// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Wonder.Extensibility.Contracts;
using Wonder.UI;
using Wonder.UI.Avalonia;
using Ellipse = global::Avalonia.Controls.Shapes.Ellipse;
using static Wonder.Core.LauncherText;

namespace Wonder.Desktop.Components;

/// <summary>Badge state of an icon shortcut: nothing to report, work in progress, or a failure.</summary>
internal enum ShortcutStatus { None, Active, Error }

/// <summary>Built-in card footprint and starting points for other shortcut presentations.</summary>
internal static class ShortcutMetrics
{
    internal static Size Card { get; } = new(14 * ComponentGrid.Unit, 7 * ComponentGrid.Unit);
    internal static Size Icon { get; } = new(64, 64);
    internal static Size Bar { get; } = new(280, 48);
    internal static Size Panel { get; } = new(400, 300);
    internal const double PanelHeaderHeight = 32;
    internal const double BadgeSize = 9;
    internal const double BadgeInset = .16;
    internal const double MeterHeight = 2;
    internal static WonderShape UtilityShape { get; } = new WonderShape.RoundedBox(.22, .22);
    internal static WonderShape CircleShape => WonderShape.Ellipse;
}

internal static class ShortcutText
{
    /// <summary>Joins the non-blank parts with a middle dot.</summary>
    internal static string Join(params string?[] parts) =>
        string.Join(" · ", parts.Where(part => !string.IsNullOrWhiteSpace(part)).Select(part => part!.Trim()));

    /// <summary>A missing key is an empty string, so a refresh before the session attaches cannot throw.</summary>
    internal static string Value(IReadOnlyDictionary<string, string> values, string key) => values.GetValueOrDefault(key) ?? "";
}

internal static class ComponentShortcuts
{
    /// <summary>
    /// A shaped button with a drawn glyph and an optional state badge.
    /// The registered outline is shared by drawing, focus and hit testing.
    /// </summary>
    internal static ComponentContent DrawnIconShortcut(ComponentPresentationContext context, string label,
        Func<IReadOnlyDictionary<string, string>, ShortcutGlyph> glyph, Action<Button> open,
        Func<IReadOnlyDictionary<string, string>, ShortcutStatus>? status = null,
        Func<IReadOnlyDictionary<string, string>, string>? tip = null,
        Func<IReadOnlyDictionary<string, string>, bool>? enabled = null, double glyphSize = 24,
        Action? dispose = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(glyph);
        ArgumentNullException.ThrowIfNull(open);
        var outline = context.Outline ?? throw new InvalidOperationException(
            Tr("图标形态必须在注册时声明形状（shape），否则呈现上下文没有可用的轮廓。"));
        var size = new Size(context.Definition.Width, context.Definition.Height);
        var inset = Math.Min(size.Width, size.Height) * ShortcutMetrics.BadgeInset;
        var glyphHost = new ContentControl { HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center, HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
        var badge = new Ellipse { Width = ShortcutMetrics.BadgeSize, Height = ShortcutMetrics.BadgeSize, IsVisible = false,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, inset, inset, 0) };
        var face = new Grid { Children = { glyphHost, badge } };
        var button = new ShapeButton(WonderMotion.Clock, outline, size, face) { Focusable = !context.IsPreview };
        var state = ShortcutStatus.None;
        var theme = Palette.Root;
        void Describe(string help) { AutomationProperties.SetName(button, label); AutomationProperties.SetHelpText(button, help); ToolTip.SetTip(button, help); }
        void Paint()
        {
            glyphHost.Foreground = theme.AccentInk;
            badge.Fill = state == ShortcutStatus.Error ? theme.Error : theme.Accent;
            badge.IsVisible = state != ShortcutStatus.None;
            face.Opacity = button.IsEnabled || context.IsPreview ? 1 : .55;
        }
        var lastGlyph = (ShortcutGlyph)(-1);
        void Update()
        {
            var values = context.Values;
            var nextGlyph = glyph(values);
            if (nextGlyph != lastGlyph)
            {
                lastGlyph = nextGlyph;
                glyphHost.Content = ComponentGlyphs.Create(nextGlyph, glyphSize);
            }
            state = status?.Invoke(values) ?? ShortcutStatus.None;
            button.IsEnabled = !context.IsPreview && (enabled?.Invoke(values) ?? true);
            var detail = tip?.Invoke(values);
            Describe(string.IsNullOrWhiteSpace(detail) ? label : detail);
            Paint();
        }
        button.Click += (_, _) => { if (!context.IsPreview) open(button); };
        button.ResourcesChanged += (_, _) => { theme = WonderThemeResources.Find(button) ?? Palette.Root; Paint(); };
        button.PropertyChanged += (_, args) => { if (args.Property == Button.IsEnabledProperty) Paint(); };
        Update();
        return new ComponentContent(button, Update, button.SetSelected, dispose: dispose, focusTarget: button);
    }

