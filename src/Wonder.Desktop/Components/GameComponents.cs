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
using Wonder.UI;
using Wonder.Workspace;
using static Wonder.Core.LauncherText;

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
        var choices = new InstanceChoices(service);
        registry.Register(new(ComponentIds.Instances, Tr("实例管理"), Tr("切换当前游戏目录内的实例，管理目录与启动设置。"), cardSize.Width, cardSize.Height),
            _ => new Runtime(service, openManager, accounts), context => PresentInstances(context, service, choices), new("manage"));
        registry.Register(new(ComponentIds.Launch, Tr("启动游戏"), Tr("点击整个组件启动当前选中的实例；长按可移动，启动详情见启动日志组件。"), cardSize.Width, cardSize.Height),
            _ => new Runtime(service, openManager, accounts), context => PresentLaunch(context, accounts is not null), new("manage", Title: Tr("游戏实例")));
        registry.Register(new(ComponentIds.LaunchLog, Tr("启动日志"), Tr("查看实时启动状态和最近 200 行日志，取消启动准备或打开完整状态窗口。"), cardSize.Width, cardSize.Height),
            _ => new Runtime(service, openManager, accounts, includeLogs: true), context => PresentLog(context, OpenStatus, service), new(OpenPage: OpenStatus));
        registry.RegisterVariant(ComponentIds.LaunchLog, ComponentVariant.Bar, new Size(300, ShortcutMetrics.Bar.Height), context =>
            ComponentContent.FeatureBar(context, Tr("查看启动状态"), ShortcutGlyph.Log, values => values.GetValueOrDefault("phase") switch
            {
                "Preparing" => values.GetValueOrDefault("status") ?? Tr("正在准备启动"), "Running" => Tr("游戏运行中"), "Exited" => Tr("游戏已退出"),
                "Failed" => Tr("启动失败"), _ => Tr("尚未启动游戏")
            }, button => OpenStatus(TopLevel.GetTopLevel(button) as Window),
                description: values => string.Join("\n", new[] { values.GetValueOrDefault("status"), values.GetValueOrDefault("error") }
                    .Where(line => !string.IsNullOrWhiteSpace(line))),
                state: values => values.GetValueOrDefault("phase") switch
                {
                    "Preparing" or "Running" => ShortcutStatus.Active, "Failed" => ShortcutStatus.Error, _ => ShortcutStatus.None
                },
                stateWord: values => values.GetValueOrDefault("phase") switch
                {
                    "Preparing" => Tr("准备中"), "Running" => Tr("运行中"), "Failed" => Tr("失败"), _ => ""
                }));
        registry.RegisterVariant(ComponentIds.Launch, ComponentVariant.Bar, ShortcutMetrics.Bar, LaunchBar);
        registry.RegisterVariant(ComponentIds.Launch, ComponentVariant.Icon, ShortcutMetrics.Icon, context => LaunchIcon(context, service),
            shape: ShortcutMetrics.CircleShape);
        registry.RegisterVariant(ComponentIds.LaunchLog, ComponentVariant.Panel, ShortcutMetrics.Panel, context => LaunchLogPanel.Present(context, OpenStatus));
        registry.RegisterVariant(ComponentIds.Launch, ComponentVariant.Panel, ShortcutMetrics.Panel, LaunchPanel.Present);
        registry.RegisterVariant(ComponentIds.Instances, ComponentVariant.Icon, ShortcutMetrics.Icon, context =>
            ComponentShortcuts.DrawnIconShortcut(context, Tr("打开实例管理"), _ => ShortcutGlyph.Instance, _ => context.Invoke("manage"),
                tip: values => ShortcutText.Join(ShortcutText.Value(values, "name"), ShortcutText.Value(values, "version")) is { Length: > 0 } text
                    ? text : Tr("尚未选择实例 · 点击打开实例管理")),
            shape: ShortcutMetrics.UtilityShape);
        registry.RegisterVariant(ComponentIds.LaunchLog, ComponentVariant.Icon, ShortcutMetrics.Icon, context =>
            ComponentShortcuts.DrawnIconShortcut(context, Tr("查看启动状态"), _ => ShortcutGlyph.Log, button => OpenStatus(TopLevel.GetTopLevel(button) as Window),
                PhaseStatus, values => ShortcutText.Join(PhaseText(values), ShortcutText.Value(values, "status"), ShortcutText.Value(values, "error"))),
            shape: ShortcutMetrics.UtilityShape);
        registry.RegisterVariant(ComponentIds.Launch, ComponentVariant.Compact, CompactEntry.Size, context =>
            CompactEntry.Create(context, Tr("打开游戏实例"), values => ShortcutText.Value(values, "name") is { Length: > 0 } name ? name : Tr("游戏实例"),
                values => LaunchGlyph(ShortcutText.Value(values, "phase")), _ => context.Invoke("manage"), PhaseStatus,
                values => ShortcutText.Join(ShortcutText.Value(values, "name"), ShortcutText.Value(values, "version"), PhaseText(values))));
        registry.RegisterVariant(ComponentIds.LaunchLog, ComponentVariant.Compact, CompactEntry.Size, context =>
            CompactEntry.Create(context, Tr("查看启动状态"), PhaseText, _ => ShortcutGlyph.Log, button => OpenStatus(TopLevel.GetTopLevel(button) as Window),
                PhaseStatus, values => ShortcutText.Join(ShortcutText.Value(values, "status"), ShortcutText.Value(values, "error"))));
        registry.RegisterVariant(ComponentIds.Instances, ComponentVariant.Compact, CompactEntry.Size, context =>
            CompactEntry.Create(context, Tr("打开实例管理"), values => ShortcutText.Value(values, "name") is { Length: > 0 } name ? name : Tr("实例管理"),
                _ => ShortcutGlyph.Instance, _ => context.Invoke("manage"),
                tip: values => ShortcutText.Join(ShortcutText.Value(values, "name"), ShortcutText.Value(values, "version"))));
        registry.RegisterVariant(ComponentIds.Instances, ComponentVariant.Bar, instanceBarSize, InstancesBar);
        registry.RegisterVariant(ComponentIds.Instances, ComponentVariant.Panel, ShortcutMetrics.Panel, context =>
        {
            var panel = new InstanceCornerPanel(context, service, choices, new Size(cardSize.Width, instanceBarSize.Height), browseResources);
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
        "Preparing" => Tr("正在准备"), "Running" => Tr("游戏运行中"), "Exited" => Tr("游戏已退出"), "Failed" => Tr("启动失败"), _ => Tr("尚未启动")
    };

    internal static ShortcutGlyph LaunchGlyph(string phase) => phase switch
    {
        "Preparing" => ShortcutGlyph.Preparing, "Running" => ShortcutGlyph.Pulse,
        "Failed" => ShortcutGlyph.Failed, _ => ShortcutGlyph.Play
    };

    private static ComponentContent InstancesBar(ComponentPresentationContext context)
    {
        var icon = new InstanceIconView(32);
        return ComponentContent.FeatureBar(context, Tr("打开实例管理"), ShortcutGlyph.Instance,
            values => ShortcutText.Join(ShortcutText.Value(values, "name"), ShortcutText.Value(values, "version")),
            _ => context.Invoke("manage"),
            description: values => ShortcutText.Join(ShortcutText.Value(values, "name"), ShortcutText.Value(values, "version"),
                ShortcutText.Value(values, "count") is { Length: > 0 } total ? total + Tr(" 个实例") : null),
            state: values => ShortcutText.Value(values, "name").Length > 0 ? ShortcutStatus.Active : ShortcutStatus.None,
            stateWord: values => ShortcutText.Value(values, "count") is { Length: > 0 } count ? count + Tr(" 个实例") : "",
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
        var help = Tr("启动游戏");
        var theme = Palette.Root;
        var lastPhase = "";
        void Paint(string phase)
        {
            var m = theme.Materials;
            var active = phase is "Preparing" or "Running";
            var failed = phase == "Failed";
            ShortcutBackground.Set(glyphTile, active ? m.ActiveGlassRim : m.GlassFace);
            glyphTile.BorderBrush = active ? theme.AccentLine  : m.GlassRim;
            glyphHost.Foreground = theme.AccentInk;
            name.Foreground    = theme.Text;
            subline.Foreground = theme.Muted;
            capsule.Background = theme.Surface;
            capsule.BorderBrush = failed ? theme.Error : active ? theme.Focus : m.GlassRim;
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
            name.Text = context.Get("name", Tr("尚未选择实例"));
            subline.Text = phase switch
            {
                "Preparing" => context.Get("status", Tr("正在准备…")),
                "Running"   => Tr("游戏运行中"),
                "Failed"    => context.Get("error", Tr("启动失败")),
                _           => ShortcutText.Join(context.Get("version", Tr("选择游戏目录")), context.Get("account-kind"))
            };
            capsuleWord.Text = phase switch
            {
                "Preparing" => Tr("准备中"), "Running" => Tr("运行中"),
                "Failed" => context.Get("can-launch") == "true" ? Tr("重试") : Tr("失败"),
                _ => Tr("启动")
            };
            help = ShortcutText.Join(name.Text, context.Get("status"));
            Paint(phase);
        }
        return ComponentContent.ActionCard(context, row, Tr("启动游戏"), _ => context.Invoke("launch"), Refresh,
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

        var icon = ComponentShortcuts.DrawnIconShortcut(context, Tr("启动游戏"), CurrentGlyph, _ => context.Invoke("launch"),
            tip: values => ShortcutText.Join(ShortcutText.Value(values, "name"), ShortcutText.Value(values, "status")),
            enabled: values => ShortcutText.Value(values, "can-launch") == "true", dispose: timer.Stop);
        timer.Tick += (_, _) => { timer.Stop(); icon.Refresh(); };
        return icon;
    }

    private static ComponentContent PresentLaunch(ComponentPresentationContext context, bool accountAware)
    {
        // The chip is reserved for launch feedback; the play glyph identifies the idle action.
        var body = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), RowDefinitions = new RowDefinitions("Auto,Auto"),
            VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false, ColumnSpacing = 14, RowSpacing = 4 };
        var glyphTile = new Border { Width = 44, Height = 44, CornerRadius = new CornerRadius(22),
            VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left,
            BorderThickness = new Thickness(1) };
        var glyphHost = new ContentControl { HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center, HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
        glyphTile.Child = glyphHost;
        var name = new TextBlock { FontSize = 17, LineHeight = 20, FontWeight = FontWeight.SemiBold,
            TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, MaxLines = 2 };
        var detail = new TextBlock { FontSize = WonderDesignTokens.BodySize, LineHeight = 16, TextWrapping = TextWrapping.Wrap,
            TextTrimming = TextTrimming.CharacterEllipsis, MaxLines = 3, Margin = new Thickness(0, 2, 0, 0) };
        var centre = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { name, detail } };
        var phaseWord = new TextBlock { FontSize = 11, LineHeight = 14, FontWeight = FontWeight.SemiBold, MaxLines = 1, VerticalAlignment = VerticalAlignment.Center };
        var phaseChip = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 3, 10, 3), BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, Child = phaseWord };
        Grid.SetColumn(centre, 1); Grid.SetColumn(phaseChip, 1); Grid.SetRow(phaseChip, 1);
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
            glyphHost.Foreground = theme.AccentInk;
            name.Foreground    = theme.Text;
            detail.Foreground  = theme.Muted;
            PaintPhase(phaseChip, phaseWord, theme, active, failed);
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
            name.Text = context.Get("name", Tr("尚未选择实例"));
            detail.Text = context.Get("version", Tr("请先在实例管理中选择实例")) + "\n" +
                context.Get("account-kind", Tr("离线模式")) + " · " + context.Get("username", "Player");
            phaseWord.Text = phase switch
            {
                "Preparing" => Tr("准备中"), "Running" => Tr("运行中"), "Failed" => Tr("失败"), _ => ""
            };
            phaseChip.IsVisible = phaseWord.Text.Length > 0;
            Paint(phase);
        }
        return ComponentContent.ActionCard(context, body, accountAware ? Tr("启动所选账户游戏") : Tr("离线启动游戏"),
            _ => context.Invoke("launch"), Refresh, () => context.Get("can-launch") == "true", () => name.Text + "\n" + detail.Text,
            new Thickness(14, 12));
    }

    private static ComponentContent PresentLog(ComponentPresentationContext context, Action<Window?> openStatus, InstanceService service)
    {
        const double normalHeaderHeight = 32;
        var layout = new Grid { RowDefinitions = new RowDefinitions("32,Auto,*,Auto") };
        var phasePill = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(8, 2, 9, 2),
            BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Center, IsVisible = false,
            Child = new TextBlock { FontSize = 9.5, LineHeight = 12, MaxLines = 1 } };
        var phasePillWord = (TextBlock)phasePill.Child;
        layout.Children.Add(ComponentShortcuts.PanelHeader(Tr("启动日志"), phasePill));
        var status = new StatusTextBlock
        {
            FontSize = 11, LineHeight = 14, TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(12, 4, 12, 4), MaxLines = 2
        };
        AutomationProperties.SetName(status, Tr("当前启动状态")); Grid.SetRow(status, 1); layout.Children.Add(status);
        var logs = new TextBox
        {
            IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, FontSize = 11,
            Margin = new Thickness(12, 0, 12, 6), Padding = new Thickness(8, 3),
            PlaceholderText = Tr("启动后在这里查看日志…")
        };
        AutomationProperties.SetName(logs, Tr("最近启动日志"));
        ScrollViewer.SetHorizontalScrollBarVisibility(logs, ScrollBarVisibility.Disabled);
        ScrollViewer.SetVerticalScrollBarVisibility(logs, ScrollBarVisibility.Auto);
        Grid.SetRow(logs, 2); layout.Children.Add(logs);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8,
            Margin = new Thickness(12, 0, 12, 6) };
        var cancel = new Button { Content = Tr("取消准备"), MinHeight = 28, FontSize = 11, Padding = new Thickness(10, 4) };
        AutomationProperties.SetName(cancel, Tr("取消启动准备")); cancel.Click += (_, _) => context.Invoke("cancel"); actions.Children.Add(cancel);
        var expand = new Button { Content = Tr("查看启动状态"), MinHeight = 28, FontSize = 11, Padding = new Thickness(10, 4), IsEnabled = !context.IsPreview };
        AutomationProperties.SetName(expand, Tr("查看启动状态"));
        expand.Click += (_, _) => { if (!context.IsPreview) openStatus(TopLevel.GetTopLevel(layout) as Window); }; actions.Children.Add(expand);
        Grid.SetRow(actions, 3); layout.Children.Add(actions);
        var theme = Palette.Root;
        void PaintPill(string phase, bool failed)
        {
            PaintPhase(phasePill, phasePillWord, theme, phase is "Preparing" or "Running", failed);
        }
        layout.ResourcesChanged += (_, _) => { theme = WonderThemeResources.Find(layout) ?? Palette.Root; var shown = context.Get("phase"); PaintPill(shown, shown == "Failed"); };
        void Refresh()
        {
            var phase = context.Get("phase");
            var error = context.Get("error");
            status.Text = context.Get("status", Tr("尚未启动游戏")) + (error.Length > 0 ? "\n" + error : "");
            status.IsError = error.Length > 0; ToolTip.SetTip(status, status.Text);
            var word = phase switch { "Preparing" => Tr("准备中"), "Running" => Tr("运行中"), "Exited" => Tr("已退出"), "Failed" => Tr("失败"), _ => "" };
            phasePill.IsVisible = word.Length > 0;
            phasePillWord.Text = word;
            PaintPill(phase, phase == "Failed");
            var text = context.IsPreview ? context.Get("logs") : service.LogText;
            if (logs.Text != text) { logs.Text = text; logs.CaretIndex = text.Length; }
            cancel.IsVisible = phase == "Preparing";
            cancel.IsEnabled = !context.IsPreview && cancel.IsVisible;
        }
        Refresh();
        return ComponentContent.Card(layout, Refresh, point => point.Y < normalHeaderHeight, focusTarget: expand);
    }

    private static ComponentContent PresentInstances(ComponentPresentationContext context, InstanceService service, InstanceChoices projection)
    {
        var layout = new Grid { RowDefinitions = new RowDefinitions("32,*,Auto") };
        var count = new TextBlock { FontSize = 10 };
        layout.Children.Add(ComponentShortcuts.PanelHeader(context.Definition.Title, count));
        var choices = new ComboBox
        {
            HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0), MinHeight = 34,
            ItemTemplate = new FuncDataTemplate<GameInstance>((item, _) => InstanceChoice(item))
        };
        AutomationProperties.SetName(choices, Tr("切换当前目录实例"));
        var refreshing = false;
        GameInstance[] current = [];
        choices.SelectionChanged += (_, _) =>
        {
            if (!refreshing && choices.SelectedItem is GameInstance item) context.Invoke("select", item.Id);
        };
        Grid.SetRow(choices, 1); layout.Children.Add(choices);
        var primary = new Button
        {
            Content = Tr("管理实例"), Margin = new Thickness(12, 0, 12, 7), MinWidth = 160, MinHeight = 28, FontSize = 11, Padding = new Thickness(10, 4),
            HorizontalAlignment = HorizontalAlignment.Center, HorizontalContentAlignment = HorizontalAlignment.Center, IsEnabled = !context.IsPreview
        };
        AutomationProperties.SetName(primary, Tr("打开实例管理"));
        primary.Click += (_, _) => context.Invoke("manage");
        Grid.SetRow(primary, 2); layout.Children.Add(primary);
        void Refresh()
        {
            var (available, directory, selected) = projection.Read();
            count.Text = directory is null ? "" : TrFormat($"{available.Length} 个实例");
            ToolTip.SetTip(count, directory);
            choices.PlaceholderText = directory is null ? Tr("尚未选择游戏目录") : available.Length == 0 ? Tr("此目录没有实例") : Tr("选择此目录中的实例");
            refreshing = true;
            try
            {
                if (!ReferenceEquals(current, available) && !current.Select(ChoiceKey).SequenceEqual(available.Select(ChoiceKey)))
                {
                    current = available;
                    choices.ItemsSource = current;
                }
                choices.SelectedIndex = Array.FindIndex(current, item => item.Id == selected);
                ToolTip.SetTip(choices, choices.SelectedItem is GameInstance item ? item.Name + " · " + item.VersionLabel : choices.PlaceholderText);
                choices.IsEnabled = !context.IsPreview && !service.IsBusy && !service.IsReadBlocked && current.Length > 0;
            }
            finally { refreshing = false; }
        }
        Refresh(); return ComponentContent.Card(layout, Refresh, point => point.Y < 32);
    }

    internal static (string Id, string Name, string Version, string Root, string? Icon) ChoiceKey(GameInstance item) =>
        (item.Id, item.Name, item.VersionLabel, item.RootDirectory, item.PresetIconPath);

    // Status words are functional content. Their foreground and opaque backing must stay a readable pair
    // even at zero shortcut background opacity or on a photograph.
    private static void PaintPhase(Border chip, TextBlock word, WonderThemeResources theme, bool active, bool failed)
    {
        chip.Background = failed ? theme.Error : active ? theme.Accent : theme.Surface;
        chip.BorderBrush = failed || active ? null : theme.Materials.GlassRim;
        word.Foreground = failed ? theme.OnError : active ? theme.OnAccent : theme.AccentInk;
    }

    internal static Control InstanceChoice(GameInstance? item)
    {
        if (item is null) return new TextBlock();
        var icon = new InstanceIconView(23);
        icon.SetIcon(InstanceIcons.FindPreset(item), InstanceIcon.DefaultKey(item));
        icon.VerticalAlignment = VerticalAlignment.Center;
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("23,8,*") };
        row.Children.Add(icon);
        var version = new HoverScrollTextBlock { Text = item.VersionLabel, FontSize = 11, LineHeight = 14 };
        version.Bind(TextBlock.ForegroundProperty, version.GetResourceObservable(WonderThemeResources.MutedKey));
        var caption = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new HoverScrollTextBlock { Text = item.Name, FontSize = 12, LineHeight = 16 },
                version
            }
        };
        Grid.SetColumn(caption, 2); row.Children.Add(caption);
        var description = ShortcutText.Join(item.Name, item.VersionLabel);
        ToolTip.SetTip(row, description);
        AutomationProperties.SetName(row, description);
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
                if (includeLogs)
                    return new Dictionary<string, string>
                    {
                        ["phase"] = service.LaunchPhase.ToString(), ["status"] = service.StatusMessage,
                        ["error"] = service.Error ?? "", ["logs"] = service.RecentLogText(LaunchLogPanel.TailLines)
                    };
                var selected = service.SelectedInstance;
                return new Dictionary<string, string>
                {
                    ["name"] = selected?.Name ?? Tr("尚未选择实例"), ["version"] = selected?.VersionLabel ?? Tr("选择已有游戏目录"), ["count"] = (service.AvailableInstanceCount ?? 0).ToString(),
                    ["icon-path"] = selected is null ? "" : InstanceIcons.FindPreset(selected) ?? "",
                    ["icon-key"] = selected is null ? "minecraft" : InstanceIcon.DefaultKey(selected),
                    ["username"] = accounts is null ? service.OfflineUsername : accounts.SelectedAccount?.Username ?? Tr("请先添加账户"),
                    ["account-kind"] = accounts is null ? Tr("离线模式") : accounts.SelectedAccount is { } account ? AccountService.KindLabel(account.Kind) : Tr("未选择账户"),
                    ["status"] = service.StatusMessage, ["error"] = service.Error ?? "",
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
        public void Resume()
        {
            if (_subscribed) return;
            _subscribed = true;
            service.Changed += OnChanged;
            if (includeLogs) service.LogChanged += OnChanged;
            else if (accounts is not null) accounts.Changed += OnChanged;
        }

        public void Suspend()
        {
            if (!_subscribed) return;
            _subscribed = false;
            service.Changed -= OnChanged;
            if (includeLogs) service.LogChanged -= OnChanged;
            else if (accounts is not null) accounts.Changed -= OnChanged;
        }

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
