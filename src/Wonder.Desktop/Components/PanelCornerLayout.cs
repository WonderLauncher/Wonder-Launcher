// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;

namespace Wonder.Desktop.Components;

/// <summary>Where the instance panel puts each control, in the panel's own coordinates.</summary>
internal readonly record struct CornerPlan(Rect Background, Rect Actions, Rect Frame, Rect Selector, Rect Manage, bool Compact)
{
    internal bool ShowFrame => Frame.Width > 0;
}

/// <summary>
/// Anchors the Card-width controls to the bottom-right of the slot. The icon frame uses the space left of the selector.
/// </summary>
internal static class PanelCornerLayout
{
    private const double RightInsetRatio = .04, BottomInsetRatio = .06, GapRatio = .03;
    private const double EdgeMargin = 8, ToolSize = 28, ToolGap = 4, FrameGap = 8;
    private const double MinimumSelectorWidth = 64, MinimumRowHeight = 22;

    internal static CornerPlan Plan(Size area, Size entry)
    {
        var right = area.Width * (1 - RightInsetRatio);
        var bottom = area.Height * (1 - BottomInsetRatio);
        var width = Math.Min(entry.Width, right - EdgeMargin);
        var left = right - width;
        var background = new Rect(EdgeMargin, EdgeMargin, ToolSize, ToolSize);
        var actions = background.WithX(background.Right + ToolGap);
        var top = left < actions.Right + ToolGap ? actions.Bottom + ToolGap : EdgeMargin;
        var handle = EditablePanel.HandleBounds(area);
        if (right > handle.Left - ToolGap) top = Math.Max(top, handle.Bottom + ToolGap);
        var room = bottom - top;
        var gap = Math.Min(area.Height * GapRatio, Math.Max(2, room - 2 * entry.Height));
        var height = Math.Min(entry.Height, (room - gap) / 2);
        if (width < MinimumSelectorWidth || height < MinimumRowHeight) return Compact(area);

        var manage = new Rect(left, bottom - height, width, height);
        var selector = manage.WithY(manage.Y - gap - height);
        var frame = new Rect(left - FrameGap - height, selector.Y, height, height);
        if (frame.Left < EdgeMargin || background.Intersects(frame) || actions.Intersects(frame)) frame = default;
        return new CornerPlan(background, actions, frame, selector, manage, false);
    }

    private static CornerPlan Compact(Size area)
    {
        var inset = Math.Min(EdgeMargin, Math.Min(area.Width, area.Height) * .05);
        var height = Math.Min(36, area.Height - 2 * inset);
        var y = area.Height - inset - height;
        var handle = EditablePanel.HandleBounds(area);
        var right = y < handle.Bottom + ToolGap ? handle.Left - ToolGap : area.Width - inset;
        var rowWidth = Math.Max(0, right - inset);
        var gap = Math.Min(ToolGap, rowWidth / 12);
        // Three square buttons and a selector share the space left of the drag handle.
        var side = Math.Min(24, Math.Min(height, (rowWidth - 3 * gap) / 5));
        var toolY = y + (height - side) / 2;
        var background = new Rect(inset, toolY, side, side);
        var actions = background.WithX(background.Right + gap);
        var manage = background.WithX(inset + rowWidth - side);
        var selector = new Rect(actions.Right + gap, y, rowWidth - 3 * (side + gap), height);
        return new CornerPlan(background, actions, default, selector, manage, true);
    }
}
