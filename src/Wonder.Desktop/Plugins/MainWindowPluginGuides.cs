// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.
using Avalonia.Controls;
using Wonder.Core;
using Wonder.Extensibility.Contracts;
using Wonder.Workspace;
using static Wonder.Core.LauncherText;

namespace Wonder.Desktop;

internal sealed partial class DownloadCenterWindow
{
    internal void ShowGuidePage(PluginGuideTarget target) => SelectPage(target switch
    {
        PluginGuideTarget.Downloads => 0,
        PluginGuideTarget.Mods => 1,
        PluginGuideTarget.Modpacks => 2,
        PluginGuideTarget.ResourcePacks => 3,
        PluginGuideTarget.Shaders => 4,
        PluginGuideTarget.DataPacks => DataPackPage,
        PluginGuideTarget.DownloadTasks => TasksPage,
        _ => throw new ArgumentOutOfRangeException(nameof(target))
    });
}

public sealed partial class MainWindow
{
    private PluginGuideWindow? _pluginGuideWindow;
    private PluginGuideContribution? _pluginGuide;
    private readonly HashSet<PluginGuideRegistration> _finishedGuides = new(ReferenceEqualityComparer.Instance);

    private void SynchronizePluginGuides()
    {
        var contributions = _plugins.Guides;
        if (_pluginGuide is { } current && !contributions.Any(item =>
                item.PluginId == current.PluginId && ReferenceEquals(item.Guide, current.Guide)))
            WithdrawPluginGuide();
        _finishedGuides.RemoveWhere(guide => !contributions.Any(item => ReferenceEquals(item.Guide, guide)));
    }

    internal void OpenPluginGuide(string pluginId)
    {
        SynchronizePluginGuides();
        if (!IsVisible || _workspaceStorageClosed || _deferPluginComponents ||
            _startupLogoActive || _startupPlayback is not null) return;
        var contribution = _plugins.Guides.FirstOrDefault(item => item.PluginId == pluginId);
        if (contribution is null) return;
        _pluginManagerWindow?.Close();
        if (_pluginGuideWindow is not null)
        {
            if (ReferenceEquals(_pluginGuide?.Guide, contribution.Guide))
            {
                if (_pluginGuideWindow.WindowState == WindowState.Minimized) _pluginGuideWindow.WindowState = WindowState.Normal;
                _pluginGuideWindow.Activate();
                return;
            }
            WithdrawPluginGuide();
        }
        _pluginGuide = contribution;
        var guide = contribution.Guide;
        if (guide.Course is not null && guide.ResumeStep is { } bookmark)
        {
            try { guide = guide with { StartStep = Math.Clamp(bookmark(), 0, guide.Steps.Count - 1) }; }
            catch (Exception error) { LauncherDiagnostics.Warn("PluginGuideResume", error); }
        }
        else if (_finishedGuides.Contains(guide)) guide = guide with { StartStep = 0 };
        var window = new PluginGuideWindow(guide,
            target => NavigatePluginGuide(contribution.PluginId, target), result => CompletePluginGuide(contribution, result),
            () => _plugins.OpenGuideVideo(contribution))
        { FontFamily = FontFamily };
        _pluginGuideWindow = window;
        window.Show(this);
    }

    private void CompletePluginGuide(PluginGuideContribution contribution, PluginGuideResult result)
    {
        if (_pluginGuide is null || !ReferenceEquals(_pluginGuide.Guide, contribution.Guide)) return;
        if (result == PluginGuideResult.Completed && contribution.Guide.CompletionTarget != PluginGuideTarget.None)
            NavigatePluginGuide(contribution.PluginId, contribution.Guide.CompletionTarget);
        // Keep the window and its current generation alive if persistence fails.
        contribution.Guide.Complete(result);
        _finishedGuides.Add(contribution.Guide);
        _pluginGuideWindow = null; _pluginGuide = null;
    }

    private void WithdrawPluginGuide()
    {
        var window = _pluginGuideWindow;
        _pluginGuideWindow = null; _pluginGuide = null;
        window?.Withdraw();
    }

