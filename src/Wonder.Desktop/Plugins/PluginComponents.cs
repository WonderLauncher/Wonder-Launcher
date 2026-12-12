// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Wonder.Extensibility;
using Wonder.Extensibility.Contracts;
using Wonder.UI;
using Wonder.Workspace;
using static Wonder.Core.LauncherText;

namespace Wonder.Desktop.Components;

internal static class PluginComponents
{
    public static void Register(ComponentRegistry registry, PluginManager manager, Action openManager)
    {
        registry.Register(new(ComponentIds.Plugins, Tr("插件"), Tr("管理本地插件、修改配置，并从在线仓库下载安装。"), ShortcutMetrics.Card.Width, ShortcutMetrics.Card.Height),
            _ => new Runtime(manager, openManager), Present, new("open"));
        registry.RegisterVariant(ComponentIds.Plugins, ComponentVariant.Bar, ShortcutMetrics.Bar, PresentBar);
        // Icon: utility shape, error badge matches the Bar's error state.
        registry.RegisterVariant(ComponentIds.Plugins, ComponentVariant.Icon, ShortcutMetrics.Icon,
            context => ComponentShortcuts.DrawnIconShortcut(context, Tr("打开插件管理"),
                _ => ShortcutGlyph.Plugin, _ => context.Invoke("open"),
                values => HasError(values) ? ShortcutStatus.Error : ShortcutStatus.None,
                Help),
            shape: ShortcutMetrics.UtilityShape);
        registry.RegisterVariant(ComponentIds.Plugins, ComponentVariant.Compact, CompactEntry.Size, context =>
            CompactEntry.Create(context, Tr("打开插件管理"),
                values => HasError(values) ? Tr("插件出错") : EnabledCount(values) > 0 ? TrFormat($"插件 · {EnabledCount(values)}") : Tr("插件"),
                _ => ShortcutGlyph.Plugin, _ => context.Invoke("open"),
                values => HasError(values) ? ShortcutStatus.Error : ShortcutStatus.None, Help));
    }

    private static ComponentContent PresentBar(ComponentPresentationContext context) =>
        ComponentContent.FeatureBar(context, Tr("打开插件管理"), ShortcutGlyph.Plugin,
            // When the status pill is present, leave the rest of the bar for the installed count.
            values => HasError(values) ? Tr("插件管理出错 · 点击查看") :
                EnabledCount(values) > 0 ? ShortcutText.Value(values, "total") : Summary(values),
            _ => context.Invoke("open"),
            description: Help,
            state: values => HasError(values) ? ShortcutStatus.Error : EnabledCount(values) > 0 ? ShortcutStatus.Active : ShortcutStatus.None,
            stateWord: values => HasError(values) ? Tr("错误") : EnabledCount(values) > 0 ? ShortcutText.Value(values, "enabled") : "");

    private static bool HasError(IReadOnlyDictionary<string, string> values) => !string.IsNullOrWhiteSpace(ShortcutText.Value(values, "error"));

    private static int EnabledCount(IReadOnlyDictionary<string, string> values) =>
        int.TryParse(values.GetValueOrDefault("enabled-count"), out var count) ? count : 0;

    private static string Summary(IReadOnlyDictionary<string, string> values) =>
        values.GetValueOrDefault("count") is { Length: > 0 } count ? count : Tr("0 个本地插件 · 0 个已启用");

    private static string Help(IReadOnlyDictionary<string, string> values) =>
        HasError(values) ? ShortcutText.Value(values, "error") : Summary(values);

