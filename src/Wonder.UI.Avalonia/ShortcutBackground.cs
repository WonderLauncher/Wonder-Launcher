// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.Collections.Specialized;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Media;
using Avalonia.Utilities;

namespace Wonder.UI.Avalonia;

/// <summary>Applies a shortcut's opacity to its painted backgrounds and never to the visual subtree.</summary>
public sealed class ShortcutBackground : AvaloniaObject
{
    public static readonly AttachedProperty<double> OpacityProperty =
        AvaloniaProperty.RegisterAttached<ShortcutBackground, Control, double>("Opacity", 1, inherits: true);


    private static readonly AttachedProperty<Paint?> PaintProperty =
        AvaloniaProperty.RegisterAttached<ShortcutBackground, Control, Paint?>("Paint");

    static ShortcutBackground()
    {
        OpacityProperty.Changed.AddClassHandler<Control>((control, _) =>
        {
            if (control.GetValue(PaintProperty) is { } paint) Apply(control, paint);
        });
    }

    public static void Set(Border control, IBrush brush) => Set(control, Border.BackgroundProperty, brush);
    public static void Set(TextBox control, IBrush brush) => Set(control, TextBox.BackgroundProperty, brush);
    public static void Set(Shape control, IBrush brush) => Set(control, Shape.FillProperty, brush);

    private static void Set(Control control, StyledProperty<IBrush?> property, IBrush brush)
    {
        var paint = control.GetValue(PaintProperty);
        if (paint is null || !ReferenceEquals(paint.Source, brush))
        {
            paint?.Release();
            paint = new Paint(property, brush);
            control.SetValue(PaintProperty, paint);
        }
        Apply(control, paint);
    }

    private static void Apply(Control control, Paint paint) =>
        control.SetValue(paint.Property, paint.Resolve(control.GetValue(OpacityProperty)));

    // Gradient brushes subscribe to their stops. Sharing a long-lived collection or its
    // mutable items would keep discarded hover/press brushes alive through those handlers.
    private sealed class Paint(StyledProperty<IBrush?> property, IBrush source)
        : IWeakEventSubscriber<AvaloniaPropertyChangedEventArgs>, IWeakEventSubscriber<NotifyCollectionChangedEventArgs>
    {
        private Brush? _local;
        private GradientStops? _stops;
        private GradientStop[] _items = [];
        private double _opacity;
        public StyledProperty<IBrush?> Property => property;
        public IBrush Source => source;

        public IBrush Resolve(double opacity)
        {
            _opacity = opacity;
            if (opacity == 1)
            {
                Release();
                return source;
            }

            if (_local is null)
            {
                _local = source switch
                {
                    ISolidColorBrush color => new SolidColorBrush(color.Color),
                    LinearGradientBrush => new LinearGradientBrush(),
                    RadialGradientBrush => new RadialGradientBrush(),
                    _ => null
                };
                // Custom brushes keep their own rendering rather than leaving an obsolete face.
                if (_local is null) return source;
                if (source is Brush mutable)
                {
                    Synchronize(mutable);
                    WeakEvents.AvaloniaPropertyChanged.Subscribe(mutable, this);
                }
            }
            _local.Opacity = source.Opacity * opacity;
            return _local;
        }

        public void Release()
        {
            if (_local is not null && source is Brush mutable)
                WeakEvents.AvaloniaPropertyChanged.Unsubscribe(mutable, this);
            UnwatchStops();
            _local = null;
        }

        public void OnEvent(object? sender, WeakEvent ev, AvaloniaPropertyChangedEventArgs e)
        {
            if (sender is GradientStop item && _local is GradientBrush copy)
            {
                for (var i = 0; i < _items.Length; i++)
                    if (_items[i] == item)
                    {
                        copy.GradientStops[i].Color = item.Color;
                        copy.GradientStops[i].Offset = item.Offset;
                    }
            }
            else if (_local is not null && source is Brush mutable) Synchronize(mutable);
        }

        public void OnEvent(object? sender, WeakEvent ev, NotifyCollectionChangedEventArgs e) => CopyStops();

        private void CopyStops()
        {
            foreach (var item in _items) WeakEvents.AvaloniaPropertyChanged.Unsubscribe(item, this);
            _items = [.. _stops!];
            var copy = ((GradientBrush)_local!).GradientStops;
            copy.Clear();
            foreach (var item in _items)
            {
                copy.Add(new GradientStop(item.Color, item.Offset));
                WeakEvents.AvaloniaPropertyChanged.Subscribe(item, this);
            }
        }

        private void UnwatchStops()
        {
            if (_stops is null) return;
            WeakEvents.CollectionChanged.Unsubscribe(_stops, this);
            foreach (var item in _items) WeakEvents.AvaloniaPropertyChanged.Unsubscribe(item, this);
            _items = [];
            _stops = null;
        }

        private void Synchronize(Brush original)
        {
            _local!.Opacity = original.Opacity * _opacity;
            _local.Transform = original.Transform;
            _local.TransformOrigin = original.TransformOrigin;
            if (original is GradientBrush gradient && _local is GradientBrush copy)
            {
                if (_stops != gradient.GradientStops)
                {
                    UnwatchStops();
                    _stops = gradient.GradientStops;
                    WeakEvents.CollectionChanged.Subscribe(_stops, this);
                    CopyStops();
                }
                copy.SpreadMethod = gradient.SpreadMethod;
            }
            switch (original)
            {
                case SolidColorBrush solid when _local is SolidColorBrush color:
                    color.Color = solid.Color;
                    break;
                case LinearGradientBrush line when _local is LinearGradientBrush linear:
                    linear.StartPoint = line.StartPoint;
                    linear.EndPoint = line.EndPoint;
                    break;
                case RadialGradientBrush glow when _local is RadialGradientBrush radial:
                    radial.Center = glow.Center;
                    radial.GradientOrigin = glow.GradientOrigin;
                    radial.RadiusX = glow.RadiusX;
                    radial.RadiusY = glow.RadiusY;
                    break;
            }
        }
    }
}
