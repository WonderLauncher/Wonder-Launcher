// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.
namespace Wonder.Extensibility.Contracts;

/// <summary>Host-owned destinations available to a declarative plugin guide.</summary>
public enum PluginGuideTarget
{
    None,
    Instances,
    InstanceMemory,
    InstanceLaunch,
    PluginConfiguration,
    InstanceOverview,
    InstanceLaunchLog,
    Downloads,
    DownloadTasks,
    Mods,
    Modpacks,
    ResourcePacks,
    Shaders,
    DataPacks,
    Accounts,
    InstanceResources,
    ComponentLibrary,
    Personalization,
    LauncherSettings,
    Plugins,
    Workspace,
    GameSettings,
    Extensions
}

public enum PluginGuideResult { Completed, Skipped }

/// <summary>One guide message and an optional host-owned navigation action.</summary>
public sealed record PluginGuideStep(string Text)
{
    /// <summary>Course navigation and transcript. Times are absolute milliseconds from the first frame.</summary>
    public string Title { get; init; } = "";
    public string Hint { get; init; } = "";
    public int StartMilliseconds { get; init; }
    public PluginGuideTarget Target { get; init; }
    public string ActionLabel { get; init; } = "";
    public double HoldMilliseconds { get; init; } = 3300;
}

/// <summary>Zero-based first step. Notes are plain text, never executable markup.</summary>
public sealed record PluginGuideChapter(int FirstStep, string Title, string Summary, string Notes = "");

/// <summary>
/// An optional non-linear presentation. VideoFile is a package-relative WebM or MP4, never a URL.
/// The same steps remain usable without a media runtime. Only the host renders controls and opens targets.
/// </summary>
public sealed record PluginGuideCourse(IReadOnlyList<PluginGuideChapter> Chapters)
{
    public string? VideoFile { get; init; }
    public int DurationMilliseconds { get; init; }
}

/// <summary>A guide registered synchronously during Activate; the host owns its window and navigation.</summary>
public sealed record PluginGuideRegistration(string Title, IReadOnlyList<PluginGuideStep> Steps,
    Action<PluginGuideResult> Complete)
{
    /// <summary>Zero-based step to resume when the guide is opened.</summary>
    public int StartStep { get; init; }
    public PluginGuideCourse? Course { get; init; }
    /// <summary>Optional live bookmark read each time a course reopens within the same activation.</summary>
    public Func<int>? ResumeStep { get; init; }
    /// <summary>Called by the host when advancing to a zero-based step, so the plugin can save progress.</summary>
    public Action<int>? StepChanged { get; init; }
    public PluginGuideTarget CompletionTarget { get; init; }
}

/// <summary>A current guide contribution paired with the plugin that owns its data and configuration.</summary>
public sealed record PluginGuideContribution(string PluginId, PluginGuideRegistration Guide);
