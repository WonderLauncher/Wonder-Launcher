// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Wonder.Workspace;
using Wonder.Desktop.Components;
using Wonder.Extensibility.Contracts;
using static Wonder.Core.LauncherText;

namespace Wonder.Desktop;

internal sealed class AreaView : Border, IDisposable
{
    public const double HeaderHeight = 46;
    public const double Inset = 14;
    private const int EditingPanelZIndex = 1000;
    public Area Area { get; }
    public Dictionary<string, ComponentView> Components { get; } = new();
    private readonly Canvas _canvas;
    internal PluginBoardRegistration? BoardRegistration { get; private set; }
    internal PluginBoardView? BoardView { get; private set; }
    private TextBlock? _placeholder;
    private readonly TextBlock _title;
    private readonly TextBlock _hint;
    private readonly TextBlock _number;
    private readonly WorkspaceCenterOverlay _centerOverlay;
    private readonly WorkspaceGridOverlay _gridOverlay;
    private readonly ComponentHost _host;
    private readonly Button _panelSwitch = new() { IsVisible = false, VerticalAlignment = VerticalAlignment.Center };
    private ComponentItem[] _panels = [];
    private string? _activePanelId;
    private double _scale = 1;
    private DefaultHomeLayout? _homeLayout;
    private int _componentOpacityPercent = 100;
    internal ComponentPositionMode PositionMode { get; set; }

