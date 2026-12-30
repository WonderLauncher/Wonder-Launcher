// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.Text.Json;

namespace Wonder.Extensibility.Games;

/// <summary>Names one entry into a world. Re-entering the same save creates a different target.</summary>
public readonly record struct GameWorld(string InstanceId, string RunId, long Epoch);
public readonly record struct GameProtocol(string Id, int Major);
public sealed record GameUpdate(GameWorld World, GameProtocol Protocol, string Kind, long Revision,
    long Cursor, JsonElement Body);
public enum GameConnection { Waiting, Connected, InWorld, Disconnected }
public sealed record GameSessionInfo(string InstanceId, string RunId, GameConnection State, GameWorld? World);
public enum GameOutcome { Applied, Rejected, Unknown, StaleTarget, Unavailable, Busy }
public sealed record GameReply(string OperationId, GameOutcome Outcome, string? Detail = null, JsonElement Body = default);

/// <summary>All interested tools share one channel per game. Observers never own the Java process.</summary>
public sealed class GameSessions(Action<Exception>? listenerError = null) : IDisposable
{
    private readonly object _gate = new();
    private readonly Dictionary<string, GameConnectionHost> _runs = new(StringComparer.Ordinal);
    private readonly HashSet<string> _enabled = new(StringComparer.Ordinal);
    private bool _disposed;

    public event Action? Changed;
    public event Action<GameUpdate>? Received;

    public IReadOnlyList<GameSessionInfo> Running
    {
        get
        {
            GameConnectionHost[] runs;
            lock (_gate) runs = _runs.Values.ToArray();
            return runs.Select(r => r.Info).ToArray();
        }
    }

    public bool EnabledFor(string instanceId)
    {
        lock (_gate) return _enabled.Contains(instanceId);
    }

    /// <summary>Only affects this launcher session. Disabling disconnects without touching saves or killing Java.</summary>
    public void SetEnabled(string instanceId, bool enabled)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
        GameConnectionHost[] removed = [];
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (enabled) _enabled.Add(instanceId);
            else
            {
                _enabled.Remove(instanceId);
                removed = _runs.Values.Where(r => r.InstanceId == instanceId).ToArray();
            }
        }
        foreach (var run in removed) run.Dispose();
        Notify();
    }

    /// <summary>Call just before process creation. Keep the returned handle alive through process exit.</summary>
    public IDisposable? Prepare(string instanceId, string runId, IDictionary<string, string?> environment)
    {
        GameConnectionHost run;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            environment.Remove(GameConnectionHost.Variable);
            if (!_enabled.Contains(instanceId)) return null;
            if (_runs.ContainsKey(runId)) throw new InvalidOperationException("The game run is already bound.");
            run = new GameConnectionHost(instanceId, runId, Notify, Deliver, End);
            _runs.Add(runId, run);
        }
        try { run.Start(environment); }
        catch { run.Dispose(); throw; }
        Notify();
        return run;
    }

    private void End(GameConnectionHost run)
    {
        lock (_gate) _runs.Remove(run.RunId);
        Notify();
    }

    public GameUpdate? Latest(GameWorld world, GameProtocol protocol) => Find(world)?.Latest(world, protocol);

    public Task<GameReply> SendAsync(GameWorld world, GameProtocol protocol, string action,
        object body, string operationId, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operationId);
        return Find(world)?.SendAsync(world, protocol, action, body, operationId, ct)
            ?? Task.FromResult(new GameReply(operationId, GameOutcome.StaleTarget));
    }

    private GameConnectionHost? Find(GameWorld world)
    {
        lock (_gate)
            return _runs.TryGetValue(world.RunId, out var run) && run.InstanceId == world.InstanceId ? run : null;
    }

    private void Notify()
    {
        if (Changed is not { } handlers) return;
        foreach (Action handler in handlers.GetInvocationList())
            try { handler(); } catch (Exception error) { listenerError?.Invoke(error); }
    }

    private void Deliver(GameUpdate update)
    {
        if (Received is not { } handlers) return;
        foreach (Action<GameUpdate> handler in handlers.GetInvocationList())
            try { handler(update); } catch (Exception error) { listenerError?.Invoke(error); }
    }

    public void Dispose()
    {
        GameConnectionHost[] runs;
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            runs = _runs.Values.ToArray();
            _enabled.Clear();
            Changed = null;
            Received = null;
        }
        foreach (var run in runs) run.Dispose();
    }
}