    /// <summary>
    /// Plugin card: a 34-DIP glass glyph tile beside an eyebrow and the installed total, a hairline, then the
    /// enabled count and the status line. A failure gets its own Error pill instead of mixing into the status text.
    /// </summary>
    private static ComponentContent Present(ComponentPresentationContext context)
    {
        var tile = new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center };
        var glyph = new ContentControl { Content = ComponentGlyphs.Create(ShortcutGlyph.Plugin, 18), IsHitTestVisible = false,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center };
        tile.Child = glyph;
        var eyebrow = new TextBlock { Text = Tr("插件"), FontSize = WonderDesignTokens.BodySize, LineHeight = 16, MaxLines = 1 };
        var total = new TextBlock { FontSize = 14, LineHeight = 17, FontWeight = FontWeight.SemiBold, MaxLines = 2,
            TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis };
        var heading = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center, Children = { eyebrow, total } };
        var pillDot = new Avalonia.Controls.Shapes.Ellipse { Width = 6, Height = 6, VerticalAlignment = VerticalAlignment.Center };
        var pillWord = new TextBlock { Text = Tr("错误"), FontSize = 11, LineHeight = 14, MaxLines = 1, VerticalAlignment = VerticalAlignment.Center };
        var pill = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(8, 3, 9, 3), BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Top, IsVisible = false,
            Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, Children = { pillDot, pillWord } } };
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,10,*,Auto") };
        header.Children.Add(tile);
        Grid.SetColumn(heading, 2); header.Children.Add(heading);
        Grid.SetColumn(pill, 3); header.Children.Add(pill);
        var hairline = new Border { Height = 1, Margin = new Thickness(0, 8, 0, 6), Opacity = .55, IsHitTestVisible = false };
        var enabled = new TextBlock { FontSize = WonderDesignTokens.BodySize, LineHeight = 16, MaxLines = 1, TextTrimming = TextTrimming.CharacterEllipsis };
        var status = new TextBlock { FontSize = WonderDesignTokens.BodySize, LineHeight = 16, TextWrapping = TextWrapping.Wrap, MaxLines = 2,
            TextTrimming = TextTrimming.CharacterEllipsis };
        var body = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { header, hairline, enabled, status } };
        var theme = Palette.Root;
        var failed = false;
        var active = false;
        void Paint()
        {
            var m = theme.Materials;
            tile.Background = active ? m.ActiveGlassRim : m.GlassFace;
            tile.BorderBrush = active ? theme.AccentLine : m.GlassRim;
            glyph.Foreground = theme.AccentInk;
            eyebrow.Foreground = theme.Muted;
            total.Foreground = theme.Text;
            hairline.Background = theme.AccentLine;
            enabled.Foreground = theme.Text;
            status.Foreground = theme.Muted;
            pillDot.Fill = theme.Error;
            pillWord.Foreground = theme.Error;
            pill.BorderBrush = theme.Error;
            pill.IsVisible = failed;
        }
        body.ResourcesChanged += (_, _) => { theme = WonderThemeResources.Find(body) ?? Palette.Root; Paint(); };
        return ComponentContent.ActionCard(context, body, Tr("打开插件管理"), "open", () =>
        {
            var values = context.Values;
            failed = HasError(values);
            active = !failed && EnabledCount(values) > 0;
            total.Text = context.Get("total", Tr("0 个本地插件"));
            enabled.Text = context.Get("enabled", Tr("0 个已启用"));
            status.Text = failed ? Tr("插件管理出错 · 点击查看") : context.Get("status", Tr("本地管理与在线仓库"));
            Paint();
        }, description: () => Help(context.Values));
    }

    private sealed class Runtime(PluginManager manager, Action openManager) : IComponentRuntime
    {
        private bool _subscribed;
        private int _refreshPending;
        public event EventHandler? Changed;
        public IReadOnlyDictionary<string, string> Values
        {
            get
            {
                var plugins = manager.Plugins;
                var enabled = plugins.Count(plugin => plugin.Enabled);
                return new Dictionary<string, string>
                {
                    ["count"] = TrFormat($"{plugins.Count} 个本地插件 · {enabled} 个已启用"),
                    ["total"] = TrFormat($"{plugins.Count} 个本地插件"),
                    ["enabled"] = TrFormat($"{enabled} 个已启用"),
                    ["enabled-count"] = enabled.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    ["status"] = manager.Error ?? Tr("本地管理与在线仓库"),
                    ["error"] = manager.Error ?? ""
                };
            }
        }
        public void Resume()
        {
            if (_subscribed) return;
            _subscribed = true;
            manager.Changed += OnChanged;
        }
        public void Suspend()
        {
            if (!_subscribed) return;
            _subscribed = false;
            manager.Changed -= OnChanged;
        }
        private void OnChanged(object? sender, EventArgs args)
        {
            if (Interlocked.Exchange(ref _refreshPending, 1) != 0) return;
            Dispatcher.UIThread.Post(() =>
            {
                Interlocked.Exchange(ref _refreshPending, 0);
                if (_subscribed) Changed?.Invoke(this, EventArgs.Empty);
            });
        }
        public void Invoke(string actionId, string? value) { if (actionId == "open") openManager(); }
        public void Dispose() { Suspend(); Changed = null; }
    }
}
