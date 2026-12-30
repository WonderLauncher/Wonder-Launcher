// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Channels;

namespace Wonder.Extensibility.Games;

/// <summary>One loopback listener per opted-in Java process. No listener exists for ordinary game launches.</summary>
internal sealed class GameConnectionHost(string instanceId, string runId, Action changed, Action<GameUpdate> deliver,
    Action<GameConnectionHost> ended) : IDisposable
{
    internal const string Variable = "WONDER_GAME_LINK";
    private readonly object _gate = new();
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    private readonly Dictionary<GameProtocol, GameUpdate> _latest = [];
    private readonly Dictionary<string, Pending> _pending = new(StringComparer.Ordinal);
    private Channel<byte[]>? _outbox;
    private long _epoch;
    private bool _left, _closed;
    private string _ticket = RandomNumberGenerator.GetHexString(64);
    private GameConnection _state = GameConnection.Waiting;

    internal string InstanceId => instanceId;
    internal string RunId => runId;
    private GameWorld? Current => _state == GameConnection.InWorld ? new(instanceId, runId, _epoch) : null;
    internal GameSessionInfo Info { get { lock (_gate) return new(instanceId, runId, _state, Current); } }

    internal GameUpdate? Latest(GameWorld target, GameProtocol protocol)
    {
        lock (_gate) return Current == target ? _latest.GetValueOrDefault(protocol) : null;
    }

    internal void Start(IDictionary<string, string?> environment)
    {
        _listener.Start(4);
        var port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        environment[Variable] = $"{port}/{runId}/{_ticket}";
        _ = AcceptAsync(_stop.Token);
    }

    private async Task AcceptAsync(CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            try
            {
                using var client = await _listener.AcceptTcpClientAsync(stop).ConfigureAwait(false);
                client.NoDelay = true;
                var stream = client.GetStream();
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop);
                timeout.CancelAfter(TimeSpan.FromSeconds(4));
                var hello = await GameWire.ReadAsync(stream, timeout.Token).ConfigureAwait(false);
                if (hello.Field("kind") != "hello" || hello.Counter("version") != GameWire.Version ||
                    hello.Field("runId") != runId || hello.Field("ticket") != _ticket) continue;
                _ticket = RandomNumberGenerator.GetHexString(64);
                await stream.WriteAsync(GameWire.Frame(new
                {
                    kind = "welcome", version = GameWire.Version, runId, ticket = _ticket
                }), timeout.Token).ConfigureAwait(false);
                await ServeAsync(stream, stop).ConfigureAwait(false);
            }
            catch (Exception error) when (error is IOException or SocketException or OperationCanceledException or
                ObjectDisposedException or InvalidDataException or JsonException)
            {
                // Bad peers are discarded. A reconnect must present the most recently issued ticket.
                if (stop.IsCancellationRequested) return;
            }
        }
    }

    private async Task ServeAsync(NetworkStream stream, CancellationToken stop)
    {
        using var session = CancellationTokenSource.CreateLinkedTokenSource(stop);
        var outbox = Channel.CreateBounded<byte[]>(new BoundedChannelOptions(32) { SingleReader = true });
        lock (_gate)
        {
            if (_closed) return;
            _outbox = outbox;
            _state = GameConnection.Connected;
        }
        changed();
        var send = WriteAsync(stream, outbox.Reader, session.Token);
        var read = ReadAsync(stream, session.Token);
        try { await Task.WhenAny(send, read).ConfigureAwait(false); }
        finally
        {
            lock (_gate)
            {
                _outbox = null;
                _state = GameConnection.Disconnected;
                _latest.Clear();
                Interrupt(GameOutcome.Unknown);
            }
            outbox.Writer.TryComplete();
            session.Cancel();
            changed();
            await Task.WhenAll(send, read).ConfigureAwait(false);
        }
    }

    private static async Task WriteAsync(NetworkStream stream, ChannelReader<byte[]> reader, CancellationToken stop)
    {
        await foreach (var bytes in reader.ReadAllAsync(stop).ConfigureAwait(false))
            await stream.WriteAsync(bytes, stop).ConfigureAwait(false);
    }

    private async Task ReadAsync(NetworkStream stream, CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            var message = await GameWire.ReadAsync(stream, stop).ConfigureAwait(false);
            if (message.Field("runId") != runId) throw new InvalidDataException("Game run mismatch");
            var kind = message.Field("kind");
            var epoch = message.Counter("worldEpoch");
            GameUpdate? update = null;
            lock (_gate)
            {
                if (_closed || _outbox is null) return;
                if (epoch == 0 || epoch < _epoch || epoch == _epoch && _left) continue;
                if (kind == "leave")
                {
                    _epoch = epoch;
                    _left = true;
                    _state = GameConnection.Connected;
                    _latest.Clear();
                    Interrupt(GameOutcome.StaleTarget);
                }
                else
                {
                    var major = message.Counter("major");
                    if (major is 0 or > int.MaxValue) throw new InvalidDataException("Game protocol version");
                    var protocol = new GameProtocol(message.Field("protocol"), (int)major);
                    if (epoch != _epoch || Current is null)
                    {
                        if (kind != "snapshot") continue;
                        Interrupt(GameOutcome.StaleTarget);
                        _epoch = epoch;
                        _left = false;
                        _state = GameConnection.InWorld;
                        _latest.Clear();
                    }
                    if (kind == "result")
                    {
                        Complete(protocol, message);
                        continue;
                    }
                    var previous = _latest.GetValueOrDefault(protocol);
                    if (previous is null && kind != "snapshot") continue;
                    if (previous is null && _latest.Count >= 64) throw new InvalidDataException("Game protocol count");
                    var revision = message.Counter("revision");
                    var cursor = message.Counter("cursor");
                    if (previous is not null && (revision < previous.Revision || cursor < previous.Cursor ||
                        kind != "snapshot" && cursor == previous.Cursor)) continue;
                    if (previous is not null && kind != "snapshot" && cursor != previous.Cursor + 1)
                        throw new InvalidDataException("Game event gap. Request a fresh snapshot on reconnect.");
                    if (!message.TryGetProperty("body", out var body) || body.ValueKind != JsonValueKind.Object)
                        throw new InvalidDataException("Missing game state");
                    update = new(new(instanceId, runId, epoch), protocol, kind, revision, cursor, body);
                    _latest[protocol] = update;
                }
            }
            if (update is not null) deliver(update);
            changed();
        }
    }

    internal async Task<GameReply> SendAsync(GameWorld target, GameProtocol protocol, string action, object body,
        string operationId, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var requestId = Guid.NewGuid().ToString("N");
        var frame = GameWire.Frame(new
        {
            kind = "action", runId, worldEpoch = target.Epoch, protocol = protocol.Id,
            major = protocol.Major, action, requestId, operationId, body
        });
        var pending = new Pending(protocol, operationId);
        lock (_gate)
        {
            if (_closed || Current != target) return new(operationId, GameOutcome.StaleTarget);
            if (!_latest.ContainsKey(protocol) || _outbox is null) return new(operationId, GameOutcome.Unavailable);
            if (_pending.Count >= 32 || !_outbox.Writer.TryWrite(frame)) return new(operationId, GameOutcome.Busy);
            _pending.Add(requestId, pending);
        }
        try { return await pending.Completion.Task.WaitAsync(TimeSpan.FromSeconds(5), ct).ConfigureAwait(false); }
        catch (Exception error) when (error is TimeoutException or OperationCanceledException)
        {
            // The server may already have applied the action. Never send a replacement automatically.
            return new(operationId, GameOutcome.Unknown);
        }
        finally { lock (_gate) _pending.Remove(requestId); }
    }

    private void Complete(GameProtocol protocol, JsonElement message)
    {
        if (!_pending.TryGetValue(message.Field("requestId"), out var request) ||
            protocol != request.Protocol || request.OperationId != message.Field("operationId")) return;
        var status = message.Field("status");
        if (status == "Accepted") return;
        var outcome = status switch
        {
            "Applied" => GameOutcome.Applied, "Rejected" => GameOutcome.Rejected,
            "StaleTarget" => GameOutcome.StaleTarget, _ => GameOutcome.Unknown
        };
        message.TryGetProperty("body", out var body);
        request.Completion.TrySetResult(new(request.OperationId, outcome,
            message.TryGetProperty("detail", out _) ? message.Field("detail") : null, body));
    }

    private void Interrupt(GameOutcome outcome)
    {
        foreach (var request in _pending.Values) request.Completion.TrySetResult(new(request.OperationId, outcome));
        _pending.Clear();
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_closed) return;
            _closed = true;
            Interrupt(GameOutcome.Unknown);
            _latest.Clear();
            _state = GameConnection.Disconnected;
        }
        _stop.Cancel();
        _listener.Stop();
        _stop.Dispose();
        ended(this);
    }

    private sealed record Pending(GameProtocol Protocol, string OperationId)
    {
        internal TaskCompletionSource<GameReply> Completion { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
