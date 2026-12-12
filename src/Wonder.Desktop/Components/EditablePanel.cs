// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Wonder.UI.Avalonia;
using Wonder.Workspace;
using static Wonder.Core.LauncherText;

namespace Wonder.Desktop.Components;

internal abstract class EditablePanel : Panel
{
    private readonly Dictionary<Control, string> _parts = new();
    private readonly DispatcherTimer _hold = new(DispatcherPriority.Input);
    private readonly Border _handle;
    private readonly PanelEditOutline _outline;
    private ComponentItem? _shortcut;
    private Action? _save;
    private (Control Control, IPointer Pointer, Point Start, Point Origin, int Layer)? _press;
    private Point _position;
    private bool _dragging;

    protected EditablePanel(ComponentPresentationContext context)
    {
        _handle = new Border
        {
            CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1),
            BorderBrush = Palette.LineStrong,
            IsVisible = !context.IsPreview, Cursor = context.IsPreview ? null : new Cursor(StandardCursorType.SizeAll),
            Child = new TextBlock { Text = "⠿", Foreground = Palette.Text, FontSize = 15,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
        };
        ShortcutBackground.Set(_handle, Palette.Surface);
        AutomationProperties.SetName(_handle, Tr("移动面板"));
        ToolTip.SetTip(_handle, Tr("长按此处移动整个面板"));
        _handle.ZIndex = int.MaxValue;
        _outline = new PanelEditOutline(this) { IsVisible = false, IsHitTestVisible = false, ZIndex = int.MaxValue };
        AddPart("drag-handle", _handle);
        Children.Add(_outline);
        _hold.Tick += (_, _) =>
        {
            _hold.Stop();
            if (_press is not { } press) return;
            _dragging = true;
            if (press.Control != _handle) press.Control.ZIndex = 1;
            _outline.InvalidateVisual();
        };
        AddHandler(PointerPressedEvent, Pressed, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerMovedEvent, Moved, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerReleasedEvent, Released, RoutingStrategies.Tunnel, handledEventsToo: true);
        PointerCaptureLost += (_, _) => CancelMove();
        DetachedFromVisualTree += (_, _) => SetEditing(false);
    }

    internal event Action<EditablePanel>? EditingEnded;
    internal bool IsEditing { get; private set; }
    internal Control DragHandle => _handle;

    internal void BindLayout(ComponentItem item, Action? save)
    {
        _shortcut = item;
        _save = save;
        InvalidateArrange();
    }

    protected void AddPart(string id, Control control)
    {
        _parts.Add(control, id);
        Children.Add(control);
    }

    internal bool CanStartDrag(Point position) => !IsEditing && _handle.IsVisible && _handle.Bounds.Contains(position);

    internal void SetEditing(bool editing, int holdMilliseconds = LauncherSettings.DefaultHoldDelayMilliseconds)
    {
        CancelMove();
        var wasEditing = IsEditing;
        IsEditing = editing && _save is not null;
        if (wasEditing && !IsEditing) EditingEnded?.Invoke(this);
        _hold.Interval = TimeSpan.FromMilliseconds(holdMilliseconds);
        _outline.IsVisible = IsEditing;
        ToolTip.SetTip(_handle, IsEditing ? Tr("长按移动拖动点") : Tr("长按此处移动整个面板"));
        Background = IsEditing ? Brushes.Transparent : null;
        InvalidateArrange();
    }

    internal void ResetLayout()
    {
        CancelMove();
        if (_shortcut?.PanelLayout is null) return;
        _shortcut.PanelLayout = null;
        foreach (var part in _parts.Keys)
            if (part != _handle) part.ZIndex = 0;
        InvalidateArrange();
        _save?.Invoke();
    }

    protected Rect ArrangePart(Control control, Rect bounds, Size slot)
    {
        if (bounds.Width > 0 && bounds.Height > 0)
        {
            if (_dragging && _press is { } press && press.Control == control)
                bounds = new Rect(ClampPosition(_position, bounds.Size, slot), bounds.Size);
            else if (_shortcut?.PanelLayout?.TryGetValue(_parts[control], out var placement) == true)
            {
                var x = placement.FromRight ? slot.Width - bounds.Width - placement.X * slot.Width : placement.X * slot.Width;
                var y = placement.FromBottom ? slot.Height - bounds.Height - placement.Y * slot.Height : placement.Y * slot.Height;
                bounds = new Rect(ClampPosition(new Point(x, y), bounds.Size, slot), bounds.Size);
            }
        }
        control.Arrange(bounds);
        return bounds;
    }

