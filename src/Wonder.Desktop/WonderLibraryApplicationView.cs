// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Wonder.Desktop.Components;
using Wonder.Extensibility.Contracts;
using static Wonder.Core.LauncherText;

namespace Wonder.Desktop;

/// <summary>Library-only presentation of one application, including its workspace presence and live operations.</summary>
internal sealed class WonderLibraryApplicationView : Border
{
    private readonly StatusTextBlock _placement = new();
    private int _shortcutCount = -1;
    internal Border DragHandle { get; }
    internal ComponentView Operations { get; }
    internal ComponentRegistration? Registration { get; }

    internal string DisplayTitle { get; }

    public WonderLibraryApplicationView(ComponentDefinition definition, ComponentRegistration? registration, ComponentView operations, bool expanded, Action<bool> expansionChanged,
        Action? newApplication = null, Action? removeApplication = null)
    {
        DisplayTitle = definition.Title;
        Registration = registration;
        Operations = operations;
        Width = 292;
        VerticalAlignment = VerticalAlignment.Top;
        Margin = new Thickness(0, 0, 16, 16);
        CornerRadius = PageStyles.CardRadius;
        this.Bind(BackgroundProperty, this.GetResourceObservable(WonderSurfaceMaterials.CardKey));
        this.Bind(BorderBrushProperty, this.GetResourceObservable(WonderSurfaceMaterials.RimKey));
        BorderThickness = new Thickness(1);
        Padding = new Thickness(16);
        AutomationProperties.SetName(this, definition.Title + Tr(" · 库内应用"));

        var heading = new StackPanel { Spacing = 2 };
        heading.Children.Add(PageStyles.SectionTitle(definition.Title));
        heading.Children.Add(_placement);
        DragHandle = new Border
        {
            Background = Brushes.Transparent, Child = heading,
            Padding = new Thickness(4, 2, 4, 2), Cursor = new Cursor(StandardCursorType.Hand)
        };
        AutomationProperties.SetName(DragHandle, Tr("拖动") + definition.Title);
        ToolTip.SetTip(DragHandle, Tr("拖到功能区创建快捷方式"));

        var toggle = new ToggleButton { IsChecked = expanded, VerticalAlignment = VerticalAlignment.Center };
        var hasAction = newApplication != null || removeApplication != null;
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions(hasAction ? "*,Auto,Auto" : "*,Auto"), ColumnSpacing = 6 };
        header.Children.Add(DragHandle);
        if (newApplication is not null)
        {
            var add = PageStyles.Button(Tr("新建"), TrFormat($"新建独立应用 {definition.Title}"), newApplication, default(Thickness));
            ToolTip.SetTip(add, Tr("新建一份空白应用，单独保存数据。"));
            Grid.SetColumn(add, 1);
            header.Children.Add(add);
        }
        var confirmation = new StackPanel { Spacing = 6, IsVisible = false };
        if (removeApplication is not null)
        {
            var remove = PageStyles.Button(Tr("移除"), TrFormat($"移除独立应用 {definition.Title}"),
                () => confirmation.IsVisible = true, default(Thickness));
            Grid.SetColumn(remove, 1);
            header.Children.Add(remove);
            confirmation.Children.Add(PageStyles.Body(Tr("仅移除这一份应用及其数据，操作无法撤销。请先移除它在工作区的快捷方式。")));
            var options = new WrapPanel();
            options.Children.Add(PageStyles.Button(Tr("取消"), TrFormat($"取消移除 {definition.Title}"), () => confirmation.IsVisible = false));
            options.Children.Add(PageStyles.Button(Tr("确认移除"), TrFormat($"确认移除 {definition.Title}"), () =>
            {
                confirmation.IsVisible = false;
                removeApplication();
            }));
            confirmation.Children.Add(options);
        }
        Grid.SetColumn(toggle, hasAction ? 2 : 1);
        header.Children.Add(toggle);
        var layout = new StackPanel { Spacing = 8 };
        layout.Children.Add(header);
        if (removeApplication is not null) layout.Children.Add(confirmation);
        layout.Children.Add(PageStyles.Hint(definition.Description));
        layout.Children.Add(Operations);
        Child = layout;

        void ShowOperations(bool show)
        {
            Operations.IsVisible = show;
            toggle.Content = show ? Tr("收起") : Tr("展开");
            AutomationProperties.SetName(toggle, (show ? Tr("收起") : Tr("展开")) + definition.Title + Tr("的操作"));
        }
        ShowOperations(expanded);
        toggle.IsCheckedChanged += (_, _) =>
        {
            var show = toggle.IsChecked == true;
            ShowOperations(show);
            expansionChanged(show);
        };
    }

    public void SetShortcutCount(int count)
    {
        if (_shortcutCount == count) return;
        _shortcutCount = count;
        _placement.Text = count == 0 ? Tr("仅在组件库") : TrFormat($"工作区有 {count} 个快捷方式");
        _placement.Tone = count == 0 ? TextTone.Muted : TextTone.Accent;
    }
}
