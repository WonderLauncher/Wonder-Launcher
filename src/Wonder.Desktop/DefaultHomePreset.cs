// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Wonder.Workspace;

namespace Wonder.Desktop;

internal static class DefaultHomePreset
{
    private static readonly Lazy<DesktopLayoutPackage> BuiltIn = new(Load);

    internal static DesktopLayoutPackage Package => BuiltIn.Value;

    internal static LauncherSettings CreateSettings() =>
        DesktopPersonalization.Apply(new LauncherSettings(), Package.Personalization);

    internal static WorkspaceDocument CreateWorkspace() => Package.Layout!.Prepare(new WorkspaceDocument());

    private static DesktopLayoutPackage Load()
    {
        using var stream = typeof(DefaultHomePreset).Assembly.GetManifestResourceStream("Wonder.DefaultHome")
            ?? throw new InvalidDataException("启动器缺少内置主页预设。");
        var package = DesktopLayoutPackage.ReadAsync(stream).GetAwaiter().GetResult();
        if (package.Layout is null) throw new InvalidDataException("内置主页预设缺少布局。");
        return package;
    }
}
