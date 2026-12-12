// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Wonder.Extensibility.Contracts;
using Wonder.UI.Avalonia;
using Ellipse = global::Avalonia.Controls.Shapes.Ellipse;

namespace Wonder.Desktop.Components;

internal sealed class ComponentPresentationContext(ComponentDefinition definition, bool preview,
    Func<IReadOnlyDictionary<string, string>> values, Action<string, string?> invoke, Geometry? outline = null,
    Action? openDetails = null, string? shortcutId = null, string? dataDirectory = null, Func<double>? scale = null)
{
    public ComponentDefinition Definition { get; } = definition;
    public bool IsPreview { get; } = preview;
    public bool IsVisible { get; private set; } = true;
    public event Action? VisibilityChanged;
    internal void SetVisible(bool visible)
    {
        if (IsVisible == visible) return;
        IsVisible = visible;
        VisibilityChanged?.Invoke();
    }
    /// <summary>Id of the shortcut this presentation is mounted for; null in previews and standalone hosts.</summary>
    public string? ShortcutId { get; } = shortcutId;
    /// <summary>The launcher data directory, or null when the host has none (tests, previews).</summary>
    public string? DataDirectory { get; } = dataDirectory;
    /// <summary>The global component scale (1 = 100%) applied to this shortcut right now.</summary>
    public double Scale => scale?.Invoke() ?? 1;
    /// <summary>Raised when the global component scale changes while the presentation stays mounted.</summary>
    public event Action? ScaleChanged;
    internal void RaiseScaleChanged() => ScaleChanged?.Invoke();
    public Geometry? Outline { get; } = outline;
    public IReadOnlyDictionary<string, string> Values => values();
    public string Get(string key, string fallback = "") => Values.GetValueOrDefault(key, fallback);
    public void Invoke(string action, string? value = null) { if (!IsPreview) invoke(action, value); }
    public void OpenDetails() { if (!IsPreview) openDetails?.Invoke(); }
}

