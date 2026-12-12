// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Media.Transformation;
using Avalonia.VisualTree;

namespace Wonder.UI.Avalonia;

/// <summary>Applies policy-aware Avalonia transitions to the painted surface of a control.</summary>
public sealed class SurfaceFeedback
{
    private static readonly TransformOperations Rest = TransformOperations.Identity;
    private static readonly TransformOperations Pressed =
        TransformOperations.Parse(FormattableString.Invariant($"scale({WonderDesignTokens.PressScale})"));
    private static readonly TransformOperations WidePressed =
        TransformOperations.Parse(FormattableString.Invariant($"scale({WonderDesignTokens.WidePressScale})"));
    private readonly Border _surface;
    private readonly bool _animateBrushes;
    private readonly Button? _pressSource;
    private readonly MotionClock _clock;
    private readonly BrushTransition _background = new() { Property = Border.BackgroundProperty };
    private readonly BrushTransition _border = new() { Property = Border.BorderBrushProperty };
    private readonly TransformOperationsTransition _scale = new() { Property = Visual.RenderTransformProperty };

    public static void Attach(Border surface, MotionClock clock, Button? pressSource = null, bool animateBrushes = true)
    {
        ArgumentNullException.ThrowIfNull(surface);
        ArgumentNullException.ThrowIfNull(clock);
        _ = new SurfaceFeedback(surface, clock, pressSource, animateBrushes);
    }

    private SurfaceFeedback(Border surface, MotionClock clock, Button? pressSource, bool animateBrushes)
    {
        _surface = surface;
        _animateBrushes = animateBrushes;
        _clock = clock;
        _pressSource = pressSource;
        if (pressSource is not null)
        {
            surface.RenderTransformOrigin = RelativePoint.Center;
            surface.RenderTransform = Rest;
        }
        surface.AttachedToVisualTree += (_, _) => Activate();
        surface.DetachedFromVisualTree += (_, _) => Deactivate();
        if (surface.IsAttachedToVisualTree()) Activate();
    }

    private void Activate()
    {
        _clock.Changed += Refresh;
        (_pressSource ?? (Control)_surface).PropertyChanged += InteractionChanged;
        Refresh();
    }

    private void Deactivate()
    {
        _clock.Changed -= Refresh;
        (_pressSource ?? (Control)_surface).PropertyChanged -= InteractionChanged;
        if (_surface.Transitions is not { } transitions) return;
        transitions.Remove(_background);
        transitions.Remove(_border);
        transitions.Remove(_scale);
    }

    private void Refresh()
    {
        if (_animateBrushes)
        {
            var source = _pressSource ?? (Control)_surface;
            var hover = _clock.Policy.Duration(source.IsPointerOver ? 95 : 120, decorative: false);
            SetDuration(_background, Border.BackgroundProperty, hover);
            SetDuration(_border, Border.BorderBrushProperty, source.IsFocused && !source.IsPointerOver ? TimeSpan.Zero : hover);
        }
        if (_pressSource is null) return;
        SetDuration(_scale, Visual.RenderTransformProperty, _clock.Policy.Duration(_pressSource.IsPressed ? 65 : 110));
        PaintScale();
    }

    private void SetDuration<T>(TransitionBase effect, StyledProperty<T> property, TimeSpan duration)
    {
        var transitions = _surface.Transitions ??= new();
        if (transitions.Contains(effect))
        {
            if (effect.Duration == duration) return;
            var presented = _surface.GetValue(property);
            var resume = duration > TimeSpan.Zero && _surface.IsAnimating(property);
            transitions.Remove(effect); // Disposes the active Avalonia animation and exposes the current base value.
            if (duration == TimeSpan.Zero) return;
            if (resume)
            {
                var target = _surface.GetValue(property);
                _surface.SetCurrentValue(property, presented);
                effect.Duration = duration;
                transitions.Add(effect);
                _surface.SetCurrentValue(property, target);
                return;
            }
        }
        effect.Duration = duration;
        if (duration > TimeSpan.Zero) transitions.Add(effect);
    }

    private void InteractionChanged(object? sender, AvaloniaPropertyChangedEventArgs args)
    {
        if (args.Property == Button.IsPressedProperty || _animateBrushes &&
            (args.Property == Control.IsPointerOverProperty || args.Property == Control.IsFocusedProperty)) Refresh();
    }

    private void PaintScale()
    {
        var pressed = _pressSource!.IsPressed && _clock.Policy.Mode == MotionMode.Standard;
        _surface.RenderTransform = !pressed ? Rest : _surface.Bounds.Width >= 120 ? WidePressed : Pressed;
    }
}
