// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia.Threading;
using Wonder.Extensibility.Contracts;
using Wonder.Extensibility.Packages;
using Wonder.Extensibility.Workers;
using static Wonder.Core.LauncherText;

namespace Wonder.Desktop.Hosting;

/// <summary>Owns installed tools for the whole launcher, including shells that never open the desktop.</summary>
internal sealed partial class WorkerTools : IDisposable
{
    private readonly LauncherRuntime _runtime;
    private readonly Dictionary<string, WorkerPackage> _bundled = new(StringComparer.Ordinal);
    private readonly ExtensionStore _store;
    private readonly Dictionary<string, WorkerSelection> _selected = new(StringComparer.Ordinal);
    private readonly Dictionary<string, WorkerSlot> _active = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Instance, string Tool), FabricModule[]> _links = [];
    private readonly Dictionary<string, string> _errors = new(StringComparer.Ordinal);
    internal event Action? Changed;
    internal IReadOnlyDictionary<string, string> Errors => _errors;
    internal IEnumerable<WorkerSelection> Installed => _selected.Values;
    internal IEnumerable<WorkerSlot> Active => _active.Values;
    internal int? ProcessId(string id) => _active.GetValueOrDefault(id)?.ProcessId;

    internal WorkerTools(LauncherRuntime runtime, WorkerPackage[] companions)
    {
        _runtime = runtime;
        _store = runtime.Extensions;
        try
        {
            foreach (var record in _store.Workers(message => _errors[""] = message))
            {
                LoadSelection(record);
            }
        }
        catch (Exception error) when (ExtensionStore.IsPackageError(error)) { _errors[""] = error.Message; }
        if (!runtime.SafeMode)
            foreach (var package in companions)
            {
                var id = package.Reference.Id;
                if (_bundled.TryAdd(id, package) && !_selected.ContainsKey(id)) _active.Add(id, new WorkerSlot(package));
            }
    }

    internal bool Bundled(string id) => _bundled.ContainsKey(id);

    internal bool Linked(string id, string instance)
    {
        lock (_links) return _links.ContainsKey((instance, id));
    }

    internal void Link(WorkerSlot slot, string instance, bool enable)
    {
        if (slot.Revoked || _runtime.SafeMode) return;
        var key = (instance, slot.Package.Reference.Id);
        bool active;
        lock (_links)
        {
            if (enable) _links[key] = slot.Package.Payload.Modules;
            else _links.Remove(key);
            active = _links.Keys.Any(k => k.Instance == instance);
        }
        _runtime.Games.SetEnabled(instance, active);
    }

    internal FabricModule[] LinkedModules(string instance)
    {
        lock (_links) return _links.Where(x => x.Key.Instance == instance).SelectMany(x => x.Value).ToArray();
    }

    private void Revoke(string id)
    {
        if (!_active.Remove(id, out var old)) return;
        string[] instances;
        lock (_links) instances = _links.Keys.Where(k => k.Tool == id).Select(k => k.Instance).ToArray();
        foreach (var instance in instances) Link(old, instance, false);
        old.Dispose();
    }

    private void Apply(WorkerSelection next, WorkerPackage? package)
    {
        var id = next.Current.Id;
        _selected[id] = next;
        Revoke(id);
        _errors.Remove(id);
        if (next.Recovered) _errors[id] = RecoveryNotice(next);
        if (!_runtime.SafeMode && next.Enabled && package is not null) _active.Add(id, CreateSlot(next, package));
        Changed?.Invoke();
    }

    internal ToolHandle? Open(string definitionId, IComponentState? state = null)
    {
        var split = definitionId.LastIndexOf('.');
        if (split < 1 || !_active.TryGetValue(definitionId[..split], out var slot)) return null;
        var app = slot.Package.Manifest.Contributions.Applications.FirstOrDefault(a => a.Id == definitionId[(split + 1)..]);
        return app is null ? null : new ToolHandle(_runtime, slot, app, state);
    }

    public void Dispose()
    {
        Changed = null;
        foreach (var item in _active.Values) item.Dispose();
        _active.Clear();
    }
}

/// <summary>The UI owns leases. A short idle grace lets a view switch keep the same activation.</summary>
internal sealed class WorkerSlot(WorkerPackage package, string? previousHash = null, WorkerTools? trialOwner = null) : IDisposable
{
    private WorkerTools? _trial = trialOwner;
    internal Task BeginAsync() => _trial?.ValidateTrialAsync(this, confirmed: false) ?? Task.CompletedTask;
    internal async Task ConfirmAsync()
    {
        if (_trial is null) return;
        await _trial.ValidateTrialAsync(this, confirmed: true);
        _trial = null;
    }

    private WorkerProcess? _worker;
    private int _references;
    private int _revision;
    internal WorkerPackage Package => package;
    internal string? PreviousHash => previousHash;
    internal ToolGameActions Actions { get; } = new();
    internal int? ProcessId => _worker?.ProcessId;
    private readonly CancellationTokenSource _revocation = new();
    internal CancellationToken Revocation => _revocation.Token;
    internal bool Revoked { get; private set; }
    internal string? Error { get; private set; }
    internal event Action? Changed;

    internal WorkerProcess Worker
    {
        get
        {
            ObjectDisposedException.ThrowIf(Revoked, this);
            if (Error is not null) throw new InvalidOperationException(Error);
            if (_worker is null)
            {
                var worker = _worker = new WorkerProcess(package);
                worker.Stopped += () => Dispatcher.UIThread.Post(() => Fail(worker, Tr("工具进程已停止。")));
            }
            return _worker;
        }
    }

    internal void Retain()
    {
        _revision++;
        _references++;
    }

    internal void Release()
    {
        if (--_references != 0 || Revoked) return;
        var revision = ++_revision;
        DispatcherTimer.RunOnce(() =>
        {
            if (_references == 0 && revision == _revision) Stop();
        }, TimeSpan.FromMilliseconds(750));
    }

    internal bool Owns(WorkerProcess worker) => _worker == worker && !Revoked;

    internal void Fail(WorkerProcess worker, string message)
    {
        if (_worker != worker || Revoked) return;
        Error = message;
        Stop();
        Changed?.Invoke();
        _trial?.Recover(this);
    }

    internal void Retry()
    {
        if (Revoked || Error is null) return;
        Error = null;
        Changed?.Invoke();
    }

    private void Stop()
    {
        var worker = _worker;
        _worker = null;
        worker?.Dispose();
    }

    public void Dispose()
    {
        if (Revoked) return;
        Revoked = true;
        _revocation.Cancel();
        _revocation.Dispose();
        Stop();
        Changed?.Invoke();
        Changed = null;
    }
}
