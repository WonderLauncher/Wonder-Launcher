// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Wonder.UI;
using Wonder.UI.Avalonia;
using static Wonder.Core.LauncherText;

namespace Wonder.Desktop.Components;

/// <summary>
/// The downloads panel as a corner composition, built like the instance panel. The base stays transparent (or shows the
/// personal background); one Card-wide group sits at the bottom right. Its focal point is the current task: the progress
/// as a large figure beside the task name, the live step and speed, and the bar. Queued and failed tasks only appear when
/// they matter for a decision: as a note in the well and, when there is more than the current task, as a short list above
/// it. The real entry to the download centre sits at the foot.
/// </summary>
internal sealed class DownloadCornerPanel : EditablePanel, IDisposable
{
    private const double WellHeight = 116, ListHeight = 150;
    private readonly ComponentPresentationContext _context;
    private readonly PanelBackground _backdrop;
    private readonly GlassButton _open = new(9, new Thickness(10, 0));
    private readonly TextBlock _openLabel = new() { FontWeight = FontWeight.SemiBold, MaxLines = 1, TextTrimming = TextTrimming.CharacterEllipsis,
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _well = new() { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), ClipToBounds = true };
    private readonly StackPanel _body = new();
    private readonly TextBlock _source = new() { MaxLines = 2, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _percent = new() { FontWeight = FontWeight.SemiBold, MaxLines = 1, VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(0, 0, 8, 0) };
    private readonly TextBlock _title = new() { FontWeight = FontWeight.SemiBold, MaxLines = 2, TextWrapping = TextWrapping.Wrap,
        TextTrimming = TextTrimming.CharacterEllipsis,
        VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _status = new() { MaxLines = 2, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _note = new() { MaxLines = 2, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly ProgressBar _progress = PageStyles.ProgressBar(Tr("当前下载进度"));
    private readonly Border _listWell = new() { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), ClipToBounds = true };
    private readonly StackPanel _list = new() { Spacing = 8, Margin = new Thickness(10, 8, 12, 8) };
    private readonly ScrollViewer _scroll;
    private DownloadComponents.TaskRow[] _rows = [];
    private bool _rowsDirty;
    private StackPlan _plan;
    private double _wellFit;
    private bool _hasList, _active, _failed, _noteError, _disposed;

    internal DownloadCornerPanel(ComponentPresentationContext context) : base(context)
    {
        _context = context;
        Background = null;
        ClipToBounds = true;

        _backdrop = new PanelBackground(context);
        _backdrop.Button.Margin = new Thickness(0);
        _backdrop.Button.Width = _backdrop.Button.Height = double.NaN;
        _backdrop.Button.HorizontalAlignment = HorizontalAlignment.Stretch;
        _backdrop.Button.VerticalAlignment = VerticalAlignment.Stretch;

        _open.Content = _openLabel;
        AutomationProperties.SetName(_open, Tr("打开下载中心"));
        ToolTip.SetTip(_open, Tr("打开下载中心：查看全部任务、暂停、重试与更换下载源"));
        _open.Click += (_, _) => { if (!_context.IsPreview && !_disposed) _context.Invoke("open"); };

        var headline = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        headline.Children.Add(_percent);
        Grid.SetColumn(_title, 1);
        headline.Children.Add(_title);
        _progress.Margin = new Thickness(0, 2, 0, 0);
        _body.Children.Add(headline);
        _body.Children.Add(_status);
        _body.Children.Add(_note);
        _body.Children.Add(_source);
        _body.Children.Add(_progress);
        _well.Child = _body;

        _scroll = new ScrollViewer { Content = _list, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, IsVisible = false };
        AutomationProperties.SetName(_scroll, Tr("下载任务列表"));
        _listWell.Child = _scroll;
        _listWell.IsVisible = false;

        // The entry comes first so Tab reaches it before anything else in the panel.
        Children.Add(_backdrop.Layer);
        AddPart("download-center", _open);
        AddPart("queue", _listWell);
        AddPart("progress", _well);
        AddPart("background", _backdrop.Button);
        ResourcesChanged += (_, _) => Paint();
        AttachedToVisualTree += (_, _) => Paint();
        context.ScaleChanged += ScaleChanged;
        Refresh();
    }

    internal StackPlan Plan => _plan;
    internal GlassButton OpenButton => _open;
    internal PanelBackground Backdrop => _backdrop;

    internal static ComponentContent Present(ComponentPresentationContext context)
    {
        var panel = new DownloadCornerPanel(context);
        return ComponentContent.PanelFrame(panel, panel.Refresh, panel.Dispose, panel.OpenButton);
    }

    private double Scale => Math.Clamp(_context.Scale, .5, 3);

    private void ScaleChanged() => InvalidateMeasure();

    private static string FirstLine(string text)
    {
        var end = text.IndexOfAny(['\r', '\n']);
        return end < 0 ? text : text[..end];
    }

    internal void Refresh()
    {
        if (_disposed) return;
        var values = _context.Values;
        var rows = DownloadComponents.ParseRows(values.GetValueOrDefault("tasks", "[]"));
        var state = values.GetValueOrDefault("state", "Idle");
        _active = values.GetValueOrDefault("active") == "true";
        var indeterminate = values.GetValueOrDefault("indeterminate") == "true";
        var percent = double.TryParse(values.GetValueOrDefault("percent"), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : 0;
        int.TryParse(values.GetValueOrDefault("failed-count"), CultureInfo.InvariantCulture, out int failed);
        int.TryParse(values.GetValueOrDefault("queued-count"), CultureInfo.InvariantCulture, out int queued);
        var status = values.GetValueOrDefault("status", "");
        var metrics = values.GetValueOrDefault("metrics", "");
        _source.Text = values.GetValueOrDefault("source", "");
        _failed = !_active && failed > 0;
        if (_active)
        {
            _title.Text = values.GetValueOrDefault("title", "");
            _percent.Text = percent.ToString("F0", CultureInfo.InvariantCulture) + "%";
            _percent.IsVisible = state == "Running" && !indeterminate;
            var speed = values.GetValueOrDefault("speed", "");
            _status.Text = string.Join(" · ", new[] { state == "Queued" ? Tr("等待开始") : FirstLine(status), speed }
                .Where(part => !string.IsNullOrEmpty(part)));
            _progress.IsVisible = true;
            _progress.IsIndeterminate = state == "Running" && indeterminate;
            _progress.Value = percent;
        }
        else
        {
            _title.Text = _failed ? TrFormat($"{failed} 项下载失败") : rows.Length == 0 ? Tr("没有下载任务") : Tr("没有进行中的下载");
            _percent.IsVisible = false;
            _status.Text = rows.Length == 0 ? "" : FirstLine(status);
            _progress.IsVisible = false;
        }
        _status.IsVisible = _status.Text?.Length > 0;
        var notes = new List<string>();
        if (queued > 0) notes.Add(TrFormat($"另有 {queued} 项排队"));
        if (failed > 0) notes.Add(_active ? TrFormat($"{failed} 项失败，可在下载中心重试") : Tr("打开下载中心查看原因或重试"));
        _note.Text = string.Join(" · ", notes);
        _note.IsVisible = notes.Count > 0;
        _noteError = failed > 0;
        ToolTip.SetTip(_well, string.Join("\n", new[] { values.GetValueOrDefault("title"), status, metrics, _source.Text }
            .Where(text => !string.IsNullOrEmpty(text))));

        // The list is only worth its space when there is more than the current task, or a failure to look at.
        _hasList = rows.Length >= 2 || failed > 0;
        if (!_hasList) rows = [];
        if (!_rows.AsSpan().SequenceEqual(rows))
        {
            _rows = rows;
            _rowsDirty = true;
        }
        _open.IsEnabled = !_context.IsPreview;
        _backdrop.Refresh();
        Paint();
        InvalidateMeasure();
    }

    /// <summary>Points in the open space start a drag; the entry, the background button and the wells keep their input.</summary>
    private void Paint()
    {
        var theme = WonderThemeResources.Find(this) ?? Palette.Root;
        var m = theme.Materials;
        ShortcutBackground.Set(_well, m.GlassFace);
        _well.BorderBrush = _failed ? theme.Error : _active ? theme.AccentLine : m.GlassRim;
        ShortcutBackground.Set(_listWell, m.GlassFace);
        _listWell.BorderBrush = m.GlassRim;
        _source.Foreground = theme.Muted;
        _percent.Foreground = theme.AccentInk;
        _title.Foreground = _failed ? theme.Error : theme.Text;
        _status.Foreground = theme.Muted;
        _note.Foreground = _noteError ? theme.Error : theme.Muted;
    }

    private StackPlan PlanFor(Size size)
    {
        var s = _context.Scale;
        return PanelStackLayout.Plan(size, new Size(ShortcutMetrics.Card.Width * s, ShortcutMetrics.Bar.Height * s),
            _wellFit > 0 ? _wellFit : WellHeight * s, _hasList ? ListHeight * s : 0, alignRight: true,
            scale: s, wellMinimum: _wellFit);
    }

    private void UpdateRows()
    {
        if (!_rowsDirty) return;
        _rowsDirty = false;
        var children = _list.Children;
        for (var i = 0; i < _rows.Length; i++)
        {
            var model = _rows[i];
            var index = i;
            while (index < children.Count && ((DownloadComponents.TaskRowControl)children[index]).Value.Key != model.Key)
                index++;
            if (index == children.Count) children.Insert(i, DownloadComponents.TaskRowView(model));
            else
            {
                if (index != i) children.Move(index, i);
                ((DownloadComponents.TaskRowControl)children[i]).Update(model);
            }
        }
        while (children.Count > _rows.Length) children.RemoveAt(children.Count - 1);
    }

    private void Apply()
    {
        var s = Scale;
        _well.IsVisible = _plan.ShowWell;
        _listWell.IsVisible = _scroll.IsVisible = _plan.ShowExtra;
        if (_plan.ShowExtra || !_hasList) UpdateRows();
        _percent.FontSize = 22 * s;
        _title.FontSize = 14 * s;
        _source.FontSize = _status.FontSize = _note.FontSize = WonderDesignTokens.BodySize * s;
        _body.Margin = new Thickness(12 * s, 9 * s, 12 * s, 9 * s);
        _body.Spacing = 3 * s;
        _source.IsVisible = !string.IsNullOrEmpty(_source.Text) && _plan.Well.Width >= 190;
        _openLabel.Text = _plan.Compact || _plan.Row.Width < 170 ? Tr("下载中心") : Tr("打开下载中心");
        _openLabel.FontSize = Math.Clamp(_plan.Row.Height * .27, 10, 15);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var size = PanelStackLayout.Finite(availableSize);
        // The well hugs its content up to its full height, so an idle panel does not carry an empty block.
        _wellFit = 0;
        _plan = PlanFor(size);
        Apply();
        _well.Measure(new Size(_plan.Well.Width, double.PositiveInfinity));
        _wellFit = Math.Ceiling(_well.DesiredSize.Height);
        _plan = PlanFor(size);
        Apply();
        _backdrop.Layer.Measure(size);
        _backdrop.Button.Measure(_plan.Background.Size);
        _well.Measure(_plan.Well.Size);
        _listWell.Measure(_plan.Extra.Size);
        _open.Measure(_plan.Row.Size);
        return default;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        _plan = PlanFor(finalSize);
        Apply();
        _backdrop.Layer.Arrange(new Rect(finalSize));
        ArrangePart(_backdrop.Button, _plan.Background, finalSize);
        ArrangePart(_listWell, _plan.ShowExtra ? _plan.Extra : default, finalSize);
        ArrangePart(_well, _plan.ShowWell ? _plan.Well : default, finalSize);
        ArrangePart(_open, _plan.Row, finalSize);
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
