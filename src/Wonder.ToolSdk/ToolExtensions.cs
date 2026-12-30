// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.Text.Json;

namespace Wonder.ToolSdk;

/// <summary>Entry point for an SDK 1 tool. One activation per live package process.</summary>
public interface IWonderExtension
{
    /// <summary>Register the views and commands from plugin.json. Complete before the first view is shown.</summary>
    ValueTask ActivateAsync(Activation app, CancellationToken stop);
}

/// <summary>The host supplies only the selected public instance and the declared game channel.</summary>
public sealed record ToolInstance(string Id, string Name, string Minecraft, bool Running, bool Linked);
/// <summary>Latest authoritative snapshot for this tool's protocol. Epoch changes even on re-entering the same save.</summary>
public sealed record ToolWorld(string RunId, long Epoch, long Revision, long Cursor, JsonElement State);
/// <summary>Application is the manifest key. ApplicationId identifies a library copy shared by its shortcuts.</summary>
public sealed record ToolSnapshot(string Application, string ApplicationId, string Language, string State)
{
    /// <summary>Only supplied for a declared game binding when an instance is selected.</summary>
    public ToolInstance? Instance { get; init; }
    /// <summary>Null until the user links a game and the channel has sent a snapshot.</summary>
    public ToolWorld? World { get; init; }
}

/// <summary>A native button bound to a declared command. Only enabled buttons can dispatch commands.</summary>
public sealed record ToolButton(string Command, string Label, bool Enabled = true);

/// <summary>Data for the native view. Input is optional and must be declared in the manifest.</summary>
public sealed record ToolView(string Title, string Text, params ToolButton[] Buttons)
{
    /// <summary>Short secondary line below the title.</summary>
    public string Caption { get; init; } = "";
    /// <summary>Initial text for an editable view. An existing local draft takes precedence.</summary>
    public string? Input { get; init; }
    /// <summary>Hint for the empty input field.</summary>
    public string? Placeholder { get; init; }
    /// <summary>Marks a running or switched-on state.</summary>
    public bool Active { get; init; }
    /// <summary>Lights the indicator to call attention to a result.</summary>
    public bool Highlight { get; init; }
}

/// <summary>Snapshot is the state the user acted on. A subsequent world change never retargets this action.</summary>
public sealed record ToolInvocation(ToolSnapshot Snapshot, string Command, string OperationId, string? Value);

/// <summary>An action intent for the declared protocol. The host owns the target, revision and operation ID.</summary>
public sealed record GameIntent(string Action, JsonElement Body);
/// <summary>Optional local state, a notice and one game intent. Local state is not proof of game execution.</summary>
public sealed record ToolResult(string? State = null, string? Notice = null, GameIntent? Game = null)
{
    /// <summary>Use the wonder.hud v1 channel to display plain text on the current single-player HUD.</summary>
    public static ToolResult ShowOnHud(string text) => Send("show", new { text });

    /// <summary>Request an action using JSON object parameters. The host checks the world and revision before dispatch.</summary>
    public static ToolResult Send(string action, object parameters, string? state = null) =>
        new(state, Game: new GameIntent(action, JsonSerializer.SerializeToElement(parameters)));
}

/// <summary>Bind all declared applications and commands during ActivateAsync. No host objects cross the process.</summary>
public sealed partial class Activation
{
    internal readonly Dictionary<string, Func<ToolSnapshot, ToolView>> Views = new(StringComparer.Ordinal);
    internal readonly Dictionary<string, Func<ToolInvocation, CancellationToken, ValueTask<ToolResult>>> Commands = new(StringComparer.Ordinal);
    private bool _ready;
    internal Activation() { }

    /// <summary>Provide a side-effect free renderer for one local application ID.</summary>
    public void BindApplication(string id, Func<ToolSnapshot, ToolView> render)
    {
        ArgumentNullException.ThrowIfNull(render);
        if (_ready || !Views.TryAdd(id, render)) throw new InvalidOperationException("Duplicate or late application registration.");
    }

    /// <summary>Register an asynchronous handler for a command. Commands are serialized per live package.</summary>
    public void BindCommand(string id, Func<ToolInvocation, CancellationToken, ValueTask<ToolResult>> execute)
    {
        ArgumentNullException.ThrowIfNull(execute);
        if (_ready || !Commands.TryAdd(id, execute)) throw new InvalidOperationException("Duplicate or late command registration.");
    }

    /// <summary>Register a synchronous handler for a command. Read any draft from the invocation value.</summary>
    public void BindCommand(string id, Func<ToolInvocation, ToolResult> execute)
    {
        ArgumentNullException.ThrowIfNull(execute);
        BindCommand(id, (input, _) => ValueTask.FromResult(execute(input)));
    }

    internal void Complete(IEnumerable<string> applications, IEnumerable<string> commands, IEnumerable<string> importers,
        IEnumerable<string> diagnostics, IEnumerable<string> sources)
    {
        _ready = true;
        if (!Views.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(applications) ||
            !Commands.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(commands) ||
            !Importers.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(importers) ||
            !Diagnostics.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(diagnostics) ||
            !Shelves.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(sources))
            throw new InvalidOperationException("The tool bindings do not match the manifest.");
    }
}
