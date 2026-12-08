// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Wonder.Application;
using Wonder.Core;
using Wonder.UI.Avalonia;
using static Wonder.Core.LauncherText;

namespace Wonder.Desktop.Components;

/// <summary>
/// The instance panel as a corner composition. The base stays transparent so the functional area shows through; only
/// the controls carry surfaces and feedback. The management button sits at the bottom right of the assigned slot, the
/// quick selector directly above it. Both use the Card width and Bar height at the current component scale.
/// </summary>
internal sealed class InstanceCornerPanel : EditablePanel, IDisposable
{
    private readonly ComponentPresentationContext _context;
    private readonly InstanceService _service;
    private readonly Action<string, InstanceContentKind>? _browseResources;
    private readonly Size _entrySize;
    private readonly PanelBackground _backdrop;
    private readonly GlassButton _manage = new(9, new Thickness(12, 0));
    private readonly TextBlock _manageLabel = new() { FontSize = 12, FontWeight = FontWeight.SemiBold, MaxLines = 1,
        TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly Control _manageGlyph = PanelGlyphs.Manage();
    private readonly InstanceQuickSelect _quick = new();
    private readonly GlassButton _actions = new(8, new Thickness(0)) { Quiet = true };
    private CornerPlan _plan;
    private bool _disposed;

    internal InstanceCornerPanel(ComponentPresentationContext context, InstanceService service, Size entrySize,
        Action<string, InstanceContentKind>? browseResources = null) : base(context)
    {
        _context = context;
        _service = service;
        _browseResources = browseResources;
        _entrySize = entrySize;
        Background = null;
        ClipToBounds = true;

        _backdrop = new PanelBackground(context);
        // The corner plan places and sizes the background button itself.
        _backdrop.Button.Margin = new Thickness(0);
        _backdrop.Button.Width = _backdrop.Button.Height = double.NaN;
        // Stretch into the planned square, so it matches the actions button beside it instead of shrinking to its glyph.
        _backdrop.Button.HorizontalAlignment = HorizontalAlignment.Stretch;
        _backdrop.Button.VerticalAlignment = VerticalAlignment.Stretch;
        Children.Add(_backdrop.Layer);
        AddPart("background", _backdrop.Button);

        AddPart("instance-icon", _quick.Frame);
        AddPart("instance-picker", _quick.Selector);
        Children.Add(_quick.Menu);
        _quick.Selected += id => context.Invoke("select", id);

        _manage.Content = _manageLabel;
        AutomationProperties.SetName(_manage, Tr("打开实例管理"));
        ToolTip.SetTip(_manage, Tr("打开实例管理窗口：登记目录、编辑启动设置与资源"));
        _manage.Click += (_, _) => context.Invoke("manage");
        AddPart("manage", _manage);

        _actions.HorizontalContentAlignment = HorizontalAlignment.Center;
        _actions.Content = PanelGlyphs.More(14);
        AutomationProperties.SetName(_actions, Tr("实例操作"));
        ToolTip.SetTip(_actions, Tr("启动设置、资源管理、检查修复与游戏目录"));
        _actions.Click += (_, _) => OpenActions();
        AddPart("actions", _actions);

        context.ScaleChanged += ScaleChanged;
        Refresh();
    }

    internal CornerPlan Plan => _plan;
    internal GlassButton ManageButton => _manage;
    internal GlassButton BackgroundButton => _backdrop.Button;
    internal PanelBackground Backdrop => _backdrop;
    internal InstanceQuickSelect Quick => _quick;
    internal bool HasBackground => _backdrop.HasImage;
    internal GlassButton ActionsButton => _actions;

    private void ScaleChanged() => InvalidateArrange();

    internal void Refresh()
    {
        if (_disposed) return;
        var catalog = _service.Catalog;
        var directory = _service.SelectedGameDirectory;
        var available = catalog.Instances.Where(item => WonderPath.Comparer.Equals(item.GameDirectoryGroup, directory)).ToArray();
        var placeholder = directory is null ? Tr("尚未选择游戏目录") : available.Length == 0 ? Tr("此目录没有实例") : Tr("选择此目录中的实例");
        _quick.Update(available, catalog.SelectedInstanceId, placeholder,
            !_context.IsPreview && !_service.IsBusy && !_service.IsReadBlocked);
        _manage.IsEnabled = !_context.IsPreview;
        _actions.IsEnabled = !_context.IsPreview;
        _backdrop.Refresh();
    }

    private void OpenActions()
    {
        if (_context.IsPreview || _disposed) return;
        BuildActionsMenu().ShowAt(_actions);
    }

    /// <summary>Every item of a menu and its submenus, depth first.</summary>
    internal static IEnumerable<MenuItem> MenuItems(MenuFlyout menu) => Flatten(menu.Items);

    private static IEnumerable<MenuItem> Flatten(IEnumerable<object?> items) =>
        items.OfType<MenuItem>().SelectMany(item => new[] { item }.Concat(Flatten(item.Items)));

    /// <summary>The instance actions menu, built from the current selection each time it opens.</summary>
    internal MenuFlyout BuildActionsMenu()
    {
        var directory = _service.SelectedGameDirectory;
        var directories = _service.Catalog.GameDirectories;
        var canEdit = SelectedForAction() is not null;
        var flyout = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedLeft };
        MenuItem Item(string header, string name, bool enabled, Action run)
        {
            var item = new MenuItem { Header = header, IsEnabled = enabled };
            AutomationProperties.SetName(item, name);
            item.Click += (_, _) => run();
            return item;
        }
        flyout.Items.Add(Item(Tr("启动设置"), Tr("编辑所选实例的启动设置"), canEdit, () => OpenDetails(InstanceDetailPage.LaunchSettings)));
        flyout.Items.Add(Item(Tr("资源管理"), Tr("管理所选实例的资源"), canEdit, () => OpenDetails(InstanceDetailPage.Resources)));
        flyout.Items.Add(Item(Tr("检查并修复"), Tr("检查并修复所选实例"), canEdit && _service.CanRepair, OpenRepair));
        flyout.Items.Add(new Separator());
        flyout.Items.Add(Item(Tr("重新扫描"), Tr("重新扫描当前游戏目录"), CanManageSelection && directory is not null,
            () => _context.Invoke("rescan-directory")));
        var directoryMenu = new MenuItem { Header = Tr("切换游戏目录"), IsEnabled = directories.Count > 0 };
        AutomationProperties.SetName(directoryMenu, Tr("切换游戏目录"));
        foreach (var path in directories)
        {
            var name = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            var entry = Item(string.IsNullOrEmpty(name) ? path : name, path, true, () => _context.Invoke("select-directory", path));
            entry.FontWeight = WonderPath.Comparer.Equals(path, directory) ? FontWeight.SemiBold : FontWeight.Normal;
            ToolTip.SetTip(entry, path);
            directoryMenu.Items.Add(entry);
        }
        flyout.Items.Add(directoryMenu);
        return flyout;
    }

