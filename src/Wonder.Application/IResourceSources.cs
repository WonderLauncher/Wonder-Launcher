// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Wonder.Core;

namespace Wonder.Application;

/// <summary>Extension-defined origins share the existing task journal, retry path and file coordinator.</summary>
public interface IResourceSources
{
    event Action? Changed;
    IReadOnlyList<ResourceOrigin> Available { get; }
    Task<ResourceSearchResult> SearchAsync(ResourceOrigin source, string query, string? minecraft, int offset, CancellationToken ct);
    Task<IReadOnlyList<ResourceVersion>> VersionsAsync(ResourceProject project, CancellationToken ct);
    Task<string> InstallAsync(ResourceInstallRequest request, IProgress<DownloadProgress> progress, CancellationToken ct);
}
