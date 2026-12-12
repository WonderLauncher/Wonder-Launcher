// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Wonder.Extensibility.Contracts;
using Wonder.UI;
using Wonder.Workspace;
using static Wonder.Core.LauncherText;

namespace Wonder.Desktop.Components;

internal static class BuiltInComponents
{
    public static ComponentRegistry CreateRegistry(Action openSettings, string dataDirectory)
    {
        var registry = new ComponentRegistry();
        var cardSize = ShortcutMetrics.Card;
        var hexagon = WonderShape.RegularPolygon(6, 0, radius: .48);
        // A flat-top hexagon is √3/2 times as high as it is wide. Fit it uniformly inside the card footprint.
        var hexagonWidth = Math.Min(cardSize.Width, 2 * cardSize.Height / Math.Sqrt(3));
        var settings = new ComponentDefinition(ComponentIds.Settings, Tr("设置"),
            Tr("调整启动器外观与工作区交互。修改立即生效，所有入口共享同一份设置。"), cardSize.Width, cardSize.Height)
        {
            Outline = hexagon.Points.Select(point => new ComponentPoint(
                .5 + (point.X - .5) * hexagonWidth / cardSize.Width,
                .5 + (point.Y - .5) * hexagonWidth / cardSize.Height)).ToArray()
        };
        registry.Register(settings, state => new SettingsRuntime(state, openSettings), Settings, new("open"));
        registry.Register(new(ComponentIds.Notes, Tr("便笺"),
            Tr("随手记录想法与待办，文字自动保存；同一应用的所有快捷方式实时同步。"), ShortcutMetrics.Card.Width, ShortcutMetrics.Card.Height),
            state => new NotesRuntime(state), Notes, new());
        registry.Register(new(ComponentIds.LauncherStatus, Tr("启动器状态"),
            Tr("查看版本、运行环境、数据位置和运行时长。组件隐藏时暂停刷新。"), ShortcutMetrics.Card.Width, ShortcutMetrics.Card.Height),
            _ => new StatusRuntime(dataDirectory), Status, new());
        registry.RegisterVariant(ComponentIds.Settings, ComponentVariant.Icon, ShortcutMetrics.Icon, SettingsIcon, shape: hexagon);
        registry.RegisterVariant(ComponentIds.Notes, ComponentVariant.Bar, ShortcutMetrics.Bar, NoteBar);
        registry.RegisterVariant(ComponentIds.Notes, ComponentVariant.Panel, new Size(320, 240), context => NotesView(context, panel: true));
        registry.RegisterVariant(ComponentIds.Notes, ComponentVariant.Icon, ShortcutMetrics.Icon, NotesIcon, shape: ShortcutMetrics.UtilityShape);
        registry.RegisterVariant(ComponentIds.LauncherStatus, ComponentVariant.Bar, ShortcutMetrics.Bar, StatusBar);
        registry.RegisterVariant(ComponentIds.Settings, ComponentVariant.Bar, ShortcutMetrics.Bar, SettingsBar);
        registry.RegisterVariant(ComponentIds.LauncherStatus, ComponentVariant.Icon, ShortcutMetrics.Icon, StatusIcon, shape: ShortcutMetrics.UtilityShape);
        registry.RegisterVariant(ComponentIds.Settings, ComponentVariant.Compact, CompactEntry.Size, context =>
            CompactEntry.Create(context, Tr("打开设置"), _ => Tr("设置"), _ => ShortcutGlyph.Settings, _ => context.Invoke("open"),
                tip: _ => Tr("外观、工作区与交互")));
        registry.RegisterVariant(ComponentIds.Notes, ComponentVariant.Compact, CompactEntry.Size, context =>
            CompactEntry.Create(context, Tr("打开便笺"), NoteSummary, _ => ShortcutGlyph.Note, _ => context.OpenDetails(),
                values => string.IsNullOrWhiteSpace(ShortcutText.Value(values, "text")) ? ShortcutStatus.None : ShortcutStatus.Active,
                values => NoteSummary(values) + Tr(" · 点击打开详情编辑")));
        registry.RegisterVariant(ComponentIds.LauncherStatus, ComponentVariant.Compact, CompactEntry.Size, context =>
            CompactEntry.Create(context, Tr("查看启动器状态"), values => values.GetValueOrDefault("uptime", "—"),
                _ => ShortcutGlyph.Pulse, _ => context.OpenDetails(), tip: StatusDetails));
        return registry;
    }

