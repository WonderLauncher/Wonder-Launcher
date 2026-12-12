// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;

namespace Wonder.Desktop.Components;

/// <summary>Where a status panel puts its controls, in the panel's own coordinates.</summary>
internal readonly record struct StackPlan(Rect Background, Rect Extra, Rect Well, Rect Row, bool Compact)
{
    internal bool ShowWell => Well.Height > 0;
    internal bool ShowExtra => Extra.Height > 0;
}

/// <summary>
/// The corner composition of the status panels, after the instance panel: one Card-wide column anchored to a bottom
/// corner. The action row sits at the foot with the Bar height, the reading well above it and an optional extra well
/// (a task list) above that. Everything else stays open for the area background and freely placed shortcuts. Small
/// slots fall back to a single row beside the background button.
/// </summary>
internal static class PanelStackLayout
{
    private const double SideInsetRatio = .04, BottomInsetRatio = .06, GapRatio = .03;
    private const double EdgeMargin = 8, ToolSize = 28, ToolGap = 4;
    private const double MinimumWidth = 96, MinimumRowHeight = 22, MinimumWell = 44, MinimumExtra = 52;

    internal static Size Finite(Size size) => new(
        double.IsFinite(size.Width) ? size.Width : ShortcutMetrics.Panel.Width,
        double.IsFinite(size.Height) ? size.Height : ShortcutMetrics.Panel.Height);

    /// <param name="scale">The component scale; the minimum sizes grow with it like the content they guard.</param>
    /// <param name="wellMinimum">The height the well's content needs; below it the well is left out instead of clipped.</param>
    internal static StackPlan Plan(Size area, Size entry, double well, double extra, bool alignRight, double scale = 1, double wellMinimum = 0)
    {
        var k = Math.Clamp(scale, .5, 3);
        var background = new Rect(EdgeMargin, EdgeMargin, ToolSize, ToolSize);
        var side = Math.Max(EdgeMargin, area.Width * SideInsetRatio);
        var width = Math.Min(entry.Width, area.Width - side - EdgeMargin);
        var left = alignRight ? area.Width - side - width : side;
        // The column only has to clear the background button when it reaches under it.
        var top = left < background.Right + ToolGap ? background.Bottom + ToolGap : EdgeMargin;
        var handle = EditablePanel.HandleBounds(area);
        if (left + width > handle.Left - ToolGap) top = Math.Max(top, handle.Bottom + ToolGap);
        var bottom = area.Height * (1 - BottomInsetRatio);
        var gap = Math.Clamp(area.Height * GapRatio, 2, 10);
        var rowHeight = Math.Min(entry.Height, bottom - top);
        if (width < MinimumWidth * k || rowHeight < MinimumRowHeight * k) return Compact(area);

        var row = new Rect(left, bottom - rowHeight, width, rowHeight);
        var wellRoom = row.Y - gap - top;
        var wellHeight = Math.Min(well, wellRoom);
        var wellRect = well > 0 && wellRoom >= Math.Max(MinimumWell * k, wellMinimum) ? new Rect(left, row.Y - gap - wellHeight, width, wellHeight) : default;
        var extraRect = default(Rect);
        if (wellRect.Height > 0 && extra > 0)
        {
            var extraBottom = wellRect.Y - gap;
            var extraHeight = Math.Min(extra, extraBottom - top);
            if (extraHeight >= MinimumExtra * k) extraRect = new Rect(left, extraBottom - extraHeight, width, extraHeight);
        }
        return new StackPlan(background, extraRect, wellRect, row, false);
    }

    private static StackPlan Compact(Size area)
    {
        var inset = Math.Min(EdgeMargin, Math.Min(area.Width, area.Height) * .05);
        var height = Math.Max(0, Math.Min(32, area.Height - 2 * inset));
        var side = Math.Min(24, height);
        var y = area.Height - inset - height;
        var background = new Rect(inset, y + (height - side) / 2, side, side);
        var handle = EditablePanel.HandleBounds(area);
        var right = y < handle.Bottom + ToolGap ? handle.Left - ToolGap : area.Width - inset;
        var row = new Rect(background.Right + ToolGap, y, Math.Max(0, right - background.Right - ToolGap), height);
        return new StackPlan(background, default, default, row, true);
    }
}