    /// <summary>
    /// A thin decorative progress meter. Its accessible description comes from the enclosing bar.
    /// </summary>
    internal static Grid MeterBar()
    {
        var fill = new Border { Height = ShortcutMetrics.MeterHeight };
        var track = new Border { Height = ShortcutMetrics.MeterHeight };
        Grid.SetColumn(track, 1);
        var grid = new Grid { Height = ShortcutMetrics.MeterHeight, IsVisible = false,
            ColumnDefinitions = new ColumnDefinitions("0*,1*") };
        grid.Children.Add(fill);
        grid.Children.Add(track);
        return grid;
    }

    /// <summary>Shows pct (0-100) or hides the meter when pct is null. Column widths change only when the value does.</summary>
    internal static void PaintMeter(Grid meter, WonderThemeResources theme, double? pct)
    {
        meter.IsVisible = pct.HasValue;
        if (!pct.HasValue) return;
        var value = Math.Clamp(pct.Value, 0, 100);
        if (meter.Tag is not double last || Math.Abs(last - value) > .001)
        {
            meter.Tag = value;
            meter.ColumnDefinitions[0].Width = new GridLength(value, GridUnitType.Star);
            meter.ColumnDefinitions[1].Width = new GridLength(100 - value, GridUnitType.Star);
        }
        ((Border)meter.Children[0]).Background = theme.Focus;
        ((Border)meter.Children[1]).Background = theme.Sunken;
    }

    /// <summary>
    /// An optional heading for presentations with a title, trailing controls and a divider.
    /// </summary>
    internal static Control PanelHeader(string title, Control? trailing = null, double leftInset = 16)
    {
        var row = new Grid { Height = ShortcutMetrics.PanelHeaderHeight, ClipToBounds = true,
            ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var label = new TextBlock { Text = title, FontSize = 12, FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(leftInset, 0, 8, 0), Foreground = Palette.AccentInk };
        row.Children.Add(label);
        if (trailing is not null)
        {
            trailing.VerticalAlignment = VerticalAlignment.Center;
            trailing.Margin = new Thickness(0, 0, 16, 0);
            if (trailing is TextBlock text && text.FontSize <= 0) text.FontSize = 10;
            Grid.SetColumn(trailing, 1);
            row.Children.Add(trailing);
        }
        var hairline = new Border { Height = 1, VerticalAlignment = VerticalAlignment.Bottom,
            Background = Palette.Line, Opacity = .55, IsHitTestVisible = false };
        Grid.SetColumnSpan(hairline, 2);
        row.Children.Add(hairline);
        void PaintDivider()
        {
            var theme = WonderThemeResources.Find(row) ?? Palette.Root;
            hairline.Background = row.IsFocused ? theme.Focus : theme.Line;
            hairline.Height = row.IsFocused ? 2 : 1;
            hairline.Opacity = row.IsFocused ? 1 : .55;
        }
        row.GotFocus += (_, _) => PaintDivider();
        row.LostFocus += (_, _) => PaintDivider();
        row.ResourcesChanged += (_, _) =>
        {
            var theme = WonderThemeResources.Find(row) ?? Palette.Root;
            label.Foreground = theme.AccentInk;
            if (trailing is TextBlock text) text.Foreground = theme.Muted;
            PaintDivider();
        };
        return row;
    }
}
