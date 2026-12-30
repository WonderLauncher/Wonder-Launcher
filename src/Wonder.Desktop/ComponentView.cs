// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Rendering;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Wonder.Desktop.Components;
using Wonder.Extensibility.Contracts;
using Wonder.UI;
using Wonder.UI.Avalonia;
using Wonder.Workspace;
using static Wonder.Core.LauncherText;

namespace Wonder.Desktop;

internal sealed class ComponentView : Viewbox, IDisposable, ICustomHitTest
{
    private static readonly MotionPreset PageChange = new(TimeSpan.FromMilliseconds(120), MotionEasing.CubicOut);
    private static readonly MotionPreset VariantChange = new(TimeSpan.FromMilliseconds(150), MotionEasing.CubicOut);
    private readonly ComponentHost _host;
    private readonly bool _preview;
    private ComponentSession? _session;
    private ComponentContent? _content;
    private ComponentPresentationContext? _presentationContext;
    private ComponentDefinition _definition;
    private ComponentOutline? _outline;
    private Geometry? _presentationOutline;
    private bool _runtimeVisible = true;
    private bool _attached;
    private bool _disposed;
    private bool _selected;
    private TextPresenter? _composingPresenter;
    private Action? _pendingVariantChange;
    private DispatcherOperation? _afterComposition;
    private enum FailureSource { None, Presentation, Runtime }
    private FailureSource _failure;
    private bool _refreshing;
    private bool _refreshPending;
    private bool _inViewport;
    private Rect _effectiveViewport;
    private double _scale = 1;
    private bool _scaleApplied;
    private bool _sidebar;
    private double _areaWidth = double.NaN;
    private bool _revealStarted;
    private MotionChannel? _surfaceMotion;
    private Control? _animatedSurface;
    private Window? _detailsWindow;
    private readonly List<Visual> _visibilityAncestors = [];
    public ComponentItem Item { get; }
    internal ComponentItem BoundApplication { get; }
    private Size? _fillSize;
    private ComponentVariant? _builtVariant;
    private readonly bool _useDefault;
    private ComponentVariant? _temporaryVariant;
    internal double PresentationScale => _scale;
    private ComponentVariantSelection Selection => _host.Registry.ResolveVariant(Item.DefinitionId,
        _useDefault ? null : _temporaryVariant ?? Item.RequestedVariant, _sidebar);
    public ComponentVariant EffectiveVariant => Selection.Variant;
    public bool IsCompact => EffectiveVariant == ComponentVariant.Compact;
    internal EditablePanel? PanelEditor => _content?.Panel;
    public Size Footprint => _fillSize ?? MeasureVariant(_host, _definition, EffectiveVariant, _areaWidth, _scale);
    private Size NativeSize => EffectiveVariant == ComponentVariant.Panel ? Footprint
        : _fillSize is not null ? new Size(_definition.Width, _definition.Height)
        : Footprint / _scale;

    internal static Size GetFootprint(ComponentHost host, ComponentItem item, double areaWidth, double scale, bool sidebar) =>
        MeasureVariant(host, host.GetDefinition(item), host.Registry.ResolveVariant(item.DefinitionId, item.RequestedVariant, sidebar).Variant, areaWidth, scale);

    private static Size MeasureVariant(ComponentHost host, ComponentDefinition definition, ComponentVariant variant, double areaWidth, double scale)
    {
        if (host.Registry.Find(definition.Id)?.Variants.TryGetValue(variant, out var presentation) == true)
            return variant == ComponentVariant.Panel ? presentation.NaturalSize : presentation.NaturalSize * scale;
        return GetFootprint(definition, areaWidth, scale, variant == ComponentVariant.Compact);
    }

    internal static Size GetFootprint(ComponentDefinition definition, double areaWidth, double scale, bool sidebarButton)
    {
        if (sidebarButton) return new Size(120 * scale, 40 * scale);
        var width = definition.Desktop.StretchToAreaWidth && double.IsFinite(areaWidth)
            ? Math.Max(ComponentGrid.Unit, areaWidth - 2 * definition.Desktop.HorizontalMargin)
            : definition.Width * scale;
        return new Size(width, definition.Height * scale);
    }

