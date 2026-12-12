// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;
using Wonder.Desktop.Components;
using Wonder.Workspace;

namespace Wonder.Desktop;

/// <summary>Temporary view geometry for the untouched built-in home. All rectangles are panel-local.</summary>
internal readonly record struct DefaultHomeLayout(Rect Plugins, Rect Settings, Rect Downloads, Rect Instances,
    Rect Accounts, double LaunchTop, double Scale, bool Icons)
{
    internal Rect BoundsFor(string id) => id switch
    {
        ComponentIds.Plugins => Plugins,
        ComponentIds.Settings => Settings,
        ComponentIds.Downloads => Downloads,
        ComponentIds.Instances => Instances,
        ComponentIds.Accounts => Accounts,
        _ => default
    };

    internal static DefaultHomeLayout Arrange(Size slot, double scale)
    {
        var gap = Math.Clamp(slot.Height * .022, 8, 16);
        var side = Math.Max(8, slot.Width * .04);
        var right = slot.Width - side;
        var bottom = slot.Height * .94;
        var card = ShortcutMetrics.Card * scale;
        var bar = ShortcutMetrics.Bar * scale;
        var icon = ShortcutMetrics.Icon * scale;
        var toolRight = Math.Min(right, slot.Width - 36);
        var header = new Rect(toolRight - bar.Width, gap, bar.Width, bar.Height);
        var settings = new Rect(toolRight - icon.Width, header.Bottom + gap, icon.Width, icon.Height);
        var downloads = new Rect(side, bottom - card.Height, card.Width, card.Height);
        var launchRoom = (ShortcutMetrics.Bar.Height + 118) * scale + 10;
        if (downloads.Right + gap <= Math.Min(header.Left, right - card.Width) &&
            downloads.Top >= 40 + icon.Height + bar.Height + 2 * gap &&
            settings.Bottom + gap + launchRoom <= bottom)
        {
            // Keep the player and instance together. When the right column is short
            // they can sit above downloads, leaving the entire launch group clear.
            var stackRight = bottom - launchRoom - gap;
            var onRight = stackRight - bar.Height - icon.Height - 2 * gap >= settings.Bottom;
            var x = onRight ? right - bar.Width : side;
            var y = onRight ? stackRight : downloads.Top - gap;
            var instances = new Rect(x, y - bar.Height, bar.Width, bar.Height);
            var accounts = new Rect(onRight ? right - icon.Width : x, instances.Top - gap - icon.Height,
                icon.Width, icon.Height);
            return new(header, settings, downloads, instances, accounts,
                (onRight ? instances.Bottom : settings.Bottom) + gap, scale, false);
        }

        // A single row keeps every command reachable even at 200% in the smallest window.
        // Leave the two upper panel tools and the lower launch information unobstructed.
        var edge = Math.Min(icon.Width, Math.Min((slot.Width - 88 - 4 * gap) / 5, slot.Height * .30));
        var start = (slot.Width - (5 * edge + 4 * gap)) / 2;
        Rect Button(int index) => new(start + index * (edge + gap), gap, edge, edge);
        return new(Button(0), Button(1), Button(2), Button(3), Button(4),
            edge + 2 * gap, edge / ShortcutMetrics.Icon.Width, true);
    }
}
