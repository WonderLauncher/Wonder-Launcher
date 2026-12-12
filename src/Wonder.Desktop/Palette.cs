// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia.Media;
using Wonder.Workspace;
using Wonder.UI.Avalonia;

namespace Wonder.Desktop;

internal static class Palette
{
    internal static WonderThemeResources Root { get; } = new();
    public static SolidColorBrush Background => Root.Background;
    public static SolidColorBrush Surface => Root.Surface;
    public static SolidColorBrush Header => Root.Header;
    public static SolidColorBrush Line => Root.Line;
    public static SolidColorBrush Text => Root.Text;
    public static SolidColorBrush Muted => Root.Muted;
    public static SolidColorBrush Accent => Root.Accent;
    public static SolidColorBrush AccentInk => Root.AccentInk;
    public static SolidColorBrush Focus => Root.Focus;
    public static SolidColorBrush Active => Root.Active;
    public static SolidColorBrush Hover => Root.Hover;
    public static SolidColorBrush Pressed => Root.Pressed;
    public static SolidColorBrush Emphasis => Root.Emphasis;
    public static SolidColorBrush Error => Root.Error;
    public static SolidColorBrush PluginVerified => Root.PluginVerified;
    public static SolidColorBrush PluginUnverified => Root.PluginUnverified;
    public static SolidColorBrush Raised => Root.Raised;
    public static SolidColorBrush Sunken => Root.Sunken;
    public static SolidColorBrush LineStrong => Root.LineStrong;
    public static SolidColorBrush AccentSoft => Root.AccentSoft;
    public static SolidColorBrush AccentLine => Root.AccentLine;
    public static SolidColorBrush OnAccent => Root.OnAccent;
    public static SolidColorBrush MarkTop => Root.MarkTop;
    public static SolidColorBrush MarkLeft => Root.MarkLeft;
    public static SolidColorBrush MarkRight => Root.MarkRight;
    public static SolidColorBrush MarkCore => Root.MarkCore;
    public static SolidColorBrush MarkTrail => Root.MarkTrail;
    public static Color ShadowColor => Root.ShadowColor;
    public static BoxShadows Elevation => Root.Elevation;
    public static Color AccentFor(AccentColor accent, bool light)
    {
        var family = accent switch
        {
            AccentColor.Blue => WonderAccent.Blue,
            AccentColor.Amber => WonderAccent.Amber,
            AccentColor.Rose => WonderAccent.Rose,
            _ => WonderAccent.Mint
        };
        return light ? family.Light : family.Dark;
    }

    public static void Apply(bool light, AccentColor accent, InterfaceStyle style = InterfaceStyle.FrostedGlass,
        bool batchIcons = false)
    {
        var mark = Root.MarkTop.Color;
        Root.Apply(light, AccentFor(accent, true), AccentFor(accent, false), style == InterfaceStyle.FrostedGlass);
        if (!batchIcons) WonderMark.RefreshWindowIcons();
        else if (mark != Root.MarkTop.Color) WonderMark.QueueWindowIcons();
    }

    internal static Color Blend(Color background, Color foreground, double amount) => WonderThemeResources.Blend(background, foreground, amount);
}
