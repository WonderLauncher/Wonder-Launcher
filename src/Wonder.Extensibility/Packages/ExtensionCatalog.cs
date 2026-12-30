// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using static Wonder.Core.LauncherText;
using static Wonder.Extensibility.Packages.ExtensionArchive;

namespace Wonder.Extensibility.Packages;

/// <summary>One immutable directory snapshot. A row never grants execution permission.</summary>
internal sealed partial class ExtensionCatalog
{
    internal sealed record Review(string Status, string Reviewer, DateTimeOffset ReviewedAt, string Sha256);
    internal sealed record Release(string Id, string Version, string Name, string Author, string Kind,
        int Size, string Sha256, string[] Required, string? File = null, int Sdk = 0, int SdkMinor = 0,
        string? HostBuild = null, Review? Review = null, string? DownloadUrl = null, string? Description = null);

    private const int IndexLimit = 2 * 1024 * 1024;
    private static readonly JsonSerializerOptions CatalogJson = new(Json)
        { UnmappedMemberHandling = JsonUnmappedMemberHandling.Skip };
    private readonly Func<Release, CancellationToken, Task<byte[]>> _read;
    internal string Name { get; }
    internal string Location { get; }
    internal IReadOnlyList<Release> Releases { get; }
    internal int Skipped { get; }

    // Different runtime targets may share a release number but have distinct host builds.
    // Keep one disabled row for a version which does not support the current launcher.
    internal IEnumerable<Release> ForHost(string build) => Releases
        .GroupBy(item => (item.Kind, item.Id, item.Version))
        .Select(group => group.FirstOrDefault(item => item.HostBuild == build) ?? group.First());

    internal static Task<ExtensionCatalog> ReadLocalAsync(string index, CancellationToken ct)
    {
        return Task.Run(() =>
        {
            var file = Path.GetFullPath(index);
            var root = Path.GetDirectoryName(file)!;
            return new ExtensionCatalog(ReadFile(file, IndexLimit), file, (entry, stop) => Task.Run(() =>
            {
                var path = Path.Combine(root, entry.File!);
                if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
                    throw new InvalidDataException(Tr("目录中的安装包不能是链接。"));
                return ReadFile(path, entry.Size);
            }, stop), local: true);
        }, ct);
    }

