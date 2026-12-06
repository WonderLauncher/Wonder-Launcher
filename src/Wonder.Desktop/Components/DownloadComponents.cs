// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.
using System.Globalization;
using System.Text.Json;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Wonder.Application;
using Wonder.Core;
using Wonder.Extensibility.Contracts;
using Wonder.Workspace;

namespace Wonder.Desktop.Components;

internal static class DownloadComponents
{
    public static void Register(ComponentRegistry registry, DownloadService service, Action openCenter)
    {
        registry.Register(new(ComponentIds.Downloads, "下载", "安装游戏、加载器、模组、整合包、资源包、光影与数据包，管理后台下载任务。", ShortcutMetrics.Card.Width, ShortcutMetrics.Card.Height),
            _ => new Runtime(service, openCenter), Present, new("open"));
        registry.RegisterVariant(ComponentIds.Downloads, ComponentVariant.Icon, ShortcutMetrics.Icon, context =>
            ComponentShortcuts.DrawnIconShortcut(context, "打开下载中心", _ => ShortcutGlyph.Download, _ => context.Invoke("open"),
                values => ShortcutText.Value(values, "state") switch
                {
                    "Running" or "Queued" => ShortcutStatus.Active, "Failed" => ShortcutStatus.Error, _ => ShortcutStatus.None
                },
                values => string.Join("\n", new[] { "title", "status", "metrics", "source" }
                    .Select(key => ShortcutText.Value(values, key)).Where(text => text.Length > 0))),
            shape: ShortcutMetrics.UtilityShape);
        registry.RegisterVariant(ComponentIds.Downloads, ComponentVariant.Panel, ShortcutMetrics.Panel, DownloadCornerPanel.Present);
        registry.RegisterVariant(ComponentIds.Downloads, ComponentVariant.Compact, CompactEntry.Size, context =>
            CompactEntry.Create(context, "打开下载中心", values => ShortcutText.Value(values, "state") switch
                {
                    "Running" => BarProgress(values) is { } percent ? FormattableString.Invariant($"下载 {percent:F0}%") : "下载中",
                    "Queued" => "排队中", "Failed" => "下载失败", _ => "下载"
                }, _ => ShortcutGlyph.Download, _ => context.Invoke("open"),
                values => ShortcutText.Value(values, "state") switch
                {
                    "Running" or "Queued" => ShortcutStatus.Active, "Failed" => ShortcutStatus.Error, _ => ShortcutStatus.None
                },
                values => string.Join("\n", new[] { "title", "status", "metrics", "source" }
                    .Select(key => ShortcutText.Value(values, key)).Where(text => text.Length > 0))));
        registry.RegisterVariant(ComponentIds.Downloads, ComponentVariant.Bar, ShortcutMetrics.Bar, context =>
            ComponentContent.FeatureBar(context, "打开下载中心", ShortcutGlyph.Download, values =>
            {
                if (values.GetValueOrDefault("active") != "true" && values.GetValueOrDefault("status") is { Length: > 0 } status)
                    return status;
                return string.Join(" · ", new[] { values.GetValueOrDefault("title", "没有进行中的下载"), values.GetValueOrDefault("metrics") }
                    .Where(text => !string.IsNullOrEmpty(text)));
            }, _ => context.Invoke("open"),
                description: values => string.Join("\n", new[] { "title", "status", "metrics", "source" }
                    .Select(key => values.GetValueOrDefault(key)).Where(text => !string.IsNullOrEmpty(text))),
                state: values => values.GetValueOrDefault("state") switch
                {
                    "Running" or "Queued" => ShortcutStatus.Active, "Failed" => ShortcutStatus.Error, _ => ShortcutStatus.None
                },
                stateWord: values => values.GetValueOrDefault("state") switch
                {
                    "Running" => "下载中", "Queued" => "排队中", "Failed" => "失败", _ => ""
                },
                meter: BarProgress, scrollSummaryOnHover: true));
    }

    private static double? BarProgress(IReadOnlyDictionary<string, string> values) =>
        values.GetValueOrDefault("active") == "true" && values.GetValueOrDefault("indeterminate") != "true" &&
        double.TryParse(values.GetValueOrDefault("percent"), CultureInfo.InvariantCulture, out var percent) ? percent : null;

