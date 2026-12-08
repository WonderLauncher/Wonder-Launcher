// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Wonder.Application;
using Wonder.Core;
using static Wonder.Core.LauncherText;

namespace Wonder.Desktop;

internal sealed class InstanceBackupWindow : Window
{
    private static readonly FilePickerFileType BackupType = new(Tr("Wonder 实例备份")) { Patterns = ["*.wonder-backup.zip", "*.zip"] };
    private readonly InstanceService _service;
    private readonly GameInstance? _instance;
    private readonly TextBox _name = new(), _folder = new() { PlaceholderText = Tr("新实例的父目录") };
    private readonly CheckBox _saves = new() { Content = Tr("包含存档"), IsChecked = true };
    private readonly TextBlock _previewText = PageStyles.Hint(""), _status = PageStyles.Hint("");
    private readonly TextBlock _copyTarget = PageStyles.Hint("");
    private readonly ListBox _filePaths = new() { Height = 165 };
    private readonly Expander _fileDetails = new() { Header = Tr("查看将还原的文件") };
    private readonly StackPanel _controls = new() { Spacing = 10 }, _restore = new() { Spacing = 7 };
    private readonly Button _inPlace;
    private readonly CancellationTokenSource _cancel = new();
    private InstanceBackupPreview? _preview;

