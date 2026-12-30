// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.IO.Compression;
using Avalonia.Threading;
using Wonder.Application;
using Wonder.Core;
using Wonder.Extensibility.Packages;
using Wonder.Infrastructure;
using Wonder.ToolSdk;
using static Wonder.Core.LauncherText;

namespace Wonder.Desktop.Hosting;

/// <summary>Maps an author shelf to native project/version models. Only the host opens the approved ZIP.</summary>
internal sealed class ToolResourceSources(WorkerTools tools) : IResourceSources
{
    private sealed record Shelf(WorkerSlot Slot, WorkerSource Definition, ResourceOrigin Origin);
    private sealed record Batch(byte[] Package, string[] Names, CancellationToken Revoked);

    public event Action? Changed
    {
        add => tools.Changed += value;
        remove => tools.Changed -= value;
    }

    private IEnumerable<Shelf> Shelves()
    {
        Dispatcher.UIThread.VerifyAccess();
        foreach (var tool in tools.Active)
        foreach (var source in tool.Package.Manifest.Contributions.Sources)
        {
            var package = tool.Package.Reference;
            var kind = source.Kind == "resourcePack" ? DownloadResourceKind.ResourcePack : DownloadResourceKind.Shader;
            yield return new(tool, source, new(package.Id + "." + source.Id, source.Title, kind, package.Sha256));
        }
    }

    public IReadOnlyList<ResourceOrigin> Available => Shelves().Select(x => x.Origin).ToArray();

    private Shelf Find(ResourceOrigin? origin) => Shelves().FirstOrDefault(s => s.Origin == origin)
        ?? throw new InvalidOperationException(Tr("此资源来源已停用或版本已变化，请重新选择来源后再试。"));

    public async Task<ResourceSearchResult> SearchAsync(ResourceOrigin source, string query, string? minecraft,
        int offset, CancellationToken ct)
    {
        var shelf = Find(source);
        if (offset < 0 || query.Length > 256 || minecraft?.Length > 100) throw new ArgumentException(Tr("资源筛选条件无效。"));
        var page = await QueryAsync(shelf, new(query, minecraft, offset, 20), ct);
        return new(page.Projects.Select(p => new ResourceProject(p.Id, p.Title, p.Description, source.Kind)
            { Origin = source, Author = shelf.Slot.Package.Manifest.Author }).ToArray(), page.Total, offset);
    }

    private Task<ShelfPage> QueryAsync(Shelf shelf, ShelfQuery query, CancellationToken ct) =>
        tools.QueryAsync(shelf.Slot, new(0, Service: shelf.Definition.Id, Search: query),
            result => ValidatePage(shelf.Definition, query, result.Page), ct);

    private static ShelfPage ValidatePage(WorkerSource shelf, ShelfQuery query, ShelfPage? page)
    {
        static bool Valid(string text, int limit) => ExtensionArchive.ValidText(text, limit);
        static bool Id(string id) => ExtensionArchive.ValidId(id);
        if (page?.Projects is not { } projects || projects.Length > query.Limit || page.Total is < 0 or > 100000 ||
            page.Total < projects.Length || projects.Any(p => p == null || !Id(p.Id) || !Valid(p.Title, 140) ||
                !Valid(p.Description, 1000) || query.ProjectId != null && query.ProjectId != p.Id ||
                p.Releases is not { Length: > 0 and <= 32 } || p.Releases.Any(v => v == null || !Id(v.Id) ||
                    !Valid(v.Name, 120) || !shelf.Archives.Contains(v.FileName, StringComparer.Ordinal) ||
                    v.GameVersions is not { Length: > 0 and <= 64 } || v.GameVersions.Any(g => !Valid(g, 80)) ||
                    v.Requires is not { Length: <= 16 } || v.Requires.Any(d => d == null || !Id(d.ProjectId) || !Id(d.VersionId))) ||
                p.Releases.DistinctBy(v => v.Id).Count() != p.Releases.Length) ||
            projects.DistinctBy(p => p.Id).Count() != projects.Length)
            throw new InvalidDataException(Tr("资源来源返回了超限数据或未声明的文件。"));
        return page;
    }

    private async Task<ShelfProject> ProjectAsync(Shelf shelf, string project, CancellationToken ct)
    {
        var page = await QueryAsync(shelf, new("", null, 0, 1, project), ct);
        return page.Projects.SingleOrDefault() ?? throw new InvalidDataException(TrFormat($"资源项目 {project} 已不可用。"));
    }

