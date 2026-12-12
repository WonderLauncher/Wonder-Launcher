// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using SkiaSharp;
using Wonder.Desktop.Components;
using Wonder.Workspace;
using static Wonder.Core.LauncherText;

namespace Wonder.Desktop;

/// <summary>A desktop layout preset with optional personalization and background images indexed by shortcut order.</summary>
internal sealed class DesktopLayoutPackage
{
    internal const string Extension = ".wonderdesktop";
    private const string ManifestName = "desktop.json", LayoutName = "layout.wonderlayout", ImagesFolder = "backgrounds/";
    private const int MaximumLayoutBytes = 2 * 1024 * 1024, MaximumManifestBytes = 32 * 1024;
    internal const long MaximumPackageBytes = 128 * 1024 * 1024;
    private sealed record Manifest(int Version, string Name, Dictionary<string, JsonElement> Personalization);

    internal DesktopLayoutPackage(string name, WorkspacePreset? layout, Dictionary<string, JsonElement> settings, Dictionary<int, byte[]> backgrounds)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 120 || (layout is null && settings.Count == 0))
            throw new InvalidDataException(Tr("请为桌面布局包选择至少一项内容，并使用 1 至 120 个字符的名称。"));
        DesktopPersonalization.Apply(new LauncherSettings(), settings);
        var shortcutCount = layout?.Areas.Sum(area => area.ApplicationReferences.Count) ?? 0;
        if (backgrounds.Keys.Any(index => index < 0 || index >= shortcutCount))
            throw new InvalidDataException(Tr("桌面布局包的背景图缺少对应的快捷方式。"));
        Name = name;
        Layout = layout;
        Personalization = settings;
        Backgrounds = backgrounds;
    }

    internal string Name { get; }
    internal WorkspacePreset? Layout { get; }
    internal IReadOnlyDictionary<string, JsonElement> Personalization { get; }
    internal IReadOnlyDictionary<int, byte[]> Backgrounds { get; }

    internal static ComponentItem[] Shortcuts(WorkspaceDocument document) =>
        document.Areas.SelectMany(area => area.Components).ToArray();

    internal async Task SaveAsync(string path)
    {
        var manifest = JsonSerializer.SerializeToUtf8Bytes(new Manifest(1, Name, new(Personalization)), DesktopPersonalization.Json);
        var layout = Layout?.ToUtf8Json();
        if (Backgrounds.Values.Sum(bytes => (long)bytes.Length) + manifest.Length + (layout?.Length ?? 0) > MaximumPackageBytes)
            throw new InvalidDataException(Tr("桌面布局包超过 128 MiB，请减少导出的背景图。"));
        var temporary = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, $".wonder-desktop-{Guid.NewGuid():N}.tmp");
        try
        {
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous))
            {
                using var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true);
                await Write(ManifestName, manifest);
                if (layout is not null) await Write(LayoutName, layout);
                foreach (var (index, image) in Backgrounds)
                    await Write(ImagesFolder + index.ToString(CultureInfo.InvariantCulture) + ".png", image, CompressionLevel.NoCompression);

                async Task Write(string name, byte[] bytes, CompressionLevel compression = CompressionLevel.Fastest)
                {
                    await using var entry = archive.CreateEntry(name, compression).Open();
                    await entry.WriteAsync(bytes).ConfigureAwait(false);
                }
            }
            File.Move(temporary, path, overwrite: true);
        }
        finally { File.Delete(temporary); }
    }

    internal static async Task<DesktopLayoutPackage> ReadAsync(Stream input)
    {
        if (!input.CanSeek || input.Length > MaximumPackageBytes + MaximumLayoutBytes)
            throw new InvalidDataException(Tr("请选择本机的桌面布局包。文件大小上限为 128 MiB。"));
        using var archive = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: true);
        if (archive.Entries.Count > 1026) throw new InvalidDataException(Tr("桌面布局包的项目数量过多。"));
        var seen = new HashSet<string>(StringComparer.Ordinal);
        Manifest? manifest = null;
        WorkspacePreset? layout = null;
        var images = new Dictionary<int, byte[]>();
        long received = 0;
        try
        {
            foreach (var entry in archive.Entries)
            {
                if (!seen.Add(entry.FullName) || entry.Length < 0 || entry.Length > MaximumPackageBytes - received)
                    throw new InvalidDataException(Tr("桌面布局包包含重复项目或超出大小限制。"));
                received += entry.Length;
                switch (entry.FullName)
                {
                    case ManifestName:
                        manifest = JsonSerializer.Deserialize<Manifest>(
                            await ReadEntry(entry, MaximumManifestBytes).ConfigureAwait(false), DesktopPersonalization.Json);
                        break;
                    case LayoutName:
                        layout = WorkspacePreset.Parse(await ReadEntry(entry, MaximumLayoutBytes).ConfigureAwait(false));
                        break;
                    default:
                        if (!entry.FullName.StartsWith(ImagesFolder, StringComparison.Ordinal) ||
                            !entry.FullName.EndsWith(".png", StringComparison.Ordinal) ||
                            !int.TryParse(entry.FullName.AsSpan(ImagesFolder.Length, entry.FullName.Length - ImagesFolder.Length - 4),
                                NumberStyles.None, CultureInfo.InvariantCulture, out var index) || images.ContainsKey(index))
                            throw new InvalidDataException(Tr("桌面布局包包含无法识别的项目。"));
                        var image = await ReadEntry(entry, (int)ShortcutAppearance.MaximumSourceBytes).ConfigureAwait(false);
                        images.Add(index, image);
                        break;
                }
            }
            if (manifest is not { Version: 1, Personalization: not null })
                throw new InvalidDataException(Tr("桌面布局包缺少清单，或版本不支持。"));
            var package = new DesktopLayoutPackage(manifest.Name, layout, manifest.Personalization, images);
            foreach (var image in images.Values) CheckBackground(image);
            return package;
        }
        catch (JsonException error) { throw new InvalidDataException(Tr("桌面布局包的个性化设置格式无效。"), error); }
    }

    private static async Task<byte[]> ReadEntry(ZipArchiveEntry entry, int limit)
    {
        if (entry.Length > limit) throw new InvalidDataException(Tr("桌面布局包中的项目超过大小限制。"));
        var bytes = new byte[(int)entry.Length];
        await using var stream = entry.Open();
        await stream.ReadExactlyAsync(bytes).ConfigureAwait(false);
        var extra = new byte[1];
        if (await stream.ReadAsync(extra).ConfigureAwait(false) != 0)
            throw new InvalidDataException(Tr("桌面布局包中的项目大小与记录不符。"));
        return bytes;
    }

    internal static void CheckBackground(byte[] image)
    {
        using var stream = new MemoryStream(image, writable: false);
        using var codec = SKCodec.Create(stream);
        if (codec is null || codec.EncodedFormat != SKEncodedImageFormat.Png ||
            codec.Info.Width is <= 0 or > ShortcutAppearance.MaximumStoredEdge || codec.Info.Height is <= 0 or > ShortcutAppearance.MaximumStoredEdge)
            throw new InvalidDataException(Tr("桌面布局包中的面板背景图无效。"));
        using var pixels = new SKBitmap(codec.Info.Width, codec.Info.Height);
        if (codec.GetPixels(pixels.Info, pixels.GetPixels()) != SKCodecResult.Success)
            throw new InvalidDataException(Tr("桌面布局包中的面板背景图不完整或已损坏。"));
    }

    internal Task<string[]> InstallBackgroundsAsync(WorkspaceDocument candidate, string? dataDirectory, ComponentItem[] previous) =>
        Task.Run(() => InstallBackgrounds(candidate, dataDirectory, previous));

    internal string[] InstallBackgrounds(WorkspaceDocument candidate, string? dataDirectory, ComponentItem[]? previous = null)
    {
        if (Backgrounds.Count == 0) return [];
        if (dataDirectory is null) throw new InvalidOperationException(Tr("当前工作区没有可写的背景图目录。"));
        var items = Shortcuts(candidate);
        var builtIn = DefaultHomePreset.IsBuiltIn(this);
        var used = new HashSet<string>(items.Select(item => item.Id), StringComparer.Ordinal);
        List<string> installed = [];
        try
        {
            foreach (var (index, bytes) in Backgrounds)
            {
                var target = items[index];
                // A restore may keep the current launch shortcut if its local file is already identical.
                // Never overwrite a previous layout's image or put a reused id in the rollback list.
                if (builtIn && previous?.FirstOrDefault(old => old.DefinitionId == target.DefinitionId &&
                    old.ApplicationId == target.ApplicationId && !used.Contains(old.Id) &&
                    ShortcutAppearance.Matches(dataDirectory, old.Id, bytes)) is { } reusable)
                {
                    target.Id = reusable.Id;
                    used.Add(target.Id);
                    continue;
                }
                var id = target.Id;
                var stored = builtIn ? ShortcutAppearance.InstallBuiltIn(dataDirectory, id, bytes)
                    : ShortcutAppearance.SaveBackground(dataDirectory, id, bytes, overwrite: false);
                if (!stored)
                    throw new IOException(Tr("无法保存桌面布局包中的背景图。"));
                installed.Add(id);
            }
            return installed.ToArray();
        }
        catch
        {
            RemoveBackgrounds(dataDirectory, installed);
            throw;
        }
    }

    internal static void RemoveBackgrounds(string? dataDirectory, IEnumerable<string> installed)
    {
        foreach (var shortcutId in installed) ShortcutAppearance.ClearBackground(dataDirectory, shortcutId);
    }
}
