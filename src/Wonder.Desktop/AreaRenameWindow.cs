// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using static Wonder.Core.LauncherText;

namespace Wonder.Desktop;

internal sealed class AreaRenameWindow : Window
{
    public AreaRenameWindow(string title)
    {
        Title = Tr("重命名功能区");
        Width = 440;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        PageStyles.ApplyWindowTheme(this);
        WonderMark.ApplyIcon(this);

        var body = new StackPanel { Margin = new Thickness(24), Spacing = 10 };
        body.Children.Add(PageStyles.SectionTitle(Tr("功能区名称")));
        var input = new TextBox { Text = title, PlaceholderText = Tr("输入功能区名称"), AcceptsReturn = false };
        AutomationProperties.SetName(input, Tr("功能区名称"));
        body.Children.Add(input);
        body.Children.Add(PageStyles.Hint(Tr("1–120 个字符，名称随布局自动保存。")));
        var error = PageStyles.Error();
        error.MinHeight = 18;
        AutomationProperties.SetName(error, Tr("名称校验提示"));
        body.Children.Add(error);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 10 };
        var cancel = new Button { Content = Tr("取消"), IsCancel = true };
        var save = new Button { Content = Tr("保存"), IsDefault = true };
        cancel.Click += (_, _) => Close();
        save.Click += (_, _) =>
        {
            var name = input.Text?.Trim() ?? "";
            if (name.Length == 0) error.Text = Tr("请输入功能区名称，不能只包含空格。");
            else if (name.Length > 120) error.Text = Tr("名称不能超过 120 个字符。");
            else if (name.Any(character => char.IsControl(character) || character is '\u2028' or '\u2029')) error.Text = Tr("名称须为单行，不能包含换行或控制字符。");
            else { Close(name); return; }
            input.Focus();
        };
        input.TextChanged += (_, _) => error.Text = "";
        actions.Children.Add(cancel);
        actions.Children.Add(save);
        body.Children.Add(actions);
        Content = body;
        Opened += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            input.Focus();
            input.SelectAll();
        });
    }
}