    private static ComponentContent NoteBar(ComponentPresentationContext context) =>
        ComponentContent.FeatureBar(context, Tr("打开便笺"), ShortcutGlyph.Note, NoteSummary, _ => context.OpenDetails(),
            description: values => string.IsNullOrWhiteSpace(ShortcutText.Value(values, "text"))
                ? Tr("空白便笺 · 点击打开详情编辑") : NoteSummary(values) + Tr(" · 点击打开详情编辑"),
            state: values => string.IsNullOrWhiteSpace(ShortcutText.Value(values, "text"))
                ? ShortcutStatus.None : ShortcutStatus.Active,
            stateWord: values => string.IsNullOrWhiteSpace(ShortcutText.Value(values, "text")) ? "" : Tr("有内容"));

    private static ComponentContent NotesIcon(ComponentPresentationContext context) =>
        ComponentShortcuts.DrawnIconShortcut(context, Tr("打开便笺"), _ => ShortcutGlyph.Note, _ => context.OpenDetails(),
            values => string.IsNullOrWhiteSpace(ShortcutText.Value(values, "text")) ? ShortcutStatus.None : ShortcutStatus.Active,
            NoteSummary);

    /// <summary>The uptime ticks every second, so only the summary carries it and the tooltip stays the same text.</summary>
    private static ComponentContent StatusBar(ComponentPresentationContext context) =>
        ComponentContent.FeatureBar(context, Tr("查看启动器状态"), ShortcutGlyph.Pulse, StatusSummary, _ => context.OpenDetails(),
            description: StatusDetails,
            state: _ => ShortcutStatus.Active);

    private static string StatusSummary(IReadOnlyDictionary<string, string> values) =>
        ShortcutText.Join(values.GetValueOrDefault("version", "—"), Tr("已运行 ") + values.GetValueOrDefault("uptime", "—"));

    private static string StatusDetails(IReadOnlyDictionary<string, string> values) => string.Join('\n',
        "Wonder Launcher  " + values.GetValueOrDefault("version", "—"), values.GetValueOrDefault("runtime", Tr("运行环境")),
        Tr("数据位置  ") + values.GetValueOrDefault("data-directory", Tr("显示时读取数据位置")));

    private static ComponentContent SettingsBar(ComponentPresentationContext context) =>
        ComponentContent.FeatureBar(context, Tr("打开设置"), ShortcutGlyph.Settings, _ => Tr("外观、工作区与交互"), _ => context.Invoke("open"),
            description: _ => Tr("打开设置：外观、工作区与交互，修改立即生效"));

    private static ComponentContent StatusIcon(ComponentPresentationContext context) =>
        ComponentShortcuts.DrawnIconShortcut(context, Tr("查看启动器状态"), _ => ShortcutGlyph.Pulse, _ => context.OpenDetails(),
            tip: StatusDetails);

    private static ComponentContent SettingsIcon(ComponentPresentationContext context) =>
        ComponentShortcuts.DrawnIconShortcut(context, Tr("打开设置"), _ => ShortcutGlyph.Settings, _ => context.Invoke("open"));

