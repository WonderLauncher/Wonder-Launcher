// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using static Wonder.Extensibility.Packages.ExtensionArchive;
using static Wonder.Core.LauncherText;

namespace Wonder.Extensibility.Packages;

internal sealed record WorkerEntry(int Sdk, string Assembly, string Type, int SdkMinor = 0);
internal sealed record GameBinding(string Protocol, int Major, string[] Actions);
internal sealed record WorkerApplication(string Id, string Title, string Description, string[] Commands)
{
    public string[] Variants { get; init; } = ["Card"];
    public GameBinding? Game { get; init; }
    public bool TextInput { get; init; }
}
internal sealed record WorkerSource(string Id, string Title, string Kind, string[] Archives);
internal sealed record WorkerDiagnostic(string Id, string Title);
internal sealed record WorkerImporter(string Id, string Title, string FileName);
internal sealed record WorkerContributions
{
    public WorkerApplication[] Applications { get; init; } = [];
    public WorkerImporter[] Importers { get; init; } = [];
    public WorkerDiagnostic[] Diagnostics { get; init; } = [];
    public WorkerSource[] Sources { get; init; } = [];
}
internal sealed record WorkerManifest(int SchemaVersion, string Id, string Name, string Version, string Author,
    string Description, WorkerEntry Worker, WorkerContributions Contributions)
{
    public string[] FabricMods { get; init; } = [];
}

internal sealed class WorkerPackage : IExtensionPackage
{
    internal WorkerManifest Manifest { get; }
    internal ManagedPayload Payload { get; }
    public ExtensionReference Reference { get; }
    public byte[] Archive { get; }

    private WorkerPackage(WorkerManifest manifest, ManagedPayload payload, byte[] bytes)
    {
        Manifest = manifest;
        Payload = payload;
        Archive = bytes;
        Reference = new(manifest.Id, manifest.Name, manifest.Version, Convert.ToHexString(SHA256.HashData(bytes)));
    }

    internal static WorkerPackage Parse(ZipArchive zip, byte[] bytes, byte[] json)
    {
        var manifest = JsonSerializer.Deserialize<WorkerManifest>(json, Json);
        if (manifest is null || manifest.SchemaVersion != 2 || manifest.Worker.Sdk != 1 || manifest.Worker.SdkMinor is < 0 or > 1 ||
            !ValidId(manifest.Id) || !ValidText(manifest.Name, 128) || !ValidText(manifest.Author, 256) ||
            !ValidText(manifest.Description, 2048) || !System.Version.TryParse(manifest.Version, out var version) ||
            version.Build < 0 || version.Revision >= 0 || version.ToString() != manifest.Version ||
            !ValidText(manifest.Worker.Type, 384) || !ValidList(manifest.FabricMods) ||
            !manifest.Worker.Assembly.StartsWith("worker/", StringComparison.Ordinal) ||
            !manifest.Worker.Assembly.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException(Tr("工具包的版本或入口声明无效。"));

        // Built-in applications own the first-level wonder.* names, such as wonder.notes.
        if (manifest.Id == "wonder") throw new InvalidDataException(Tr("工具标识 wonder 已保留给内置应用。"));
        var apps = manifest.Contributions.Applications;
        var importers = manifest.Contributions.Importers;
        if (importers.Length > 16 || importers.Any(i => i is null || !ValidId(i.Id) || !ValidText(i.Title, 128)
                || !ValidText(i.FileName, 128) || !PackagePaths.IsPathSegment(i.FileName)) ||
            importers.DistinctBy(i => i.Id).Count() != importers.Length)
            throw new InvalidDataException(Tr("工具包中的导入器或文件名无效。"));
        var diagnostics = manifest.Contributions.Diagnostics;
        if (diagnostics.Length > 16 || diagnostics.Any(d => d is null || !ValidId(d.Id) || !ValidText(d.Title, 128)) ||
            diagnostics.DistinctBy(d => d.Id).Count() != diagnostics.Length)
            throw new InvalidDataException(Tr("工具包中的诊断声明无效。"));
        var sources = manifest.Contributions.Sources;
        if (sources.Length > 16 || sources.Any(s => s is null || !ValidId(s.Id) || s.Id.Contains('.') || !ValidText(s.Title, 100) ||
            s.Kind is not ("resourcePack" or "shader") || !ValidList(s.Archives) || s.Archives.Length == 0 ||
            s.Archives.Any(name => !PackagePaths.IsPathSegment(name) || !name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
                || zip.GetEntry("resources/" + name) is not { Length: > 0 and <= 33554432 })) ||
            sources.DistinctBy(s => s.Id).Count() != sources.Length)
            throw new InvalidDataException(Tr("工具包中的资源来源或归档声明无效。"));
        if (apps.Length + importers.Length + diagnostics.Length + sources.Length == 0 || apps.Length > 32 || apps.Any(a => a is null || !ValidId(a.Id) || a.Id.Contains('.') ||
            manifest.Id.Length + a.Id.Length + 1 > 160 || !ValidText(a.Title, 128) || !ValidText(a.Description, 512) ||
            !ValidList(a.Commands) || !a.Commands.All(ValidId) || !ValidList(a.Variants) ||
            !a.Variants.Contains("Card") || a.Variants.Any(v => v is not ("Compact" or "Icon" or "Bar" or "Card" or "Panel")) ||
            a.Game is { } game && (!ValidId(game.Protocol) || game.Major <= 0 || !ValidList(game.Actions) ||
                game.Actions.Any(action => !ValidText(action, 80)))) ||
            apps.DistinctBy(a => a.Id).Count() != apps.Length)
            throw new InvalidDataException(Tr("请检查工具声明中的应用、形态和动作。"));
        return new(manifest, ManagedPayload.Read(zip, "worker", manifest.Worker.Assembly, manifest.FabricMods), bytes);
    }
}
