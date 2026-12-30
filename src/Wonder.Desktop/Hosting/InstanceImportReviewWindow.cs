// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Wonder.Core;
using static Wonder.Core.LauncherText;

namespace Wonder.Desktop.Hosting;

internal sealed class InstanceImportReviewWindow : ToolWindow
{
    internal InstanceImportReviewWindow(ImportPreview preview, InstanceCatalog catalog)
    {
        Title = Tr("确认导入实例");
        Width = 760; Height = 600; MinWidth = 490; MinHeight = 330;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        PageStyles.ApplyWindowTheme(this);
        WonderMark.ApplyIcon(this);
        var page = new Grid { RowDefinitions = new("Auto,*,Auto"), RowSpacing = 16, Margin = new Thickness(24) };
        var header = new StackPanel { Spacing = 6 };
        header.Children.Add(PageStyles.PageTitle(Title));
        header.Children.Add(PageStyles.Hint(Tr("只登记勾选的档案。相同档案有多个来源时只选一个。")));
        page.Children.Add(header);
        var rows = new StackPanel { Spacing = 10 };
        var scroll = new ScrollViewer { Content = rows, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        Grid.SetRow(scroll, 1);
        page.Children.Add(scroll);
        var status = PageStyles.Hint();
        var choices = new List<(ImportChoice Choice, CheckBox Select)>();
        var duplicates = preview.Choices.GroupBy(x => x.Instance.Id)
            .Where(group => group.Count() > 1).Select(group => group.Key).ToHashSet();
        foreach (var choice in preview.Choices)
        {
            var item = choice.Instance;
            var duplicate = duplicates.Contains(item.Id);
            var check = new CheckBox { Content = item.Name, IsChecked = !duplicate };
            AutomationProperties.SetName(check, item.Name);
            choices.Add((choice, check));
            var card = new StackPanel { Spacing = 5 };
            card.Children.Add(check);
            card.Children.Add(PageStyles.Body(choice.Source + "   ·   " + item.VersionLabel));
            card.Children.Add(PageStyles.Hint(item.DefaultGameDirectory));
            if (duplicate) card.Children.Add(PageStyles.Error(Tr("同一档案存在多个候选。")));
            if (catalog.Instances.Any(x => x.Id == item.Id)) card.Children.Add(PageStyles.Hint(Tr("将刷新现有登记，保留本机设置。")));
            rows.Children.Add(PageStyles.Card(card));
        }
        foreach (var notice in preview.Notices.Take(30)) rows.Children.Add(PageStyles.Error(notice));
        var footer = new StackPanel { Spacing = 8 };
        var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = Tr("取消");
        actions.Children.Add(PageStyles.Button(cancel, cancel, () => Close(null)));
        var confirm = Tr("登记所选实例");
        var submit = PageStyles.Button(confirm, confirm, () =>
        {
            var selected = choices.Where(c => c.Select.IsChecked == true).Select(c => c.Choice).ToArray();
            if (selected.Any(row => row.Slot?.Revoked == true))
            {
                status.Text = Tr("识别器已更换或停用，请重新选择目录。");
                return;
            }
            if (selected.Length != 0 && selected.DistinctBy(x => x.Instance.Id).Count() == selected.Length)
                Close(selected);
        });
        submit.Background = Palette.Accent;
        submit.Foreground = Palette.OnAccent;
        actions.Children.Add(submit);
        footer.Children.Add(status);
        footer.Children.Add(actions);
        Grid.SetRow(footer, 2);
        page.Children.Add(footer);
        Content = page;
        foreach (var entry in choices) entry.Select.IsCheckedChanged += (_, _) => Update();
        Update();
        void Update()
        {
            var selected = choices.Where(c => c.Select.IsChecked == true).Select(c => c.Choice.Instance.Id).ToArray();
            var hasConflict = selected.Distinct().Count() != selected.Length;
            submit.IsEnabled = !hasConflict && selected.Length > 0;
            status.Text = hasConflict ? Tr("同一档案只能登记一次，请取消重复的选择。") :
                TrFormat($"已选 {selected.Length} 个，共 {choices.Count} 个候选。");
        }
    }
}