    internal bool DeferVariantChangeDuringComposition(Action change)
    {
        if (_composingPresenter is null)
        {
            if (_content?.FocusTarget is not TextBox editor ||
                editor.FindDescendantOfType<TextPresenter>() is not { PreeditText.Length: > 0 } presenter)
                return false;
            _composingPresenter = presenter;
            presenter.PropertyChanged += PreeditChanged;
        }
        _pendingVariantChange = change;
        return true;
    }

    private void PreeditChanged(object? sender, AvaloniaPropertyChangedEventArgs args)
    {
        if (args.Property != TextPresenter.PreeditTextProperty || _afterComposition is not null ||
            !string.IsNullOrEmpty(_composingPresenter?.PreeditText)) return;
        // IMEs can clear preedit before delivering the committed TextInput in the same input batch.
        _afterComposition = Dispatcher.UIThread.InvokeAsync(() =>
        {
            _afterComposition = null;
            if (!string.IsNullOrEmpty(_composingPresenter?.PreeditText)) return;
            var change = _pendingVariantChange;
            CancelDeferredVariantChange();
            change?.Invoke();
        }, DispatcherPriority.Background);
    }

    internal void CancelDeferredVariantChange()
    {
        _afterComposition?.Abort();
        _afterComposition = null;
        if (_composingPresenter is not null) _composingPresenter.PropertyChanged -= PreeditChanged;
        _composingPresenter = null;
        _pendingVariantChange = null;
    }

    public void SetAreaPresentation(bool sidebar, double areaWidth, Size? fillSize = null, ComponentVariant? temporaryVariant = null)
    {
        _temporaryVariant = temporaryVariant;
        _fillSize = sidebar ? null : fillSize;
        _sidebar = sidebar;
        _areaWidth = areaWidth;
        if (_builtVariant != EffectiveVariant)
        {
            // Replace the interactive tree immediately. Only the incoming surface fades;
            // the outgoing presenter can release its input, subscriptions and resources now.
            var startOpacity = _animatedSurface?.Opacity ?? .6;
            var previous = _content?.FocusTarget;
            var restoreFocus = previous?.IsFocused == true;
            (int Start, int End)? selection = previous is TextBox editor && restoreFocus
                ? (editor.SelectionStart, editor.SelectionEnd) : null;
            BuildContent();
            if (restoreFocus && _content?.FocusTarget is { } target)
            {
                target.Focus();
                if (selection is { } range && target is TextBox newEditor)
                {
                    newEditor.SelectionStart = range.Start;
                    newEditor.SelectionEnd = range.End;
                }
            }
            if (!_preview && _failure == FailureSource.None && Child is { } surface && IsInVisibleViewport && ButtonClickRipples.AnimationsEnabled())
                AnimateSurface(surface, VariantChange, startOpacity);
        }
        UpdateSize();
    }

