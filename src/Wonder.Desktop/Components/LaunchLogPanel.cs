// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Wonder.UI.Avalonia;
using static Wonder.Core.LauncherText;

namespace Wonder.Desktop.Components;

/// <summary>
/// The launch log panel as a corner composition, built like the instance panel. The base stays transparent (or shows the
/// personal background); one Card-wide group sits at the bottom left. Its focal point is the status well: the phase as a
/// ringed glyph and a word, the latest meaningful update and, when the well has room, the last few log lines. Below it
/// are the real entries: the launch status window, and cancelling preparation while that is possible. The full log and
/// the diagnostics stay in the status window.
/// </summary>
internal sealed class LaunchLogPanel : EditablePanel, IDisposable
{
    private const double WellHeight = 136, TailThreshold = 120;
    private const int TailLines = 6;
    private readonly ComponentPresentationContext _context;
    private readonly Action<Window?> _openStatus;
    private readonly PanelBackground _backdrop;
    private readonly Border _well = new() { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), ClipToBounds = true };
    private readonly Grid _body = new() { RowDefinitions = new RowDefinitions("Auto,Auto,*") };
    private readonly Border _tile = new() { BorderThickness = new Thickness(1.5), VerticalAlignment = VerticalAlignment.Center };
    private readonly ContentControl _glyph = new() { IsHitTestVisible = false, HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center, HorizontalContentAlignment = HorizontalAlignment.Center,
        VerticalContentAlignment = VerticalAlignment.Center };
    private readonly TextBlock _eyebrow = new() { Text = Tr("启动日志"), LetterSpacing = 1, MaxLines = 1 };
    private readonly TextBlock _phase = new() { FontWeight = FontWeight.SemiBold, MaxLines = 1, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _latest = new() { TextWrapping = TextWrapping.Wrap, MaxLines = 2, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBox _tail = new()
    {
        IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 0, Padding = new Thickness(0),
        BorderThickness = new Thickness(0), Background = Brushes.Transparent, PlaceholderText = Tr("启动后在这里显示最近几行日志")
    };
    private readonly GlassButton _expand = new(9, new Thickness(8, 0));
    private readonly GlassButton _cancel = new(9, new Thickness(8, 0));
    private readonly TextBlock _expandLabel = Label();
    private readonly TextBlock _cancelLabel = Label();
    private StackPlan _plan;
    private double _wellFit;
    private string _phaseKey = "";
    private (string Phase, double Scale) _glyphKey;
    private bool _hasError, _disposed;

    internal LaunchLogPanel(ComponentPresentationContext context, Action<Window?> openStatus) : base(context)
    {
        _context = context;
        _openStatus = openStatus;
        Background = null;
        ClipToBounds = true;

        _backdrop = new PanelBackground(context);
        _backdrop.Button.Margin = new Thickness(0);
        _backdrop.Button.Width = _backdrop.Button.Height = double.NaN;
        _backdrop.Button.HorizontalAlignment = HorizontalAlignment.Stretch;
        _backdrop.Button.VerticalAlignment = VerticalAlignment.Stretch;

        _expand.Content = _expandLabel;
        AutomationProperties.SetName(_expand, Tr("查看启动状态"));
        ToolTip.SetTip(_expand, Tr("打开启动状态窗口：完整日志与诊断信息"));
        _expand.Click += (_, _) => { if (!_context.IsPreview && !_disposed) _openStatus(TopLevel.GetTopLevel(this) as Window); };
        _cancel.Content = _cancelLabel;
        AutomationProperties.SetName(_cancel, Tr("取消启动准备"));
        ToolTip.SetTip(_cancel, Tr("停止正在进行的启动准备，不会启动游戏"));
        _cancel.Click += (_, _) => { if (!_context.IsPreview && !_disposed) _context.Invoke("cancel"); };

        _tile.Child = _glyph;
        var heading = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center, Children = { _eyebrow, _phase } };
        var top = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,10,*") };
        top.Children.Add(_tile);
        Grid.SetColumn(heading, 2);
        top.Children.Add(heading);
        AutomationProperties.SetName(_latest, Tr("当前启动状态"));
        AutomationProperties.SetName(_tail, Tr("最近启动日志"));
        ScrollViewer.SetHorizontalScrollBarVisibility(_tail, ScrollBarVisibility.Disabled);
        ScrollViewer.SetVerticalScrollBarVisibility(_tail, ScrollBarVisibility.Auto);
        Grid.SetRow(_latest, 1);
        Grid.SetRow(_tail, 2);
        _body.Children.Add(top);
        _body.Children.Add(_latest);
        _body.Children.Add(_tail);
        _well.Child = _body;

        // The entries come first so Tab reaches them before the log tail.
        Children.Add(_backdrop.Layer);
        AddPart("status-window", _expand);
        AddPart("cancel", _cancel);
        AddPart("status", _well);
        AddPart("background", _backdrop.Button);
        ResourcesChanged += (_, _) => Paint();
        AttachedToVisualTree += (_, _) => Paint();
        context.ScaleChanged += ScaleChanged;
        Refresh();
    }

    internal StackPlan Plan => _plan;
    internal GlassButton ExpandButton => _expand;
    internal GlassButton CancelButton => _cancel;
    internal PanelBackground Backdrop => _backdrop;

    internal static ComponentContent Present(ComponentPresentationContext context, Action<Window?> openStatus)
    {
        var panel = new LaunchLogPanel(context, openStatus);
        return ComponentContent.PanelFrame(panel, panel.Refresh, panel.Dispose, panel.ExpandButton);
    }

    private double Scale => Math.Clamp(_context.Scale, .5, 3);

    private void ScaleChanged() => InvalidateMeasure();

    private static TextBlock Label() => new() { FontWeight = FontWeight.SemiBold, MaxLines = 1, TextTrimming = TextTrimming.CharacterEllipsis,
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };

    private static string Tail(string logs)
    {
        var lines = logs.Split('\n').Select(line => line.TrimEnd('\r')).Where(line => line.Trim().Length > 0).ToArray();
        return string.Join(Environment.NewLine, lines.Skip(Math.Max(0, lines.Length - TailLines)));
    }

    internal void Refresh()
    {
        if (_disposed) return;
        _phaseKey = _context.Get("phase");
        var status = _context.Get("status");
        var error = _context.Get("error");
        _hasError = error.Length > 0;
        _phase.Text = GameComponents.DescribePhase(_phaseKey);
        // The most recent meaningful update: the error when there is one, otherwise the service's own status line.
        _latest.Text = _hasError ? error : status.Length > 0 ? status : Tr("启动游戏后，这里显示当前进展");
        var detail = string.Join("\n", new[] { status, error }.Where(text => text.Length > 0));
        ToolTip.SetTip(_latest, detail.Length > 0 ? detail : null);
        var tail = Tail(_context.Get("logs"));
        if (_tail.Text != tail) { _tail.Text = tail; _tail.CaretIndex = tail.Length; }
        var preparing = _phaseKey == "Preparing";
        _cancel.IsVisible = preparing;
        _cancel.IsEnabled = preparing && !_context.IsPreview;
        _expand.IsEnabled = !_context.IsPreview;
        _backdrop.Refresh();
        UpdateGlyph();
        Paint();
        InvalidateMeasure();
    }

    /// <summary>Points in the open space start a drag; the entries, the background button and the well keep their input.</summary>
    private void UpdateGlyph()
    {
        var key = (_phaseKey, Scale);
        if (key == _glyphKey && _glyph.Content is not null) return;
        _glyphKey = key;
        _glyph.Content = ComponentGlyphs.Create(GameComponents.LaunchGlyph(_phaseKey), 18 * Scale);
    }

    private void Paint()
    {
        var theme = WonderThemeResources.Find(this) ?? Palette.Root;
        var m = theme.Materials;
        var failed = _phaseKey == "Failed";
        var active = _phaseKey is "Preparing" or "Running";
        ShortcutBackground.Set(_well, m.GlassFace);
        _well.BorderBrush = failed ? theme.Error : active ? theme.AccentLine : m.GlassRim;
        ShortcutBackground.Set(_tile, active ? m.ActiveGlassRim : m.GlassFace);
        _tile.BorderBrush = failed ? theme.Error : active ? theme.AccentLine : m.GlassRim;
        _glyph.Foreground = failed ? theme.Error : theme.Accent;
        _eyebrow.Foreground = theme.Muted;
        _phase.Foreground = failed ? theme.Error : active ? theme.Accent : theme.Text;
        _latest.Foreground = _hasError ? theme.Error : theme.Text;
        _tail.Foreground = theme.Muted;
    }

    private StackPlan PlanFor(Size size)
    {
        var s = _context.Scale;
        return PanelStackLayout.Plan(size, new Size(ShortcutMetrics.Card.Width * s, ShortcutMetrics.Bar.Height * s),
            _wellFit > 0 ? Math.Min(WellHeight * s, _wellFit) : WellHeight * s, 0, alignRight: false,
            // The scrolling log tail absorbs a shorter well; without it the status must fit whole or the well is left out.
            scale: s, wellMinimum: _wellFit > 0 && !_tail.IsVisible ? Math.Min(WellHeight * s, _wellFit) : 0);
    }

    private void Apply()
    {
        var s = Scale;
        _well.IsVisible = _plan.ShowWell;
        _tile.Width = _tile.Height = 36 * s;
        _tile.CornerRadius = new CornerRadius(18 * s);
        _eyebrow.FontSize = 9 * s;
        _phase.FontSize = 15 * s;
        _latest.FontSize = 11 * s;
        _tail.FontSize = 10 * s;
        _body.Margin = new Thickness(12 * s, 10 * s, 12 * s, 8 * s);
        _body.RowSpacing = 6 * s;
        var shortLabels = _plan.Compact || _plan.Row.Width < 220;
        _expandLabel.Text = shortLabels ? Tr("查看状态") : Tr("查看启动状态");
        _cancelLabel.Text = shortLabels ? Tr("取消") : Tr("取消准备");
        _expandLabel.FontSize = _cancelLabel.FontSize = Math.Clamp(_plan.Row.Height * .27, 10, 15);
        UpdateGlyph();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var size = PanelStackLayout.Finite(availableSize);
        // The room decides whether the log tail fits; the well then hugs its content up to its full height.
        _wellFit = 0;
        _plan = PlanFor(size);
        _tail.IsVisible = _plan.Well.Height >= TailThreshold * Scale;
        Apply();
        _well.Measure(new Size(_plan.Well.Width, double.PositiveInfinity));
        _wellFit = Math.Ceiling(_well.DesiredSize.Height);
        _plan = PlanFor(size);
        Apply();
        _backdrop.Layer.Measure(size);
        _backdrop.Button.Measure(_plan.Background.Size);
        _well.Measure(_plan.Well.Size);
        _expand.Measure(_plan.Row.Size);
        _cancel.Measure(_plan.Row.Size);
        return default;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        _plan = PlanFor(finalSize);
        Apply();
        _backdrop.Layer.Arrange(new Rect(finalSize));
        ArrangePart(_backdrop.Button, _plan.Background, finalSize);
        ArrangePart(_well, _plan.ShowWell ? _plan.Well : default, finalSize);
        var row = _plan.Row;
        if (_cancel.IsVisible)
        {
            var gap = Math.Min(6, row.Width / 24);
            var width = Math.Round((row.Width - gap) * .4);
            ArrangePart(_cancel, new Rect(row.X, row.Y, width, row.Height), finalSize);
            ArrangePart(_expand, new Rect(row.X + width + gap, row.Y, row.Width - width - gap, row.Height), finalSize);
        }
        else
        {
            _cancel.Arrange(default);
            ArrangePart(_expand, row, finalSize);
        }
        ArrangeEditor(finalSize);
        return finalSize;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _context.ScaleChanged -= ScaleChanged;
        _backdrop.Dispose();
    }
}
