// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.IO.Compression;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using static Wonder.Extensibility.Packages.ExtensionArchive;
using static Wonder.Core.LauncherText;

namespace Wonder.Extensibility.Packages;

/// <summary>Read-only metadata validation for code packages. Never resolves or executes a candidate assembly.</summary>
internal sealed record ManagedPayload(string Risk, IReadOnlyDictionary<string, byte[]> Assemblies, string EntryName, FabricModule[] Modules)
{
    private static readonly HashSet<string> HostLibraries = new(StringComparer.OrdinalIgnoreCase)
    {
        "Wonder.Core", "Wonder.Application", "Wonder.Desktop", "Wonder.Infrastructure",
        "Wonder.UI", "Wonder.UI.Avalonia", "Wonder.Workspace", "Wonder.Extensibility", "Wonder.Extensibility.Contracts"
    };

    private static bool DesktopOnly(string name) => HostLibraries.Contains(name) ||
        name.Equals("Avalonia", StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("Avalonia.", StringComparison.OrdinalIgnoreCase);

    internal static ManagedPayload Read(ZipArchive zip, string folder, string entryPath, string[] fabricMods)
    {
        var risk = System.Text.Encoding.UTF8.GetString(ReadEntry(zip, "RISK.md", 64 * 1024)).Trim();
        if (risk.Length == 0 || ReadEntry(zip, "LICENSE", 1024 * 1024).Length == 0)
            throw new InvalidDataException(Tr("扩展缺少风险说明或许可。"));

        var assemblies = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        string? entryName = null;
        foreach (var file in zip.Entries.Where(e => e.FullName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)))
        {
            if (!file.FullName.StartsWith(folder + "/", StringComparison.Ordinal))
                throw new InvalidDataException(TrFormat($"程序集应位于 {folder} 目录。"));
            var image = ReadEntry(zip, file.FullName, MaxZipBytes);
            using var pe = new PEReader(new MemoryStream(image, writable: false));
            if (!pe.HasMetadata) throw new BadImageFormatException(Tr("扩展入口需要托管程序集。"));
            var reader = pe.GetMetadataReader();
            if (!reader.IsAssembly) throw new BadImageFormatException(Tr("扩展入口需要托管程序集。"));
            var name = reader.GetString(reader.GetAssemblyDefinition().Name);
            if (folder == "worker" && reader.AssemblyReferences.Any(handle =>
                DesktopOnly(reader.GetString(reader.GetAssemblyReference(handle).Name))))
                throw new InvalidDataException(TrFormat($"普通工具程序集 {name} 引用了桌面私有接口。请使用工具 SDK。"));
            if (DesktopOnly(name) || name.StartsWith("System.", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("Wonder.ToolSdk", StringComparison.OrdinalIgnoreCase) || !assemblies.TryAdd(name, image))
                throw new InvalidDataException(Tr("请移除重复的程序集或宿主共享库。"));
            if (file.FullName == entryPath) entryName = name;
        }
        var jars = zip.Entries.Where(f => f.FullName.EndsWith(".jar", StringComparison.OrdinalIgnoreCase)).ToArray();
        if (jars.Length != fabricMods.Length ||
            fabricMods.Any(f => !f.StartsWith("game/", StringComparison.Ordinal) || !f.EndsWith(".jar", StringComparison.Ordinal)))
            throw new InvalidDataException(Tr("游戏模组与包内声明不匹配。"));
        var modules = fabricMods.Select(f => FabricModule.Read(ReadEntry(zip, f, MaxZipBytes))).ToArray();
        return new(risk, assemblies, entryName ?? throw new InvalidDataException(Tr("扩展包中找不到入口程序集。")), modules);
    }
}
