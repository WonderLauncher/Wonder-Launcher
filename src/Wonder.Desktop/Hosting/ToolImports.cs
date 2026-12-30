// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.Security.Cryptography;
using System.Text;
using Wonder.Application;
using Wonder.Core;
using Wonder.Extensibility.Packages;
using Wonder.ToolSdk;
using static Wonder.Core.LauncherText;

namespace Wonder.Desktop.Hosting;

internal sealed record ImportChoice(GameInstance Instance, string Source, WorkerSlot? Slot = null,
    string? File = null, string? Digest = null, ImportProfile? Profile = null);
internal sealed record ImportPreview(IReadOnlyList<ImportChoice> Choices, IReadOnlyList<string> Notices,
    IReadOnlyList<GameInstance> Native);

internal static class ToolImports
{
    internal static bool Matches(WorkerTools tools, string path) => tools.Active.Any(slot =>
        slot.Package.Manifest.Contributions.Importers.Any(i => File.Exists(Path.Combine(path, i.FileName))));

    internal static async Task<ImportPreview> ReadAsync(WorkerTools tools, IInstanceDiscovery discovery, string selected, CancellationToken ct, GameInstance? refresh = null)
    {
        var path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(selected));
        var binding = refresh?.ImportBinding;
        var results = new Dictionary<string, DiscoveryResult>(WonderPath.Comparer);
        var original = results[path] = await discovery.DiscoverAsync(path, ct);
        var choices = original.Instances.Select(item => new ImportChoice(item, Tr("内置识别"))).ToList();
        if (refresh != null) choices.Clear();
        var diagnostics = new List<string>();
        if (original.Instances.Count != 0) diagnostics.AddRange(original.Diagnostics);
        foreach (var slot in tools.Active.ToArray())
        foreach (var importer in slot.Package.Manifest.Contributions.Importers)
        {
            ct.ThrowIfCancellationRequested();
            if (binding != null && (slot.Package.Reference.Id != binding.ToolId || importer.Id != binding.ImporterId ||
                importer.FileName != binding.FileName)) continue;
            var file = Path.Combine(path, importer.FileName);
            if (!File.Exists(file)) continue;
            var label = slot.Package.Reference.Name + " · " + importer.Title;
            try
            {
                var input = await Task.Run(() =>
                {
                    CheckLink(file);
                    var bytes = ExtensionArchive.ReadFile(file, 32768);
                    return (File: new ImportFile(importer.FileName, new UTF8Encoding(false, true).GetString(bytes).TrimStart('\ufeff')),
                        Digest: Convert.ToHexString(SHA256.HashData(bytes)));
                }, ct);
                var report = await tools.QueryAsync(slot, new(0, Service: importer.Id, Import: input.File),
                    r => Validate(r.Imported), ct);
                if (!string.IsNullOrWhiteSpace(report.Notice)) diagnostics.Add(label + " · " + report.Notice);
                foreach (var profile in report.Profiles)
                {
                    try
                    {
                        ct.ThrowIfCancellationRequested();
                        var folder = DirectoryBelow(path, profile.Root);
                        var play = DirectoryBelow(folder, profile.Play);
                        if (!results.TryGetValue(folder, out var found))
                            results[folder] = found = await discovery.DiscoverAsync(folder, ct);
                        var template = found.Instances.FirstOrDefault(x =>
                            x.Source is InstanceSource.Official or InstanceSource.Hmcl or InstanceSource.Pcl &&
                            x.VersionId == profile.Version && WonderPath.Comparer.Equals(x.RootDirectory, folder));
                        if (template == null) throw new InvalidDataException(TrFormat($"未在目录中找到版本 {profile.Version}。"));
                        var key = "tool:" + importer.FileName + ":" + profile.Id;
                        if (refresh != null && (refresh.SourceProfileId != key ||
                            !WonderPath.Comparer.Equals(folder, refresh.RootDirectory))) continue;
                        var canonical = OperatingSystem.IsWindows() ? folder.ToUpperInvariant() : folder;
                        var id = "tool-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical + "\n" + key)));
                        var candidate = template with
                        {
                            Id = refresh?.Id ?? id, SourceProfileId = key, Name = profile.Name, SourcePath = folder,
                            ImportBinding = new(path, importer.FileName, slot.Package.Reference.Id, importer.Id),
                            DefaultGameDirectory = play, ConfigSource = file + " · " + profile.Id, ImportedSettings = new(),
                            Overrides = new(), PresetIconPath = null
                        };
                        candidate.Validate();
                        choices.Add(new(candidate, label + " · " + profile.Id, slot, file, input.Digest, profile));
                    }
                    catch (Exception error) when (ExtensionStore.IsPackageError(error) || error is InvalidOperationException)
                    { diagnostics.Add(label + " · " + profile.Name + " · " + error.Message); }
                }
            }
            catch (Exception error) when (error is not OperationCanceledException || !ct.IsCancellationRequested)
            { diagnostics.Add(label + " · " + error.Message); }
        }
        if (refresh != null && choices.Count == 0)
            diagnostics.Add(Tr("找不到原档案。请核对清单，并确认对应的导入器已启用。现有登记已保留。"));
        return new(choices, diagnostics, refresh is null ? results.Values.SelectMany(r => r.Instances).ToArray() : []);
    }

    internal static async Task<DiscoveryResult> ConfirmAsync(ImportChoice[] choices, CancellationToken ct)
    {
        await Task.Run(() =>
        {
            foreach (var group in choices.Where(c => c.File != null).GroupBy(c => c.File!))
            {
                ct.ThrowIfCancellationRequested();
                CheckLink(group.Key);
                var digest = Convert.ToHexString(SHA256.HashData(ExtensionArchive.ReadFile(group.Key, 32768)));
                foreach (var choice in group)
                {
                    if (choice.Digest != digest)
                        throw new InvalidDataException(Tr("导入清单已变化，请重新选择目录。"));
                    var folder = DirectoryBelow(Path.GetDirectoryName(group.Key)!, choice.Profile!.Root);
                    DirectoryBelow(folder, choice.Profile.Play);
                    if (choice.Instance.MetadataPaths.Any(file => !System.IO.File.Exists(file)))
                        throw new InvalidDataException(Tr("游戏版本文件已变化，请重新选择目录。"));
                }
            }
        }, ct);
        if (choices.Any(choice => choice.Slot?.Revoked == true))
            throw new InvalidOperationException(Tr("识别器已更换或停用，请重新选择目录。"));
        return new(choices.Select(c => c.Instance).ToArray(), []);
    }

    private static ImportReport Validate(ImportReport? report)
    {
        if (report?.Profiles is not { Length: <= 64 } || report.Notice?.Length > 512 ||
            report.Profiles.Any(p => p == null || !ExtensionArchive.ValidId(p.Id) ||
                !ExtensionArchive.ValidText(p.Name, 120) || !ExtensionArchive.ValidText(p.Root, 256) ||
                !ExtensionArchive.ValidText(p.Version, 200) || !ExtensionArchive.ValidText(p.Play, 256)))
            throw new InvalidDataException(Tr("识别器返回的档案不符合要求。"));
        return report;
    }

    private static string DirectoryBelow(string root, string relative)
    {
        if (relative == ".") return root;
        foreach (var part in PackagePaths.SplitRelativePath(relative))
        {
            root = Path.Combine(root, part);
            if (!Directory.Exists(root)) throw new DirectoryNotFoundException(TrFormat($"找不到目录 {relative}。"));
            CheckLink(root);
        }
        return root;
    }

    private static void CheckLink(string path)
    {
        if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidDataException(Tr("扩展识别器不能沿链接读取其他目录。"));
    }
}
