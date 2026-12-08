// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Wonder.Application;
using Wonder.Core;
using Wonder.Workspace;
using static Wonder.Core.LauncherText;

namespace Wonder.Desktop;

internal enum InstanceDetailPage { LaunchSettings, Resources }

internal sealed class InstanceDetailsWindow : ToolWindow
{
    private static readonly ConditionalWeakTable<ComponentItem, Dictionary<string, InstanceLaunchSettingsEditor.Draft>> ShortcutDrafts = new();
    private readonly InstanceService _service;
    private readonly string _instanceId;
    private readonly InstanceDetailPage _page;
    private readonly ComponentItem? _shortcut;
    private readonly InstanceLaunchSettingsEditor? _settings;
    private readonly InstanceContentPage? _resources;
    private bool _closed;
    private int _pendingRefresh;

    internal static void Open(Window owner, InstanceService service, GameInstance instance, InstanceDetailPage page,
        ComponentItem? shortcut, Action<string, InstanceContentKind>? browseResources)
    {
        var existing = owner.OwnedWindows.OfType<InstanceDetailsWindow>().FirstOrDefault(window =>
            window._instanceId == instance.Id && window._page == page && ReferenceEquals(window._shortcut, shortcut));
        if (existing is not null)
        {
            if (existing.WindowState == WindowState.Minimized) existing.WindowState = WindowState.Normal;
            existing.Activate();
            return;
        }
        new InstanceDetailsWindow(service, instance, page, shortcut, browseResources) { FontFamily = owner.FontFamily }.Show(owner);
    }

    private InstanceDetailsWindow(InstanceService service, GameInstance instance, InstanceDetailPage page,
        ComponentItem? shortcut, Action<string, InstanceContentKind>? browseResources)
    {
        _service = service;
        _instanceId = instance.Id;
        _page = page;
        _shortcut = shortcut;
        Width = 860;
        Height = 700;
        MinWidth = 360;
        MinHeight = 380;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        PageStyles.ApplyWindowTheme(this);
        WonderMark.ApplyIcon(this);

        Control body;
        if (page == InstanceDetailPage.LaunchSettings)
        {
            Dictionary<string, InstanceLaunchSettingsEditor.Draft> drafts =
                shortcut is null ? new() : ShortcutDrafts.GetOrCreateValue(shortcut);
            _settings = new InstanceLaunchSettingsEditor(service, drafts);
            _settings.ShowInstance(instance);
            body = _settings;
        }
        else
        {
            _resources = new InstanceContentPage(service, this, browseResources);
            _resources.SetInstance(instance);
            body = _resources;
        }
        Title = WindowTitle(instance);
        Content = new Border { Padding = new Thickness(24), Child = body };
        _service.Changed += ServiceChanged;
    }

    private string WindowTitle(GameInstance instance) =>
        instance.Name + (_page == InstanceDetailPage.LaunchSettings ? Tr(" · 启动设置") : Tr(" · 资源管理"));

    private void ServiceChanged(object? sender, EventArgs args)
    {
        if (Dispatcher.UIThread.CheckAccess()) Refresh();
        else if (Interlocked.Exchange(ref _pendingRefresh, 1) == 0)
            Dispatcher.UIThread.Post(() =>
            {
                Interlocked.Exchange(ref _pendingRefresh, 0);
                Refresh();
            });
    }

    private void Refresh()
    {
        if (_closed) return;
        var instance = _service.Catalog.Instances.FirstOrDefault(item => item.Id == _instanceId);
        if (instance is null || _service.IsReadBlocked)
        {
            Close();
            return;
        }
        Title = WindowTitle(instance);
        _settings?.Refresh(instance);
        _resources?.SetInstance(instance);
    }

    protected override void OnClosed(EventArgs args)
    {
        _closed = true;
        _service.Changed -= ServiceChanged;
        _resources?.Dispose();
        base.OnClosed(args);
    }
}
