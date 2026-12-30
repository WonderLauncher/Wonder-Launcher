// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Wonder.Core;
using static Wonder.Core.LauncherText;

namespace Wonder.Extensibility.Packages;

/// <summary>Pinned Fabric payload. It is never copied into the player's mods directory.</summary>
internal sealed record FabricModule(string Id, string Version, string Minecraft, string Sha256, byte[] Content)
{
    internal static FabricModule Read(byte[] bytes)
    {
        using var archive = new ZipArchive(new MemoryStream(bytes, writable: false), ZipArchiveMode.Read);
        using var manifest = JsonDocument.Parse(ExtensionArchive.ReadEntry(archive, "fabric.mod.json", 256 * 1024));
        var root = manifest.RootElement;
        if (!TryString(root, "id", out var id) || !ExtensionArchive.ValidId(id) ||
            !TryString(root, "version", out var version) || !root.TryGetProperty("depends", out var depends) ||
            !TryString(depends, "minecraft", out var minecraft) || !System.Version.TryParse(minecraft, out _))
            throw new InvalidDataException(Tr("此游戏模组缺少明确的 Fabric 版本信息。"));
        return new(id, version, minecraft, Convert.ToHexString(SHA256.HashData(bytes)), bytes);
    }

    internal static string? Incompatibility(FabricModule[] modules, GameInstance instance)
    {
        var loader = instance.ModLoaders.FirstOrDefault(l => l.Name.Equals("Fabric", StringComparison.OrdinalIgnoreCase));
        if (loader is null || !System.Version.TryParse(loader.Version, out var version) || version < new System.Version(0, 16, 14))
            return Tr("联动需要 Fabric Loader 0.16.14 或更新版本。关闭联动可正常启动。");
        if (modules.Length != 0 && !modules.Any(m => m.Minecraft == instance.GameVersion))
            return TrFormat($"此工具支持 Minecraft {string.Join(" / ", modules.Select(m => m.Minecraft).Distinct())}。请选择匹配的实例。");
        return null;
    }

    internal static string[] Prepare(ExtensionStore store, FabricModule[] modules, GameInstance instance)
    {
        if (modules.Length == 0) return [];
        if (Incompatibility(modules, instance) is { } reason) throw new InvalidOperationException(reason);
        var targets = modules.Where(m => m.Minecraft == instance.GameVersion).DistinctBy(m => m.Sha256).ToArray();
        if (targets.DistinctBy(m => m.Id).Count() != targets.Length)
            throw new InvalidOperationException(Tr("多个扩展需要不同版本的同一游戏模组。"));
        var folder = Path.Combine(instance.EffectiveSettings.GameDirectory ?? instance.DefaultGameDirectory, "mods");
        var api = false;
        if (Directory.Exists(folder))
        {
            foreach (var path in Directory.EnumerateFiles(folder, "*.jar"))
            {
                if (Path.GetFileName(path).StartsWith('.') || File.GetAttributes(path).HasFlag(FileAttributes.Hidden)) continue;
                var id = ReadModId(path);
                if (id == "fabric-api") api = true;
                if (targets.Any(m => m.Id == id))
                    throw new InvalidOperationException(TrFormat($"实例中已有 {id}。请关闭联动，或先手动处理同名模组。"));
            }
        }
        if (!api) throw new InvalidOperationException(Tr("此实例需要安装对应游戏版本的 Fabric API。关闭联动可正常启动。"));
        return targets.Select(store.Materialize).ToArray();
    }

    internal static string? ReadModId(string path)
    {
        try
        {
            using var zip = ZipFile.OpenRead(path);
            if (zip.GetEntry("fabric.mod.json") is null) return null;
            using var doc = JsonDocument.Parse(ExtensionArchive.ReadEntry(zip, "fabric.mod.json", 256 * 1024));
            return TryString(doc.RootElement, "id", out var id) ? id : null;
        }
        catch (Exception error) when (error is InvalidDataException or JsonException) { return null; }
    }

    private static bool TryString(JsonElement element, string name, out string text)
    {
        text = "";
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out var value) ||
            value.ValueKind != JsonValueKind.String) return false;
        text = value.GetString()!;
        return text.Length is > 0 and <= 100 && !text.Any(char.IsControl);
    }
}