/// <summary>Desktop-only presentation adapter. It owns controls and optional view-local subscriptions.</summary>
internal sealed class ComponentContent(Control control, Action? refresh = null, Action<bool>? select = null,
    Func<Point, bool>? canStartDrag = null, Action? dispose = null, Control? focusTarget = null) : IDisposable
{
    public Control Control { get; } = control;
    internal EditablePanel? Panel { get; init; }
    public Control? FocusTarget { get; } = focusTarget ?? control as Button;
    public void Refresh() => refresh?.Invoke();
    public void SetSelected(bool value) => select?.Invoke(value);
    public bool CanStartDrag(Point point) => canStartDrag?.Invoke(point) ?? true;
    public void Dispose() => dispose?.Invoke();

    public static ComponentContent Text(ComponentPresentationContext context, string text)
    {
        var body = new StackPanel { Spacing = 12, Margin = new Thickness(16) };
        body.Children.Add(PageStyles.SectionTitle(context.Definition.Title));
        body.Children.Add(PageStyles.Body(text));
        return Card(body);
    }

    public static ComponentContent ActionCard(ComponentPresentationContext context, Control body, string label, string action,
        Action refresh, Func<bool>? enabled = null, Func<string>? description = null) =>
        ActionCard(context, body, label, _ => context.Invoke(action), refresh, enabled, description);

    /// <summary>
    /// Reference presentation for a shortcut that combines one action with a live summary and optional progress.
    /// </summary>
    internal static ComponentContent FeatureBar(ComponentPresentationContext context, string label, ShortcutGlyph glyph,
        Func<IReadOnlyDictionary<string, string>, string> summary, Action<Button> open,
        Func<IReadOnlyDictionary<string, string>, string>? description = null,
        Func<IReadOnlyDictionary<string, string>, ShortcutStatus>? state = null,
        Func<IReadOnlyDictionary<string, string>, double?>? meter = null,
        Func<IReadOnlyDictionary<string, string>, string>? stateWord = null,
        bool scrollSummaryOnHover = false, ComponentContent? leading = null)
    {
        const double tileSize = 34;
        const double meterGap = 2;
        var glyphTile = new Border { Width = tileSize, Height = tileSize, CornerRadius = new CornerRadius(9),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
        var glyphHost = new ContentControl { Content = leading?.Control ?? ComponentGlyphs.Create(glyph, 18),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false };
        glyphTile.Child = glyphHost;
        var eyebrow = new TextBlock { Text = context.Definition.Title, FontSize = 11, LineHeight = 14, MaxLines = 1,
            TextTrimming = TextTrimming.CharacterEllipsis };
        TextBlock summaryText = scrollSummaryOnHover ? new HoverScrollTextBlock() : new TextBlock();
        summaryText.FontSize = 12.5;
        summaryText.LineHeight = 16;
        summaryText.MaxLines = 1;
        summaryText.FontWeight = FontWeight.SemiBold;
        summaryText.TextTrimming = TextTrimming.CharacterEllipsis;
        summaryText.VerticalAlignment = VerticalAlignment.Center;
        var centre = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center,
            Children = { eyebrow, summaryText } };
        var pillDot = new Ellipse { Width = 6, Height = 6, VerticalAlignment = VerticalAlignment.Center };
        var pillWord = new TextBlock { FontSize = 11, LineHeight = 14, MaxLines = 1,
            VerticalAlignment = VerticalAlignment.Center };
        var pill = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(8, 3, 9, 3),
            BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right, IsVisible = false,
            Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5,
                Children = { pillDot, pillWord } } };
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,10,*,10,Auto"),
            VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(glyphTile);
        Grid.SetColumn(centre, 2); row.Children.Add(centre);
        Grid.SetColumn(pill, 4); row.Children.Add(pill);
        var body = new Grid { Height = tileSize, VerticalAlignment = VerticalAlignment.Center, Children = { row } };
        var meterBar = meter is null ? null : ComponentShortcuts.MeterBar();
        if (meterBar is not null)
        {
            body.Height += meterGap + ShortcutMetrics.MeterHeight;
            body.RowDefinitions.Add(new RowDefinition(new GridLength(tileSize)));
            body.RowDefinitions.Add(new RowDefinition(GridLength.Star));
            meterBar.VerticalAlignment = VerticalAlignment.Bottom;
            Grid.SetRow(meterBar, 1);
            body.Children.Add(meterBar);
        }
        var dotStatus = ShortcutStatus.None;
        double? progress = null;
        var theme = Palette.Root;
        void Paint()
        {
            var m = theme.Materials;
            ShortcutBackground.Set(glyphTile, dotStatus == ShortcutStatus.Active ? m.ActiveGlassRim : m.GlassFace);
            glyphTile.BorderBrush  = dotStatus == ShortcutStatus.Active ? theme.AccentLine  : m.GlassRim;
            glyphTile.BorderThickness = new Thickness(1);
            glyphHost.Foreground   = theme.AccentInk;
            eyebrow.Foreground     = theme.Muted;
            summaryText.Foreground = theme.Text;
            pillDot.Fill    = dotStatus == ShortcutStatus.Error ? theme.Error : theme.Accent;
            pillWord.Foreground = dotStatus == ShortcutStatus.Error ? theme.Error : theme.AccentInk;
            pill.BorderBrush    = dotStatus == ShortcutStatus.Error ? theme.Error : theme.AccentLine;
            if (meterBar is not null) ComponentShortcuts.PaintMeter(meterBar, theme, progress);
        }
        body.ResourcesChanged += (_, _) => { theme = WonderThemeResources.Find(body) ?? Palette.Root; Paint(); };
        var content = ActionCard(context, body, label, open, () =>
        {
            var values = context.Values;
            summaryText.Text = summary(values);
            leading?.Refresh();
            dotStatus = state?.Invoke(values) ?? ShortcutStatus.None;
            var word = stateWord?.Invoke(values);
            pill.IsVisible = dotStatus != ShortcutStatus.None && !string.IsNullOrWhiteSpace(word);
            pillWord.Text = word ?? "";
            progress = meter?.Invoke(values);
            Paint();
        }, description: () => description?.Invoke(context.Values) ?? summaryText.Text ?? "",
            padding: new Thickness(12, 0), dispose: leading is null ? null : leading.Dispose);
        if (summaryText is HoverScrollTextBlock scrolling) scrolling.HoverTarget = (Button)content.Control;
        return content;
    }

    internal static ComponentContent ActionCard(ComponentPresentationContext context, Control body, string label,
        Action<Button> open, Action refresh, Func<bool>? enabled = null, Func<string>? description = null,
        Thickness? padding = null, bool dimWhenDisabled = true, Action? dispose = null)
    {
        body.IsHitTestVisible = false;
        var surface = new Border { CornerRadius = PageStyles.CardRadius, ClipToBounds = true };
        surface.Child = new GlassSurface(surface, WonderMotion.Clock) { Padding = padding ?? new Thickness(16, 12), Child = body };
        // Keep pointer hits stable while the painted surface shrinks during a press.
        var hitTarget = new Border { Background = Brushes.Transparent, CornerRadius = surface.CornerRadius, Child = surface };
        var button = new Button
        {
            HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch,
            // The inner surface owns press feedback; Fluent must not scale the hit target too.
            RenderTransform = new MatrixTransform(Matrix.Identity),
            Template = new FuncControlTemplate<Button>((_, _) => hitTarget)
        };
        Wonder.UI.Avalonia.SurfaceFeedback.Attach(surface, WonderMotion.Clock, button);
        AutomationProperties.SetName(button, label);
        button.Click += (_, _) => { if (!context.IsPreview) open(button); };
        var selected = false;
        var theme = Palette.Root;
        button.ResourcesChanged += (_, _) =>
        {
            theme = WonderThemeResources.Find(button) ?? Palette.Root;
            Paint();
        };
        void Paint()
        {
            ShortcutBackground.Set(surface, button.IsPressed ? theme.Pressed : button.IsPointerOver ? theme.Hover : theme.Materials.GlassFace);
            surface.BorderBrush = button.IsFocused ? theme.Focus : selected ? theme.Materials.ActiveGlassRim : button.IsPointerOver ? theme.Materials.HoverRim : theme.Materials.GlassRim;
            surface.BorderThickness = new Thickness(selected || button.IsFocused ? 2 : 1);
            body.Opacity = button.IsEnabled || context.IsPreview || !dimWhenDisabled ? 1 : .55;
        }
        button.PropertyChanged += (_, args) =>
        {
            if (args.Property == Button.IsPressedProperty || args.Property == Button.IsPointerOverProperty ||
                args.Property == Button.IsFocusedProperty || args.Property == Button.IsEnabledProperty) Paint();
        };
        void Update()
        {
            refresh();
            button.IsEnabled = !context.IsPreview && (enabled?.Invoke() ?? true);
            var help = description?.Invoke() ?? context.Definition.Description;
            AutomationProperties.SetHelpText(button, help);
            ToolTip.SetTip(button, help);
            Paint();
        }
        Update();
        return new ComponentContent(button, Update, value => { selected = value; Paint(); }, dispose: dispose);
    }

    internal static ComponentContent Card(Control body, Action? refresh = null, Func<Point, bool>? canStartDrag = null,
        Action? dispose = null, Control? focusTarget = null, EditablePanel? panel = null)
    {
        var border = new Border
        {
            CornerRadius = PageStyles.CardRadius, ClipToBounds = true
        };
        border.Child = new GlassSurface(border, WonderMotion.Clock) { Child = body };
        var selected = false;
        void Paint()
        {
            var materials = (WonderThemeResources.Find(border) ?? Palette.Root).Materials;
            ShortcutBackground.Set(border, materials.RaisedCard);
            border.BorderBrush = selected ? materials.ActiveGlassRim : materials.GlassRim;
            border.BorderThickness = new Thickness(selected ? 2 : 1);
        }
        Paint();
        border.ResourcesChanged += (_, _) => Paint();
        return new ComponentContent(border, refresh, value => { selected = value; Paint(); }, canStartDrag, dispose, focusTarget) { Panel = panel };
    }

    internal static ComponentContent PanelFrame(EditablePanel panel, Action refresh, Action dispose, Control focus)
    {
        var frame = new Border { CornerRadius = PageStyles.CardRadius, BorderThickness = new Thickness(2),
            BorderBrush = Brushes.Transparent, Child = panel };
        void Select(bool active) => frame.BorderBrush = active
            ? (WonderThemeResources.Find(frame) ?? Palette.Root).Materials.ActiveGlassRim : Brushes.Transparent;
        return new ComponentContent(frame, refresh, Select, dispose: dispose, focusTarget: focus) { Panel = panel };
    }
}
