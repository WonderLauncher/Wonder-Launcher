// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Wonder.Application;
using Wonder.Core;
using Wonder.Infrastructure;
using Wonder.Extensibility.Contracts;
using Wonder.Workspace;

namespace Wonder.Desktop.Components;

internal static class GameComponents
{
    public static void Register(ComponentRegistry registry, InstanceService service, Action openManager, AccountService? accounts = null,
        Action<string, InstanceContentKind>? browseResources = null)
    {
        LaunchStatusWindow? statusWindow = null;
        void OpenStatus(Window? owner)
        {
            if (statusWindow is not null) { if (statusWindow.WindowState == WindowState.Minimized) statusWindow.WindowState = WindowState.Normal; statusWindow.Activate(); return; }
            statusWindow = new LaunchStatusWindow(service);
            if (owner is not null) statusWindow.FontFamily = owner.FontFamily;
            statusWindow.Closed += (_, _) => statusWindow = null;
            if (owner is null) statusWindow.Show(); else statusWindow.Show(owner);
        }
        var cardSize = ShortcutMetrics.Card;
        var instanceBarSize = ShortcutMetrics.Bar;
        registry.Register(new(ComponentIds.Instances, "实例管理", "切换当前游戏目录内的实例，管理目录与启动设置。", cardSize.Width, cardSize.Height),
            _ => new Runtime(service, openManager, accounts), context => PresentInstances(context, service), new("manage"));
        registry.Register(new(ComponentIds.Launch, "启动游戏", "点击整个组件启动当前选中的实例；长按可移动，启动详情见启动日志组件。", cardSize.Width, cardSize.Height),
            _ => new Runtime(service, openManager, accounts), context => PresentLaunch(context, accounts is not null), new("manage", Title: "游戏实例"));
        registry.Register(new(ComponentIds.LaunchLog, "启动日志", "查看实时启动状态和最近 200 行日志，取消启动准备或打开完整状态窗口。", cardSize.Width, cardSize.Height),
            _ => new Runtime(service, openManager, accounts, includeLogs: true), context => PresentLog(context, OpenStatus), new(OpenPage: OpenStatus));
        registry.RegisterVariant(ComponentIds.LaunchLog, ComponentVariant.Bar, new Size(300, ShortcutMetrics.Bar.Height), context =>
            ComponentContent.FeatureBar(context, "查看启动状态", ShortcutGlyph.Log, values => values.GetValueOrDefault("phase") switch
            {
                "Preparing" => values.GetValueOrDefault("status") ?? "正在准备启动", "Running" => "游戏运行中", "Exited" => "游戏已退出",
                "Failed" => "启动失败", _ => "尚未启动游戏"
            }, button => OpenStatus(TopLevel.GetTopLevel(button) as Window),
                description: values => string.Join("\n", new[] { values.GetValueOrDefault("status"), values.GetValueOrDefault("error") }
                    .Where(line => !string.IsNullOrWhiteSpace(line))),
                state: values => values.GetValueOrDefault("phase") switch
                {
                    "Preparing" or "Running" => ShortcutStatus.Active, "Failed" => ShortcutStatus.Error, _ => ShortcutStatus.None
                },
                stateWord: values => values.GetValueOrDefault("phase") switch
                {
                    "Preparing" => "准备中", "Running" => "运行中", "Failed" => "失败", _ => ""
                }));
        registry.RegisterVariant(ComponentIds.Launch, ComponentVariant.Bar, ShortcutMetrics.Bar, LaunchBar);
        registry.RegisterVariant(ComponentIds.Launch, ComponentVariant.Icon, ShortcutMetrics.Icon, context => LaunchIcon(context, service),
            shape: ShortcutMetrics.CircleShape);
        registry.RegisterVariant(ComponentIds.LaunchLog, ComponentVariant.Panel, ShortcutMetrics.Panel, context => LaunchLogPanel.Present(context, OpenStatus));
        registry.RegisterVariant(ComponentIds.Launch, ComponentVariant.Panel, ShortcutMetrics.Panel, LaunchPanel.Present);
        registry.RegisterVariant(ComponentIds.Instances, ComponentVariant.Icon, ShortcutMetrics.Icon, context =>
            ComponentShortcuts.DrawnIconShortcut(context, "打开实例管理", _ => ShortcutGlyph.Instance, _ => context.Invoke("manage"),
                tip: values => ShortcutText.Join(ShortcutText.Value(values, "name"), ShortcutText.Value(values, "version")) is { Length: > 0 } text
                    ? text : "尚未选择实例 · 点击打开实例管理"),
            shape: ShortcutMetrics.UtilityShape);
        registry.RegisterVariant(ComponentIds.LaunchLog, ComponentVariant.Icon, ShortcutMetrics.Icon, context =>
            ComponentShortcuts.DrawnIconShortcut(context, "查看启动状态", _ => ShortcutGlyph.Log, button => OpenStatus(TopLevel.GetTopLevel(button) as Window),
                PhaseStatus, values => ShortcutText.Join(PhaseText(values), ShortcutText.Value(values, "status"), ShortcutText.Value(values, "error"))),
            shape: ShortcutMetrics.UtilityShape);
        registry.RegisterVariant(ComponentIds.Launch, ComponentVariant.Compact, CompactEntry.Size, context =>
            CompactEntry.Create(context, "打开游戏实例", values => ShortcutText.Value(values, "name") is { Length: > 0 } name ? name : "游戏实例",
                values => LaunchGlyph(ShortcutText.Value(values, "phase")), _ => context.Invoke("manage"), PhaseStatus,
                values => ShortcutText.Join(ShortcutText.Value(values, "name"), ShortcutText.Value(values, "version"), PhaseText(values))));
        registry.RegisterVariant(ComponentIds.LaunchLog, ComponentVariant.Compact, CompactEntry.Size, context =>
            CompactEntry.Create(context, "查看启动状态", PhaseText, _ => ShortcutGlyph.Log, button => OpenStatus(TopLevel.GetTopLevel(button) as Window),
                PhaseStatus, values => ShortcutText.Join(ShortcutText.Value(values, "status"), ShortcutText.Value(values, "error"))));
        registry.RegisterVariant(ComponentIds.Instances, ComponentVariant.Compact, CompactEntry.Size, context =>
            CompactEntry.Create(context, "打开实例管理", values => ShortcutText.Value(values, "name") is { Length: > 0 } name ? name : "实例管理",
                _ => ShortcutGlyph.Instance, _ => context.Invoke("manage"),
                tip: values => ShortcutText.Join(ShortcutText.Value(values, "name"), ShortcutText.Value(values, "version"))));
        registry.RegisterVariant(ComponentIds.Instances, ComponentVariant.Bar, instanceBarSize, InstancesBar);
        registry.RegisterVariant(ComponentIds.Instances, ComponentVariant.Panel, ShortcutMetrics.Panel, context =>
        {
            var panel = new InstanceCornerPanel(context, service, new Size(cardSize.Width, instanceBarSize.Height), browseResources);
            return ComponentContent.PanelFrame(panel, panel.Refresh, panel.Dispose, panel.Quick.Selector);
        });
    }

