// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using static Wonder.Core.LauncherText;

namespace Wonder.Desktop;

internal sealed class DirectorySettingsWindow : Window
{
    private bool _working, _closed;

    public DirectorySettingsWindow(string path, Func<string, Task<string?>> move)
    {
        Title = Tr("游戏目录设置 · Wonder Launcher"); Width = 610; Height = 480; MinWidth = 480; MinHeight = 400;
        PageStyles.ApplyWindowTheme(this); WindowStartupLocation = WindowStartupLocation.CenterOwner;
        WonderMark.ApplyIcon(this);
        var layout = new Grid { RowDefinitions = new RowDefinitions("*,Auto"), Margin = new Thickness(24) };
        var content = new StackPanel { Spacing = 12 };
        content.Children.Add(PageStyles.PageTitle(Tr("游戏目录设置")));
        content.Children.Add(PageStyles.Hint(Tr("将实际移动或重命名文件夹，并更新 Wonder 中的实例路径。修改前请关闭使用此目录的游戏和其他启动器。")));

        var current = new StackPanel { Spacing = 6 };
        current.Children.Add(PageStyles.SectionTitle(Tr("当前目录")));
        current.Children.Add(PageStyles.Code(Tr("当前：") + path, selectable: true));
        content.Children.Add(PageStyles.Card(current));

        var parent = new TextBox { Text = Path.GetDirectoryName(path), MaxLength = 32767 }; AutomationProperties.SetName(parent, Tr("目录父路径"));
        var name = new TextBox { Text = Path.GetFileName(path), MaxLength = 120 }; AutomationProperties.SetName(name, Tr("目录昵称"));
        var preview = PageStyles.Body("", TextTone.Accent);
        var error = PageStyles.Error();
        // Moving a directory is not the place to make people type an absolute path from memory.
        var browse = PageStyles.Button(Tr("浏览…"), Tr("选择父目录"), () => { });
        browse.Margin = new Thickness(0);
        browse.Click += (_, _) => UiOperation.Start(async () =>
        {
            if (StorageProvider.CanPickFolder)
            {
                var picked = (await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = Tr("选择新的父目录"), AllowMultiple = false })).FirstOrDefault()?.TryGetLocalPath();
                if (!_closed && !_working && !string.IsNullOrWhiteSpace(picked)) parent.Text = picked;
            }
            else error.Text = Tr("当前平台不支持目录选择，请手动填写完整路径。");
        }, () => _closed || _working);
        var parentRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,8,Auto") };
        parentRow.Children.Add(parent);
        Grid.SetColumn(browse, 2); parentRow.Children.Add(browse);
        var moveTo = new StackPanel { Spacing = 12 };
        moveTo.Children.Add(PageStyles.SectionTitle(Tr("移动到新位置")));
        var parentField = new StackPanel { Spacing = 6 };
        parentField.Children.Add(PageStyles.Label(Tr("父目录路径"))); parentField.Children.Add(parentRow);
        moveTo.Children.Add(parentField);
        var nameField = new StackPanel { Spacing = 6 };
        nameField.Children.Add(PageStyles.Label(Tr("目录昵称（实际文件夹名）"))); nameField.Children.Add(name);
        moveTo.Children.Add(nameField);
        moveTo.Children.Add(preview);
        moveTo.Children.Add(error);
        content.Children.Add(PageStyles.Card(moveTo));

        string Target()
        {
            var folderName = name.Text ?? ""; var parentPath = parent.Text ?? "";
            if (string.IsNullOrWhiteSpace(folderName) || folderName is "." or ".." || folderName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || folderName.EndsWith('.') || folderName.EndsWith(' '))
                throw new ArgumentException(Tr("目录昵称必须是有效的单个文件夹名称。"));
            if (!Path.IsPathFullyQualified(parentPath)) throw new ArgumentException(Tr("父目录必须填写完整路径。"));
            return Path.GetFullPath(Path.Combine(parentPath, folderName));
        }
        void Preview()
        {
            try { preview.Text = Tr("修改后：") + Target(); }
            catch (Exception error) when (error is ArgumentException or PathTooLongException or NotSupportedException)
            { preview.Text = Tr("请填写有效的目录路径和昵称。"); }
        }
        parent.PropertyChanged += (_, e) => { if (e.Property == TextBox.TextProperty) Preview(); }; name.PropertyChanged += (_, e) => { if (e.Property == TextBox.TextProperty) Preview(); }; Preview();
        layout.Children.Add(new ScrollViewer { Content = content, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled });
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 10, Margin = new Thickness(0, 16, 0, 0) };
        var cancel = new Button { Content = Tr("取消") }; AutomationProperties.SetName(cancel, Tr("取消目录修改")); cancel.Click += (_, _) => Close(false);
        var save = new Button { Content = Tr("保存并修改文件夹") }; AutomationProperties.SetName(save, Tr("保存目录设置"));
        save.Click += (_, _) => UiOperation.Start(async () =>
        {
            if (_working) return;
            _working = true; save.IsEnabled = cancel.IsEnabled = parent.IsEnabled = name.IsEnabled = browse.IsEnabled = false;
            try
            {
                var problem = await move(Target());
                if (problem is null) { _working = false; Close(true); return; }
                error.Text = problem;
            }
            catch (Exception ex) { error.Text = ex.Message; }
            finally { _working = false; save.IsEnabled = cancel.IsEnabled = parent.IsEnabled = name.IsEnabled = browse.IsEnabled = true; }
        });
        actions.Children.Add(cancel); actions.Children.Add(save); Grid.SetRow(actions, 1); layout.Children.Add(actions); Content = layout;
        Closing += (_, e) => { if (_working) e.Cancel = true; };
        Closed += (_, _) => _closed = true;
        KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Escape && !_working) { Close(false); e.Handled = true; } };
    }
}
