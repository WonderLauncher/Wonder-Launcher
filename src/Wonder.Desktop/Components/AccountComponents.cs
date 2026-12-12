// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.Text.Json;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Wonder.Application;
using Wonder.Core;
using Wonder.Extensibility.Contracts;
using Wonder.UI;
using Wonder.Workspace;
using Ellipse = global::Avalonia.Controls.Shapes.Ellipse;
using static Wonder.Core.LauncherText;

namespace Wonder.Desktop.Components;

internal static class AccountComponents
{
    public static void Register(ComponentRegistry registry, AccountService service, Action openManager, InstanceService? instances = null,
        Func<string, CancellationToken, Task<byte[]>>? textureDownload = null)
    {
        registry.Register(new(ComponentIds.Accounts, Tr("账户管理"), Tr("添加、删除和选择微软正版、第三方与离线账户。"), ShortcutMetrics.Card.Width, ShortcutMetrics.Card.Height),
            _ => new Runtime(service, openManager, instances), context => Present(context, service, instances, textureDownload), new("manage"));
        registry.RegisterVariant(ComponentIds.Accounts, ComponentVariant.Bar, ShortcutMetrics.Bar,
            context => PresentBar(context, service, instances, textureDownload));
        registry.RegisterVariant(ComponentIds.Accounts, ComponentVariant.Icon, ShortcutMetrics.Icon,
            context => PresentIcon(context, service, instances, textureDownload), shape: AvatarShape);
        registry.RegisterVariant(ComponentIds.Accounts, ComponentVariant.Compact, CompactEntry.Size, context =>
            CompactEntry.Create(context, Tr("打开账户管理"), values => ShortcutText.Value(values, "selected").Length > 0 ? ShortcutText.Value(values, "name") : Tr("账户管理"),
                _ => ShortcutGlyph.Account, _ => context.Invoke("manage"),
                values => ShortcutText.Value(values, "alert") == "true" ? ShortcutStatus.Error : ShortcutStatus.None, Help));
    }

    /// <summary>A square with softened corners, so the avatar reads as a Minecraft head rather than a badge.</summary>
    internal static WonderShape AvatarShape { get; } = new WonderShape.RoundedBox(.14, .14);

    private static string NoAccountHint => Tr("添加账户以选择游戏身份");

    // Only the name and the kind label are shown. Tokens, skin addresses and server addresses never reach text, tooltips or automation properties.
    private static string Summary(IReadOnlyDictionary<string, string> values) =>
        ShortcutText.Value(values, "selected").Length == 0 ? NoAccountHint
            : ShortcutText.Join(ShortcutText.Value(values, "name"), ShortcutText.Value(values, "kind"));

    private static string Help(IReadOnlyDictionary<string, string> values) =>
        ShortcutText.Join(Summary(values), ShortcutText.Value(values, "status"));

    private static ComponentContent PresentBar(ComponentPresentationContext context, AccountService service, InstanceService? instances,
        Func<string, CancellationToken, Task<byte[]>>? textureDownload) =>
        ComponentContent.FeatureBar(context, Tr("打开账户管理"), ShortcutGlyph.Account, Summary,
            _ => context.Invoke("manage"),
            description: Help,
            state: values => ShortcutText.Value(values, "alert") == "true" ? ShortcutStatus.Error
                : ShortcutText.Value(values, "selected").Length == 0 ? ShortcutStatus.None : ShortcutStatus.Active,
            stateWord: values => ShortcutText.Value(values, "alert") == "true" ? Tr("警告") : "",
            leading: SelectedAvatar(context, service, instances, textureDownload, 32));