    internal static ShortcutStatus PhaseStatus(IReadOnlyDictionary<string, string> values) => ShortcutText.Value(values, "phase") switch
    {
        "Preparing" or "Running" => ShortcutStatus.Active, "Failed" => ShortcutStatus.Error, _ => ShortcutStatus.None
    };

    internal static string PhaseText(IReadOnlyDictionary<string, string> values) => DescribePhase(ShortcutText.Value(values, "phase"));

    internal static string DescribePhase(string phase) => phase switch
    {
        "Preparing" => "正在准备", "Running" => "游戏运行中", "Exited" => "游戏已退出", "Failed" => "启动失败", _ => "尚未启动"
    };

    internal static ShortcutGlyph LaunchGlyph(string phase) => phase switch
    {
        "Preparing" => ShortcutGlyph.Preparing, "Running" => ShortcutGlyph.Pulse,
        "Failed" => ShortcutGlyph.Failed, _ => ShortcutGlyph.Play
    };

    private static ComponentContent InstancesBar(ComponentPresentationContext context)
    {
        var icon = new InstanceIconView(32);
        return ComponentContent.FeatureBar(context, "打开实例管理", ShortcutGlyph.Instance,
            values => ShortcutText.Join(ShortcutText.Value(values, "name"), ShortcutText.Value(values, "version")),
            _ => context.Invoke("manage"),
            description: values => ShortcutText.Join(ShortcutText.Value(values, "name"), ShortcutText.Value(values, "version"),
                ShortcutText.Value(values, "count") is { Length: > 0 } total ? total + " 个实例" : null),
            state: values => ShortcutText.Value(values, "name").Length > 0 ? ShortcutStatus.Active : ShortcutStatus.None,
            stateWord: values => ShortcutText.Value(values, "count") is { Length: > 0 } count ? count + " 个实例" : "",
            leading: new ComponentContent(icon, () => icon.SetIcon(context.Get("icon-path"), context.Get("icon-key", "minecraft"))));
    }

