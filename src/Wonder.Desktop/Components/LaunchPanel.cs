// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Wonder.UI;
using Wonder.UI.Avalonia;
using static Wonder.Core.LauncherText;

namespace Wonder.Desktop.Components;

/// <summary>
/// The launch panel turns a functional area into a play area. Like the instance panel the base stays transparent (or shows
/// the personal background) and one Card-wide group sits at the bottom right: the launch target (instance, version, account
/// and phase) in a well, and the launch key below it. The key is its own control; only the open space starts a drag, and
/// switching variants or dragging never launches.
/// </summary>
internal sealed class LaunchPanel : EditablePanel, IDisposable
{
    private const double WellHeight = 104;
    private readonly ComponentPresentationContext _context;
    private readonly PanelBackground _backdrop;
    private readonly Border _well = new() { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), ClipToBounds = true };
    private readonly Grid _body = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
    private readonly InstanceIconView _icon = new(36);
    private readonly Viewbox _iconBox = new() { Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false };
    private readonly TextBlock _eyebrow = new() { Text = Tr("启动游戏"), LetterSpacing = 1, MaxLines = 1 };
    private readonly TextBlock _name = new() { FontWeight = FontWeight.SemiBold, MaxLines = 1, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _detail = new() { MaxLines = 2, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _phase = new() { MaxLines = 2, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly StackPanel _text = new();
    private readonly GlassButton _launch = new(10, new Thickness(10, 0));
    private readonly TextBlock _launchLabel = new() { FontWeight = FontWeight.SemiBold, MaxLines = 1, TextTrimming = TextTrimming.CharacterEllipsis,
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private StackPlan _plan;
    private double _wellFit;
    private string _phaseKey = "";
    private bool _canLaunch, _hasError, _disposed;

    internal LaunchPanel(ComponentPresentationContext context) : base(context)
    {
        _context = context;
        Background = null;
        ClipToBounds = true;
        _backdrop = new PanelBackground(context);
        _backdrop.Button.Margin = new Thickness(0);
        _backdrop.Button.Width = _backdrop.Button.Height = double.NaN;
        _backdrop.Button.HorizontalAlignment = HorizontalAlignment.Stretch;
        _backdrop.Button.VerticalAlignment = VerticalAlignment.Stretch;

        _launch.Content = _launchLabel;
        AutomationProperties.SetName(_launch, Tr("启动游戏"));
        _launch.Click += (_, _) =>
        {
            if (!_context.IsPreview && !_disposed && _context.Get("can-launch") == "true") _context.Invoke("launch");
        };

        _iconBox.Child = _icon;
        _text.Children.Add(_eyebrow);
        _text.Children.Add(_name);
        _text.Children.Add(_detail);
        _text.Children.Add(_phase);
        AutomationProperties.SetName(_phase, Tr("当前启动状态"));
        _body.Children.Add(_iconBox);
        Grid.SetColumn(_text, 1);
        _body.Children.Add(_text);
        _well.Child = _body;

        Children.Add(_backdrop.Layer);
        AddPart("launch", _launch);
        AddPart("status", _well);
        AddPart("background", _backdrop.Button);
        ResourcesChanged += (_, _) => Paint();
        AttachedToVisualTree += (_, _) => Paint();
        context.ScaleChanged += ScaleChanged;
        Refresh();
    }

    internal StackPlan Plan => _plan;
    internal GlassButton LaunchButton => _launch;
    internal PanelBackground Backdrop => _backdrop;

    internal static ComponentContent Present(ComponentPresentationContext context)
    {
        var panel = new LaunchPanel(context);
        return ComponentContent.PanelFrame(panel, panel.Refresh, panel.Dispose, panel.LaunchButton);
    }

    private double _homeHeader, _textScale;

    internal void ReserveHeader(double height)
    {
        if (_homeHeader == height) return;
        _homeHeader = height;
        InvalidateMeasure();
    }
    private void ScaleChanged() => InvalidateMeasure();

    internal void Refresh()
    {
        if (_disposed) return;
        _phaseKey = _context.Get("phase");
        _canLaunch = _context.Get("can-launch") == "true";
        var error = _context.Get("error");
        _hasError = error.Length > 0;
        var name = _context.Get("name");
        _name.Text = name.Length > 0 ? name : Tr("尚未选择实例");
        _detail.Text = ShortcutText.Join(_context.Get("version"), _context.Get("username"));
        _detail.IsVisible = _detail.Text.Length > 0;
        ToolTip.SetTip(_name, _name.Text);
        ToolTip.SetTip(_detail, _detail.Text);
        _phase.Text = _hasError ? error : _phaseKey == "Preparing" ? _context.Get("status", Tr("正在准备启动")) : _phaseKey switch
        {
            "Running" => Tr("游戏运行中"), "Exited" => Tr("游戏已退出"), "Failed" => Tr("启动失败"), _ => _canLaunch ? Tr("准备就绪") : ""
        };
        _phase.IsVisible = _phase.Text.Length > 0;
        ToolTip.SetTip(_phase, _phase.Text.Length > 0 ? _phase.Text : null);
        AutomationProperties.SetHelpText(_launch, ShortcutText.Join(_name.Text, _detail.Text, _phase.Text));
        _launchLabel.Text = _phaseKey switch
        {
            "Preparing" => Tr("正在准备…"), "Running" => Tr("游戏运行中"), "Failed" when _canLaunch => Tr("重试"), _ => Tr("启动游戏")
        };
        _launch.IsEnabled = !_context.IsPreview && _canLaunch;
        // The launch key carries the panel's accent while it can act.
        _launch.SetSelected(_canLaunch && !_context.IsPreview);
        ToolTip.SetTip(_launch, _canLaunch ? Tr("启动当前选中的实例") :
            ShortcutText.Join(_name.Text, _detail.Text, _phase.Text));
        _icon.SetIcon(_context.Get("icon-path"), _context.Get("icon-key", "minecraft"));
        _backdrop.Refresh();
        Paint();
        InvalidateMeasure();
    }

    private void Paint()
    {
        var theme = WonderThemeResources.Find(this) ?? Palette.Root;
        var m = theme.Materials;
        var failed = _phaseKey == "Failed";
        var active = _phaseKey is "Preparing" or "Running";
        ShortcutBackground.Set(_well, m.GlassFace);
        _well.BorderBrush = failed ? theme.Error : active ? theme.AccentLine : m.GlassRim;
        _eyebrow.Foreground = theme.Muted;
        _name.Foreground = theme.Text;
        _detail.Foreground = theme.Muted;
        _phase.Foreground = _hasError || failed ? theme.Error : active ? theme.AccentInk : theme.Muted;
    }

    private StackPlan PlanFor(Size size)
    {
        var s = _context.Scale;
        return PanelStackLayout.Plan(size, new Size(ShortcutMetrics.Card.Width * s, ShortcutMetrics.Bar.Height * s),
            _wellFit > 0 ? _wellFit : WellHeight * s, 0, alignRight: true, scale: s, wellMinimum: _wellFit);
    }

    private void Apply()
    {
        var s = _textScale;
        _well.IsVisible = _plan.ShowWell;
        _iconBox.Width = _iconBox.Height = 36 * s;
        _iconBox.Margin = new Thickness(0, 2 * s, 10 * s, 0);
        _eyebrow.FontSize = WonderDesignTokens.BodySize * s;
        _name.FontSize = 15 * s;
        _detail.FontSize = _phase.FontSize = WonderDesignTokens.BodySize * s;
        _text.Spacing = 2 * s;
        _body.Margin = new Thickness(12 * s, 10 * s, 12 * s, 10 * s);
        _launchLabel.FontSize = Math.Clamp(_plan.Row.Height * .3, 10, 16);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var size = PanelStackLayout.Finite(availableSize);
        _textScale = Math.Clamp(_context.Scale, .5, 3);
        _wellFit = 0;
        _plan = PlanFor(size);
        var room = Math.Floor(_plan.Row.Top - Math.Clamp(size.Height * .03, 2, 10) - _homeHeader);
        // Prefer the selected instance and the latest status to the repeated launch heading. Keep full
        // strings in help text and tips, and measure again after wrapping changes the number of lines.
        var compact = _homeHeader > 0 && _phase.IsVisible && room < 125 * _textScale;
        _eyebrow.IsVisible = !compact;
        _detail.MaxLines = compact ? 1 : 2;
        _phase.MaxLines = 2;
        MeasureWell();
        if (_homeHeader > 0 && room > 0 && _wellFit > room)
        {
            var minimum = Math.Min(_textScale, .95);
            _textScale = Math.Max(minimum, _textScale * (room - 4) / _wellFit);
            MeasureWell();
            if (_wellFit > room)
            {
                _eyebrow.IsVisible = false;
                _detail.MaxLines = _phase.MaxLines = 1;
                _textScale = Math.Max(minimum, _textScale * (room - 4) / _wellFit);
                MeasureWell();
            }
        }

        void MeasureWell()
        {
            Apply();
            if (_wellFit > 0)
            {
                // Avalonia normally propagates the changed text metrics on the next layout pass.
                // The fit calculation needs the new natural height in this same pass.
                _text.InvalidateMeasure();
                _body.InvalidateMeasure();
                _well.InvalidateMeasure();
            }
            _well.Measure(new Size(_plan.Row.Width, double.PositiveInfinity));
            _wellFit = Math.Ceiling(_well.DesiredSize.Height);
        }
        _plan = PlanFor(size);
        Apply();
        _backdrop.Layer.Measure(size);
        _backdrop.Button.Measure(_plan.Background.Size);
        _well.Measure(_plan.Well.Size);
        _launch.Measure(_plan.Row.Size);
        return default;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        _plan = PlanFor(finalSize);
        Apply();
        _backdrop.Layer.Arrange(new Rect(finalSize));
        ArrangePart(_backdrop.Button, _plan.Background, finalSize);
        ArrangePart(_well, _plan.ShowWell ? _plan.Well : default, finalSize);
        ArrangePart(_launch, _plan.Row, finalSize);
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
