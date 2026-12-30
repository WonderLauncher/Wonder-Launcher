// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Wonder.Application;
using Wonder.Core;
using ResourceProvider = Wonder.Core.ResourceProvider;
using static Wonder.Core.LauncherText;

namespace Wonder.Desktop;

internal sealed partial class DownloadCenterWindow : ToolWindow
{
    internal const bool ShowCurseForgeByDefault = false;
    private const int DataPackPage = 5, TasksPage = 6;
    private bool IsResourcePage => _page is >= 1 and <= DataPackPage;

    private readonly DownloadService _downloads;
    private readonly InstanceService _instances;
    private readonly bool _showCurseForge;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly List<NavigationCardButton> _navigation = [];
    private readonly Control _gamePage, _resourcesPage, _tasksPage;
    private readonly TextBlock _title, _subtitle, _source;
    private readonly StatusTextBlock _status;
    private readonly ScrollViewer _scroll;
    private int _page, _refreshPending, _instancesPending;
    private bool _deferredDownloads;
    private bool _deferredGameList;
    private long _catalogRevision = -1;
    private bool _closed;

    public DownloadCenterWindow(DownloadService downloads, InstanceService instances, Action openSettings,
        ResourceProvider resourceProvider = ResourceProvider.Modrinth, bool showCurseForge = ShowCurseForgeByDefault, ResourceOrigin? initialSource = null)
    {
        _downloads = downloads; _instances = instances;
        _showCurseForge = showCurseForge;
        Title = Tr("下载 · Wonder Launcher"); Width = 1120; Height = 810; MinWidth = 860; MinHeight = 580;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; PageStyles.ApplyWindowTheme(this);
        WonderMark.ApplyIcon(this);
        var layout = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto"), Margin = new Thickness(24) };
        var heading = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, 0, 0, 22) };
        var brand = new StackPanel { Spacing = 5 };
        brand.Children.Add(PageStyles.PageTitle(Tr("下载")));
        _source = PageStyles.Hint(""); brand.Children.Add(_source); heading.Children.Add(brand);
        var settings = ActionButton(Tr("下载设置"), openSettings); settings.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(settings, 1); heading.Children.Add(settings); layout.Children.Add(heading);
        var content = new Grid { ColumnDefinitions = new ColumnDefinitions("190,22,*") };
        var nav = new StackPanel { Spacing = 8 };
        string[] titles = [Tr("游戏"), Tr("模组"), Tr("整合包"), Tr("资源包"), Tr("光影"), Tr("数据包"), Tr("任务管理")];
        string[] captions = [Tr("Minecraft 与加载器"), Tr("拓展游戏玩法"), Tr("一键安装新实例"), Tr("方块、音效与界面"), Tr("光照与渲染效果"), Tr("存档玩法与规则"), Tr("进度、暂停与重试")];
        for (var i = 0; i < titles.Length; i++)
        {
            var index = i;
            var button = new NavigationCardButton(WonderMotion.Clock, Tr("下载分类·") + titles[i], titles[i], captions[i], null, () => SelectPage(index));
            button.MinHeight = 68; button.SetCompact(true); _navigation.Add(button); nav.Children.Add(button);
        }
        content.Children.Add(new ScrollViewer { Content = nav, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
        var body = new StackPanel { Spacing = 15, Margin = new Thickness(0, 0, 6, 18) };
        _title = PageStyles.PageTitle(""); _subtitle = PageStyles.Hint(""); body.Children.Add(_title); body.Children.Add(_subtitle);
        _gamePage = BuildGamePage(); _resourcesPage = BuildResourcesPage(resourceProvider); _tasksPage = BuildTasksPage();
        body.Children.Add(_gamePage); body.Children.Add(_resourcesPage); body.Children.Add(_tasksPage);
        _scroll = new ScrollViewer { Content = body, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        Grid.SetColumn(_scroll, 2); content.Children.Add(_scroll); Grid.SetRow(content, 1); layout.Children.Add(content);
        _status = new StatusTextBlock { Text = Tr("关闭此窗口后，下载任务继续运行。") };
        _status.Margin = new Thickness(0, 15, 0, 0); AutomationProperties.SetName(_status, Tr("下载中心状态"));
        Grid.SetRow(_status, 2); layout.Children.Add(_status); Content = layout;
        if (downloads.Sources != null) downloads.Sources.Changed += SourcesChanged;
        downloads.Changed += OnDownloadsChanged; instances.Changed += OnInstancesChanged;
        Opened += (_, _) =>
        {
            RefreshCatalog();
            if (initialSource == null) UiOperation.Start(LoadGameVersionsAsync, () => _closed);
            else
            {
                _deferredGameList = true;
                BrowseSource(initialSource);
            }
        };
        PropertyChanged += (_, args) =>
        {
            if (args.Property != WindowStateProperty && args.Property != IsVisibleProperty || !CanRefresh) return;
            RefreshCatalog();
            if (_deferredDownloads) RefreshDownloads();
        };
        Closed += (_, _) =>
        {
            if (downloads.Sources != null) downloads.Sources.Changed -= SourcesChanged;
            _closed = true; downloads.Changed -= OnDownloadsChanged; instances.Changed -= OnInstancesChanged;
            _lifetime.Cancel(); _lifetime.Dispose();
        };
        KeyDown += (_, e) => { if (e.Key == Key.Escape) { Close(); e.Handled = true; } };
        SelectPage(0); RefreshDownloads();
    }

    internal void BrowseSource(ResourceOrigin origin)
    {
        _resourceQuery.Text = "";
        SelectPage(origin.Kind == DownloadResourceKind.ResourcePack ? 3 : 4, source: origin);
    }

    private void SelectPage(int page, GameInstance? resourceTarget = null, ResourceOrigin? source = null)
    {
        var changed = page != _page; _page = page;
        for (var i = 0; i < _navigation.Count; i++) _navigation[i].Selected = i == page;
        _navigation[page].BringIntoView();
        _gamePage.IsVisible = page == 0; _resourcesPage.IsVisible = IsResourcePage; _tasksPage.IsVisible = page == TasksPage;
        _title.Text = page switch { 0 => Tr("安装 Minecraft"), 1 => Tr("发现模组"), 2 => Tr("发现整合包"), 3 => Tr("发现资源包"), 4 => Tr("发现光影"), DataPackPage => Tr("发现数据包"), _ => Tr("下载任务") };
        _subtitle.Text = page switch
        {
            0 => Tr("选择游戏版本和加载器，创建独立实例；安装完成后自动加入实例管理。"),
            2 => Tr("选择整合包，在新目录中安装游戏、加载器和资源。"),
            DataPackPage => Tr("按内容分类与 Minecraft 版本筛选数据包，选择实例和存档安装，或单独下载。"),
            TasksPage => Tr("查看每一步的进度。暂停和继续复用已下载文件，失败后可以重试。"),
            _ => Tr("按内容分类、Minecraft 版本与加载器筛选资源，可安装到实例或单独下载。")
        };
        _scroll.Offset = default;
        if (page == 0 && _deferredGameList)
        {
            _deferredGameList = false;
            UiOperation.Start(LoadGameVersionsAsync, () => _closed);
        }
        if (changed || resourceTarget is not null || source is not null)
        {
            _resourceRequest?.Cancel(); _versionRequest?.Cancel();
            if (IsResourcePage)
            {
                RefreshSources(source);
                _targetInstanceRow.IsVisible = true;
                _managedResources.IsVisible = page is 1 or 2 && _downloads.Catalog is IResourceUpdates;
                if (resourceTarget is not null)
                {
                    _resourceGame.Text = resourceTarget.GameVersion;
                    ConfigureResourceFilters(ResourceKind);
                    SelectLoaderForTarget(resourceTarget);
                }
                UiOperation.Start(() => SearchResourcesAsync(0), () => _closed);
            }
            else { _categoryRequest?.Cancel(); _categoryContext = null; ResetWorlds(); }
        }
        if (page == TasksPage) RefreshTasks();
    }

    private bool CanRefresh => !_closed && IsVisible && WindowState != WindowState.Minimized;

    private void OnDownloadsChanged(object? sender, EventArgs e)
    {
        if (Interlocked.Exchange(ref _refreshPending, 1) != 0) return;
        Dispatcher.UIThread.Post(() =>
        {
            Interlocked.Exchange(ref _refreshPending, 0);
            if (CanRefresh) RefreshDownloads();
            else _deferredDownloads = true;
        });
    }

    private void OnInstancesChanged(object? sender, EventArgs e)
    {
        if (Interlocked.Exchange(ref _instancesPending, 1) != 0) return;
        Dispatcher.UIThread.Post(() =>
        {
            Interlocked.Exchange(ref _instancesPending, 0);
            if (CanRefresh) RefreshCatalog();
        });
    }

    private void RefreshCatalog()
    {
        var revision = _instances.CatalogRevision;
        if (_catalogRevision == revision) return;
        _catalogRevision = revision;
        RefreshInstances();
        RefreshGameInstallDirectory();
    }

    private void RefreshDownloads()
    {
        _deferredDownloads = false;
        _source.Text = Tr("下载源：") + SourceLabel(_downloads.Options.Source) + TrFormat($" · {_downloads.Options.ConcurrentFiles} 文件并发 · {_downloads.Options.ConnectionsPerFile} 连接/文件");
        if (_page == TasksPage) RefreshTasks();
        if (_downloads.StorageError is { } error) ShowStatus(error, true);
    }
    internal static string SourceLabel(DownloadSource source) => source switch { DownloadSource.Official => Tr("官方"), DownloadSource.BmclApi => "BMCLAPI", _ => Tr("自动（镜像优先）") };
    private void ShowStatus(string message, bool error = false) { if (_closed) return; _status.Text = message; _status.IsError = error; }
    private void Queued(string title) { ShowStatus(title + Tr(" 已加入下载队列。关闭窗口不影响下载。")); SelectPage(TasksPage); }
    private static Button ActionButton(string title, Action action) =>
        PageStyles.Button(title, title, action, margin: new Thickness(0));
    private static TextBox Input(string name, string placeholder = "", string? value = null)
    {
        var box = new TextBox { PlaceholderText = placeholder, Text = value, MinHeight = 36 }; AutomationProperties.SetName(box, name); return box;
    }
    private static ComboBox Choice(string name, string[]? values = null)
    {
        var choice = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, MinHeight = 36, ItemsSource = values };
        AutomationProperties.SetName(choice, name); return choice;
    }
    private static StackPanel Field(string label, Control control)
    {
        var field = new StackPanel { Spacing = 6 }; field.Children.Add(PageStyles.Hint(label)); field.Children.Add(control); return field;
    }
    private static StackPanel Stack(params Control[] children)
    {
        var stack = new StackPanel { Spacing = 12 }; foreach (var child in children) stack.Children.Add(child); return stack;
    }
    private Control DirectoryField(string label, TextBox field)
    {
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,10,Auto") }; row.Children.Add(field);
        var choose = ActionButton(TrFormat($"选择{label}"), () => UiOperation.Start(() => PickDirectoryAsync(field), () => _closed)); Grid.SetColumn(choose, 2); row.Children.Add(choose);
        return Field(label, row);
    }
    private async Task PickDirectoryAsync(TextBox input)
    {
        try
        {
            var folder = (await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = Tr("选择实例保存位置"), AllowMultiple = false })).FirstOrDefault()?.TryGetLocalPath();
            if (!_closed && folder is not null) input.Text = folder;
        }
        catch (Exception ex) { ShowStatus(Tr("无法选择目录：") + ex.Message, true); }
    }
    internal static string NewInstancePath(string? parent, string? name)
    {
        name = name?.Trim(); parent = parent?.Trim();
        if (string.IsNullOrWhiteSpace(name) || name is "." or ".." || name.Length > 100 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.Contains('/') || name.Contains('\\') || name.EndsWith('.') || name.EndsWith(' '))
            throw new ArgumentException(Tr("请输入有效的实例名称，不包含路径或特殊文件名字符。"));
        if (string.IsNullOrWhiteSpace(parent) || !Path.IsPathFullyQualified(parent)) throw new ArgumentException(Tr("请选择完整的实例保存目录。"));
        var path = Path.Combine(Path.GetFullPath(parent), name);
        if (File.Exists(path) || Directory.Exists(path)) throw new IOException(Tr("同名目录已存在，请换一个实例名称；现有内容不会被覆盖。"));
        return path;
    }

    private string DefaultGameInstallDirectory() => _instances.SelectedGameDirectory ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Games", "Wonder");

    internal static string NewGameInstallPath(string? parent, string? name)
    {
        if (string.IsNullOrWhiteSpace(parent) || !Path.IsPathFullyQualified(parent.Trim())) throw new ArgumentException(Tr("请选择完整的游戏目录。"));
        return NewInstancePath(Path.Combine(parent.Trim(), "instances"), name);
    }
}
