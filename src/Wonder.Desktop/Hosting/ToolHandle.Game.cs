// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.Text.Json;
using System.Text.Json.Nodes;
using Avalonia.Threading;
using Wonder.ToolSdk;
using Wonder.Extensibility.Games;
using Wonder.Extensibility.Packages;
using static Wonder.Core.LauncherText;

namespace Wonder.Desktop.Hosting;

public sealed partial class ToolHandle
{
    private int _refreshPending;
    private ToolGameActions.Receipt? CurrentReceipt =>
        _shown is { Instance: { } instance, World: { } world } && Protocol is { } channel
            ? _slot.Actions.Find(new(instance.Id, world.RunId, world.Epoch), channel) : null;
    private GameProtocol? Protocol => _app.Game is { } link ? new GameProtocol(link.Protocol, link.Major) : null;
    public bool Linked => _app.Game is not null && _runtime.Instances.SelectedInstance is { } selected &&
        _runtime.Tools.Linked(_slot.Package.Reference.Id, selected.Id);
    private string? LinkIssue => _app.Game is not null && !Linked && _runtime.Instances.SelectedInstance is { } instance
        ? FabricModule.Incompatibility(_slot.Package.Payload.Modules, instance) : null;
    public bool CanLink => !Busy && !_disposed && !_slot.Revoked && _app.Game is not null &&
        !_runtime.Instances.IsBusy && _runtime.Instances.SelectedInstance is not null && LinkIssue is null;
    public bool CanInspect => CurrentReceipt?.Unknown == true;
    public string Notice => LinkIssue ?? (CurrentReceipt is { } receipt && (receipt.Sending || receipt.Unknown || _notice.Length == 0)
        ? receipt.Message : _notice);

    private void ObserveGame(bool subscribe)
    {
        if (_app.Game is null) return;
        if (subscribe)
        {
            _runtime.Instances.Changed += InstanceChanged;
            _runtime.Games.Changed += GameChanged;
            _slot.Actions.Changed += ActionsChanged;
        }
        else
        {
            _runtime.Instances.Changed -= InstanceChanged;
            _runtime.Games.Changed -= GameChanged;
            _slot.Actions.Changed -= ActionsChanged;
        }
    }

    private void ActionsChanged()
    {
        if (_disposed) return;
        Publish();
        if (_dirty && !Busy) Refresh();
    }

    private void InstanceChanged(object? sender, EventArgs args) => GameChanged();

    private void GameChanged()
    {
        if (Interlocked.Exchange(ref _refreshPending, 1) != 0) return;
        Dispatcher.UIThread.Post(() =>
        {
            Interlocked.Exchange(ref _refreshPending, 0);
            Refresh();
        });
    }

    private void ToggleLink()
    {
        if (!CanLink || _runtime.Instances.SelectedInstance is not { } selected ||
            _shown?.Instance?.Id != selected.Id) return;
        _runtime.Tools.Link(_slot, selected.Id, !Linked);
        Refresh();
    }

    private ToolSnapshot Snapshot()
    {
        var input = new ToolSnapshot(_app.Id, _applicationId, System.Globalization.CultureInfo.CurrentUICulture.Name, _saved);
        if (Protocol is not { } protocol || _runtime.Instances.SelectedInstance is not { } instance) return input;
        var linked = Linked;
        var world = linked ? CurrentWorld(instance.Id) : null;
        var update = world is { } target ? _runtime.Games.Latest(target, protocol) : null;
        if (_shown is { } shown && shown.Instance?.Id != instance.Id) _notice = "";
        return input with
        {
            Instance = new(instance.Id, instance.Name, instance.GameVersion,
                _runtime.Instances.LatestGameRun is { Running: true } run && run.InstanceId == instance.Id, linked),
            World = update is null ? null : new(update.World.RunId, update.World.Epoch,
                update.Revision, update.Cursor, update.Body)
        };
    }

    private GameWorld? CurrentWorld(string instanceId)
    {
        var runs = _runtime.Games.Running.Where(run => run.InstanceId == instanceId).ToArray();
        return runs.Length == 1 ? runs[0].World : null;
    }

    private async Task<string> ExecuteGameAsync(ToolInvocation command, GameIntent intent)
    {
        if (_app.Game is not { } link || Protocol is not { } protocol || !link.Actions.Contains(intent.Action) ||
            intent.Action == "inspect" || intent.Body.ValueKind != JsonValueKind.Object ||
            intent.Body.GetRawText().Length > 8192)
            throw new InvalidDataException(Tr("工具请求了未声明的游戏操作。"));
        if (command.Snapshot.World is not { } captured || command.Snapshot.Instance is not { } instance ||
            !Linked || instance.Id != _runtime.Instances.SelectedInstance?.Id) return Tr("游戏目标已变化，请重新确认。");
        var world = new GameWorld(instance.Id, captured.RunId, captured.Epoch);
        if (CurrentWorld(instance.Id) != world ||
            _runtime.Games.Latest(world, protocol)?.Revision != captured.Revision)
            return Tr("游戏目标已变化，请重新确认。");
        var body = JsonNode.Parse(intent.Body.GetRawText())!.AsObject();
        body["expectedRevision"] = captured.Revision;
        await _slot.Actions.SendAsync(_runtime.Games, world, protocol, intent.Action, body, command.OperationId);
        return "";
    }

    private async Task InspectAsync()
    {
        if (CurrentReceipt is not { Unknown: true } pending || Protocol is not { } protocol || !Linked ||
            _runtime.Instances.SelectedInstance?.Id != pending.World.InstanceId ||
            CurrentWorld(pending.World.InstanceId) != pending.World) return;
        _notice = "";
        await _slot.Actions.SendAsync(_runtime.Games, pending.World, protocol, "inspect", new { }, pending.Id);
    }
}
