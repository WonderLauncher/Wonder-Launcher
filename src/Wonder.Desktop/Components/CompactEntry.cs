// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Ellipse = Avalonia.Controls.Shapes.Ellipse;

namespace Wonder.Desktop.Components;

/// <summary>
/// The Compact shortcut of the built-in components: one 120×40 glass button with the component's drawn glyph, a short live
/// title and a status dot. It only signals what deserves attention and leads to the component's real destination; the
/// full summary sits in the tooltip and the automation help text.
/// </summary>
internal static class CompactEntry
{
    internal static Size Size { get; } = new(120, 40);

    internal static ComponentContent Create(ComponentPresentationContext context, string label,
        Func<IReadOnlyDictionary<string, string>, string> title, Func<IReadOnlyDictionary<string, string>, ShortcutGlyph> glyph,
        Action<Button> open, Func<IReadOnlyDictionary<string, string>, ShortcutStatus>? state = null,
        Func<IReadOnlyDictionary<string, string>, string>? tip = null, Func<IReadOnlyDictionary<string, string>, bool>? enabled = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        var button = new GlassButton(9, new Thickness(8, 0))
        {
            HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch
        };
        var glyphHost = new ContentControl { IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center,
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center };
        var text = new TextBlock { FontSize = 11, FontWeight = FontWeight.SemiBold, MaxLines = 1,
            TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        var dot = new Ellipse { Width = 7, Height = 7, VerticalAlignment = VerticalAlignment.Center, IsVisible = false };
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 6 };
        row.Children.Add(glyphHost);
        Grid.SetColumn(text, 1); row.Children.Add(text);
        Grid.SetColumn(dot, 2); row.Children.Add(dot);
        button.Content = row;
        AutomationProperties.SetName(button, label);
        var status = ShortcutStatus.None;
        var lastGlyph = (ShortcutGlyph)(-1);
        void Paint()
        {
            var theme = WonderThemeResources.Find(button) ?? Palette.Root;
            glyphHost.Foreground = status == ShortcutStatus.Error ? theme.Error : theme.AccentInk;
            dot.Fill = status == ShortcutStatus.Error ? theme.Error : theme.Accent;
            dot.IsVisible = status != ShortcutStatus.None;
        }
        void Update()
        {
            var values = context.Values;
            var next = glyph(values);
            if (next != lastGlyph) { lastGlyph = next; glyphHost.Content = ComponentGlyphs.Create(next, 16); }
            text.Text = title(values);
            status = state?.Invoke(values) ?? ShortcutStatus.None;
            button.IsEnabled = !context.IsPreview && (enabled?.Invoke(values) ?? true);
            var detail = tip?.Invoke(values);
            var help = string.IsNullOrWhiteSpace(detail) ? label : detail;
            AutomationProperties.SetHelpText(button, help);
            ToolTip.SetTip(button, help);
            Paint();
        }
        button.Click += (_, _) => { if (!context.IsPreview) open(button); };
        button.ResourcesChanged += (_, _) => Paint();
        button.AttachedToVisualTree += (_, _) => Paint();
        Update();
        return new ComponentContent(button, Update, button.SetSelected, focusTarget: button);
    }
}
