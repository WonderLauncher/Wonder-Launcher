// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Path = Avalonia.Controls.Shapes.Path;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;

namespace Wonder.Desktop.Components;

/// <summary>
/// Drawn 16×16 glyphs for the small panel controls. Font symbols such as ◫ or ⋯ vanish at control sizes and differ between
/// fonts, so these are geometry whose stroke and fill follow the owning button's Foreground and therefore every style,
/// theme and custom accent.
/// </summary>
internal static class PanelGlyphs
{
    private const string PictureData =
        "M3.5,3 H12.5 Q14,3 14,4.5 V11.5 Q14,13 12.5,13 H3.5 Q2,13 2,11.5 V4.5 Q2,3 3.5,3 Z " +
        "M2.6,11.4 L6.2,7.6 L8.6,10 L10.2,8.6 L13.4,11.6 " +
        "M10.6,6.1 m-1.15,0 a1.15,1.15 0 1,0 2.3,0 a1.15,1.15 0 1,0 -2.3,0";
    private const string MoreData =
        "M3.5,8 m-1.35,0 a1.35,1.35 0 1,0 2.7,0 a1.35,1.35 0 1,0 -2.7,0 " +
        "M8,8 m-1.35,0 a1.35,1.35 0 1,0 2.7,0 a1.35,1.35 0 1,0 -2.7,0 " +
        "M12.5,8 m-1.35,0 a1.35,1.35 0 1,0 2.7,0 a1.35,1.35 0 1,0 -2.7,0";
    private const string ChevronUpData = "M4,10 L8,6 L12,10";
    private const string ManageData = "M2.5,5 H13.5 M2.5,11 H13.5 M10,3 V7 M6,9 V13";

    /// <summary>A framed landscape: the panel background picker.</summary>
    internal static Control Picture(double size = 16) => Glyph(PictureData, size, stroke: 1.3, fill: false);
    /// <summary>Three dots: a menu of further actions.</summary>
    internal static Control More(double size = 16) => Glyph(MoreData, size, stroke: 0, fill: true);
    /// <summary>An upward chevron: a list that opens above its control.</summary>
    internal static Control ChevronUp(double size = 12) => Glyph(ChevronUpData, size, stroke: 1.7, fill: false);
    /// <summary>Two sliders: the full management window, used where a label no longer fits.</summary>
    internal static Control Manage(double size = 16) => Glyph(ManageData, size, stroke: 1.5, fill: false);

    internal static Control Glyph(string data, double size, double stroke, bool fill)
    {
        var foreground = new Binding(nameof(TemplatedControl.Foreground))
        {
            RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor) { AncestorType = typeof(TemplatedControl) }
        };
        var path = new Path
        {
            Data = Geometry.Parse(data), Width = 16, Height = 16, Stretch = Stretch.None,
            StrokeThickness = stroke, StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round,
            IsHitTestVisible = false
        };
        if (fill) path[!Shape.FillProperty] = foreground;
        else path[!Shape.StrokeProperty] = foreground;
        return new Viewbox
        {
            Width = size, Height = size, Stretch = Stretch.Uniform, IsHitTestVisible = false,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Child = path
        };
    }
}