    internal string NavigatePluginGuide(string pluginId, PluginGuideTarget target)
    {
        switch (target)
        {
            case PluginGuideTarget.Downloads:
            case PluginGuideTarget.DownloadTasks:
            case PluginGuideTarget.Mods:
            case PluginGuideTarget.Modpacks:
            case PluginGuideTarget.ResourcePacks:
            case PluginGuideTarget.Shaders:
            case PluginGuideTarget.DataPacks:
                OpenDownloadCenter();
                _downloadCenter!.ShowGuidePage(target);
                return Tr("已打开下载中心。请核对版本和目标实例后再操作。");
            case PluginGuideTarget.Accounts:
                OpenAccountManager();
                return Tr("已打开账户管理。教程不会读取登录信息。");
            case PluginGuideTarget.InstanceResources:
                OpenInstanceManager();
                if (_instances.SelectedInstance is not { } selected)
                {
                    _instanceManager!.ShowInstanceList();
                    return Tr("请先选择实例，再打开资源管理。");
                }
                _instanceManager!.ShowResources(selected.Id);
                return Tr("已打开所选实例的资源管理。");
            case PluginGuideTarget.ComponentLibrary:
                OpenComponentLibrary();
                return Tr("已打开组件库。");
            case PluginGuideTarget.Workspace:
                Activate();
                return Tr("已回到工作区。");
            case PluginGuideTarget.GameSettings:
                OpenSettings();
                _settingsWindow!.ShowGameMemorySettings();
                return Tr("已打开全局游戏设置。");
            case PluginGuideTarget.Personalization:
            case PluginGuideTarget.LauncherSettings:
                OpenSettings();
                if (target == PluginGuideTarget.Personalization) _settingsWindow!.ShowPersonalization();
                else _settingsWindow!.ShowLauncherSettings();
                return Tr("已打开设置。更改由你确认。");
            case PluginGuideTarget.Extensions:
                Runtime.ManageExtensions(this);
                return Tr("已打开新版扩展管理。");
            case PluginGuideTarget.Plugins:
                OpenPluginManager();
                return Tr("已打开插件管理。");
            case PluginGuideTarget.Instances:
                OpenInstanceManager();
                _instanceManager!.ShowInstanceList();
                return _instances.Catalog.Instances.Count == 0
                    ? Tr("实例列表已打开。可以先导入已有实例，也可以继续了解其他功能。")
                    : Tr("实例列表已打开。点击实例可切换目标；看完后回到这里继续。");
            case PluginGuideTarget.InstanceMemory:
                if (_instances.SelectedInstance is { } instance)
                {
                    OpenInstanceManager();
                    _instanceManager!.ShowMemorySettings(instance.Id);
                    return Tr("已打开所选实例的 Java 与内存设置。修改后需在该窗口保存；看完后继续。");
                }
                OpenSettings();
                _settingsWindow!.ShowGameMemorySettings();
                return Tr("尚未选择实例，已打开全局 Java 与内存设置。可以先了解，也可以稍后导入实例。");
            case PluginGuideTarget.InstanceLaunch:
            case PluginGuideTarget.InstanceOverview:
                _workspace.EnsureInstanceOverview(target == PluginGuideTarget.InstanceLaunch ? ComponentIds.Launch : ComponentIds.Instances);
                Activate();
                return _instances.SelectedInstance is null
                    ? Tr("实例管理、启动和日志入口已在工作区显示。选择实例后即可使用启动按钮；现在可以继续。")
                    : Tr("实例管理、启动和日志入口已在工作区显示。是否启动由你决定，看完后继续。");
            case PluginGuideTarget.InstanceLaunchLog:
                _workspace.EnsureInstanceOverview(ComponentIds.LaunchLog);
                Activate();
                return Tr("已定位到启动日志。启动后可在这里查看输出和错误；还未启动时，日志可以为空。");
            case PluginGuideTarget.PluginConfiguration:
                OpenPluginManager();
                if (!_pluginManagerWindow!.OpenConfiguration(pluginId))
                    throw new InvalidOperationException(Tr("当前插件配置暂时无法打开。"));
                return Tr("已打开这个插件的配置。保存后会应用新配置，引导会从已记录的位置继续。");
            default:
                return "";
        }
    }
}