    /// <summary>
    /// The launch bar is the primary-action strip: a phase marker, the instance name over one line of context
    /// (version and account, or the live phase), and the action word on the right. The whole strip starts the game.
    /// </summary>
    private static ComponentContent LaunchBar(ComponentPresentationContext context)
    {
        var glyphTile = new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(17),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
            BorderThickness = new Thickness(1) };
        var glyphHost = new ContentControl { HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center, HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
        glyphTile.Child = glyphHost;
        var name = new TextBlock { FontSize = 13, FontWeight = FontWeight.SemiBold, MaxLines = 1,
            TextTrimming = TextTrimming.CharacterEllipsis };
        var subline = new TextBlock { FontSize = 10, MaxLines = 1, TextTrimming = TextTrimming.CharacterEllipsis };
        var centre = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center,
            Children = { name, subline } };
        var capsuleWord = new TextBlock { FontSize = 10, FontWeight = FontWeight.SemiBold, MaxLines = 1,
            VerticalAlignment = VerticalAlignment.Center };
        var capsule = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 4, 10, 4), BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right,
            Child = capsuleWord };
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,10,*,10,Auto"),
            VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(glyphTile);
        Grid.SetColumn(centre, 2);  row.Children.Add(centre);
        Grid.SetColumn(capsule, 4); row.Children.Add(capsule);
        var help = "启动游戏";
        var theme = Palette.Root;
        var lastPhase = "";
        void Paint(string phase)
        {
            var m = theme.Materials;
            var active = phase is "Preparing" or "Running";
            var failed = phase == "Failed";
            ShortcutBackground.Set(glyphTile, active ? m.ActiveGlassRim : m.GlassFace);
            glyphTile.BorderBrush = active ? theme.AccentLine  : m.GlassRim;
            glyphHost.Foreground  = theme.Accent;
            name.Foreground    = theme.Text;
            subline.Foreground = theme.Muted;
            ShortcutBackground.Set(capsule, theme.Surface);
            capsule.BorderBrush = failed ? theme.Error : active ? theme.Accent : m.GlassRim;
            capsuleWord.Foreground = theme.Text;
        }
        row.ResourcesChanged += (_, _) =>
        {
            theme = WonderThemeResources.Find(row) ?? Palette.Root;
            Paint(lastPhase);
        };
        void Refresh()
        {
            var phase = context.Get("phase");
            if (phase != lastPhase)
            {
                lastPhase = phase;
                glyphHost.Content = ComponentGlyphs.Create(LaunchGlyph(phase), 17);
            }
            name.Text = context.Get("name", "尚未选择实例");
            subline.Text = phase switch
            {
                "Preparing" => context.Get("status", "正在准备…"),
                "Running"   => "游戏运行中",
                "Failed"    => context.Get("error", "启动失败"),
                _           => ShortcutText.Join(context.Get("version", "选择游戏目录"), context.Get("account-kind"))
            };
            capsuleWord.Text = phase switch
            {
                "Preparing" => "准备中", "Running" => "运行中",
                "Failed" => context.Get("can-launch") == "true" ? "重试" : "失败",
                _ => "启动"
            };
            help = ShortcutText.Join(name.Text, context.Get("status"));
            Paint(phase);
        }
        return ComponentContent.ActionCard(context, row, "启动游戏", _ => context.Invoke("launch"), Refresh,
            () => context.Get("can-launch") == "true", () => help, new Thickness(12, 0), dimWhenDisabled: false);
    }

    private static ComponentContent LaunchIcon(ComponentPresentationContext context, InstanceService service)
    {
        var confirmation = TimeSpan.FromSeconds(3);
        var timer = new DispatcherTimer();
        ShortcutGlyph CurrentGlyph(IReadOnlyDictionary<string, string> values)
        {
            var phase = ShortcutText.Value(values, "phase");
            if (!context.IsPreview && (phase is "Running" or "Exited") && service.LatestGameRun is { } run)
            {
                var elapsed = run.Running ? run.Duration : DateTimeOffset.UtcNow - run.StartedAt;
                if (elapsed >= TimeSpan.Zero && elapsed < confirmation)
                {
                    if (!timer.IsEnabled)
                    {
                        timer.Interval = confirmation - elapsed;
                        timer.Start();
                    }
                    return ShortcutGlyph.Check;
                }
            }
            timer.Stop();
            return phase == "Failed" ? ShortcutGlyph.Failed : ShortcutGlyph.Play;
        }

        var icon = ComponentShortcuts.DrawnIconShortcut(context, "启动游戏", CurrentGlyph, _ => context.Invoke("launch"),
            tip: values => ShortcutText.Join(ShortcutText.Value(values, "name"), ShortcutText.Value(values, "status")),
            enabled: values => ShortcutText.Value(values, "can-launch") == "true", dispose: timer.Stop);
        timer.Tick += (_, _) => { timer.Stop(); icon.Refresh(); };
        return icon;
    }

    private static ComponentContent PresentLaunch(ComponentPresentationContext context, bool accountAware)
    {
        // The chip is reserved for launch feedback; the play glyph identifies the idle action.
        var body = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,14,*,Auto"), VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false, ColumnSpacing = 0 };
        var glyphTile = new Border { Width = 44, Height = 44, CornerRadius = new CornerRadius(22),
            VerticalAlignment = VerticalAlignment.Stretch, HorizontalAlignment = HorizontalAlignment.Left,
            BorderThickness = new Thickness(1) };
        var glyphHost = new ContentControl { HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center, HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
        glyphTile.Child = glyphHost;
        var name = new TextBlock { FontSize = 19, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, MaxLines = 1 };
        var detail = new TextBlock { FontSize = 10.5, TextTrimming = TextTrimming.CharacterEllipsis, MaxLines = 2, Margin = new Thickness(0, 3, 0, 0) };
        var centre = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { name, detail } };
        var phaseWord = new TextBlock { FontSize = 10, FontWeight = FontWeight.SemiBold, MaxLines = 1, VerticalAlignment = VerticalAlignment.Center };
        var phaseChip = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 4, 10, 4), BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right, Child = phaseWord };
        Grid.SetColumn(centre, 2); Grid.SetColumn(phaseChip, 3);
        body.Children.Add(glyphTile); body.Children.Add(centre); body.Children.Add(phaseChip);
        var theme = Palette.Root;
        var lastPhase = "";
        void Paint(string phase)
        {
            var m = theme.Materials;
            var active = phase is "Preparing" or "Running";
            var failed = phase == "Failed";
            ShortcutBackground.Set(glyphTile, active ? m.ActiveGlassRim : m.GlassFace);
            glyphTile.BorderBrush = active ? theme.AccentLine  : m.GlassRim;
            glyphHost.Foreground  = theme.Accent;
            name.Foreground    = theme.Text;
            detail.Foreground  = theme.Muted;
            ShortcutBackground.Set(phaseChip, failed ? theme.Error : active ? theme.Accent : m.GlassFace);
            phaseChip.BorderBrush = failed || active ? null : m.GlassRim;
            phaseWord.Foreground  = failed || active ? theme.OnAccent : theme.Accent;
        }
        body.ResourcesChanged += (_, _) => { theme = WonderThemeResources.Find(body) ?? Palette.Root; Paint(lastPhase); };
        void Refresh()
        {
            var phase = context.Get("phase");
            if (phase != lastPhase)
            {
                lastPhase = phase;
                glyphHost.Content = ComponentGlyphs.Create(LaunchGlyph(phase), 22);
            }
            name.Text = context.Get("name", "尚未选择实例");
            detail.Text = context.Get("version", "请先在实例管理中选择实例") + "\n" +
                context.Get("account-kind", "离线模式") + " · " + context.Get("username", "Player");
            phaseWord.Text = phase switch
            {
                "Preparing" => "准备中", "Running" => "运行中", "Failed" => "失败", _ => ""
            };
            phaseChip.IsVisible = phaseWord.Text.Length > 0;
            Paint(phase);
        }
        return ComponentContent.ActionCard(context, body, accountAware ? "启动所选账户游戏" : "离线启动游戏",
            _ => context.Invoke("launch"), Refresh, () => context.Get("can-launch") == "true", () => name.Text + "\n" + detail.Text,
            new Thickness(14, 12));
    }

    private static ComponentContent PresentLog(ComponentPresentationContext context, Action<Window?> openStatus)
    {
        const double normalHeaderHeight = 32;
        var layout = new Grid { RowDefinitions = new RowDefinitions("32,Auto,*,Auto") };
        var phasePill = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(8, 2, 9, 2),
            BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Center, IsVisible = false,
            Child = new TextBlock { FontSize = 9.5, LineHeight = 12, MaxLines = 1 } };
        var phasePillWord = (TextBlock)phasePill.Child;
        layout.Children.Add(ComponentShortcuts.PanelHeader("启动日志", phasePill));
        var status = new StatusTextBlock
        {
            FontSize = 11, LineHeight = 14, TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(12, 4, 12, 4), MaxLines = 2
        };
        AutomationProperties.SetName(status, "当前启动状态"); Grid.SetRow(status, 1); layout.Children.Add(status);
        var logs = new TextBox
        {
            IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, FontSize = 11,
            Margin = new Thickness(12, 0, 12, 6), Padding = new Thickness(8, 3),
            PlaceholderText = "启动后在这里查看日志…"
        };
        AutomationProperties.SetName(logs, "最近启动日志");
        ScrollViewer.SetHorizontalScrollBarVisibility(logs, ScrollBarVisibility.Disabled);
        ScrollViewer.SetVerticalScrollBarVisibility(logs, ScrollBarVisibility.Auto);
        Grid.SetRow(logs, 2); layout.Children.Add(logs);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8,
            Margin = new Thickness(12, 0, 12, 6) };
        var cancel = new Button { Content = "取消准备", MinHeight = 28, FontSize = 11, Padding = new Thickness(10, 4) };
        AutomationProperties.SetName(cancel, "取消启动准备"); cancel.Click += (_, _) => context.Invoke("cancel"); actions.Children.Add(cancel);
        var expand = new Button { Content = "查看启动状态", MinHeight = 28, FontSize = 11, Padding = new Thickness(10, 4), IsEnabled = !context.IsPreview };
        AutomationProperties.SetName(expand, "查看启动状态");
        expand.Click += (_, _) => { if (!context.IsPreview) openStatus(TopLevel.GetTopLevel(layout) as Window); }; actions.Children.Add(expand);
        Grid.SetRow(actions, 3); layout.Children.Add(actions);
        var theme = Palette.Root;
        void PaintPill(string phase, bool failed)
        {
            var m = theme.Materials;
            var active = phase is "Preparing" or "Running";
            ShortcutBackground.Set(phasePill, failed ? theme.Error : active ? m.ActiveGlassRim : m.GlassFace);
            phasePill.BorderBrush = failed ? theme.Error : active ? theme.AccentLine : m.GlassRim;
            phasePillWord.Foreground = failed ? theme.OnAccent : theme.Accent;
        }
        layout.ResourcesChanged += (_, _) => { theme = WonderThemeResources.Find(layout) ?? Palette.Root; var shown = context.Get("phase"); PaintPill(shown, shown == "Failed"); };
        void Refresh()
        {
            var phase = context.Get("phase");
            var error = context.Get("error");
            status.Text = context.Get("status", "尚未启动游戏") + (error.Length > 0 ? "\n" + error : "");
            status.IsError = error.Length > 0; ToolTip.SetTip(status, status.Text);
            var word = phase switch { "Preparing" => "准备中", "Running" => "运行中", "Exited" => "已退出", "Failed" => "失败", _ => "" };
            phasePill.IsVisible = word.Length > 0;
            phasePillWord.Text = word;
            PaintPill(phase, phase == "Failed");
            var text = context.Get("logs");
            if (logs.Text != text) { logs.Text = text; logs.CaretIndex = text.Length; }
            cancel.IsVisible = phase == "Preparing";
            cancel.IsEnabled = !context.IsPreview && cancel.IsVisible;
        }
        Refresh();
        return ComponentContent.Card(layout, Refresh, point => point.Y < normalHeaderHeight, focusTarget: expand);
    }

    private static ComponentContent PresentInstances(ComponentPresentationContext context, InstanceService service)
    {
        var layout = new Grid { RowDefinitions = new RowDefinitions("32,*,Auto") };
        var count = new TextBlock { FontSize = 10 };
        layout.Children.Add(ComponentShortcuts.PanelHeader(context.Definition.Title, count));
        var choices = new ComboBox
        {
            HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0), MinHeight = 34,
            ItemTemplate = new FuncDataTemplate<GameInstance>((item, _) => InstanceChoice(item))
        };
        AutomationProperties.SetName(choices, "切换当前目录实例");
        var refreshing = false;
        GameInstance[] current = [];
        choices.SelectionChanged += (_, _) =>
        {
            if (!refreshing && choices.SelectedItem is GameInstance item) context.Invoke("select", item.Id);
        };
        Grid.SetRow(choices, 1); layout.Children.Add(choices);
        var primary = new Button
        {
            Content = "管理实例", Margin = new Thickness(12, 0, 12, 7), MinWidth = 160, MinHeight = 28, FontSize = 11, Padding = new Thickness(10, 4),
            HorizontalAlignment = HorizontalAlignment.Center, HorizontalContentAlignment = HorizontalAlignment.Center, IsEnabled = !context.IsPreview
        };
        AutomationProperties.SetName(primary, "打开实例管理");
        primary.Click += (_, _) => context.Invoke("manage");
        Grid.SetRow(primary, 2); layout.Children.Add(primary);
        void Refresh()
        {
            var catalog = service.Catalog;
            var directory = service.SelectedGameDirectory;
            var available = catalog.Instances.Where(item => WonderPath.Comparer.Equals(item.GameDirectoryGroup, directory)).ToArray();
            count.Text = directory is null ? "" : $"{available.Length} 个实例";
            ToolTip.SetTip(count, directory);
            choices.PlaceholderText = directory is null ? "尚未选择游戏目录" : available.Length == 0 ? "此目录没有实例" : "选择此目录中的实例";
            refreshing = true;
            try
            {
                if (!current.Select(ChoiceKey).SequenceEqual(available.Select(ChoiceKey)))
                {
                    current = available;
                    choices.ItemsSource = current;
                }
                choices.SelectedIndex = Array.FindIndex(current, item => item.Id == catalog.SelectedInstanceId);
                ToolTip.SetTip(choices, choices.SelectedItem is GameInstance item ? item.Name + " · " + item.VersionLabel : choices.PlaceholderText);
                choices.IsEnabled = !context.IsPreview && !service.IsBusy && !service.IsReadBlocked && current.Length > 0;
            }
            finally { refreshing = false; }
        }
        Refresh(); return ComponentContent.Card(layout, Refresh, point => point.Y < 32);
    }

    internal static (string Id, string Name, string Version, string Root, string? Icon) ChoiceKey(GameInstance item) =>
        (item.Id, item.Name, item.VersionLabel, item.RootDirectory, item.PresetIconPath);

    internal static Control InstanceChoice(GameInstance? item)
    {
        if (item is null) return new TextBlock();
        var icon = new InstanceIconView(23);
        icon.SetIcon(InstanceIcons.FindPreset(item), InstanceIcon.DefaultKey(item));
        icon.VerticalAlignment = VerticalAlignment.Center;
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("23,8,*") };
        row.Children.Add(icon);
        var caption = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new HoverScrollTextBlock { Text = item.Name, FontSize = 12, LineHeight = 16 },
                new HoverScrollTextBlock { Text = item.VersionLabel, FontSize = 11, LineHeight = 14, Foreground = Palette.Muted }
            }
        };
        Grid.SetColumn(caption, 2); row.Children.Add(caption);
        return row;
    }
    private static TextBlock Label() => new() { FontSize = 11, Foreground = Palette.Muted, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis };

    private sealed class Runtime(InstanceService service, Action openManager, AccountService? accounts, bool includeLogs = false) : IComponentRuntime
    {
        private bool _subscribed;
        private int _pending;
        public event EventHandler? Changed;
        public IReadOnlyDictionary<string, string> Values
        {
            get
            {
                var catalog = service.Catalog; var selected = catalog.Instances.FirstOrDefault(x => x.Id == catalog.SelectedInstanceId);
                return new Dictionary<string, string>
                {
                    ["name"] = selected?.Name ?? "尚未选择实例", ["version"] = selected?.VersionLabel ?? "选择已有游戏目录", ["count"] = catalog.Instances.Count.ToString(),
                    ["icon-path"] = selected is null ? "" : InstanceIcons.FindPreset(selected) ?? "",
                    ["icon-key"] = selected is null ? "minecraft" : InstanceIcon.DefaultKey(selected),
                    ["username"] = accounts is null ? catalog.OfflineUsername : accounts.SelectedAccount?.Username ?? "请先添加账户",
                    ["account-kind"] = accounts is null ? "离线模式" : accounts.SelectedAccount is { } account ? AccountService.KindLabel(account.Kind) : "未选择账户",
                    ["status"] = service.StatusMessage, ["error"] = service.Error ?? "",
                    ["logs"] = includeLogs ? string.Join(Environment.NewLine, service.LogLines) : "",
                    ["phase"] = service.LaunchPhase.ToString(), ["can-launch"] = (!service.IsBusy && selected is not null && (accounts is null || !accounts.IsBusy && !accounts.IsReadBlocked && accounts.SelectedAccount is not null)).ToString().ToLowerInvariant()
                };
            }
        }
        private void OnChanged(object? sender, EventArgs args)
        {
            if (Dispatcher.UIThread.CheckAccess()) Changed?.Invoke(this, EventArgs.Empty);
            else if (Interlocked.Exchange(ref _pending, 1) == 0) Dispatcher.UIThread.Post(() =>
            {
                Interlocked.Exchange(ref _pending, 0);
                if (_subscribed) Changed?.Invoke(this, EventArgs.Empty);
            });
        }
        public void Resume() { if (!_subscribed) { service.Changed += OnChanged; if (accounts is not null) accounts.Changed += OnChanged; _subscribed = true; OnChanged(this, EventArgs.Empty); } }
        public void Suspend() { if (_subscribed) { service.Changed -= OnChanged; if (accounts is not null) accounts.Changed -= OnChanged; _subscribed = false; } }
        public void Invoke(string actionId, string? value)
        {
            if (actionId == "manage") openManager();
            else if (actionId == "select-directory" && value is not null) service.SelectGameDirectory(value);
            else if (actionId == "rescan-directory" && !service.IsBusy && !service.IsReadBlocked && service.SelectedGameDirectory is { } directory)
                UiOperation.Start(() => service.ReadGameDirectoryAsync(directory));
            else if (actionId == "select" && value is not null) UiOperation.Start(() => service.SelectAsync(value));
            else if (actionId == "launch") UiOperation.Start(() => service.LaunchSelectedAsync());
            else if (actionId == "cancel") service.CancelPreparation();
        }
        public void Dispose() { Suspend(); Changed = null; }
    }
}