    public async Task<IReadOnlyList<ResourceVersion>> VersionsAsync(ResourceProject project, CancellationToken ct)
    {
        var shelf = Find(project.Origin);
        var listing = await ProjectAsync(shelf, project.Id, ct);
        using var zip = new ZipArchive(new MemoryStream(shelf.Slot.Package.Archive, writable: false), ZipArchiveMode.Read);
        return listing.Releases.Select(v =>
        {
            var size = zip.GetEntry("resources/" + v.FileName)!.Length;
            var file = new DownloadFile($"wonder-package:{shelf.Origin.PackageHash}/{v.FileName}", v.FileName, Size: size);
            return new ResourceVersion(v.Id, project.Id, v.Name, v.Id, v.GameVersions, [], [file],
                v.Requires.Select(d => new ResourceDependency(d.ProjectId, d.VersionId, "required")).ToArray())
                { ReleaseType = "release" };
        }).ToArray();
    }

    private async Task<Batch> ResolveAsync(ResourceInstallRequest request, CancellationToken ct)
    {
        var shelf = Find(request.Project.Origin);
        if (shelf.Origin.Kind != request.Project.Kind || request.Version.ProjectId != request.Project.Id)
            throw new InvalidDataException(Tr("资源版本不属于所选项目。"));
        var releases = new Dictionary<string, string>(StringComparer.Ordinal);
        var visiting = new HashSet<string>(StringComparer.Ordinal);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await Visit(request.Project.Id, request.Version.Id);
        if (shelf.Slot.Revoked) throw new InvalidOperationException(Tr("扩展资源来源未启用。"));
        return new(shelf.Slot.Package.Archive, names.ToArray(), shelf.Slot.Revocation);

        async Task Visit(string project, string version)
        {
            ct.ThrowIfCancellationRequested();
            if (releases.TryGetValue(project, out var pinned))
            {
                if (pinned != version || visiting.Contains(project))
                    throw new InvalidDataException(Tr("所选扩展资源存在循环依赖或版本冲突。"));
                return;
            }
            if (releases.Count >= 32) throw new InvalidDataException(Tr("资源依赖层级过多。"));
            visiting.Add(project);
            releases.Add(project, version);
            var listing = await ProjectAsync(shelf, project, ct);
            var entry = listing.Releases.FirstOrDefault(item => item.Id == version)
                ?? throw new InvalidOperationException(Tr("资源版本已不可用。"));
            if (!request.DownloadOnly && !entry.GameVersions.Contains(request.MinecraftVersion, StringComparer.Ordinal))
                throw new InvalidDataException(Tr("发布包不兼容当前目标实例。"));
            if (project == request.Project.Id &&
                (request.Version.Files.Count != 1 || request.Version.Files[0].Destination != entry.FileName ||
                    !request.Version.Dependencies.SequenceEqual(entry.Requires.Select(d => new ResourceDependency(d.ProjectId, d.VersionId, "required")))))
                throw new InvalidDataException(Tr("项目文件或依赖已变化，请重新选择版本。"));
            if (!request.DownloadOnly)
                foreach (var dep in entry.Requires) await Visit(dep.ProjectId, dep.VersionId);
            if (!names.Add(entry.FileName)) throw new InvalidDataException(Tr("依赖文件名冲突：") + entry.FileName);
            visiting.Remove(project);
        }
    }

    public async Task<string> InstallAsync(ResourceInstallRequest request, IProgress<DownloadProgress> progress, CancellationToken ct)
    {
        var batch = await Dispatcher.UIThread.InvokeAsync(() => ResolveAsync(request, ct)).ConfigureAwait(false);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(batch.Revoked, ct);
        try
        {
            var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            using var zip = new ZipArchive(new MemoryStream(batch.Package, writable: false), ZipArchiveMode.Read);
            foreach (var name in batch.Names)
            {
                stop.Token.ThrowIfCancellationRequested();
                files.Add(name, ExtensionArchive.ReadEntry(zip, "resources/" + name, 33554432));
            }
            return await MinecraftDownloadCatalog.InstallPackagedAsync(request, files, progress, stop.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested && batch.Revoked.IsCancellationRequested)
        { throw new InvalidOperationException(Tr("扩展资源来源未启用。")); }
    }
}