    private ExtensionCatalog(byte[] json, string location, Func<Release, CancellationToken, Task<byte[]>> read, bool local)
    {
        _read = read;
        Location = location;
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { AllowDuplicateProperties = false, MaxDepth = 16 });
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("schemaVersion", out var schema) ||
            schema.ValueKind != JsonValueKind.Number || !schema.TryGetInt32(out var v) || v != 2 ||
            !root.TryGetProperty("product", out var product) || product.ValueKind != JsonValueKind.String || !product.ValueEquals("wonder") ||
            !root.TryGetProperty("name", out var title) || title.ValueKind != JsonValueKind.String || !ValidText(title.GetString(), 128) ||
            !root.TryGetProperty("releases", out var releases) || releases.ValueKind != JsonValueKind.Array || releases.GetArrayLength() > 2048)
            throw new InvalidDataException(Tr("请选择 Wonder 新版扩展目录 index.json。"));
        Name = title.GetString()!;
        var entries = new List<Release>();
        foreach (var element in releases.EnumerateArray())
        {
            try
            {
                if (element.Deserialize<Release>(CatalogJson) is { } item && Supported(item, local)) entries.Add(item);
            }
            catch (JsonException) { /* Skip a single incompatible release, not the rest of the catalog. */ }
        }
        // Conflicting records for the same version must not be settled by display order.
        Releases = entries.GroupBy(e => (e.Id, e.Version, e.HostBuild)).Where(group => group.Count() == 1)
            .Select(group => group.Single()).OrderBy(e => e.Kind == "kernel" ? 2 : e.Required.Length > 1 ? 1 : 0)
            .ThenBy(e => e.Name).ThenByDescending(e => Version.Parse(e.Version)).ToArray();
        Skipped = releases.GetArrayLength() - Releases.Count;
    }

    private static bool Supported(Release e, bool local)
    {
        if (!ValidId(e.Id) || !ValidText(e.Name, 128) || !ValidText(e.Author, 256) || !Version.TryParse(e.Version, out var ver) ||
            ver.Build < 0 || ver.Revision >= 0 || ver.ToString() != e.Version || e.Size is <= 0 or > MaxZipBytes ||
            e.Description != null && !ValidText(e.Description, 2048) ||
            e.Sha256.Length != 64 || !e.Sha256.All(char.IsAsciiHexDigit) ||
            !ValidList(e.Required) || !e.Required.Contains(e.Kind) ||
            e.Required.Any(role => role is not ("worker" or "course" or "kernel" or "game" or "importers" or "diagnostics" or "sources")))
            return false;
        if (e.File is { } file)
        {
            if (e.DownloadUrl != null || !PackagePaths.IsPathSegment(file) || !file.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) return false;
        }
        else if (local || !IsHttps(e.DownloadUrl)) return false;
        if (e.Review is { } review && (review.Status is not ("verified" or "revoked") || review.ReviewedAt == default ||
            !ValidText(review.Reviewer, 128) || !review.Sha256.Equals(e.Sha256, StringComparison.OrdinalIgnoreCase))) return false;
        return e.Kind switch
        {
            "worker" => e.Sdk == 1 && e.SdkMinor is >= 0 and <= 1 && e.HostBuild == null,
            "course" => e.Sdk == 0 && e.HostBuild == null,
            "kernel" => e.Sdk == 0 && Guid.TryParseExact(e.HostBuild, "N", out _),
            _ => false
        };
    }

    private static bool IsHttps(string? link) => ValidText(link, 2048) && Uri.TryCreate(link, UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps && uri.Host.Length > 0 && uri.UserInfo.Length == 0 && uri.Fragment.Length == 0;

    private static IEnumerable<string> Roles(IExtensionPackage package)
    {
        if (package is WorkerPackage worker)
        {
            yield return "worker";
            if (worker.Manifest.FabricMods.Length != 0) yield return "game";
            if (worker.Manifest.Contributions.Diagnostics.Length != 0) yield return "diagnostics";
            if (worker.Manifest.Contributions.Importers.Length != 0) yield return "importers";
            if (worker.Manifest.Contributions.Sources.Length != 0) yield return "sources";
        }
        else if (package is KernelPackage kernel)
        {
            yield return "kernel";
            if (kernel.Companion != null) yield return "worker";
            if (kernel.Manifest.FabricMods.Length != 0) yield return "game";
        }
        else yield return "course";
    }

    internal async Task<IExtensionPackage> InspectAsync(Release item, CancellationToken ct)
    {
        if (!Releases.Contains(item)) throw new ArgumentException(Tr("此版本已不在所选目录中。"));
        var bytes = await _read(item, ct).ConfigureAwait(false);
        return await Task.Run(() =>
        {
            if (bytes.Length != item.Size || !Convert.ToHexString(SHA256.HashData(bytes)).Equals(item.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException(Tr("扩展包大小或摘要与目录不符。"));
            var package = Inspect(bytes);
            var reference = package.Reference;
            bool Describes(string description) => item.Description is null || item.Description == description;
            var matches = package switch
            {
                WorkerPackage tool => item.Kind == "worker" && Describes(tool.Manifest.Description) && tool.Manifest.Author == item.Author &&
                    tool.Manifest.Worker.Sdk == item.Sdk && tool.Manifest.Worker.SdkMinor == item.SdkMinor,
                CoursePackage course => item.Kind == "course" && Describes(course.Installation.Manifest.Description) && course.Installation.Manifest.Author == item.Author,
                KernelPackage kernel => item.Kind == "kernel" && Describes(kernel.Manifest.Description) && kernel.Manifest.Author == item.Author &&
                    kernel.Manifest.Kernel.HostBuild == item.HostBuild,
                _ => false
            };
            if (!matches || !Roles(package).ToHashSet(StringComparer.Ordinal).SetEquals(item.Required) ||
                reference.Id != item.Id || reference.Version != item.Version || reference.Name != item.Name)
                throw new InvalidDataException(Tr("扩展的名称、版本或入口与目录不一致。"));
            return package;
        }, ct).ConfigureAwait(false);
    }
}
