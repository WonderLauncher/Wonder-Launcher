// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using static Wonder.Extensibility.Packages.ExtensionArchive;
using static Wonder.Core.LauncherText;

namespace Wonder.Extensibility.Packages;

internal sealed record KernelModule(string HostBuild, string Assembly, string Type)
{
    public string[] Replaces { get; init; } = [];
    public string[] Decorates { get; init; } = [];
    public string[] Modifies { get; init; } = [];
}

internal sealed record KernelManifest(int SchemaVersion, string Id, string Name, string Version, string Author,
    string Description, KernelModule Kernel)
{
    public string? Companion { get; init; }
    public string[] Requires { get; init; } = [];
    public string[] FabricMods { get; init; } = [];
}

internal sealed record ExtensionReference(string Id, string Name, string Version, string Sha256);

/// <summary>Read and verify once. Installation and the loader both consume the exact bytes reviewed.</summary>
internal sealed class KernelPackage : IExtensionPackage
{
    internal KernelManifest Manifest { get; }
    public ExtensionReference Reference { get; }
    public byte[] Archive { get; }
    internal WorkerPackage? Companion { get; private init; }
    internal ManagedPayload Payload { get; }
    internal string Risk => Payload.Risk;
    internal IReadOnlyDictionary<string, byte[]> Assemblies => Payload.Assemblies;
    internal string EntryName => Payload.EntryName;
    internal FabricModule[] Modules => Payload.Modules;

    private KernelPackage(KernelManifest manifest, byte[] archive, ManagedPayload payload)
    {
        Manifest = manifest;
        Reference = new(manifest.Id, manifest.Name, manifest.Version, Convert.ToHexString(SHA256.HashData(archive)));
        Archive = archive;
        Payload = payload;
    }

    internal static KernelPackage Read(string path) => Inspect(path) as KernelPackage ??
        throw new InvalidDataException(Tr("所选包不是内核扩展。"));

    internal static KernelPackage Parse(ZipArchive zip, byte[] bytes, byte[] json)
    {
        var manifest = JsonSerializer.Deserialize<KernelManifest>(json, Json);
        if (manifest is null || manifest.SchemaVersion != 2 || !ValidId(manifest.Id) ||
            !ValidText(manifest.Name, 128) || !ValidText(manifest.Author, 256) || !ValidText(manifest.Description, 2048) ||
            !System.Version.TryParse(manifest.Version, out var version) || version.Build < 0 ||
            version.Revision >= 0 || version.ToString() != manifest.Version ||
            !ValidList(manifest.Requires) || !manifest.Requires.All(ValidId) || !ValidList(manifest.FabricMods))
            throw new InvalidDataException(Tr("内核扩展清单的格式或身份信息无效。"));
        var module = manifest.Kernel;
        if (!Guid.TryParseExact(module.HostBuild, "N", out _) || !ValidText(module.Type, 384) ||
            !ValidText(module.Assembly, 256) || !module.Assembly.StartsWith("kernel/", StringComparison.Ordinal) ||
            !module.Assembly.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ||
            !ValidList(module.Replaces) || !ValidList(module.Decorates) || !ValidList(module.Modifies) ||
            module.Replaces.Length + module.Decorates.Length + module.Modifies.Length == 0)
            throw new InvalidDataException(Tr("内核扩展入口或接管声明无效。"));
        WorkerPackage? tool = null;
        if (manifest.Companion is { } file)
        {
            if (!file.StartsWith("tools/", StringComparison.Ordinal) || !file.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException(Tr("附带工具路径无效。"));
            tool = (WorkerPackage)Inspect(ReadEntry(zip, file, MaxZipBytes), toolOnly: true);
        }
        return new(manifest, bytes, ManagedPayload.Read(zip, "kernel", module.Assembly, manifest.FabricMods))
        {
            Companion = tool
        };
    }
}
