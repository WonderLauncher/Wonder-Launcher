// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Wonder.Desktop.Components;
using Wonder.Extensibility.Contracts;

namespace Wonder.Desktop.Hosting;

/// <summary>Copy on the first change. The package hash selects a version of this app's state and draft.
/// Switching the program needs no destructive rewrite of the workspace, even when the desktop is closed.</summary>
internal sealed class ToolData(WorkerSlot slot, IComponentState? state)
{
    private const string Current = "tool.";
    private const string Backup = "tool.previous.";
    private readonly string _version = slot.Package.Reference.Sha256;

    internal (string Saved, string? Draft) Read()
    {
        if (state is null) return ("", null);
        var data = state.Snapshot;
        var current = data.GetValueOrDefault(Current + "hash");
        var other = data.GetValueOrDefault(Backup + "hash");
        var fromBackup = current != _version && other is not null &&
            (other == _version || other == slot.PreviousHash);
        var prefix = fromBackup ? Backup : Current;
        return (data.GetValueOrDefault(prefix + "state", ""), data.GetValueOrDefault(prefix + "input"));
    }

    internal void Save(string saved, string? draft)
    {
        if (state is not ILibraryState library) return;
        var data = library.Snapshot;
        var changes = new Dictionary<string, string?>
        {
            [Current + "hash"] = _version,
            [Current + "state"] = saved,
            [Current + "input"] = draft
        };
        if (data.GetValueOrDefault(Current + "hash") != _version)
        {
            var previous = slot.PreviousHash ?? data.GetValueOrDefault(Current + "hash");
            if (previous is not null && previous != data.GetValueOrDefault(Backup + "hash"))
            {
                changes[Backup + "hash"] = previous;
                changes[Backup + "state"] = data.GetValueOrDefault(Current + "state");
                changes[Backup + "input"] = data.GetValueOrDefault(Current + "input");
            }
        }
        library.Update(changes);
    }
}
