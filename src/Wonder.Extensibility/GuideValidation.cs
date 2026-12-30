// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Wonder.Extensibility.Contracts;
using static Wonder.Core.LauncherText;

namespace Wonder.Extensibility;

/// <summary>Validate the host's shared guide presentation model, regardless of the contribution's source.</summary>
internal static class GuideValidation
{
    private static bool HasText(string? value, int maximum) => !string.IsNullOrWhiteSpace(value) && value.Length <= maximum;

    internal static PluginGuideRegistration Validate(PluginGuideRegistration guide)
    {
        ArgumentNullException.ThrowIfNull(guide);
        var limit = guide.Course is null ? 32 : 512;
        if (!HasText(guide.Title, 256) || guide.Title.Any(char.IsControl) || guide.Complete is null ||
            !Enum.IsDefined(guide.CompletionTarget) || guide.Steps is not { Count: > 0 } || guide.Steps.Count > limit)
            throw new InvalidDataException(Tr("插件引导的标题、完成动作或步骤无效。"));

        var steps = guide.Steps.ToArray();
        if (steps.Length < 1 || steps.Length > limit || guide.StartStep < 0 || guide.StartStep >= steps.Length ||
            steps.Any(step => step is null || !HasText(step.Text, 2048) || step.Text.Any(char.IsControl) ||
                !Enum.IsDefined(step.Target) || step.ActionLabel is null || step.ActionLabel.Length > 80 ||
                step.ActionLabel.Any(char.IsControl) || !double.IsFinite(step.HoldMilliseconds) || step.HoldMilliseconds is < 0 or > 60_000))
            throw new InvalidDataException(Tr("插件引导的文字、导航目标、停留时间或起始步骤无效。"));

        return guide with
        {
            Steps = Array.AsReadOnly(steps),
            Course = guide.Course is { } course ? ValidateCourse(course, steps) : null
        };
    }

    private static PluginGuideCourse ValidateCourse(PluginGuideCourse course, PluginGuideStep[] steps)
    {
        static bool Label(string? value, int limit, bool optional = false) =>
            value is not null && (optional || !string.IsNullOrWhiteSpace(value)) &&
            value.Length <= limit && !value.Any(char.IsControl);

        if (course.Chapters is not { Count: >= 1 and <= 64 })
            throw new InvalidDataException(Tr("教程需要有效的章节目录。"));
        var chapters = course.Chapters.ToArray();
        if (chapters.Length is < 1 or > 64 || chapters.Where((c, i) =>
            c is null || !Label(c.Title, 120) || !Label(c.Summary, 256, true) ||
            c.Notes is null || c.Notes.Length > 16384 || c.Notes.Any(ch => char.IsControl(ch) && ch is not ('\n' or '\r' or '\t')) ||
            c.FirstStep >= steps.Length || (i == 0 ? c.FirstStep != 0 : c.FirstStep <= chapters[i - 1].FirstStep)).Any())
            throw new InvalidDataException(Tr("教程章节标题、讲义或起始步骤无效。"));
        if (course.VideoFile is { } file)
        {
            var name = Packages.PackagePaths.SplitRelativePath(file)[^1];
            if ((!name.EndsWith(".webm", StringComparison.OrdinalIgnoreCase) &&
                 !name.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase)) ||
                course.DurationMilliseconds is <= 0 or > 86_400_000)
                throw new InvalidDataException(Tr("教程视频文件或时长无效。"));
        }
        for (var i = 0; i < steps.Length; i++)
        {
            var step = steps[i];
            if (!Label(step.Title, 160) || !Label(step.Hint, 512, true) ||
                course.VideoFile is not null && (step.StartMilliseconds >= course.DurationMilliseconds ||
                (i == 0 ? step.StartMilliseconds != 0 : step.StartMilliseconds <= steps[i - 1].StartMilliseconds)))
                throw new InvalidDataException(Tr("教程步骤标题或时间轴无效。"));
        }
        return course with { Chapters = Array.AsReadOnly(chapters) };
    }
}