    private InstanceBackupWindow(InstanceService service, GameInstance? instance)
    {
        _service = service; _instance = instance;
        Title = instance is null ? Tr("从备份还原") : Tr("克隆与备份 · ") + instance.Name;
        Width = 610; Height = 575; MinWidth = 440; MinHeight = 380;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        PageStyles.ApplyWindowTheme(this); WonderMark.ApplyIcon(this);
        _name.Text = instance is null ? "" : instance.Name + Tr(" 副本");
        _controls.Children.Add(PageStyles.DialogTitle(instance?.Name ?? Tr("还原实例")));
        _controls.Children.Add(PageStyles.Hint(Tr("新实例名称"))); _controls.Children.Add(_name);
        AutomationProperties.SetName(_name, Tr("新实例名称"));
        var location = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8 };
        location.Children.Add(_folder);
        var browse = ActionButton(Tr("选择父目录…"), async () =>
        {
            var directory = (await StorageProvider.OpenFolderPickerAsync(new() { Title = Tr("选择新实例的父目录") })).FirstOrDefault();
            if (directory?.TryGetLocalPath() is { } path) _folder.Text = path;
        });
        Grid.SetColumn(browse, 1); location.Children.Add(browse); _controls.Children.Add(location);
        if (instance is not null)
        {
            _controls.Children.Add(_saves);
            var actions = new WrapPanel();
            actions.Children.Add(ActionButton(Tr("克隆为新实例"), async () =>
            {
                var copy = await service.CloneInstanceAsync(instance.Id, Destination(), NameForCopy(), _saves.IsChecked == true, _cancel.Token);
                _status.Text = Tr("克隆已登记：") + copy.RootDirectory;
            }));
            actions.Children.Add(ActionButton(Tr("创建备份…"), async () =>
            {
                var chosen = await StorageProvider.SaveFilePickerAsync(new() { Title = Tr("创建实例备份"), FileTypeChoices = [BackupType],
                    SuggestedFileName = $"Wonder-{DateTime.Now:yyyyMMdd-HHmmss}.wonder-backup.zip" });
                if (chosen?.TryGetLocalPath() is not { } path) return;
                _status.Text = Tr("正在写入备份…");
                await service.CreateInstanceBackupAsync(instance.Id, path, _saves.IsChecked == true, _cancel.Token);
                _status.Text = Tr("备份已保存：") + path;
            }));
            _controls.Children.Add(actions);
        }
        _inPlace = ActionButton(Tr("确认还原当前实例"), async () =>
        {
            var result = await service.RestoreInstanceInPlaceAsync(_instance!.Id, _preview!, _cancel.Token);
            _status.Text = result.PreviousDirectory is { } previous ? Tr("已还原当前实例。替换前的目录保存在 ") + previous : Tr("已在原登记路径重建实例。");
            _restore.IsVisible = false;
        });
        _controls.Children.Add(ActionButton(Tr("选择备份并预览…"), async () =>
        {
            var file = (await StorageProvider.OpenFilePickerAsync(new() { Title = Tr("选择 Wonder 实例备份"), FileTypeFilter = [BackupType] })).FirstOrDefault();
            if (file?.TryGetLocalPath() is not { } path) return;
            await PreviewAsync(path);
        }));
        _restore.Children.Add(_previewText);
        _restore.Children.Add(_copyTarget);
        _name.TextChanged += (_, _) => ShowCopyTarget();
        _folder.TextChanged += (_, _) => ShowCopyTarget();
        ScrollViewer.SetHorizontalScrollBarVisibility(_filePaths, ScrollBarVisibility.Auto);
        AutomationProperties.SetName(_filePaths, Tr("备份内的相对文件路径"));
        _fileDetails.Content = _filePaths;
        _restore.Children.Add(_fileDetails);
        var restoreActions = new WrapPanel();
        restoreActions.Children.Add(ActionButton(Tr("确认还原到新目录"), async () =>
        {
            var copy = await service.RestoreInstanceBackupAsync(_preview!, Destination(), NameForCopy(), _cancel.Token);
            _status.Text = Tr("已还原到 ") + copy.RootDirectory;
        }));
        restoreActions.Children.Add(_inPlace); _restore.Children.Add(restoreActions);
        _restore.IsVisible = false; _controls.Children.Add(_restore);
        var pane = new StackPanel { Spacing = 12, Margin = new Thickness(20) };
        pane.Children.Add(_controls); pane.Children.Add(_status);
        AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);
        pane.Children.Add(PageStyles.Button(Tr("关闭"), Tr("关闭克隆与备份"), Close));
        Content = new ScrollViewer { Content = pane };
        Closed += (_, _) => _cancel.Cancel();
    }

    internal static Task ShowAsync(Window owner, InstanceService service, GameInstance? instance) =>
        new InstanceBackupWindow(service, instance) { FontFamily = owner.FontFamily }.ShowDialog(owner);

    internal async Task PreviewAsync(string path)
    {
        _preview = null; _restore.IsVisible = false; _fileDetails.IsExpanded = false; _filePaths.ItemsSource = null;
        var preview = await _service.PreviewInstanceBackupAsync(path, _cancel.Token);
        _preview = preview;
        _name.Text = preview.Name + Tr(" 副本");
        _filePaths.ItemsSource = preview.FilePaths;
        _previewText.Text = TrFormat($"备份实例：{preview.Name} · {preview.VersionId}\n{preview.CreatedAt.LocalDateTime:g} · {preview.FileCount} 个文件 · {preview.Bytes / 1048576d:N1} MiB\n") +
            (preview.IncludesSaves ? Tr("已包含存档。") : Tr("未包含存档。原位还原将保留当前 saves 目录中的世界。")) + "\n" + preview.ArchivePath;
        _inPlace.IsVisible = _instance is not null && _service.CanRestoreInPlace(_instance.Id, preview);
        if (_inPlace.IsVisible) _previewText.Text += Directory.Exists(_instance!.RootDirectory)
            ? TrFormat($"\n原位还原目标：{_instance.Name} · {_instance.RootDirectory}。替换前的完整目录会保留在旁边。")
            : TrFormat($"\n将按原实例 {_instance.Name} 的 ID 重建已缺失的目录：{_instance.RootDirectory}");
        ShowCopyTarget();
        _restore.IsVisible = true; _status.Text = Tr("请核对备份内容与目标后确认。");
    }

    private void ShowCopyTarget()
    {
        try { _copyTarget.Text = Tr("新副本目录：") + Destination(); }
        catch (ArgumentException) { _copyTarget.Text = Tr("还原为新副本时，请在上方填写名称并选择父目录。"); }
    }

    private Button ActionButton(string label, Func<Task> action) => PageStyles.Button(label, label, () => UiOperation.Start(async () =>
    {
        if (!_controls.IsEnabled) return;
        _controls.IsEnabled = false; _status.Text = Tr("正在处理…");
        try { await action(); if (_status.Text == Tr("正在处理…")) _status.Text = ""; }
        catch (OperationCanceledException) when (_cancel.IsCancellationRequested) { }
        catch (Exception ex) { _status.Text = ex.Message; }
        finally { _controls.IsEnabled = true; }
    }));

    private string NameForCopy() => string.IsNullOrWhiteSpace(_name.Text) ? throw new ArgumentException(Tr("请输入新实例名称。")) : _name.Text.Trim();
    private string Destination()
    {
        var name = NameForCopy();
        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name is "." or ".." || name.Contains('\\') || name.Contains('/'))
            throw new ArgumentException(Tr("新实例名称必须能用作文件夹名称。"));
        if (!Path.IsPathFullyQualified(_folder.Text ?? "")) throw new ArgumentException(Tr("请先选择新实例的父目录。"));
        return Path.Combine(_folder.Text!, name);
    }
}
