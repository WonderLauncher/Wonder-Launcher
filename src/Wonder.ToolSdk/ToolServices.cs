// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

namespace Wonder.ToolSdk;

/// <summary>The single UTF-8 file requested by this importer in the directory the user chose.</summary>
public sealed record ImportFile(string FileName, string Text);

/// <summary>Root is relative to the selection. Play is relative to the game root. Use "." for the root itself.</summary>
public sealed record ImportProfile(string Id, string Name, string Root, string Version, string Play = ".");

/// <summary>Only suggestions. The host checks each installation and asks the player before registering it.</summary>
public sealed record ImportReport(ImportProfile[] Profiles, string? Notice = null);

/// <summary>Facts about the instance the player is inspecting. No paths, commands, logs or credentials.</summary>
public sealed record InstanceFacts(string Minecraft, string[] Loaders, int MinimumMemoryMb, int MaximumMemoryMb,
    bool CustomJava, int MissingMetadata, int EnabledModCount, bool FabricApi, bool Partial, string Language);

/// <summary>A plain-language finding. Advice is displayed to the user and never executed.</summary>
public sealed record Finding(string Title, string Advice, bool Warning = false);

/// <summary>Read-only advice for one inspection.</summary>
public sealed record DiagnosticReport(Finding[] Findings);

/// <summary>Search one shelf in pages or fetch the exact project requested by the host.</summary>
public sealed record ShelfQuery(string Query, string? Minecraft, int Offset, int Limit, string? ProjectId = null);
/// <summary>One required release on the same shelf.</summary>
public sealed record ShelfDependency(string ProjectId, string VersionId);
/// <summary>FileName is an archive declared by the source in plugin.json. The host owns the destination.</summary>
public sealed record ShelfRelease(string Id, string Name, string[] GameVersions, string FileName, ShelfDependency[] Requires);
/// <summary>Project identifiers are local to one source.</summary>
public sealed record ShelfProject(string Id, string Title, string Description, ShelfRelease[] Releases);
/// <summary>Search results, before desktop presentation.</summary>
public sealed record ShelfPage(ShelfProject[] Projects, int Total);

public sealed partial class Activation
{
    internal readonly Dictionary<string, Func<ShelfQuery, ShelfPage>> Shelves = new(StringComparer.Ordinal);

    /// <summary>Provide a searchable, versioned source of packaged archives to the download center.</summary>
    public void BindSource(string id, Func<ShelfQuery, ShelfPage> search)
    {
        ArgumentNullException.ThrowIfNull(search);
        if (_ready || !Shelves.TryAdd(id, search)) throw new InvalidOperationException("Duplicate or late resource source.");
    }

    internal readonly Dictionary<string, Func<InstanceFacts, DiagnosticReport>> Diagnostics = new(StringComparer.Ordinal);

    /// <summary>Register a check for an instance the user explicitly asks to inspect.</summary>
    public void BindDiagnostic(string id, Func<InstanceFacts, DiagnosticReport> inspect)
    {
        ArgumentNullException.ThrowIfNull(inspect);
        if (_ready || !Diagnostics.TryAdd(id, inspect)) throw new InvalidOperationException("Duplicate or late diagnostic registration.");
    }

    internal readonly Dictionary<string, Func<ImportFile, ImportReport>> Importers = new(StringComparer.Ordinal);

    /// <summary>Bind one manifest importer. Parse the supplied text without touching the game or writing an index.</summary>
    public void BindImporter(string id, Func<ImportFile, ImportReport> read)
    {
        ArgumentNullException.ThrowIfNull(read);
        if (_ready || !Importers.TryAdd(id, read)) throw new InvalidOperationException("Duplicate or late importer registration.");
    }
}