    /// <summary>
    /// The account icon: a clickable square filled edge to edge with the current two-layer head. A click opens a quick
    /// switch menu of the accounts the Card already offers; the fixed footer opens the real account manager.
    /// </summary>
    private static ComponentContent PresentIcon(ComponentPresentationContext context, AccountService service, InstanceService? instances,
        Func<string, CancellationToken, Task<byte[]>>? textureDownload)
    {
        var outline = context.Outline ?? throw new InvalidOperationException(Tr("账户图标必须在注册时声明形状。"));
        var size = new Size(context.Definition.Width, context.Definition.Height);
        var host = new Grid();
        var badge = new Ellipse { Width = ShortcutMetrics.BadgeSize, Height = ShortcutMetrics.BadgeSize, IsVisible = false, IsHitTestVisible = false,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 4, 4, 0) };
        var avatar = SelectedAvatar(context, service, instances, textureDownload, size.Width);
        host.Children.Add(avatar.Control);
        host.Children.Add(badge);
        var button = new ShapeButton(WonderMotion.Clock, outline, size, host) { Focusable = !context.IsPreview };
        AutomationProperties.SetName(button, Tr("切换游戏账户"));
        var menu = new DropUpMenu { MinimumWidth = 220 };
        var manage = new Button { Content = Tr("打开账户管理"), MinHeight = 30, FontSize = 11, Margin = new Thickness(6),
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center };
        AutomationProperties.SetName(manage, ManageLabel);
        manage.Click += (_, _) => { menu.Close(); context.Invoke("manage"); };
        menu.Footer = new Border { BorderThickness = new Thickness(0, 1, 0, 0), BorderBrush = Palette.Line, Child = manage };
        menu.Chosen += id => { if (id != context.Get("selected")) context.Invoke("select", id); };
        var root = new Grid { Children = { button, menu } };
        button.Click += (_, _) => { if (!context.IsPreview) menu.Open(button); };
        string? shownChoices = null;
        var theme = Palette.Root;
        void Paint() => badge.Fill = theme.Error;
        button.ResourcesChanged += (_, _) => { theme = WonderThemeResources.Find(button) ?? Palette.Root; Paint(); };
        void Refresh()
        {
            var values = context.Values;
            var help = Help(values);
            AutomationProperties.SetHelpText(button, help);
            ToolTip.SetTip(button, help + Tr("\n点击切换账户"));
            badge.IsVisible = ShortcutText.Value(values, "alert") == "true";
            Paint();
            button.IsEnabled = !context.IsPreview && !service.IsBusy;
            avatar.Refresh();
            var choices = service.IsReadBlocked ? "" : ShortcutText.Value(values, "choices");
            var selected = ShortcutText.Value(values, "selected");
            if (choices + "|" + selected != shownChoices)
            {
                shownChoices = choices + "|" + selected;
                Choice[] list;
                try { list = JsonSerializer.Deserialize<Choice[]>(choices.Length == 0 ? "[]" : choices) ?? []; }
                catch (JsonException) { list = []; }
                menu.SetItems(list.Select(choice => new DropUpItem(choice.Id,
                    new TextBlock { Text = choice.Label, FontSize = 12, MaxLines = 1, TextTrimming = TextTrimming.CharacterEllipsis,
                        VerticalAlignment = VerticalAlignment.Center },
                    choice.Id == selected, choice.Label)).ToArray());
            }
        }
        Refresh();
        return new ComponentContent(root, Refresh, button.SetSelected, dispose: () => { menu.Close(); avatar.Dispose(); }, focusTarget: button);
    }

    private static string ManageLabel => Tr("打开账户管理");

    private static ComponentContent Present(ComponentPresentationContext context, AccountService service, InstanceService? instances,
        Func<string, CancellationToken, Task<byte[]>>? textureDownload)
    {
        var layout = new Grid { RowDefinitions = new RowDefinitions("32,*,Auto,Auto") };
        layout.Children.Add(ComponentShortcuts.PanelHeader(context.Definition.Title));
        var name = new TextBlock { FontSize = 14, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Palette.Text };
        var detail = new TextBlock { FontSize = 10, Foreground = Palette.Muted, TextTrimming = TextTrimming.CharacterEllipsis };
        var choices = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, MinHeight = 28, FontSize = 11, Padding = new Thickness(8, 4), PlaceholderText = Tr("选择游戏账户") };
        choices.Margin = new Thickness(14, 1, 14, 4);
        Grid.SetRow(choices, 2);
        layout.Children.Add(choices);
        AutomationProperties.SetName(choices, Tr("切换游戏账户"));
        var refreshing = false; Choice[] current = [];
        choices.SelectionChanged += (_, _) => { if (!refreshing && choices.SelectedIndex >= 0 && choices.SelectedIndex < current.Length) context.Invoke("select", current[choices.SelectedIndex].Id); };
        const double avatarSize = 32;
        var identity = new Grid { ColumnDefinitions = new ColumnDefinitions("32,8,*"),
            Margin = new Thickness(14, 2, 14, 0), VerticalAlignment = VerticalAlignment.Center };
        var avatar = SelectedAvatar(context, service, instances, textureDownload, avatarSize);
        identity.Children.Add(avatar.Control);
        var details = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { name, detail } };
        Grid.SetColumn(details, 2);
        identity.Children.Add(details);
        Grid.SetRow(identity, 1);
        layout.Children.Add(identity);
        var button = new GlassButton(9, new Thickness(12, 0))
        {
            Content = Tr("管理账户"), Margin = new Thickness(12, 0, 12, 8), MinWidth = 160, MinHeight = 28, FontSize = 11,
            HorizontalAlignment = HorizontalAlignment.Center, HorizontalContentAlignment = HorizontalAlignment.Center
        };
        AutomationProperties.SetName(button, Tr("打开账户管理")); button.Click += (_, _) => context.Invoke("manage"); Grid.SetRow(button, 3); layout.Children.Add(button);
        void Refresh()
        {
            name.Text = context.Get("name", Tr("尚未选择账户"));
            var kind = context.Get("kind");
            var status = context.Get("status");
            detail.Text = status.Length == 0 ? kind : kind.Length == 0 ? status : $"{kind} · {status}";
            ToolTip.SetTip(detail, detail.Text);
            avatar.Refresh();
            ToolTip.SetTip(name, name.Text); refreshing = true;
            try
            {
                current = JsonSerializer.Deserialize<Choice[]>(context.Get("choices", "[]")) ?? [];
                choices.ItemsSource = current.Select(x => x.Label).ToArray(); choices.SelectedIndex = Array.FindIndex(current, x => x.Id == context.Get("selected"));
            }
            finally { refreshing = false; }
            choices.IsEnabled = !context.IsPreview && context.Get("busy") != "true" && current.Length > 0;
            button.IsEnabled = !context.IsPreview;
        }
        Refresh(); return ComponentContent.Card(layout, Refresh, point => point.Y < ShortcutMetrics.PanelHeaderHeight, avatar.Dispose);
    }

    private static ComponentContent SelectedAvatar(ComponentPresentationContext context, AccountService service, InstanceService? instances,
        Func<string, CancellationToken, Task<byte[]>>? textureDownload, double size)
    {
        var holder = new Grid { Width = size, Height = size };
        var cache = AccountAvatarLoader.For(service);
        AccountSkinPreview? avatar = null;
        string? skinKey = null, retentionKey = null;
        void Refresh()
        {
            var profile = service.SelectedAccount;
            if (profile?.Id != context.Get("selected")) profile = null;
            var instance = profile?.Kind == AccountKind.Offline ? instances?.SelectedInstance : null;
            var alternatives = profile?.Kind == AccountKind.Offline ? instances?.Catalog.Instances : null;
            var key = AccountAvatarLoader.Key(profile, instance, alternatives);
            if (key == skinKey) return;

            var nextRetentionKey = AccountAvatarLoader.RetentionKey(profile);
            var retained = retentionKey == nextRetentionKey ? avatar?.Avatar : null;
            retentionKey = nextRetentionKey;
            skinKey = key;
            avatar?.Dispose();
            holder.Children.Clear();
            var next = new AccountSkinPreview(textureDownload) { Width = size, Height = size, HeadOnly = true };
            avatar = next;
            holder.Children.Add(next);
            AutomationProperties.SetName(next, Tr("当前账户皮肤头像"));
            if (retained is not null) next.RestoreAvatar(retained);
            if (profile is null)
                ToolTip.SetTip(next, context.IsPreview ? Tr("显示当前账户的皮肤头像与头部外层") : Tr("添加并选择账户以显示头像"));
            else
            {
                next.LoadedTexture += () => ToolTip.SetTip(next, next.Description);
                if (context.IsPreview && cache.Get(key) is { } cached)
                {
                    next.RestoreAvatar(cached);
                    ToolTip.SetTip(next, cached.Description);
                }
                else UiOperation.Start(() => AccountAvatarLoader.LoadAsync(next, profile, instance, alternatives, cache));
            }
        }
        return new ComponentContent(holder, Refresh, dispose: () => avatar?.Dispose());
    }
    private sealed record Choice(string Id, string Label);
    private sealed class Runtime(AccountService service, Action openManager, InstanceService? instances) : IComponentRuntime
    {
        private bool _subscribed;
        public event EventHandler? Changed;
        public IReadOnlyDictionary<string, string> Values
        {
            get
            {
                var account = service.SelectedAccount;
                var busy = service.IsBusy;
                return new Dictionary<string, string>
                {
                    ["name"] = account?.Username ?? Tr("尚未选择账户"),
                    ["kind"] = account is null ? Tr("添加账户以选择游戏身份") : AccountService.KindLabel(account.Kind),
                    ["selected"] = account?.Id ?? "", ["busy"] = busy || service.IsReadBlocked ? "true" : "false",
                    ["skin"] = account?.SkinUrl ?? "", ["alert"] = service.Error is not null ? "true" : "false",
                    ["status"] = busy ? Tr("正在处理账户…") : service.Error is not null ? Tr("账户操作未完成 · 打开账户中心查看") : account?.Kind == AccountKind.Offline ? account.OfflineSkinId is { } skinId ? Tr("默认皮肤 · ") + OfflineDefaultSkins.Get(skinId).Name : Tr("自动分配默认皮肤") : "",
                    ["choices"] = JsonSerializer.Serialize(service.Accounts.Select(x => new Choice(x.Id, x.Username + " · " + AccountService.KindLabel(x.Kind))))
                };
            }
        }
        public void Resume() { if (_subscribed) return; _subscribed = true; service.Changed += OnChanged; if (instances is not null) instances.Changed += OnChanged; }
        public void Suspend() { if (!_subscribed) return; _subscribed = false; service.Changed -= OnChanged; if (instances is not null) instances.Changed -= OnChanged; }
        private void OnChanged(object? sender, EventArgs args)
        {
            if (Dispatcher.UIThread.CheckAccess()) Changed?.Invoke(this, EventArgs.Empty);
            else Dispatcher.UIThread.Post(() => { if (_subscribed) Changed?.Invoke(this, EventArgs.Empty); });
        }
        public void Invoke(string actionId, string? value) { if (actionId == "manage") openManager(); else if (actionId == "select" && value is not null && !service.IsReadBlocked && !service.IsBusy) UiOperation.Start(() => service.SelectAsync(value)); }
        public void Dispose() { Suspend(); Changed = null; }
    }
}
