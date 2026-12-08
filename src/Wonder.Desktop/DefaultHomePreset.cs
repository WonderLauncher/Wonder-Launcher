// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Wonder.Workspace;
using static Wonder.Core.LauncherText;

namespace Wonder.Desktop;

internal static class DefaultHomePreset
{
    private static readonly Lazy<DesktopLayoutPackage> BuiltIn = new(Load);

    internal static DesktopLayoutPackage Package => BuiltIn.Value;

    internal static LauncherSettings CreateSettings() =>
        DesktopPersonalization.Apply(new LauncherSettings(), Package.Personalization);

    internal static WorkspaceDocument CreateWorkspace() => LocalizeWorkspace(Package.Layout!.Prepare(new WorkspaceDocument()));

    internal static WorkspaceDocument LocalizeWorkspace(WorkspaceDocument workspace)
    {
        foreach (var area in workspace.Areas)
            if (area.Title == "主页") area.Title = Tr("主页");
        return workspace;
    }

    private static DesktopLayoutPackage Load()
    {
        using var stream = typeof(DefaultHomePreset).Assembly.GetManifestResourceStream("Wonder.DefaultHome")
            ?? throw new InvalidDataException(Tr("启动器缺少内置主页预设。"));
        var package = DesktopLayoutPackage.ReadAsync(stream).GetAwaiter().GetResult();
        if (package.Layout is null) throw new InvalidDataException(Tr("内置主页预设缺少布局。"));
        return package;
    }
}
