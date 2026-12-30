// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.
using Wonder.Extensibility.Contracts;
using static Wonder.Core.LauncherText;

namespace Wonder.Extensibility;

public sealed partial class PluginManager
{
    /// <summary>Guides supplied by successfully activated plugins in the current generation.</summary>
    public IReadOnlyList<PluginGuideContribution> Guides
    {
        get
        {
            lock (_gate)
                return _running.OrderBy(item => item.Key, StringComparer.Ordinal)
                    .Where(item => item.Value.Context.Guide is not null)
                    .Select(item => new PluginGuideContribution(item.Key, item.Value.Context.Guide!)).ToArray();
        }
    }

    /// <summary>Open only the current activation's declared media. Recheck links after package updates.</summary>
    public FileStream OpenGuideVideo(PluginGuideContribution contribution)
    {
        lock (_gate)
        {
            if (!_running.TryGetValue(contribution.PluginId, out var plugin) ||
                !ReferenceEquals(plugin.Context.Guide, contribution.Guide) ||
                contribution.Guide.Course?.VideoFile is not { } file)
                throw new InvalidOperationException(Tr("教程已关闭或没有视频。"));
            var directory = _installed[contribution.PluginId].Directory;
            var path = CheckedLocalPath(directory, Path.Combine(directory, Path.Combine(SplitRelativePath(file))));
            return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        }
    }

    private static PluginGuideRegistration ValidateGuide(PluginGuideRegistration guide) => GuideValidation.Validate(guide);
}