    public ComponentView(ComponentItem item, ComponentHost host, bool preview = false, bool livePreview = false, bool useDefault = false)
    {
        _useDefault = useDefault;
        Item = item;
        BoundApplication = item.Application;
        _host = host;
        _preview = preview;
        _definition = host.GetDefinition(item);
        if (preview)
        {
            IsHitTestVisible = false;
            KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.None);
        }
        Stretch = Stretch.Uniform;
        StretchDirection = StretchDirection.Both;
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Top;
        ToolTip.SetTip(this, _definition.Description);
        BuildContent();
        AttachedToVisualTree += (_, _) =>
        {
            if (_disposed || _preview && !livePreview) return;
            _attached = true;
            _inViewport = _preview;
            _visibilityAncestors.AddRange(this.GetVisualAncestors().Prepend(this));
            foreach (var ancestor in _visibilityAncestors) ancestor.PropertyChanged += AncestorVisibilityChanged;
            // Layout supplies the first effective viewport; an offscreen catalogue card never starts eagerly.
            _session = _host.Attach(Item, visible: false);
            _session.Changed += RuntimeChanged;
            UpdateVisibility();
            Refresh();
        };
        DetachedFromVisualTree += (_, _) =>
        {
            CancelDeferredVariantChange();
            _attached = false;
            _inViewport = false;
            _effectiveViewport = default;
            _presentationContext?.SetVisible(false);
            ReleaseVisibilitySubscriptions();
            DetachSession();
            FinishSurfaceMotion();
        };
        EffectiveViewportChanged += (_, args) =>
        {
            if (_preview) return;
            _effectiveViewport = args.EffectiveViewport;
            UpdateViewportIntersection();
        };
        // An initially hidden page can receive its viewport while its bounds are
        // still empty. Its first arrange need not change that viewport.
        SizeChanged += (_, _) => UpdateViewportIntersection();
    }

    private void UpdateViewportIntersection()
    {
        if (_preview || !_attached) return;
        var intersects = _effectiveViewport.Intersects(new Rect(Bounds.Size));
        if (_inViewport == intersects) return;
        _inViewport = intersects;
        UpdateVisibility();
    }

    internal bool IsInVisibleViewport => _attached && _runtimeVisible && _inViewport &&
        _visibilityAncestors.All(ancestor => ancestor.IsVisible && ancestor is not Window { WindowState: WindowState.Minimized });

    private void UpdateVisibility()
    {
        var visible = IsInVisibleViewport;
        if (!visible) FinishSurfaceMotion();
        _presentationContext?.SetVisible(visible);
        _session?.SetVisible(visible);
        if (visible && _refreshPending) Refresh();
    }

    private void AncestorVisibilityChanged(object? sender, AvaloniaPropertyChangedEventArgs args)
    {
        if (args.Property == IsVisibleProperty || args.Property == Window.WindowStateProperty) UpdateVisibility();
    }

    private void ReleaseVisibilitySubscriptions()
    {
        foreach (var ancestor in _visibilityAncestors) ancestor.PropertyChanged -= AncestorVisibilityChanged;
        _visibilityAncestors.Clear();
    }

    public void SetRuntimeVisible(bool visible)
    {
        _runtimeVisible = visible;
        UpdateVisibility();
    }

    public void SetScale(double factor)
    {
        if (!double.IsFinite(factor) || factor <= 0)
            throw new ArgumentOutOfRangeException(nameof(factor));
        _scale = factor;
        _scaleApplied = true;
        UpdateSize();
        // Fill presentations can adjust the sizes of their own controls while the slot stays the same.
        _presentationContext?.RaiseScaleChanged();
    }

    internal void ApplyOpacity(int globalOpacityPercent) =>
        SetValue(ShortcutBackground.OpacityProperty, globalOpacityPercent * (Item.OpacityPercent ?? 100) / 10_000d);

    internal void SetDragOpacity(double opacity) => Opacity = opacity;

    private void UpdateSize()
    {
        Width = Footprint.Width;
        Height = Footprint.Height;
        if (Child is not null && (Child.Width != NativeSize.Width || Child.Height != NativeSize.Height))
        {
            Child.Width = NativeSize.Width;
            Child.Height = NativeSize.Height;
            if (_presentationOutline is not null)
                _presentationOutline.Transform = new ScaleTransform(NativeSize.Width, NativeSize.Height);
        }
    }

    internal void ShowPage()
    {
        if (!_disposed && !_preview && IsInVisibleViewport && Child is { } surface && ButtonClickRipples.AnimationsEnabled())
            AnimateSurface(surface, PageChange, .72);
    }

    public void RevealOnFirstActivation()
    {
        if (_revealStarted || _preview || _disposed) return;
        _revealStarted = true;
        var options = _definition.Desktop;
        if (options.RevealDurationMilliseconds <= 0 || Child is null || !_attached || !_runtimeVisible || !IsEffectivelyVisible ||
            !ButtonClickRipples.AnimationsEnabled()) return;
        var preset = new MotionPreset(TimeSpan.FromMilliseconds(options.RevealDurationMilliseconds),
            MotionEasing.CubicOut, TimeSpan.FromMilliseconds(options.RevealDelayMilliseconds));
        AnimateSurface(Child, preset, 0, options.RevealOffsetY);
    }

    private void AnimateSurface(Control surface, MotionPreset preset, double fromOpacity, double offsetY = 0)
    {
        FinishSurfaceMotion();
        _animatedSurface = surface;
        var translation = offsetY == 0 ? null : new TranslateTransform(0, offsetY);
        if (translation is not null) surface.RenderTransform = translation;
        _surfaceMotion ??= WonderMotion.CreateChannel();
        _surfaceMotion.Play(preset, progress =>
        {
            surface.Opacity = fromOpacity + (1 - fromOpacity) * progress;
            if (translation is not null) translation.Y = offsetY * (1 - progress);
        }, FinishSurfaceMotion, () => IsInVisibleViewport);
    }

    private void FinishSurfaceMotion()
    {
        if (_animatedSurface is null) return;
        _surfaceMotion?.Cancel();
        _animatedSurface.Opacity = 1;
        _animatedSurface.RenderTransform = null;
        _animatedSurface = null;
    }

    public bool IsHitAt(Point local)
    {
        if (Child is null) return false;
        var point = this.TranslatePoint(local, Child);
        var size = NativeSize;
        if (point is not { } p || !new Rect(size).Contains(p) || size.Width <= 0 || size.Height <= 0) return false;
        return _outline?.Geometry.FillContains(new Point(p.X / size.Width, p.Y / size.Height)) ?? true;
    }

    bool ICustomHitTest.HitTest(Point point) => IsHitAt(point);

    public bool CanStartDrag(Point local)
    {
        if (_disposed || !IsHitAt(local) || Child is null) return false;
        try
        {
            if (_content?.Panel is { } panel)
                return this.TranslatePoint(local, panel) is { } at && panel.CanStartDrag(at);
            var point = this.TranslatePoint(local, Child);
            return point.HasValue && (_content?.CanStartDrag(point.Value) ?? true);
        }
        catch (Exception exception)
        {
            FailPresentation(exception);
            return false;
        }
    }

    public void SetSelected(bool selected)
    {
        if (_disposed) return;
        _selected = selected;
        try { _content?.SetSelected(selected); }
        catch (Exception exception) { FailPresentation(exception); }
    }

    private void RuntimeChanged(object? sender, EventArgs args)
    {
        // Other shortcuts may keep the same application running while this
        // presentation is paged out. The shared snapshot already holds its latest state.
        if (!IsInVisibleViewport && _session?.Status is ComponentRunStatus.Ready or ComponentRunStatus.Suspended)
        {
            _refreshPending = true;
            return;
        }
        Refresh();
    }

    private void Refresh()
    {
        if (_disposed || _refreshing) return;
        _refreshPending = false;
        _refreshing = true;
        try
        {
            var runtimeFailed = _session?.Status is ComponentRunStatus.Faulted or ComponentRunStatus.Unavailable ||
                _host.Registry.Find(Item.DefinitionId) is null;
            var definition = _host.GetDefinition(Item);
            if (runtimeFailed != (_failure == FailureSource.Runtime) || definition != _definition)
            {
                _definition = definition;
                ToolTip.SetTip(this, _definition.Description);
                BuildContent();
            }
            _content?.Refresh();
        }
        catch (Exception exception)
        {
            FailPresentation(exception);
        }
        finally { _refreshing = false; }
    }

    private void BuildContent()
    {
        ReleaseContent();
        if (_scaleApplied) SetScale(_scale);
        _outline = null;
        var registration = _host.Registry.Find(Item.Application.DefinitionId);
        _builtVariant = EffectiveVariant;
        var variant = registration?.Variants.GetValueOrDefault(EffectiveVariant);
        _outline = _host.GetOutline(Item, EffectiveVariant);
        if (registration is null || _session?.Status is ComponentRunStatus.Faulted or ComponentRunStatus.Unavailable)
        {
            BuildFailure(_session?.Error ?? Tr("尚未安装或注册：") + Item.Application.DefinitionId, FailureSource.Runtime);
            return;
        }
        try
        {
            var visualDefinition = variant is null ? _definition : _definition with { Width = variant.NaturalSize.Width, Height = variant.NaturalSize.Height };
            _presentationOutline = _outline is null ? null : WonderGeometry.AtSize(_outline.Geometry, NativeSize);
            var context = new ComponentPresentationContext(visualDefinition, _preview,
                () => _session?.Values ?? new ReadOnlyDictionary<string, string>(Item.Application.State),
                (action, value) => _session?.Invoke(action, value), _presentationOutline, OpenDetails,
                _preview ? null : Item.Id, _host.DataDirectory, () => _scale);
            context.SetVisible(IsInVisibleViewport);
            _presentationContext = context;
            _content = Selection.Entry is { } entry ? BuildSidebarEntry(context, entry) : (variant?.Create ?? registration.CreatePresentation)(context);
            _failure = FailureSource.None;
            Child = new Grid { Width = NativeSize.Width, Height = NativeSize.Height, Children = { _content.Control },
                Clip = _outline is { ClipContent: true } ? _presentationOutline : null };
            _content.Panel?.BindLayout(Item, _preview ? null : _host.NotifyLayoutChanged);
            _content.SetSelected(_selected);
            _content.Refresh();
        }
        catch (Exception exception)
        {
            FailPresentation(exception);
        }
    }

    private ComponentContent BuildSidebarEntry(ComponentPresentationContext context, ComponentSidebarEntry entry)
    {
        var title = entry.Title ?? _definition.Title;
        // The folded-sidebar entry is a small glass tile: a centred title, an accent rim while selected, and the
        // same press feedback as the shortcut surfaces. It stays one plain button, so the title remains its Content.
        var presenter = new ContentPresenter
        {
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            [!ContentPresenter.ContentProperty] = new TemplateBinding(Button.ContentProperty)
        };
        var surface = new Border { CornerRadius = new CornerRadius(9), ClipToBounds = true };
        surface.Child = new GlassSurface(surface, WonderMotion.Clock) { Padding = new Thickness(8, 0), Child = presenter };
        // Keep pointer hits stable while the painted surface shrinks during a press.
        var hitTarget = new Border { Background = Brushes.Transparent, CornerRadius = surface.CornerRadius, Child = surface };
        var button = new Button
        {
            Content = title, FontSize = 11.5, FontWeight = FontWeight.Medium, Padding = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
            // The inner surface owns press feedback; Fluent must not scale the hit target too.
            RenderTransform = new MatrixTransform(Matrix.Identity),
            Template = new FuncControlTemplate<Button>((_, _) => hitTarget),
            IsEnabled = !_preview
        };
        SurfaceFeedback.Attach(surface, WonderMotion.Clock, button);
        var openTitle = TrFormat($"打开{title}");
        AutomationProperties.SetName(button, openTitle);
        ToolTip.SetTip(button, openTitle + Tr(" · 长按移动"));
        button.Click += (_, _) =>
        {
            if (entry.OpenPage is not null) entry.OpenPage(TopLevel.GetTopLevel(this) as Window);
            else if (entry.ActionId is not null) context.Invoke(entry.ActionId);
            else context.OpenDetails();
        };
        var selected = false;
        var theme = Palette.Root;
        void Paint()
        {
            ShortcutBackground.Set(surface, button.IsPressed ? theme.Pressed : button.IsPointerOver ? theme.Hover
                : selected ? theme.Active : theme.Materials.GlassFace);
            surface.BorderBrush = button.IsFocused ? theme.Focus : selected ? theme.Materials.ActiveGlassRim
                : button.IsPointerOver ? theme.Materials.HoverRim : theme.Materials.GlassRim;
            surface.BorderThickness = new Thickness(selected || button.IsFocused ? 2 : 1);
            button.Foreground = selected || button.IsPointerOver || button.IsFocused ? theme.Text : theme.Muted;
            surface.Opacity = button.IsEnabled || _preview ? 1 : .55;
        }
        button.PropertyChanged += (_, args) =>
        {
            if (args.Property == Button.IsPressedProperty || args.Property == Button.IsPointerOverProperty ||
                args.Property == Button.IsFocusedProperty || args.Property == Button.IsEnabledProperty) Paint();
        };
        button.ResourcesChanged += (_, _) =>
        {
            theme = WonderThemeResources.Find(button) ?? Palette.Root;
            Paint();
        };
        Paint();
        return new ComponentContent(button, select: value => { selected = value; Paint(); });
    }

    private void OpenDetails()
    {
        if (_detailsWindow is not null)
        {
            if (_detailsWindow.WindowState == WindowState.Minimized) _detailsWindow.WindowState = WindowState.Normal;
            _detailsWindow.Activate();
            return;
        }
        _detailsWindow = ShowDetails(Item, _host, TopLevel.GetTopLevel(this) as Window);
        _detailsWindow.Closed += (_, _) => _detailsWindow = null;
    }

    internal static Window ShowDetails(ComponentItem item, ComponentHost host, Window? owner)
    {
        var definition = host.GetDefinition(item);
        var component = new ComponentView(item, host, useDefault: true);
        component.SetScale(1);
        var details = new Window
        {
            Title = definition.Title, Width = definition.Width + 32, Height = definition.Height + 32,
            MinWidth = definition.Width + 32, MinHeight = definition.Height + 32,
            Background = Palette.Background, Content = new Border { Padding = new Thickness(16), Child = component }
        };
        WonderMark.ApplyIcon(details);
        if (owner is not null) details.FontFamily = owner.FontFamily;
        details.Closed += (_, _) => component.Dispose();
        if (owner is null) details.Show(); else details.Show(owner);
        return details;
    }

    private void FailPresentation(Exception exception)
    {
        BuildFailure(exception.Message, FailureSource.Presentation);
    }

    private void BuildFailure(string? error, FailureSource source)
    {
        ReleaseContent();
        _failure = source;
        _outline = null;
        _presentationOutline = null;
        var panel = new StackPanel { Spacing = 9, Margin = new Thickness(14) };
        panel.Children.Add(PageStyles.SectionTitle(source == FailureSource.Presentation ? Tr("此处组件显示失败") : Tr("组件暂不可用"), TextTone.Error));
        var identifier = PageStyles.Hint(Item.Application.DefinitionId);
        identifier.FontSize = 10;
        identifier.LineHeight = double.NaN;
        panel.Children.Add(identifier);
        var message = PageStyles.Body(error ?? "");
        message.FontSize = 11;
        message.LineHeight = double.NaN;
        message.MaxHeight = 56;
        panel.Children.Add(message);
        var retry = new Button { Content = Tr("重试"), FontSize = 11, IsEnabled = !_preview, HorizontalAlignment = HorizontalAlignment.Left };
        retry.Click += (_, _) =>
        {
            if (_disposed || _preview) return;
            if (_failure == FailureSource.Presentation) BuildContent();
            else _session?.Retry();
        };
        panel.Children.Add(retry);
        _content = ComponentContent.Card(panel, canStartDrag: point => point.Y < 40);
        Child = new Grid { Width = NativeSize.Width, Height = NativeSize.Height, Children = { _content.Control } };
        _content.SetSelected(_selected);
    }

    private void DetachSession()
    {
        if (_session is null) return;
        _session.Changed -= RuntimeChanged;
        _session.Dispose();
        _session = null;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _detailsWindow?.Close();
        ReleaseVisibilitySubscriptions();
        DetachSession();
        ReleaseContent();
    }

    private void ReleaseContent()
    {
        CancelDeferredVariantChange();
        FinishSurfaceMotion();
        var content = _content;
        _content = null;
        _presentationContext = null;
        content?.Panel?.SetEditing(false);
        // A faulty native presenter must still release its session and leave other components usable.
        try { content?.Dispose(); }
        catch (Exception error) { Wonder.Core.LauncherDiagnostics.Warn("DisposeComponentContent", error); }
    }
}