    private static ComponentContent Present(ComponentPresentationContext context)
    {
        // Card anatomy: a 30-DIP glass glyph tile beside an eyebrow + task title, the live step and metrics below,
        // and the shared 2-DIP meter at the foot instead of a stock progress bar.
        var body = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        var tile = new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center };
        var glyph = new ContentControl { Content = ComponentGlyphs.Create(ShortcutGlyph.Download, 16), IsHitTestVisible = false,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center };
        tile.Child = glyph;
        var eyebrow = new TextBlock { Text = "下载", FontSize = 8.5, LineHeight = 11, LetterSpacing = 1.0, MaxLines = 1, Foreground = Palette.Muted };
        var title = new TextBlock { FontSize = 13, LineHeight = 17, FontWeight = FontWeight.SemiBold, Foreground = Palette.Text,
            TextTrimming = TextTrimming.CharacterEllipsis, MaxLines = 1 };
        var heading = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center, Children = { eyebrow, title } };
        var source = Label(); source.VerticalAlignment = VerticalAlignment.Top;
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,10,*,Auto") };
        header.Children.Add(tile);
        Grid.SetColumn(heading, 2); header.Children.Add(heading);
        Grid.SetColumn(source, 3); header.Children.Add(source);
        var status = Label(); status.TextWrapping = TextWrapping.Wrap; status.MaxLines = 2;
        var metrics = Label();
        var progress = PageStyles.ProgressBar("当前下载步骤进度");
        progress.Margin = new Thickness(0, 3, 0, 0);
        body.Children.Add(header); body.Children.Add(status); body.Children.Add(metrics); body.Children.Add(progress);
        var theme = Palette.Root;
        var active = false;
        void Paint()
        {
            var m = theme.Materials;
            tile.Background = active ? m.ActiveGlassRim : m.GlassFace;
            tile.BorderBrush = active ? theme.AccentLine : m.GlassRim;
            glyph.Foreground = theme.Accent;
            eyebrow.Foreground = theme.Muted;
            title.Foreground = theme.Text;
        }
        body.ResourcesChanged += (_, _) => { theme = WonderThemeResources.Find(body) ?? Palette.Root; Paint(); };
        void Refresh()
        {
            var values = context.Values;
            title.Text = values.GetValueOrDefault("title", "没有进行中的下载");
            status.Text = values.GetValueOrDefault("status", ""); status.IsVisible = status.Text.Length > 0;
            metrics.Text = values.GetValueOrDefault("metrics", ""); metrics.IsVisible = metrics.Text.Length > 0;
            source.Text = values.GetValueOrDefault("source", "");
            active = values.GetValueOrDefault("active") == "true";
            progress.IsVisible = active;
            progress.IsIndeterminate = values.GetValueOrDefault("indeterminate") == "true";
            progress.Value = double.TryParse(values.GetValueOrDefault("percent"), CultureInfo.InvariantCulture, out var value) ? value : 0;
            Paint();
        }
        return ComponentContent.ActionCard(context, body, "打开下载中心", "open", Refresh, description: () =>
            string.Join("\n", new[] { title.Text, status.Text, metrics.Text, source.Text }.Where(text => !string.IsNullOrEmpty(text))));
    }

    private static TextBlock Label() => new() { FontSize = 10, LineHeight = 14, Foreground = Palette.Muted, TextTrimming = TextTrimming.CharacterEllipsis };

    internal sealed record TaskRow(string Key, string Title, string State, int Percent, string Status);

    /// <summary>Running and queued tasks first, at most 20; Percent is -1 while the total is unknown.</summary>
    private static string SerializeTasks(IReadOnlyList<DownloadTaskSnapshot> tasks) => JsonSerializer.Serialize(tasks
        .OrderBy(x => x.State == DownloadTaskState.Running ? 0 : x.State == DownloadTaskState.Queued ? 1 : 2).Take(20)
        .Select(x => new TaskRow(x.Id, x.Title, x.State.ToString(), RowPercent(x), x.Progress.Stage)).ToArray());

    private static int RowPercent(DownloadTaskSnapshot task)
    {
        var p = task.Progress;
        if (task.State == DownloadTaskState.Completed) return 100;
        if (p.TotalBytes is > 0) return (int)Math.Round(Math.Clamp(p.BytesReceived * 100d / p.TotalBytes.Value, 0, 100));
        return p.TotalFiles > 0 ? (int)Math.Round(Math.Clamp(p.CompletedFiles * 100d / p.TotalFiles, 0, 100)) : -1;
    }

    internal static TaskRow[] ParseRows(string json)
    {
        try { return JsonSerializer.Deserialize<TaskRow[]>(json) ?? []; }
        catch (JsonException) { return []; }
    }

    private static string StateWord(string state) => state switch
    {
        "Running" => "下载中", "Queued" => "排队中", "Paused" => "已暂停", "Completed" => "已完成", "Failed" => "失败", "Cancelled" => "已取消", _ => state
    };

    private static TextBlock TaskLine(string text, bool error)
    {
        var line = error ? PageStyles.Error(text) : Label();
        line.Text = text; line.FontSize = 10; line.LineHeight = 14; line.TextWrapping = TextWrapping.NoWrap;
        line.TextTrimming = TextTrimming.CharacterEllipsis; line.MaxLines = 1;
        return line;
    }

    internal static StackPanel TaskRowView(TaskRow row)
    {
        var failed = row.State == "Failed";
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8 };
        head.Children.Add(new TextBlock { Text = row.Title, FontSize = 12, LineHeight = 16, Foreground = Palette.Text, TextTrimming = TextTrimming.CharacterEllipsis, MaxLines = 1 });
        var tail = TaskLine(StateWord(row.State) + ((row.Percent >= 0 && row.State is "Running" or "Paused") ? $" · {row.Percent}%" : ""), failed);
        Grid.SetColumn(tail, 1); head.Children.Add(tail);
        var panel = new StackPanel { Spacing = 2, Children = { head, TaskLine(row.Status, failed) } };
        if (row.State is "Running" or "Queued")
        {
            var bar = PageStyles.ProgressBar("任务下载进度·" + row.Title, row.State == "Running" && row.Percent < 0);
            bar.Value = Math.Max(0, row.Percent);
            panel.Children.Add(bar);
        }
        ToolTip.SetTip(panel, ShortcutText.Join(row.Title, row.Status));
        return panel;
    }

    private sealed class Runtime(DownloadService service, Action openCenter) : IComponentRuntime
    {
        private bool _subscribed; private int _pending;
        public event EventHandler? Changed;
        public IReadOnlyDictionary<string, string> Values
        {
            get
            {
                var tasks = service.Tasks;
                var running = tasks.FirstOrDefault(x => x.State == DownloadTaskState.Running);
                var active = running ?? tasks.FirstOrDefault(x => x.State == DownloadTaskState.Queued);
                var p = active?.Progress;
                var knownTotal = p?.TotalBytes is > 0 || p?.TotalFiles > 0;
                var percent = Math.Clamp(p?.TotalBytes is > 0 ? p.BytesReceived * 100d / p.TotalBytes.Value : p?.TotalFiles > 0 ? p.CompletedFiles * 100d / p.TotalFiles : 0, 0, 100);
                var queued = tasks.Count(x => x.State == DownloadTaskState.Queued) - (active?.State == DownloadTaskState.Queued ? 1 : 0);
                var failed = tasks.Count(x => x.State == DownloadTaskState.Failed);
                var speed = running is null ? "" : DownloadCenterWindow.Bytes((long)Math.Max(0, running.Progress.BytesPerSecond)) + "/s";
                var status = p?.Stage ?? "";
                if (p is { TotalSteps: > 0 })
                {
                    var step = string.IsNullOrWhiteSpace(p.StepName) ? p.Stage : p.StepName;
                    status = $"第 {p.StepNumber}/{p.TotalSteps} 步 · {step}";
                    if (p.Stage != step) status += "\n" + p.Stage;
                }
                var metrics = new List<string>();
                if (knownTotal) metrics.Add($"{percent:F0}%");
                if (speed.Length > 0) metrics.Add(speed);
                if (queued > 0) metrics.Add($"{queued} 项排队");
                if (active is null && tasks.Count > 0)
                    status = $"{tasks.Count(x => x.State == DownloadTaskState.Completed)} 项完成 · {tasks.Count(x => x.State == DownloadTaskState.Paused)} 项暂停 · {failed} 项失败";
                return new Dictionary<string, string>
                {
                    ["title"] = active?.Title ?? "没有进行中的下载",
                    ["status"] = status,
                    ["metrics"] = string.Join(" · ", metrics),
                    ["speed"] = speed,
                    ["queued-count"] = queued.ToString(CultureInfo.InvariantCulture),
                    ["failed-count"] = failed.ToString(CultureInfo.InvariantCulture),
                    ["source"] = "下载源：" + DownloadCenterWindow.SourceLabel(service.Options.Source),
                    ["active"] = active is null ? "false" : "true",
                    ["indeterminate"] = running is not null && !knownTotal ? "true" : "false",
                    ["percent"] = percent.ToString(CultureInfo.InvariantCulture),
                    ["state"] = running is not null ? "Running" : active is not null ? "Queued" : failed > 0 ? "Failed" : "Idle",
                    ["tasks"] = SerializeTasks(tasks),
                    ["task-count"] = tasks.Count.ToString(CultureInfo.InvariantCulture)
                };
            }
        }
        public void Resume() { if (_subscribed) return; _subscribed = true; service.Changed += OnChanged; }
        public void Suspend() { if (!_subscribed) return; _subscribed = false; service.Changed -= OnChanged; }
        private void OnChanged(object? sender, EventArgs args)
        {
            if (Interlocked.Exchange(ref _pending, 1) != 0) return;
            Dispatcher.UIThread.Post(() => { Interlocked.Exchange(ref _pending, 0); if (_subscribed) Changed?.Invoke(this, EventArgs.Empty); });
        }
        public void Invoke(string actionId, string? value) { if (actionId == "open") openCenter(); }
        public void Dispose() { Suspend(); Changed = null; }
    }
}
