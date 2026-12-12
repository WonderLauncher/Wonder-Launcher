// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;
using Wonder.UI.Avalonia;

namespace Wonder.Desktop.Components;

/// <summary>
/// The small glass control of the shortcut set: a rounded surface with the shared reflection and the same hover, press and
/// focus language as the shortcut surfaces, with every effect confined to its own bounds. It stays a plain Button, so
/// keyboard activation, automation and Click behave as usual. A quiet button keeps a flat face until it is hovered.
/// </summary>
internal sealed class GlassButton : Button
{
    private readonly double _radius;
    private readonly Thickness _inset;
    private Border? _surface;
    private bool _selected, _quiet;

    internal GlassButton(double radius = 9, Thickness? inset = null)
    {
        _radius = radius;
        _inset = inset ?? new Thickness(10, 0);
        Padding = new Thickness(0);
        FocusAdorner = null;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        VerticalContentAlignment = VerticalAlignment.Center;
        // The inner surface owns press feedback, so the hit target must not scale with it.
        RenderTransform = new MatrixTransform(Matrix.Identity);
        Template = new FuncControlTemplate<GlassButton>((_, _) => BuildSurface());
        ResourcesChanged += (_, _) => Paint();
        AttachedToVisualTree += (_, _) => Paint();
    }

    internal bool Quiet
    {
        get => _quiet;
        set { _quiet = value; Paint(); }
    }

    internal void SetSelected(bool selected)
    {
        _selected = selected;
        Paint();
    }

    private Border BuildSurface()
    {
        var presenter = new ContentPresenter
        {
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Center,
            [!ContentPresenter.ContentProperty] = new TemplateBinding(ContentProperty)
        };
        var surface = new Border { CornerRadius = new CornerRadius(_radius), ClipToBounds = true };
        surface.Child = new GlassSurface(surface, WonderMotion.Clock) { Padding = _inset, Child = presenter };
        SurfaceFeedback.Attach(surface, WonderMotion.Clock, this);
        _surface = surface;
        Paint();
        return new Border { Background = Brushes.Transparent, CornerRadius = surface.CornerRadius, Child = surface };
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsPointerOverProperty || change.Property == IsPressedProperty ||
            change.Property == IsFocusedProperty || change.Property == IsEnabledProperty) Paint();
    }

    private void Paint()
    {
        if (_surface is null) return;
        var theme = WonderThemeResources.Find(this) ?? Palette.Root;
        var emphasized = _selected || IsFocused;
        ShortcutBackground.Set(_surface, IsPressed ? theme.Pressed : IsPointerOver ? theme.Hover : _selected ? theme.Active
            : _quiet && !IsFocused ? Brushes.Transparent : theme.Materials.GlassFace);
        // A quiet button keeps its face clear so the panel shows through, but its rim stays, so it still reads as a control.
        _surface.BorderBrush = IsFocused ? theme.Focus : _selected ? theme.Materials.ActiveGlassRim : IsPointerOver ? theme.Materials.HoverRim
            : theme.Materials.GlassRim;
        _surface.BorderThickness = new Thickness(emphasized ? 2 : 1);
        _surface.Opacity = IsEnabled ? 1 : .83;
        Foreground = !IsEnabled || _quiet && !(IsPointerOver || emphasized) ? theme.Muted : theme.Text;
    }
}