    internal static Rect HandleBounds(Size slot)
    {
        var side = Math.Min(24, Math.Max(0, Math.Min(slot.Width, slot.Height) - 8));
        return new Rect(Math.Max(0, slot.Width - side - 4), 4, side, side);
    }

    protected void ArrangeEditor(Size slot)
    {
        ArrangePart(_handle, HandleBounds(slot), slot);
        _outline.Arrange(new Rect(slot));
        if (IsEditing) _outline.InvalidateVisual();
    }

    private static Point ClampPosition(Point point, Size control, Size slot) => new(
        Math.Clamp(point.X, 0, Math.Max(0, slot.Width - control.Width)),
        Math.Clamp(point.Y, 0, Math.Max(0, slot.Height - control.Height)));

    private void Pressed(object? sender, PointerPressedEventArgs e)
    {
        if (!IsEditing || _press is not null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        e.Handled = true;
        var point = e.GetPosition(this);
        var control = _parts.Keys.Reverse().OrderByDescending(control => control.ZIndex)
            .FirstOrDefault(control => control.IsVisible && control.Bounds.Width > 0 && control.Bounds.Height > 0 && control.Bounds.Contains(point));
        if (control is null) return;
        _position = control.Bounds.Position;
        _press = (control, e.Pointer, point, _position, control.ZIndex);
        e.Pointer.Capture(this);
        _hold.Start();
    }

    private void Moved(object? sender, PointerEventArgs e)
    {
        if (_press is not { } press || press.Pointer != e.Pointer) return;
        e.Handled = true;
        var delta = e.GetPosition(this) - press.Start;
        if (!_dragging)
        {
            if (delta.X * delta.X + delta.Y * delta.Y > 49) _hold.Stop();
            return;
        }
        _position = press.Origin + delta;
        InvalidateArrange();
    }

    private void Released(object? sender, PointerReleasedEventArgs e)
    {
        if (_press is not { } press || press.Pointer != e.Pointer) return;
        e.Handled = true;
        var size = press.Control.Bounds.Size;
        var slot = Bounds.Size;
        var target = ClampPosition(press.Origin + (e.GetPosition(this) - press.Start), size, slot);
        if (_dragging && target != press.Origin && press.Control.IsVisible && size.Width > 0 && size.Height > 0 &&
            slot.Width > 0 && slot.Height > 0 && _shortcut is { } item)
        {
            var fromRight = target.X + size.Width / 2 > slot.Width / 2;
            var fromBottom = target.Y + size.Height / 2 > slot.Height / 2;
            var x = fromRight ? slot.Width - target.X - size.Width : target.X;
            var y = fromBottom ? slot.Height - target.Y - size.Height : target.Y;
            (item.PanelLayout ??= new(StringComparer.Ordinal))[_parts[press.Control]] =
                new(fromRight, fromBottom, Math.Max(0, x / slot.Width), Math.Max(0, y / slot.Height));
            _save?.Invoke();
        }
        CancelMove();
    }

    internal bool CancelMove()
    {
        _hold.Stop();
        if (_press is not { } press) return false;
        _press = null;
        _dragging = false;
        press.Control.ZIndex = press.Layer;
        if (press.Pointer.Captured == this) press.Pointer.Capture(null);
        InvalidateArrange();
        return true;
    }

    private sealed class PanelEditOutline(EditablePanel panel) : Control
    {
        public override void Render(DrawingContext context)
        {
            var theme = WonderThemeResources.Find(panel) ?? Palette.Root;
            var outline = new Pen(theme.Focus, 1, DashStyle.Dash);
            foreach (var part in panel._parts.Keys)
            {
                var bounds = part.Bounds;
                if (part.IsVisible && bounds.Width > 2 && bounds.Height > 2)
                    context.DrawRectangle(null, outline, bounds.Deflate(1), 6, 6);
            }
        }
    }
}