    public AreaView(Area area, int index, ComponentHost host, bool showNumber = false)
    {
        Area = area;
        _host = host;
        Background = WonderMaterials.FrostedPanel;
        BorderBrush = WonderMaterials.GlassRim;
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(16);
        ClipToBounds = true;
        var grid = new Grid { RowDefinitions = new RowDefinitions("46,*") };
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto"), Margin = new Thickness(17, 0, 17, 0), Background = Brushes.Transparent };
        _number = new TextBlock { FontFamily = new FontFamily("Cascadia Mono,Consolas,monospace"), Foreground = Palette.Muted, FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0), IsVisible = showNumber };
        _title = new TextBlock { FontSize = 14, FontWeight = FontWeight.SemiBold, Foreground = Palette.Text, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 10, 0) };
        _hint = new TextBlock { Text = "⠿", FontSize = 18, Foreground = Palette.Muted, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(_title, 1);
        Grid.SetColumn(_panelSwitch, 2);
        Grid.SetColumn(_hint, 3);
        AutomationProperties.SetName(_panelSwitch, Tr("切换功能区面板"));
        _panelSwitch.Click += (_, _) =>
        {
            var next = (ActivePanelIndex + 1) % Math.Max(1, PanelCount);
            var id = _activePanelId = BoardView is not null && next == 0 ? null : _panels[next - BoardSlots].Id;
            (Parent as WorkspaceView)?.InvalidateArrange();
            // Only an explicit page turn gets a fade. Resizing, restoring a workspace and drag selection stay direct.
            if (id is not null && WonderMotion.DecorationsEnabled)
                Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    if (_activePanelId == id && _panelSwitch.IsVisible && Components.TryGetValue(id, out var view))
                        view.ShowPage();
                }, Avalonia.Threading.DispatcherPriority.Loaded);
        };
        header.Children.Add(_number);
        header.Children.Add(_title);
        header.Children.Add(_panelSwitch);
        header.Children.Add(_hint);
        ToolTip.SetTip(header, Tr("长按顶边栏拖动：目标边缘上下左右摆放，中央交换位置"));
        _canvas = new Canvas { ClipToBounds = true, Margin = new Thickness(Inset, 0, Inset, Inset) };
        Grid.SetRow(_canvas, 1);
        grid.Children.Add(header);
        _gridOverlay = new WorkspaceGridOverlay { IsVisible = false, IsHitTestVisible = false, Opacity = .55, Margin = new Thickness(Inset, 0, Inset, Inset) };
        Grid.SetRow(_gridOverlay, 1);
        grid.Children.Add(_gridOverlay);
        grid.Children.Add(_canvas);
        _centerOverlay = new WorkspaceCenterOverlay(area) { IsVisible = false, IsHitTestVisible = false };
        Grid.SetRow(_centerOverlay, 1);
        grid.Children.Add(_centerOverlay);
        Child = grid;
        RefreshContents(index);
    }

    internal void SetBoard(PluginBoardRegistration? registration, Action dismiss)
    {
        if (ReferenceEquals(registration, BoardRegistration)) return;
        var grid = (Grid)Child!;
        if (BoardView is { } previous)
        {
            previous.Dispose();
            grid.Children.Remove(previous);
            BoardView = null;
        }
        BoardRegistration = registration;
        if (registration is null) return;
        var board = new PluginBoardView(registration) { Focusable = true };
        BoardView = board;
        Grid.SetRow(board, 1);
        grid.Children.Insert(grid.Children.IndexOf(_gridOverlay), board);
        board.Dismissed += dismiss;
        board.Open();
    }

    internal void RefreshContents(int index, IReadOnlySet<string>? changedDefinitions = null)
    {
        RefreshPanelSlots();
        _number.Text = (index + 1).ToString("00");
        if (_title.Text != Area.Title)
        {
            _title.Text = Area.Title;
            ToolTip.SetTip(_title, Area.Title + Tr("\n右键可重命名功能区"));
        }
        var current = Area.Components.ToHashSet();
        foreach (var view in Components.Values.ToArray())
        {
            if (current.Contains(view.Item) && view.BoundApplication == view.Item.Application &&
                changedDefinitions?.Contains(view.Item.DefinitionId) != true) continue;
            Components.Remove(view.Item.Id);
            view.Dispose();
            _canvas.Children.Remove(view);
        }
        var empty = Area.Components.Count == 0 && BoardView is null;
        if (empty && _placeholder is null)
        {
            _placeholder = new TextBlock { Text = Tr("右键打开组件库，或拖入组件"), FontSize = 12, Foreground = Palette.Muted, IsHitTestVisible = false };
            Canvas.SetLeft(_placeholder, 10);
            Canvas.SetTop(_placeholder, 12);
            _canvas.Children.Add(_placeholder);
        }
        else if (!empty && _placeholder is not null)
        {
            _canvas.Children.Remove(_placeholder);
            _placeholder = null;
        }
        for (var i = 0; i < Area.Components.Count; i++)
        {
            var item = Area.Components[i];
            if (!Components.TryGetValue(item.Id, out var view))
            {
                view = new ComponentView(item, _host);
                view.SetScale(_scale);
                view.ApplyOpacity(_componentOpacityPercent);
                view.SetAreaPresentation(Area.SidebarEdge != SidebarEdge.None, Bounds.Width > 0 ? Bounds.Width : double.NaN);
                Components.Add(item.Id, view);
                _canvas.Children.Insert(i, view);
            }
            else if (_canvas.Children[i] != view)
                _canvas.Children.Move(_canvas.Children.IndexOf(view), i);
        }
    }

    public void ShowNumber(bool visible) => _number.IsVisible = visible;

    internal void ApplyComponentOpacity(int percent)
    {
        _componentOpacityPercent = percent;
        foreach (var view in Components.Values) view.ApplyOpacity(percent);
    }

    internal IEnumerable<ComponentView> ComponentsInHitOrder() =>
        _canvas.Children.OfType<ComponentView>().Reverse().OrderByDescending(view => view.ZIndex);

    public void ShowCenter(bool visible) => _centerOverlay.IsVisible = visible;

    public void ShowGrid(bool visible) => _gridOverlay.IsVisible = visible;

    private int BoardSlots => BoardView is null ? 0 : 1;
    private int PanelCount => _panels.Length + BoardSlots;
    private int ActivePanelIndex => _activePanelId is null ? 0 :
        Math.Max(0, Array.FindIndex(_panels, item => item.Id == _activePanelId) + BoardSlots);

    internal void RefreshPanelSlots()
    {
        _panels = Area.Components.Where(item => item.LayoutMode == ComponentLayoutMode.Fill).ToArray();
        if (!_panels.Any(item => item.Id == _activePanelId)) _activePanelId = null;
    }

    internal void SelectPanel(ComponentItem? item)
    {
        _activePanelId = item?.Id;
        (Parent as WorkspaceView)?.InvalidateArrange();
    }

    private static WonderPanelLayout PanelLayout(Size size, int count) => new(new LayoutRect(Inset + 1, HeaderHeight + 1,
        Math.Max(0, size.Width - 2 * (Inset + 1)), Math.Max(0, size.Height - HeaderHeight - Inset - 2)), count);

    internal Rect? PanelBounds(ComponentItem item, Size areaSize)
    {
        if (Area.SidebarEdge != SidebarEdge.None || item.LayoutMode != ComponentLayoutMode.Fill) return null;
        var index = Array.IndexOf(_panels, item);
        var incoming = index < 0;
        var layout = PanelLayout(areaSize, PanelCount + (incoming ? 1 : 0));
        var slot = layout.Slot(incoming ? PanelCount : index + BoardSlots);
        var bounds = new Rect(slot.X, slot.Y, slot.Width, slot.Height);
        if (_host.Registry.ResolveVariant(item.DefinitionId, item.RequestedVariant, sidebar: false).Variant == ComponentVariant.Panel)
            return bounds;

        // Keep the page and its position in the tiled layout. A card used as a
        // fallback keeps its own aspect ratio instead of becoming a stretched panel.
        var definition = _host.GetDefinition(item);
        var scale = Math.Min(_scale, Math.Min(bounds.Width / definition.Width, bounds.Height / definition.Height));
        var fallback = new Rect(0, 0, definition.Width * scale, definition.Height * scale);
        return bounds.CenterRect(fallback);
    }

    internal bool IsPanelSwitcher(Visual? source) => source == _panelSwitch ||
        source is not null && Avalonia.VisualTree.VisualExtensions.IsVisualAncestorOf(_panelSwitch, source);

    public void SetScale(double scale)
    {
        if (_scale == scale) return;
        _scale = scale;
        _gridOverlay.Unit = Wonder.Extensibility.Contracts.ComponentGrid.Unit * scale;
        _gridOverlay.InvalidateVisual();
        foreach (var component in Components.Values) component.SetScale(scale);
    }

    public void SetRuntimeVisible(bool visible)
    {
        if (GetValue(PluginBoardView.HostVisibleProperty) != visible)
            SetValue(PluginBoardView.HostVisibleProperty, visible);
        foreach (var view in Components.Values) view.SetRuntimeVisible(visible);
    }

    public void Dispose()
    {
        BoardView?.Dispose();
        foreach (var view in Components.Values) view.Dispose();
    }

    public void Highlight(bool source, bool target, bool pending = false, AreaPlacement? placement = null)
    {
        BorderBrush = source || target || pending ? WonderMaterials.ActiveGlassRim : WonderMaterials.GlassRim;
        Background = target && placement is null ? Palette.Active : WonderMaterials.FrostedPanel;
        Opacity = source ? .65 : 1;
        _hint.Text = target ? placement switch
        {
            AreaPlacement.Top => Tr("放在上方"), AreaPlacement.Bottom => Tr("放在下方"),
            AreaPlacement.Left => Tr("放在左侧"), AreaPlacement.Right => Tr("放在右侧"), _ => Tr("松开交换")
        } : source ? Tr("拖动中") : pending ? Tr("按住…") : "⠿";
        _hint.FontSize = source || target || pending ? 11 : 18;
    }

    public Rect ComponentRect(ComponentView view, Size areaSize)
    {
        var panel = PanelBounds(view.Item, areaSize);
        var home = _homeLayout;
        var isTool = home.HasValue && !panel.HasValue;
        var scale = isTool ? home!.Value.Scale : _scale;
        if (view.PresentationScale != scale) view.SetScale(scale);
        view.SetAreaPresentation(Area.SidebarEdge != SidebarEdge.None, areaSize.Width, panel?.Size,
            isTool && home!.Value.Icons ? ComponentVariant.Icon : null);
        if (panel.HasValue)
        {
            if (view.PanelEditor is LaunchPanel launch) launch.ReserveHeader(home?.LaunchTop ?? 0);
            return panel.Value;
        }
        if (isTool)
            return home!.Value.BoundsFor(view.Item.DefinitionId).Translate(new Vector(Inset + 1, HeaderHeight + 1));
        var margin = ShortcutMargin(view.EffectiveVariant, _host.GetDefinition(view.Item).Desktop);
        var footprint = view.Footprint;
        var centerRect = ComponentRect(areaSize, footprint, view.Item.X + Area.CenterX, view.Item.Y + Area.CenterY, margin);
        if (!UsesBorderPosition(view.Item)) return centerRect;
        var travel = BorderTravel(areaSize, footprint, margin);
        var border = view.Item.BorderPosition ?? ToBorderPosition(travel, centerRect.Position);
        return new Rect(travel.X + travel.Width * border.X, travel.Y + travel.Height * border.Y, footprint.Width, footprint.Height);
    }

    internal static Rect ComponentRect(Size areaSize, Size size, double offsetX, double offsetY, double? horizontalMargin)
    {
        var position = WorkspaceLayout.FromCenterOffset(areaSize.Width, areaSize.Height, size.Width, size.Height, offsetX, offsetY);
        if (horizontalMargin is { } margin)
        {
            position.X = Math.Clamp(position.X, margin, Math.Max(margin, areaSize.Width - margin - size.Width));
            position.Y = Math.Clamp(position.Y, HeaderHeight + 1, Math.Max(HeaderHeight + 1, areaSize.Height - Inset - 1 - size.Height));
        }
        return new Rect(position.X, position.Y, size.Width, size.Height);
    }

    internal static double? ShortcutMargin(ComponentVariant variant, ComponentDesktopOptions desktop) =>
        variant == ComponentVariant.Compact ? Inset + 1 : desktop.StretchToAreaWidth ? desktop.HorizontalMargin : null;

    public Size GetComponentFootprint(ComponentItem item) => PanelBounds(item, Bounds.Size)?.Size ??
        ComponentView.GetFootprint(_host, item, Bounds.Width, _scale, Area.SidebarEdge != SidebarEdge.None);

    private bool UsesBorderPosition(ComponentItem item) => PositionMode == ComponentPositionMode.BorderProportional &&
        Area.SidebarEdge == SidebarEdge.None && item.LayoutMode == ComponentLayoutMode.Free;

    private static Rect BorderTravel(Size area, Size footprint, double? horizontalMargin)
    {
        var left = horizontalMargin ?? Inset + 1;
        var top = HeaderHeight + 1;
        return new Rect(left, top, Math.Max(0, area.Width - 2 * left - footprint.Width),
            Math.Max(0, area.Height - top - Inset - 1 - footprint.Height));
    }

    private static ComponentBorderPosition ToBorderPosition(Rect travel, Point position, ComponentBorderPosition? previous = null) =>
        new(travel.Width > 0 ? Math.Clamp((position.X - travel.X) / travel.Width, 0, 1) : previous?.X ?? .5,
            travel.Height > 0 ? Math.Clamp((position.Y - travel.Y) / travel.Height, 0, 1) : previous?.Y ?? .5);

    internal static ComponentBorderPosition MakeBorderPosition(Size areaSize, Rect rect, double? horizontalMargin,
        ComponentBorderPosition? previous = null) =>
        ToBorderPosition(BorderTravel(areaSize, rect.Size, horizontalMargin), rect.Position, previous);

    internal bool ReturnToCenterOffsets()
    {
        var changed = false;
        foreach (var view in Components.Values)
        {
            if (view.Item.BorderPosition is null) continue;
            if (UsesBorderPosition(view.Item) && Bounds.Width > 0 && Bounds.Height > 0)
            {
                var rect = ComponentRect(view, Bounds.Size);
                view.Item.X = rect.Center.X - Bounds.Width / 2 - Area.CenterX;
                view.Item.Y = rect.Center.Y - Bounds.Height / 2 - Area.CenterY;
            }
            view.Item.BorderPosition = null;
            changed = true;
        }
        return changed;
    }

    // Only committed area sizes can turn a legacy centre offset into a saved proportion.
    // In particular, a closing rail still presents its compact width on the first frame.
    internal bool SeedBorderPositions(Size size)
    {
        if (PositionMode != ComponentPositionMode.BorderProportional || Area.SidebarEdge != SidebarEdge.None ||
            size.Width <= 2 * (Inset + 1) || size.Height <= HeaderHeight + Inset + 2) return false;
        var changed = false;
        foreach (var view in Components.Values)
        {
            var item = view.Item;
            if (item.BorderPosition is not null || item.LayoutMode != ComponentLayoutMode.Free) continue;
            var variant = _host.Registry.ResolveVariant(item.DefinitionId, item.RequestedVariant, sidebar: false).Variant;
            var margin = ShortcutMargin(variant, _host.GetDefinition(item).Desktop);
            var footprint = ComponentView.GetFootprint(_host, item, size.Width, _scale, sidebar: false);
            var rect = ComponentRect(size, footprint, item.X + Area.CenterX, item.Y + Area.CenterY, margin);
            item.BorderPosition = MakeBorderPosition(size, rect, margin);
            changed = true;
        }
        return changed;
    }

    public void PositionComponents(Size size)
    {
        _gridOverlay.Origin = PositionMode == ComponentPositionMode.BorderProportional && Area.SidebarEdge == SidebarEdge.None
            ? new Point() : new Point(size.Width / 2 + Area.CenterX - Inset - 1, size.Height / 2 + Area.CenterY - HeaderHeight - 1);
        _gridOverlay.InvalidateVisual();
        _centerOverlay.Origin = new Point(size.Width / 2 + Area.CenterX - 1, size.Height / 2 + Area.CenterY - HeaderHeight - 1);
        _centerOverlay.InvalidateVisual();
        var hasPanels = _panels.Length > 0 && Area.SidebarEdge == SidebarEdge.None;
        var layout = PanelLayout(size, Math.Max(1, PanelCount));
        var paged = hasPanels && layout.IsPaged;
        _homeLayout = null;
        if (hasPanels && PanelCount == 1 && PositionMode == ComponentPositionMode.BorderProportional &&
            Parent is WorkspaceView workspace && ReferenceEquals(workspace.Document.Root?.Area, Area) &&
            DefaultHomePreset.HasOriginalPositions(Area))
        {
            var slot = layout.Slot(0);
            if (slot.Width >= 360 && slot.Height >= 200)
                _homeLayout = DefaultHomeLayout.Arrange(new Size(slot.Width, slot.Height), _scale);
        }
        var active = ActivePanelIndex;
        _panelSwitch.IsVisible = paged;
        if (paged)
        {
            var label = TrFormat($"面板 {active + 1}/{PanelCount} ›");
            if (!Equals(_panelSwitch.Content, label)) _panelSwitch.Content = label;
        }
        if (BoardView is { } board)
        {
            board.IsVisible = !paged || active == 0;
            var slot = layout.Slot(0);
            board.Margin = hasPanels ? new Thickness(slot.X - 1, 0, Math.Max(0, size.Width - 1 - slot.X - slot.Width),
                Math.Max(0, size.Height - 1 - slot.Y - slot.Height)) : default;
        }
        foreach (var view in Components.Values)
        {
            var index = hasPanels ? Array.IndexOf(_panels, view.Item) : -1;
            // Free shortcuts retain their own transient emphasis z-order above the fill layer.
            var visible = index < 0 || !paged || index + BoardSlots == active;
            if (!visible && view.PanelEditor is { IsEditing: true } editor) editor.SetEditing(false);
            if (index >= 0) view.ZIndex = view.PanelEditor?.IsEditing == true ? EditingPanelZIndex : -1;
            else if (view.ZIndex is -1 or EditingPanelZIndex) view.ZIndex = 0;
            view.IsVisible = visible;
            var rect = ComponentRect(view, size);
            view.Width = rect.Width;
            view.Height = rect.Height;
            Canvas.SetLeft(view, rect.X - Inset - 1);
            Canvas.SetTop(view, rect.Y - HeaderHeight - 1);
        }
    }
}