    private bool CanManageSelection => !_context.IsPreview && !_disposed && !_service.IsReadBlocked && !_service.IsBusy;

    private GameInstance? SelectedForAction() =>
        CanManageSelection && _service.SelectedInstance is { } instance &&
        WonderPath.Comparer.Equals(instance.GameDirectoryGroup, _service.SelectedGameDirectory) ? instance : null;

    private void OpenDetails(InstanceDetailPage page)
    {
        if (SelectedForAction() is not { } instance || TopLevel.GetTopLevel(this) is not Window owner) return;
        InstanceDetailsWindow.Open(owner, _service, instance, page, this.FindAncestorOfType<ComponentView>()?.Item, _browseResources);
    }

    private void OpenRepair()
    {
        if (_service.CanRepair && SelectedForAction() is { } instance && TopLevel.GetTopLevel(this) is Window owner)
            UiOperation.Start(() => InstanceRepairWindow.ShowAsync(owner, _service, instance));
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (var child in Children) child.Measure(availableSize);
        return default;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        _plan = PanelCornerLayout.Plan(finalSize, _entrySize * _context.Scale);
        _backdrop.Layer.Arrange(new Rect(finalSize));
        ArrangePart(_backdrop.Button, _plan.Background, finalSize);
        ArrangePart(_actions, _plan.Actions, finalSize);
        _quick.Frame.IsVisible = _plan.ShowFrame;
        ArrangePart(_quick.Frame, _plan.ShowFrame ? _plan.Frame : default, finalSize);
        var selector = ArrangePart(_quick.Selector, _plan.Selector, finalSize);
        // The menu anchors on the selector; its zero-size host only has to live inside this panel for the theme.
        _quick.Menu.Arrange(new Rect(selector.TopLeft, new Size()));
        ArrangePart(_manage, _plan.Manage, finalSize);
        // In the compact row the management button becomes a square: a glyph that keeps its accessible name.
        Control manageContent = _plan.Compact ? _manageGlyph : _manageLabel;
        if (!ReferenceEquals(_manage.Content, manageContent)) _manage.Content = manageContent;
        _manageLabel.Text = Tr("管理实例");
        _manageLabel.FontSize = Math.Clamp(_plan.Manage.Height * .27, 10, 15);
        _manageGlyph.Width = _manageGlyph.Height = Math.Clamp(_plan.Manage.Height * .5, 10, 18);
        ArrangeEditor(finalSize);
        return finalSize;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _context.ScaleChanged -= ScaleChanged;
        _quick.Dispose();
        _backdrop.Dispose();
    }
}
