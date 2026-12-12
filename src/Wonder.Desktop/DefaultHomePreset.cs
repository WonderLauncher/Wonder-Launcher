// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.IO.Compression;
using Wonder.Workspace;
using static Wonder.Core.LauncherText;

namespace Wonder.Desktop;

internal static class DefaultHomePreset
{
    private static readonly Lazy<DesktopLayoutPackage> BuiltIn = new(Load);

    internal static DesktopLayoutPackage Package => BuiltIn.Value;

    internal static bool IsBuiltIn(DesktopLayoutPackage? package) =>
        package is not null && BuiltIn.IsValueCreated && ReferenceEquals(package, BuiltIn.Value);

    internal static LauncherSettings CreateSettings() =>
        DesktopPersonalization.Apply(new LauncherSettings(), Package.Personalization);

    internal static WorkspaceDocument CreateWorkspace() => LocalizeWorkspace(Package.Layout!.Prepare(new WorkspaceDocument()));

    internal static WorkspaceDocument LocalizeWorkspace(WorkspaceDocument workspace)
    {
        foreach (var area in workspace.Areas)
            if (area.Title == "主页") area.Title = Tr("主页");
        return workspace;
    }

    private static readonly Lazy<List<ComponentItem>> Original = new(() =>
    {
        // Existing desktops only need the layout to recognize the factory positions.
        // Reading the full package here would also decode its background on the UI thread.
        if (BuiltIn.IsValueCreated) return CreateWorkspace().Root!.Area!.Components;
        using var stream = typeof(DefaultHomePreset).Assembly.GetManifestResourceStream("Wonder.DefaultHome")!;
        using var package = new ZipArchive(stream, ZipArchiveMode.Read);
        using var input = package.GetEntry("layout.wonderlayout")!.Open();
        using var layout = new MemoryStream();
        input.CopyTo(layout);
        return WorkspacePreset.Parse(layout.ToArray()).Prepare(new WorkspaceDocument()).Root!.Area!.Components;
    });

    internal static bool HasOriginalPositions(Area area)
    {
        if (area.Components.Count != 6 || area.Components[0].DefinitionId != ComponentIds.Launch ||
            area.CenterX != 0 || area.CenterY != 0 || area.SidebarEdge != SidebarEdge.None) return false;
        var original = Original.Value;
        if (original.Count != area.Components.Count) return false;
        for (var i = 0; i < original.Count; i++)
        {
            var item = area.Components[i];
            var source = original[i];
            if (item.DefinitionId != source.DefinitionId || item.RequestedVariant != source.RequestedVariant ||
                item.PanelLayout is not null || item.BorderPosition != source.BorderPosition ||
                item.X != source.X || item.Y != source.Y) return false;
        }
        return true;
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
