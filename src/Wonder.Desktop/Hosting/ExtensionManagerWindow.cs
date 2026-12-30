// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Wonder.Extensibility.Packages;
using static Wonder.Core.LauncherText;

namespace Wonder.Desktop.Hosting;

/// <summary>Available from the native desktop even when no extension code can be loaded.</summary>
internal sealed partial class ExtensionManagerWindow : ToolWindow
{
    private readonly ExtensionStore _store;
    private readonly LauncherRuntime? _runtime;
    private readonly StackPanel _details = new() { Spacing = 14 };
    private readonly TextBlock _status = PageStyles.Hint();
    private readonly ScrollViewer _scroll;
    private readonly string? _recovery;
    private bool _closed;
    private bool _busy;

    internal ExtensionManagerWindow(ExtensionStore store, string? recovery, LauncherRuntime? runtime = null)
    {
        _store = store;
        _runtime = runtime;
        _recovery = recovery;
        Title = Tr("扩展管理 · Wonder Launcher");
        Width = 820;
        Height = 660;
        MinWidth = 570;
        MinHeight = 440;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        PageStyles.ApplyWindowTheme(this);
        WonderMark.ApplyIcon(this);
        var layout = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto"), RowSpacing = 16, Margin = new Thickness(24) };
        var header = new StackPanel { Spacing = 6 };
        header.Children.Add(PageStyles.PageTitle(recovery is null ? Tr("扩展管理") : Tr("恢复启动")));
        header.Children.Add(PageStyles.Hint(Tr("工具和内容包启用后即可使用。替换主窗口和底层服务的内核扩展下次启动生效。")));
        if (recovery is not null) header.Children.Add(PageStyles.Error(recovery));
        layout.Children.Add(header);
        _scroll = new ScrollViewer { Content = _details, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        Grid.SetRow(_scroll, 1);
        layout.Children.Add(_scroll);
        AutomationProperties.SetName(_status, Tr("扩展管理状态"));
        var footer = new DockPanel();
        _stopRead = Button(Tr("取消读取"), () => _reading?.Cancel());
        _stopRead.IsVisible = false;
        DockPanel.SetDock(_stopRead, Dock.Right);
        footer.Children.Add(_stopRead);
        footer.Children.Add(_status);
        Grid.SetRow(footer, 2);
        layout.Children.Add(footer);
        Content = layout;
        Closing += (_, args) =>
        {
            if (_reading != null) { _reading.Cancel(); return; }
            if (!_busy) return;
            args.Cancel = true;
            _status.Text = Tr("正在读取或保存扩展，请稍后关闭。");
        };
        Closed += (_, _) => _closed = true;
        Refresh();
    }

    private void Refresh(string? result = null)
    {
        _details.Children.Clear();
        _scroll.Offset = default;
        var tools = new WrapPanel();
        tools.Children.Add(Button(Tr("导入扩展 ZIP"), () => Run(PickAsync)));
        if (_runtime is { SafeMode: false })
        {
            if (File.Exists(BundledCatalog)) tools.Children.Add(Button(Tr("随包扩展"), () => OpenLocal(BundledCatalog)));
            tools.Children.Add(Button(Tr("打开扩展目录"), CatalogPage));
        }
        tools.Children.Add(Button(Tr("使用内置组合"), () => ConfirmProfile(KernelProfile.Empty)));
        tools.Children.Add(Button(Tr("恢复上次可用组合"), () => ReviewAction(() => ConfirmProfile(_store.LastGood))));
        if (_recovery is not null)
            tools.Children.Add(Button(Tr("下次重试当前组合"), () => ReviewAction(() => ConfirmProfile(_store.Active))));
        _details.Children.Add(tools);
        _status.Text = result ?? Tr("切回内置组合会保留安装文件和数据。独立安装的工具与课程不受影响。");
        if (_runtime is not null)
        {
            ListWorkers(_runtime.Tools);
            if (!_runtime.SafeMode) ReviewAction(ListCourses);
        }
        var heading = new StackPanel { Spacing = 5 };
        heading.Children.Add(PageStyles.SectionTitle(Tr("当前构建标识")));
        heading.Children.Add(PageStyles.Code(_store.HostBuild, selectable: true));
        heading.Children.Add(PageStyles.Hint(Tr("内核包必须匹配此构建。使用 --safe-mode 可在启动前跳过所有外部插件。")));
        _details.Children.Add(PageStyles.Card(heading));
        _details.Children.Add(PageStyles.SectionTitle(Tr("下次启动使用的扩展")));
        ReviewAction(() =>
        {
            var profile = _store.Active;
            if (profile.Packages.Length == 0) _details.Children.Add(PageStyles.Hint(Tr("仅使用内置实现。")));
            foreach (var item in profile.Packages)
            {
                var info = new StackPanel { Spacing = 5 };
                info.Children.Add(PageStyles.SectionTitle(item.Name + "  " + item.Version));
                info.Children.Add(PageStyles.Hint(item.Id));
                info.Children.Add(PageStyles.Code("SHA-256  " + item.Sha256, selectable: true));
                info.Children.Add(Button(Tr("移出组合"), () => ConfirmProfile(profile.Without(item.Id))));
                _details.Children.Add(PageStyles.Card(info));
            }
        });
    }

    private async Task PickAsync()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Tr("选择扩展包"),
            FileTypeFilter = [new FilePickerFileType(Tr("扩展 ZIP")) { Patterns = ["*.zip"] }]
        });
        if (!_closed && files.SingleOrDefault()?.TryGetLocalPath() is { } path)
        {
            var package = await Task.Run(() => ExtensionArchive.Inspect(path));
            if (!_closed) InspectPackage(package);
        }
    }

    private void InspectPackage(IExtensionPackage package)
    {
        if (package is KernelPackage kernel) Review(kernel);
        else if (package is CoursePackage course) Review(course);
        else if (package is WorkerPackage tool) Review(tool);
    }

    internal void Review(KernelPackage package)
    {
        LauncherHost.Validate(package);
        var manifest = package.Manifest;
        var module = manifest.Kernel;
        _details.Children.Clear();
        _scroll.Offset = default;
        _details.Children.Add(PageStyles.SectionTitle(manifest.Name + "  " + manifest.Version));
        _details.Children.Add(PageStyles.Body(manifest.Description));
        _details.Children.Add(PageStyles.Hint(manifest.Id + "  ·  " + manifest.Author));
        _details.Children.Add(PageStyles.Code("SHA-256  " + package.Reference.Sha256, selectable: true));
        _details.Children.Add(PageStyles.Error(Tr("完全信任的代码可访问整个启动器进程及当前用户的文件和网络。请核对来源。")));
        var claims = new StackPanel { Spacing = 6 };
        Add(Tr("替换"), module.Replaces);
        Add(Tr("包装"), module.Decorates);
        Add(Tr("修改内部行为"), module.Modifies);
        Add(Tr("依赖"), manifest.Requires);
        Add(Tr("可选游戏联动"), package.Modules.Select(m => $"{m.Id}  {m.Version}  ·  Minecraft {m.Minecraft}").ToArray());
        if (package.Companion is { } tool)
        {
            Add(Tr("附带普通工具"), [tool.Reference.Name + "  " + tool.Reference.Version]);
            Add(Tr("随工具提供的游戏模组"), tool.Payload.Modules.Select(m => m.Id).ToArray());
            claims.Children.Add(PageStyles.Hint(Tr("单独安装过同名工具时，优先沿用它的版本和启停选择。")));
        }
        if (package.Modules.Length != 0 || package.Companion?.Payload.Modules.Length > 0)
            claims.Children.Add(PageStyles.Hint(Tr("为实例开启联动后，这些模组将随游戏在 Java 进程中执行。不会写入实例的 mods 目录。")));
        _details.Children.Add(PageStyles.Card(claims));
        _details.Children.Add(PageStyles.SectionTitle(Tr("作者的风险说明")));
        _details.Children.Add(PageStyles.Body(package.Risk, selectable: true));
        Choices(Tr("信任并于下次启动启用"), () =>
        {
            LauncherHost.Validate(package);
            _store.Enable(package);
        });
        _status.Text = Tr("同一标识的原版本会被替换。取消将保留原组合。");

        void Add(string label, string[] entries)
        {
            if (entries.Length != 0) claims.Children.Add(PageStyles.Body(label + "   " + string.Join(" · ", entries)));
        }
    }

    private void ListCourses()
    {
        var courses = _store.ReadCourses(error => _status.Text = error);
        if (courses.Count == 0) return;
        _details.Children.Add(PageStyles.SectionTitle(Tr("课程内容包")));
        foreach (var course in courses)
        {
            var details = new StackPanel { Spacing = 7 };
            var manifest = course.Manifest;
            details.Children.Add(PageStyles.SectionTitle(manifest.Name + "   " + manifest.Version));
            details.Children.Add(PageStyles.Hint(manifest.Description));
            var actions = new WrapPanel();
            if (course.Enabled)
                actions.Children.Add(PageStyles.Button(Tr("使用教程"), Tr("使用教程 ") + manifest.Name, () => ReviewAction(() =>
                {
                    _runtime!.OpenCourse(manifest.Id);
                    Close();
                })));
            actions.Children.Add(Button(course.Enabled ? Tr("停用") : Tr("启用"), () => ReviewAction(() =>
            {
                _store.SetCourse(course with { Enabled = !course.Enabled });
                _runtime!.RefreshCourses();
                Refresh(Tr("课程状态已更新，书签与桌面位置已保留。"));
            })));
            actions.Children.Add(Button(Tr("移除课程"), () =>
            {
                _details.Children.Clear();
                _details.Children.Add(PageStyles.SectionTitle(manifest.Name));
                _details.Children.Add(PageStyles.Hint(Tr("移除后将关闭教程并撤回课程入口。保留原包、媒体缓存、书签和桌面位置。")));
                Choices(Tr("确认移除"), () => _store.RemoveCourse(course), true);
            }));
            details.Children.Add(actions);
            _details.Children.Add(PageStyles.Card(details));
        }
    }

    internal void Review(CoursePackage package)
    {
        if (_runtime is null || _runtime.SafeMode)
            throw new InvalidOperationException(Tr("请在正常启动后导入课程。"));
        var course = package.Installation;
        var m = course.Manifest;
        _details.Children.Clear();
        _scroll.Offset = default;
        _details.Children.Add(PageStyles.SectionTitle(m.Name + "   " + m.Version));
        _details.Children.Add(PageStyles.Body(m.Description));
        _details.Children.Add(PageStyles.Hint(m.Id + "  ·  " + m.Author));
        _details.Children.Add(PageStyles.Code("SHA-256  " + package.Reference.Sha256, selectable: true));
        _details.Children.Add(PageStyles.Card(PageStyles.Body(TrFormat($"课程内容包 · {course.Book.Course.Chapters.Count} 章，{course.Book.Steps.Length} 步。"))));
        _details.Children.Add(PageStyles.Hint(Tr("Wonder 读取本地课程并保存学习进度。内容包不执行插件代码，不会自动播放、登录或启动游戏。")));
        Choices(Tr("安装并启用课程"), () => _store.InstallCourse(package), true);
        _status.Text = Tr("同名标识的课程会更新，书签和桌面位置保留。");
    }

    private void ConfirmProfile(KernelProfile profile)
    {
        _details.Children.Clear();
        _scroll.Offset = default;
        _details.Children.Add(PageStyles.SectionTitle(Tr("确认下次启动组合")));
        _details.Children.Add(PageStyles.Hint(Tr("更改组合不会删除扩展包、桌面布局和独立存档。")));
        if (profile.Packages.Length == 0) _details.Children.Add(PageStyles.Body(Tr("仅使用内置实现。")));
        foreach (var item in profile.Packages)
        {
            _details.Children.Add(PageStyles.Body(item.Name + "  " + item.Version + "  ·  " + item.Id));
            _details.Children.Add(PageStyles.Code(item.Sha256, selectable: true));
        }
        Choices(Tr("确认组合"), () => _store.Set(profile));
    }

    private void Choices(string text, Action apply, bool content = false)
    {
        var accept = Button(text, () => Run(async () =>
        {
            await Task.Run(apply);
            if (content) _runtime!.RefreshCourses();
            if (!_closed) Refresh(content ? Tr("课程已更新。") : Tr("已保存。关闭 Wonder 后重新打开即可生效。"));
        }));
        accept.Background = Palette.Accent;
        accept.Foreground = Palette.OnAccent;
        _details.Children.Add(new WrapPanel { Children = { Button(Tr("取消"), () => Refresh()), accept } });
    }

    private static Button Button(string label, Action action) => PageStyles.Button(label, label, action);

    private void ReviewAction(Action action)
    {
        try { action(); }
        catch (Exception error) when (ExtensionStore.IsPackageError(error) || error is InvalidOperationException) { _status.Text = error.Message; }
    }

    private void Run(Func<Task> action) => UiOperation.Start(async () =>
    {
        if (_busy || _closed) return;
        _busy = true;
        _details.IsEnabled = false;
        try { await action(); }
        catch (OperationCanceledException) { _status.Text = Tr("读取已取消或超时。"); }
        catch (Exception error) { _status.Text = Tr("无法应用扩展。") + error.Message; }
        finally { _busy = false; _details.IsEnabled = true; }
    });
}
