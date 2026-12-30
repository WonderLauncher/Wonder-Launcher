// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.Text.Json;
using static Wonder.Core.LauncherText;

namespace Wonder.Extensibility.Packages;

/// <summary>Current and previous authorized archives. No code or mod runs during discovery.</summary>
internal sealed record WorkerTrial(bool WasEnabled, ExtensionReference? Older, bool Started = false);

internal sealed record WorkerSelection(ExtensionReference Current, bool Enabled,
    ExtensionReference? Previous = null, WorkerTrial? Trial = null, bool Recovered = false)
{
    internal WorkerSelection Stable => Trial is null ? this : new(Previous!, Trial.WasEnabled, Trial.Older);
}

internal sealed partial class ExtensionStore
{
    private string WorkerPath(string id)
    {
        if (!ExtensionArchive.ValidId(id)) throw new InvalidDataException(Tr("工具标识无效。"));
        return Location("workers", id + ".json");
    }

    internal IEnumerable<WorkerSelection> Workers(Action<string> report)
    {
        var folder = Path.GetDirectoryName(WorkerPath("index"))!;
        if (!Directory.Exists(folder)) yield break;
        foreach (var path in Directory.EnumerateFiles(folder, "*.json").Order(StringComparer.Ordinal))
        {
            WorkerSelection selection;
            try
            {
                var id = Path.GetFileNameWithoutExtension(path);
                selection = JsonSerializer.Deserialize<WorkerSelection>(ExtensionArchive.ReadFile(WorkerPath(id), 16 * 1024),
                    ExtensionArchive.Json) ?? throw new InvalidDataException(Tr("工具记录无效。"));
                if (selection.Current.Id != id || selection.Previous is not null && selection.Previous.Id != id ||
                    selection.Trial is not null && (selection.Previous is null ||
                    selection.Trial.Older is { } older && older.Id != id))
                    throw new InvalidDataException(Tr("工具标识与文件不匹配。"));
            }
            catch (Exception error) when (IsPackageError(error)) { report(error.Message); continue; }
            yield return selection;
        }
    }

    internal WorkerPackage ReadWorker(ExtensionReference reference)
    {
        if (reference.Sha256.Length != 64 || !reference.Sha256.All(char.IsAsciiHexDigitUpper) ||
            ExtensionArchive.Inspect(PackagePath(reference)) is not WorkerPackage package || package.Reference != reference)
            throw new InvalidDataException(TrFormat($"工具 {reference.Id} 的内容已改变，请重新导入并确认。"));
        return package;
    }

    internal WorkerPackage? SaveSelection(WorkerSelection selection)
    {
        var package = selection.Enabled ? ReadWorker(selection.Current) : null;
        WriteWorkerRecord(selection);
        return package;
    }

    internal void SaveWorker(WorkerSelection selection, WorkerPackage approved)
    {
        if (approved.Reference != selection.Current) throw new InvalidOperationException();
        Retain(approved);
        WriteWorkerRecord(selection);
    }

    internal void WriteWorkerRecord(WorkerSelection selection) =>
        WriteBytes(WorkerPath(selection.Current.Id), JsonSerializer.SerializeToUtf8Bytes(selection, ExtensionArchive.Json));

    internal void RemoveWorker(string id) => File.Delete(WorkerPath(id));
}