    private static ComponentContent Settings(ComponentPresentationContext context)
    {
        var stack = new StackPanel { Spacing = 5, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var settingsGlyph = new ContentControl { Content = ComponentGlyphs.Create(ShortcutGlyph.Settings, 28),
            HorizontalAlignment = HorizontalAlignment.Center, HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center, Foreground = Palette.AccentInk };
        settingsGlyph.ResourcesChanged += (_, _) =>
            settingsGlyph.Foreground = (WonderThemeResources.Find(settingsGlyph) ?? Palette.Root).AccentInk;
        stack.Children.Add(settingsGlyph);
        stack.Children.Add(new TextBlock { Text = Tr("设置"), FontSize = 12, FontWeight = FontWeight.SemiBold, Foreground = Palette.Text, HorizontalAlignment = HorizontalAlignment.Center });
        stack.Children.Add(new TextBlock { Text = Tr("外观与交互"), FontSize = 10, Foreground = Palette.Muted, HorizontalAlignment = HorizontalAlignment.Center });
        return SettingsButton(context, stack);
    }

    private static ComponentContent SettingsButton(ComponentPresentationContext context, Control content)
    {
        var size = new Size(context.Definition.Width, context.Definition.Height);
        var action = new ShapeButton(WonderMotion.Clock, context.Outline!, size, content);
        AutomationProperties.SetName(action, Tr("打开设置"));
        action.Click += (_, _) => context.Invoke("open");
        return new ComponentContent(action, select: action.SetSelected);
    }

    private static string NoteSummary(IReadOnlyDictionary<string, string> values)
    {
        var text = values.GetValueOrDefault("text").AsSpan().Trim();
        if (text.IsEmpty) return Tr("空白便笺");
        var lineEnd = text.IndexOfAny('\r', '\n');
        return (lineEnd < 0 ? text : text[..lineEnd]).TrimEnd().ToString();
    }

    private static ComponentContent Notes(ComponentPresentationContext context) => NotesView(context, panel: false);

    /// <summary>The shared notes editor. Only the Panel carries the personal background; the Card stays as it was.</summary>
    private static ComponentContent NotesView(ComponentPresentationContext context, bool panel)
    {
        const double normalHeaderHeight = ShortcutMetrics.PanelHeaderHeight;
        var backdrop = panel ? new PanelBackground(context) : null;
        var layout = new Grid { RowDefinitions = new RowDefinitions("32,*,25") };
        // The background button takes the header's left corner; the title moves right to make room for it.
        var inset = backdrop is { Button.IsVisible: true } ? PanelBackground.Inset + PanelBackground.Size + 8 : 16;
        var heading = ComponentShortcuts.PanelHeader(Tr("便笺"),
            panel ? null : new TextBlock { Text = Tr("长按标题移动"), FontSize = 10 }, inset);
        // Shift+F10 on the title targets the shortcut. Keep the editor's text menu and IME handling intact.
        if (!context.IsPreview)
        {
            heading.Focusable = true;
            AutomationProperties.SetName(heading, Tr("便笺"));
        }
        var input = new TextBox
        {
            Text = context.Get("text"), AcceptsReturn = true, TextWrapping = TextWrapping.Wrap,
            PlaceholderText = Tr("写下想法、待办或下次游玩的计划…"), MaxLength = 65_536,
            Margin = new Thickness(12, 2, 12, 2), FontSize = 12,
            Background = Brushes.Transparent, BorderThickness = new Thickness(0),
            Foreground = Palette.Text, IsReadOnly = context.IsPreview
        };
        AutomationProperties.SetName(input, Tr("便笺内容"));
        ScrollViewer.SetHorizontalScrollBarVisibility(input, ScrollBarVisibility.Disabled);
        ScrollViewer.SetVerticalScrollBarVisibility(input, ScrollBarVisibility.Auto);
        var footer = new TextBlock { Text = Tr("自动保存 · 与所有快捷方式同步"), FontSize = 10,
            Foreground = Palette.Muted, Margin = new Thickness(15, 2, 12, 0) };
        var refreshing = false;
        // TextChanged is queued by Avalonia; observe the property so closing a view cannot drop its last edit.
        input.PropertyChanged += (_, args) =>
        {
            if (args.Property == TextBox.TextProperty && !refreshing) context.Invoke("set-text", input.Text ?? "");
        };
        void RefreshText()
        {
            var text = context.Get("text");
            if (input.Text == text) return;
            refreshing = true;
            try { input.Text = text; }
            finally { refreshing = false; }
        }
        if (backdrop is null)
        {
            Grid.SetRow(input, 1);
            Grid.SetRow(footer, 2);
            layout.Children.Add(heading);
            layout.Children.Add(input);
            layout.Children.Add(footer);
            return ComponentContent.Card(layout, RefreshText, point => point.Y < normalHeaderHeight, focusTarget: input);
        }
        void PaintEditor()
        {
            var materials = (WonderThemeResources.Find(input) ?? Palette.Root).Materials;
            ShortcutBackground.Set(input, backdrop.HasImage ? materials.GlassFace : Brushes.Transparent);
        }
        backdrop.Changed += PaintEditor;
        input.AttachedToVisualTree += (_, _) => PaintEditor();
        input.ResourcesChanged += (_, _) => PaintEditor();
        var editor = new NotesPanel(context, backdrop, heading, input, footer);
        return ComponentContent.Card(editor, () => { RefreshText(); backdrop.Refresh(); },
            dispose: backdrop.Dispose, focusTarget: input, panel: editor);
    }

    private static ComponentContent Status(ComponentPresentationContext context)
    {
        var panel = new Grid { RowDefinitions = new RowDefinitions("32,*") };
        panel.Children.Add(ComponentShortcuts.PanelHeader(Tr("启动器状态"), new TextBlock { Text = Tr("实时"), FontSize = 10 }));
        var uptime = new StatusTextBlock { FontSize = 18, LineHeight = 22, FontWeight = FontWeight.SemiBold, MaxLines = 1,
            TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap, Tone = TextTone.Accent };
        var body = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto"), ColumnDefinitions = new ColumnDefinitions("Auto,*"),
            RowSpacing = 4, ColumnSpacing = 12, Margin = new Thickness(16, 6, 16, 8),
            VerticalAlignment = VerticalAlignment.Center, Children = { uptime }
        };
        Grid.SetColumnSpan(uptime, 2);
        TextBlock Field(int row, string label)
        {
            var caption = new StatusTextBlock { Text = label, FontSize = 10, LineHeight = 15,
                TextWrapping = TextWrapping.NoWrap };
            var value = new StatusTextBlock { FontSize = 11, LineHeight = 15, MaxLines = 1,
                TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap, Tone = TextTone.Primary };
            Grid.SetRow(caption, row);
            Grid.SetRow(value, row);
            Grid.SetColumn(value, 1);
            body.Children.Add(caption);
            body.Children.Add(value);
            return value;
        }
        var version = Field(1, Tr("版本"));
        var runtime = Field(2, Tr("运行环境"));
        var location = Field(3, Tr("数据位置"));
        Grid.SetRow(body, 1);
        panel.Children.Add(body);
        void Refresh()
        {
            uptime.Text = Tr("已运行  ") + context.Get("uptime", "—");
            version.Text = "Wonder Launcher  " + context.Get("version", "—");
            runtime.Text = context.Get("runtime", Tr("运行环境"));
            location.Text = context.Get("data-directory", Tr("显示时读取数据位置"));
            ToolTip.SetTip(location, location.Text);
        }
        Refresh();
        return ComponentContent.Card(panel, Refresh, point => point.Y < ShortcutMetrics.PanelHeaderHeight);
    }

