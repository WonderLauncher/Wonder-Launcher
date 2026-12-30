// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia.Threading;
using Wonder.Desktop.Components;
using Wonder.Extensibility.Contracts;
using Wonder.ToolSdk;
using Wonder.Extensibility.Packages;
using Wonder.Extensibility.Workers;
using static Wonder.Core.LauncherText;

namespace Wonder.Desktop.Hosting;

/// <summary>One native presentation binding. All worker communication is asynchronous.</summary>
public sealed partial class ToolHandle : IComponentRuntime
{
    private readonly LauncherRuntime _runtime;
    private readonly WorkerSlot _slot;
    private readonly WorkerApplication _app;
    private readonly ToolData _data;
    private readonly string _applicationId;
    private string _saved, _notice = "";
    private string? _draft;
    private bool _visible, _disposed, _dirty, _rendering;
    private ToolSnapshot? _shown;
    public ToolView? View { get; private set; }
    private bool _executing;
    public bool Busy => _executing || CurrentReceipt?.Sending == true;
    public bool Revoked => _slot.Revoked;
    public string? Error => _slot.Revoked ? Tr("工具已停用。") : _slot.Error;
    public event EventHandler? Changed;
    public IReadOnlyDictionary<string, string> Values { get; private set; } = new Dictionary<string, string>();

    internal ToolHandle(LauncherRuntime runtime, WorkerSlot slot, WorkerApplication app, IComponentState? state)
    {
        _runtime = runtime;
        _slot = slot;
        _app = app;
        _data = new(slot, state);
        _applicationId = (state as ILibraryState)?.ApplicationId ?? slot.Package.Manifest.Id + "." + app.Id;
        (_saved, _draft) = _data.Read();
        _slot.Changed += SlotChanged;
        Publish();
    }

    public void Resume()
    {
        if (_disposed || _visible || _slot.Revoked) return;
        _visible = true;
        _slot.Retain();
        ObserveGame(true);
        _shown = null;
        Publish();
        Refresh();
    }

    public void Suspend()
    {
        if (!_visible) return;
        _visible = false;
        ObserveGame(false);
        _slot.Release();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Suspend();
        _slot.Changed -= SlotChanged;
        Changed = null;
    }

    private void SlotChanged()
    {
        if (_disposed) return;
        _shown = null;
        View = null;
        Publish();
        if (_visible && Error is null) Refresh();
    }

    private void Refresh()
    {
        if (!_visible || _disposed || Error is not null) return;
        _dirty = true;
        if (!_rendering && !Busy) UiOperation.Start(RenderAsync);
    }

    private async Task RenderAsync()
    {
        _rendering = true;
        var worker = _slot.Worker;
        try
        {
            while (_dirty && _visible && !_disposed && !Busy && Error is null)
            {
                _dirty = false;
                var snapshot = Snapshot();
                await _slot.BeginAsync();
                var view = await worker.RenderAsync(snapshot, CancellationToken.None);
                if (Error is not null) break;
                if (!_slot.Owns(worker)) { _dirty = true; break; }
                Validate(view);
                await _slot.ConfirmAsync();
                if (_dirty || !_visible || _disposed || Busy || !_slot.Owns(worker)) continue;
                _shown = snapshot;
                View = view;
                Publish();
            }
        }
        catch (Exception error) { _slot.Fail(worker, Explain(error)); }
        finally
        {
            _rendering = false;
            if (_dirty && _visible && !_disposed && !Busy && Error is null) Refresh();
        }
    }

    private void Validate(ToolView view)
    {
        if (view.Title.Length > 160 || view.Text.Length > 4096 || view.Caption.Length > 512 ||
            view.Input?.Length > 2048 || view.Placeholder?.Length > 256 || view.Input is not null && !_app.TextInput ||
            view.Buttons.Length > 6 || view.Buttons.Any(b => b is null || !_app.Commands.Contains(b.Command) ||
                string.IsNullOrWhiteSpace(b.Label) || b.Label.Length > 100) ||
            view.Buttons.DistinctBy(b => b.Command).Count() != view.Buttons.Length)
            throw new InvalidDataException(Tr("工具返回了无效的界面或未声明的操作。"));
    }

    public void Invoke(string actionId, string? value = null)
    {
        if (!_visible || _disposed || _slot.Revoked || Busy) return;
        if (actionId == "$edit" && _app.TextInput && value is { Length: <= 2048 })
        {
            if (_draft == value) return;
            _data.Save(_saved, value);
            _draft = value;
            Publish();
            return;
        }
        if (actionId == "$retry") { _slot.Retry(); return; }
        if (actionId == "$link") { ToggleLink(); return; }
        if (actionId == "$inspect") { UiOperation.Start(InspectAsync); return; }
        if (CanInspect || _shown is null || View is null || !View.Buttons.Any(b => b.Command == actionId && b.Enabled) ||
            value is { Length: > 2048 } || value is not null && !_app.TextInput) return;
        var command = new ToolInvocation(_shown, actionId, Guid.NewGuid().ToString("N"), value);
        UiOperation.Start(() => InvokeAsync(command));
    }

    private async Task InvokeAsync(ToolInvocation command)
    {
        var worker = _slot.Worker;
        _slot.Retain();
        _executing = true;
        _notice = "";
        Publish();
        try
        {
            var result = await worker.InvokeAsync(command, CancellationToken.None);
            if (_disposed || Error is not null || !_slot.Owns(worker)) return;
            if (result.State?.Length > 8192 || result.Notice?.Length > 1024)
                throw new InvalidDataException(Tr("工具返回的数据过大。"));
            var message = result.Game is null ? result.Notice : await ExecuteGameAsync(command, result.Game);
            if (_disposed || Error is not null || !_slot.Owns(worker)) return;
            if (result.State is { } next && next != _saved)
            {
                _data.Save(next, _draft);
                _saved = next;
            }
            _notice = message ?? "";
        }
        catch (Exception error) { _slot.Fail(worker, Explain(error)); }
        finally
        {
            _executing = false;
            _slot.Release();
            if (!_disposed)
            {
                _shown = null;
                Publish();
                Refresh();
            }
        }
    }

    private static string Explain(Exception error) => error switch
    {
        TimeoutException => Tr("工具响应超时，已停止该进程。"),
        IOException or ObjectDisposedException or OperationCanceledException => Tr("工具进程已停止。"),
        _ => error.Message
    };

    private void Publish()
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["title"] = View?.Title ?? _app.Title,
            ["text"] = Error ?? View?.Text ?? Tr("正在打开工具…"),
            ["caption"] = View?.Caption ?? "",
            ["linked"] = Linked ? "true" : "false",
            ["canLink"] = CanLink ? "true" : "false",
            ["unknown"] = CanInspect ? "true" : "false",
            ["active"] = View?.Active == true ? "true" : "false",
            ["notice"] = Notice,
            ["highlight"] = View?.Highlight == true ? "true" : "false",
            ["ready"] = _shown is not null && !Busy && Error is null ? "true" : "false",
            ["failed"] = Error is null ? "false" : "true",
            ["busy"] = Busy ? "true" : "false"
        };
        if (View is { } view)
        {
            if (view.Input is not null) values["input"] = _draft ?? view.Input;
            if (view.Placeholder is not null) values["placeholder"] = view.Placeholder;
            foreach (var button in view.Buttons)
            {
                values["label." + button.Command] = button.Label;
                values["enabled." + button.Command] = button.Enabled ? "true" : "false";
            }
        }
        Values = values;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
