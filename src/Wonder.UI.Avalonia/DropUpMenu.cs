// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Wonder.UI.Avalonia;

/// <summary>One row of a <see cref="DropUpMenu"/>. The key comes back through Chosen; Content is drawn inside the row.</summary>
public sealed record DropUpItem(string Key, Control Content, bool IsCurrent, string AutomationName);

/// <summary>
/// A list that opens upward from a target control, right-aligned with it and as wide as it, on a card surface.
/// The rows scroll inside the space above the target; an optional footer stays fixed below them, so an action such
/// as "open the manager" stays reachable when the list is long or empty. Add the menu to the same panel as its
/// target so the popup inherits the target's theme resources.
/// </summary>
public sealed class DropUpMenu : Panel
{
    public const double RowHeight = 32, EdgeGap = 6, MinimumListHeight = 48;
    private readonly Popup _popup;
    private readonly StackPanel _rows = new();
    private readonly ScrollViewer _scroll;
    private readonly Border _footerHost = new();

    public DropUpMenu()
    {
        Width = Height = 0;
        IsHitTestVisible = false;
        Focusable = false;
        _scroll = new ScrollViewer { Content = _rows, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var surface = new Border { CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), ClipToBounds = true,
            Child = new StackPanel { Children = { _scroll, _footerHost } } };
        PageStyles.BindBrush(surface, Border.BackgroundProperty, WonderSurfaceMaterials.CardKey);
        PageStyles.BindBrush(surface, Border.BorderBrushProperty, WonderSurfaceMaterials.RimKey);
        _popup = new Popup { Placement = PlacementMode.TopEdgeAlignedRight, IsLightDismissEnabled = true, Child = surface };
        surface.KeyDown += OnKeyDown;
        _popup.Opened += (_, _) => Dispatcher.UIThread.Post(FocusInitial, DispatcherPriority.Input);
        _popup.Closed += (_, _) =>
        {
            Closed?.Invoke();
            RestoreFocus();
        };
        Children.Add(_popup);
    }

    public event Action<string>? Chosen;
    public event Action? Closed;
    public bool IsOpen => _popup.IsOpen;
    /// <summary>The menu is at least this wide in DIP, even when the target is narrower.</summary>
    public double MinimumWidth { get; set; }
    public int Count => _rows.Children.Count;

    /// <summary>A fixed row below the scrolling list; it stays visible however long or empty the list is.</summary>
    public Control? Footer { get => _footerHost.Child; set => _footerHost.Child = value; }

    // --- items
    public void SetItems(IReadOnlyList<DropUpItem> items)
    {
        _rows.Children.Clear();
        foreach (var item in items) _rows.Children.Add(BuildRow(item));
    }

    private Button BuildRow(DropUpItem item)
    {
        // The row paints its own rounded surface, so hover, press, focus and the current mark stay inside the row.
        var presenter = new ContentPresenter
        {
            VerticalContentAlignment = VerticalAlignment.Center,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            [!ContentPresenter.ContentProperty] = new TemplateBinding(Button.ContentProperty)
        };
        var surface = new Border { CornerRadius = new CornerRadius(7), Margin = new Thickness(4, 1), Padding = new Thickness(8, 4),
            BorderBrush = Brushes.Transparent, BorderThickness = new Thickness(1), Child = presenter };
        var row = new Button { Content = item.Content, MinHeight = RowHeight, Padding = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Stretch, Background = Brushes.Transparent,
            Template = new FuncControlTemplate<Button>((_, _) => surface), Tag = item.IsCurrent,
            FontWeight = item.IsCurrent ? FontWeight.SemiBold : FontWeight.Normal };
        AutomationProperties.SetName(row, item.AutomationName);
        void Paint()
        {
            if (WonderThemeResources.Find(row) is not { } theme) return;
            surface.Background = row.IsPressed ? theme.Pressed : row.IsPointerOver || row.IsFocused ? theme.Hover
                : item.IsCurrent ? theme.Active : Brushes.Transparent;
            surface.BorderBrush = row.IsFocused ? theme.Materials.ActiveGlassRim : Brushes.Transparent;
            row.Foreground = item.IsCurrent ? theme.Accent : theme.Text;
        }
        row.PropertyChanged += (_, args) =>
        {
            if (args.Property == Button.IsPressedProperty || args.Property == Button.IsPointerOverProperty ||
                args.Property == InputElement.IsFocusedProperty) Paint();
        };
        row.ResourcesChanged += (_, _) => Paint();
        row.AttachedToVisualTree += (_, _) => Paint();
        row.Click += (_, _) => Choose(item.Key);
        return row;
    }

    private void Choose(string key)
    {
        Close();
        Chosen?.Invoke(key);
    }

    // --- placement: width follows the target on screen, the list gets the room above it
    public void Open(Control target)
    {
        if (_popup.IsOpen || TopLevel.GetTopLevel(target) is not { } top) return;
        if (target.TranslatePoint(default, top) is not { } origin ||
            target.TranslatePoint(new Point(target.Bounds.Width, 0), top) is not { } right) return;
        // A narrow target such as an avatar square still gets a readable menu; it stays right-aligned with the target.
        var width = Math.Max(Math.Max(1, right.X - origin.X), MinimumWidth);
        _footerHost.Measure(new Size(width, double.PositiveInfinity));
        _scroll.MaxHeight = Math.Max(MinimumListHeight, origin.Y - EdgeGap - _footerHost.DesiredSize.Height - 2);
        _popup.PlacementTarget = target;
        _popup.Width = width;
        _popup.IsOpen = true;
    }

    public void Close()
    {
        if (!_popup.IsOpen) return;
        // Only a deliberate close (a chosen row, Esc) returns focus to the target; light dismiss leaves it where the click went.
        _restoreFocus = true;
        _popup.IsOpen = false;
    }

    // --- keyboard: arrows move between the rows and the footer action, Home and End jump, Esc closes
    private bool _restoreFocus;

    private List<Control> Stops()
    {
        var stops = _rows.Children.OfType<Button>().Where(row => row.IsEnabled).Cast<Control>().ToList();
        if (_footerHost.Child is Control footer)
            stops.AddRange(footer.GetSelfAndVisualDescendants().OfType<Button>().Where(button => button.IsEnabled).Take(1));
        return stops;
    }

    private void FocusInitial()
    {
        if (!_popup.IsOpen) return;
        var stops = Stops();
        var first = stops.FirstOrDefault(stop => stop.Tag is true) ?? stops.FirstOrDefault();
        first?.Focus(NavigationMethod.Directional);
        first?.BringIntoView();
    }

    private void RestoreFocus()
    {
        if (!_restoreFocus) return;
        _restoreFocus = false;
        if (_popup.PlacementTarget is { IsEffectivelyVisible: true } target) target.Focus(NavigationMethod.Directional);
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
            e.Handled = true;
            return;
        }
        var stops = Stops();
        if (stops.Count == 0) return;
        var index = stops.FindIndex(stop => stop.IsFocused || stop.IsKeyboardFocusWithin);
        int? next = e.Key switch
        {
            Key.Down => index < 0 ? 0 : Math.Min(stops.Count - 1, index + 1),
            Key.Up => index < 0 ? stops.Count - 1 : Math.Max(0, index - 1),
            Key.Home => 0,
            Key.End => stops.Count - 1,
            _ => null
        };
        if (next is not { } target) return;
        stops[target].Focus(NavigationMethod.Directional);
        stops[target].BringIntoView();
        e.Handled = true;
    }
}