    private sealed class SettingsRuntime(IComponentState state, Action openSettings) : IComponentRuntime
    {
        public IReadOnlyDictionary<string, string> Values => state.Snapshot;
        public event EventHandler? Changed { add { } remove { } }
        public void Resume() { }
        public void Suspend() { }
        public void Invoke(string actionId, string? value) { if (actionId == "open") openSettings(); }
        public void Dispose() { }
    }

    private sealed class NotesRuntime(IComponentState state) : IComponentRuntime
    {
        public IReadOnlyDictionary<string, string> Values => state.Snapshot;
        public event EventHandler? Changed { add { } remove { } }
        public void Resume() { }
        public void Suspend() { }
        public void Invoke(string actionId, string? value) { if (actionId == "set-text") state.Set("text", value ?? ""); }
        public void Dispose() { }
    }

    private sealed class StatusRuntime : IComponentRuntime
    {
        private readonly Dictionary<string, string> _values;
        private readonly DispatcherTimer _timer;
        private static readonly long ProcessStart = GetProcessStart();
        public IReadOnlyDictionary<string, string> Values => _values;
        public event EventHandler? Changed;

        public StatusRuntime(string dataDirectory)
        {
            _values = new()
            {
                ["version"] = typeof(BuiltInComponents).Assembly.GetName().Version?.ToString(3) ?? Tr("未知"),
                ["runtime"] = RuntimeInformation.FrameworkDescription + " · " + RuntimeInformation.ProcessArchitecture,
                ["data-directory"] = dataDirectory
            };
            _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _timer.Tick += Tick;
            UpdateUptime();
        }
        private static long GetProcessStart()
        {
            using var process = Process.GetCurrentProcess();
            return Stopwatch.GetTimestamp() - (long)((DateTime.Now - process.StartTime).TotalSeconds * Stopwatch.Frequency);
        }
        private void UpdateUptime()
        {
            var elapsed = Stopwatch.GetElapsedTime(ProcessStart);
            _values["uptime"] = $"{(int)elapsed.TotalHours:00}:{elapsed.Minutes:00}:{elapsed.Seconds:00}";
        }
        private void Tick(object? sender, EventArgs args) { UpdateUptime(); Changed?.Invoke(this, EventArgs.Empty); }
        public void Resume() { UpdateUptime(); _timer.Start(); }
        public void Suspend() => _timer.Stop();
        public void Invoke(string actionId, string? value) { }
        public void Dispose()
        {
            _timer.Stop();
            _timer.Tick -= Tick;
            Changed = null;
        }
    }
}
