// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Wonder.Extensibility.Packages;
using static Wonder.Core.LauncherText;

namespace Wonder.Desktop.Hosting;

internal sealed partial class WorkerTools
{
    private readonly SemaphoreSlim _updates = new(1, 1);

    private static string RecoveryNotice(WorkerSelection record) =>
        TrFormat($"上次更新没有成功，已恢复 {record.Current.Name} {record.Current.Version} 和它的应用数据。");

    private WorkerSlot CreateSlot(WorkerSelection record, WorkerPackage package) =>
        new(package, record.Previous?.Sha256, record.Trial is null ? null : this);

    private void LoadSelection(WorkerSelection record)
    {
        var id = record.Current.Id;
        _selected.Add(id, record);
        if (_runtime.SafeMode) return;
        try
        {
            if (record.Trial is { Started: true })
            {
                var restored = record.Stable with { Recovered = true };
                Apply(restored, _store.SaveSelection(restored));
            }
            else if (record.Enabled)
            {
                try { Apply(record, _store.ReadWorker(record.Current)); }
                catch (Exception error) when (record.Trial != null && ExtensionStore.IsPackageError(error))
                {
                    var restored = record.Stable with { Recovered = true };
                    Apply(restored, _store.SaveSelection(restored));
                }
            }
            else if (record.Recovered) _errors[id] = RecoveryNotice(record);
        }
        catch (Exception error) when (ExtensionStore.IsPackageError(error)) { _errors[id] = error.Message; }
    }

    private async Task UpdateAsync(Func<Task> change)
    {
        await _updates.WaitAsync();
        try
        {
            ObjectDisposedException.ThrowIf(_runtime.IsDisposed, this);
            await change();
        }
        finally { _updates.Release(); }
    }

    internal Task InstallAsync(WorkerPackage package) => UpdateAsync(async () =>
    {
        var existing = _selected.GetValueOrDefault(package.Reference.Id);
        var stable = existing?.Stable;
        WorkerSelection next;
        if (stable?.Current == package.Reference)
            next = stable with { Enabled = true, Recovered = false };
        else
            next = new(package.Reference, true, stable?.Current, stable is null ? null : new(stable.Enabled, stable.Previous));
        await Task.Run(() => _store.SaveWorker(next, package));
        if (!_runtime.IsDisposed) Apply(next, package);
    });

    internal Task SetEnabledAsync(string id, bool enabled) => UpdateAsync(async () =>
    {
        var current = _selected[id];
        var next = current with { Enabled = enabled, Recovered = false,
            Trial = current.Trial is { } trial ? trial with { Started = false } : null };
        var package = await Task.Run(() => _store.SaveSelection(next));
        if (!_runtime.IsDisposed) Apply(next, package);
    });

    internal Task RestoreAsync(string id) => UpdateAsync(async () =>
    {
        var old = _selected[id];
        if (old.Previous is null) throw new InvalidOperationException(Tr("没有可恢复的工具版本。"));
        var next = old.Trial is not null ? old.Stable : new WorkerSelection(old.Previous, true, old.Current);
        var previous = await Task.Run(() => _store.SaveSelection(next));
        if (!_runtime.IsDisposed) Apply(next, previous);
    });

    internal void Remove(string id)
    {
        if (!_updates.Wait(0)) throw new InvalidOperationException(Tr("工具繁忙，请稍后再试。"));
        try
        {
            _store.RemoveWorker(id);
            _selected.Remove(id);
            Revoke(id);
            if (_bundled.TryGetValue(id, out var bundled)) _active.Add(id, new WorkerSlot(bundled));
            _errors.Remove(id);
            Changed?.Invoke();
        }
        finally { _updates.Release(); }
    }

    // Persist the start marker before the first worker call. A power loss before the first
    // validated response restores the last good selection without running candidate code.
    internal Task ValidateTrialAsync(WorkerSlot slot, bool confirmed) => UpdateAsync(async () =>
    {
        var id = slot.Package.Reference.Id;
        if (_active.GetValueOrDefault(id) != slot || slot.Error != null) throw new ObjectDisposedException(nameof(WorkerSlot));
        var record = _selected[id];
        if (record.Trial is not { } trial || !confirmed && trial.Started) return;
        var next = record with { Trial = confirmed ? null : trial with { Started = true } };
        await Task.Run(() => _store.WriteWorkerRecord(next));
        _selected[id] = next;
    });

    internal void Recover(WorkerSlot slot) => UiOperation.Start(() => UpdateAsync(async () =>
    {
        var id = slot.Package.Reference.Id;
        if (_active.GetValueOrDefault(id) != slot || _selected[id].Trial is null) return;
        var next = _selected[id].Stable with { Recovered = true };
        try
        {
            var previous = await Task.Run(() => _store.SaveSelection(next));
            if (!_runtime.IsDisposed) Apply(next, previous);
        }
        catch (Exception error) when (ExtensionStore.IsPackageError(error)) { _errors[id] = error.Message; }
    }));
}
