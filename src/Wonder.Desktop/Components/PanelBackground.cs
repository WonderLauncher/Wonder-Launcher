// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Wonder.UI.Avalonia;
using static Wonder.Core.LauncherText;

namespace Wonder.Desktop.Components;

/// <summary>
/// The personal background shared by every panel: an image layer that fills the panel behind its controls (aspect kept,
/// cropped as needed) and a quiet button in the upper-left corner that picks, replaces or clears it. The image is a local
/// appearance choice of this shortcut, stored under WonderData; without one the layer is empty and the panel base shows.
/// The host places Layer behind its content and Button above it, at <see cref="ButtonBounds"/>.
/// </summary>
internal sealed class PanelBackground : IDisposable
{
    /// <summary>Left inset and side of the button; Top centres it on the 32 DIP panel header line.</summary>
    internal const double Inset = 8, Top = 4, Size = 24;
    private readonly ComponentPresentationContext _context;
    private readonly Image _image = new() { Stretch = Stretch.UniformToFill, IsHitTestVisible = false, IsVisible = false };
    private Bitmap? _bitmap;
    private TopLevel? _top;
    private CancellationTokenSource? _loading, _saving;
    private PixelSize _loadedSize, _requestedSize;
    private DispatcherTimer? _release;
    private int _selection;
    private bool _stored, _disposed;

    internal PanelBackground(ComponentPresentationContext context, double cornerRadius = 12)
    {
        _context = context;
        Layer = new Border { ClipToBounds = true, IsHitTestVisible = false, CornerRadius = new CornerRadius(cornerRadius), Child = _image };
        _image.Bind(Visual.OpacityProperty, Layer.GetObservable(ShortcutBackground.OpacityProperty));
        Button = new GlassButton(8, new Thickness(0)) { Quiet = true, Width = Size, Height = Size,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(Inset, Top, 0, 0),
            HorizontalContentAlignment = HorizontalAlignment.Center, Content = PanelGlyphs.Picture(15) };
        AutomationProperties.SetName(Button, Tr("设置面板背景图"));
        Button.Click += (_, _) => Clicked();
        _stored = ShortcutAppearance.HasBackground(context.DataDirectory, context.ShortcutId);
        context.VisibilityChanged += UpdateImage;
        Layer.AttachedToVisualTree += (_, _) =>
        {
            if (_disposed) return;
            _top = TopLevel.GetTopLevel(Layer);
            if (_top is not null) _top.ScalingChanged += OnScalingChanged;
            UpdateImage();
        };
        Layer.DetachedFromVisualTree += (_, _) => Detach();
        Layer.SizeChanged += (_, _) => UpdateImage();
        Layer.PropertyChanged += (_, args) =>
        {
            if (args.Property == ShortcutBackground.OpacityProperty) UpdateImage();
        };
        Refresh();
    }

    internal Border Layer { get; }
    internal GlassButton Button { get; }
    internal bool HasImage => _bitmap is not null;
    internal static Rect ButtonBounds => new(Inset, Top, Size, Size);
    /// <summary>Raised after the image was set, replaced or cleared, so a host can adapt its own surfaces.</summary>
    internal event Action? Changed;

    internal void Refresh()
    {
        var available = _context.ShortcutId is not null && _context.DataDirectory is not null;
        Button.IsVisible = _context.ShortcutId is not null;
        Button.IsEnabled = !_context.IsPreview && available;
        ToolTip.SetTip(Button, !_stored ? Tr("选择本地图片作为面板背景") : Tr("更换或清除面板背景图"));
    }

    private void OnScalingChanged(object? sender, EventArgs e) => UpdateImage();

    private void Detach()
    {
        if (_top is not null) _top.ScalingChanged -= OnScalingChanged;
        _top = null;
        _loading?.Cancel();
        _release?.Stop();
        ShowImage(null, default);
    }

    private void UpdateImage()
    {
        if (_disposed || !_stored || _top is null) return;
        if (!_context.IsVisible || Layer.GetValue(ShortcutBackground.OpacityProperty) <= 0)
        {
            _loading?.Cancel();
            if (_bitmap is not null && _release?.IsEnabled != true)
            {
                // A brief switch or drag should not force a new decode.
                _release ??= new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
                _release.Tick -= ReleaseHidden;
                _release.Tick += ReleaseHidden;
                _release.Start();
            }
            return;
        }
        _release?.Stop();
        if (Layer.Bounds.Width <= 0 || Layer.Bounds.Height <= 0) return;
        // Use physical pixels and coarse steps. Repeated resizing keeps the current image during the drag.
        var scale = _top.RenderScaling;
        int Bucket(double dip) => (int)Math.Clamp(Math.Ceiling(dip * scale / 96) * 96, 96, ShortcutAppearance.MaximumStoredEdge);
        var target = new PixelSize(Bucket(Layer.Bounds.Width), Bucket(Layer.Bounds.Height));
        if (_loading is { IsCancellationRequested: false } && target == _requestedSize) return;
        var defer = _loading is not null || _bitmap is not null;
        _loading?.Cancel();
        if (target == _loadedSize) return;
        _requestedSize = target;
        UiOperation.Start(() => LoadAsync(target, defer), () => _disposed);
    }

    private void ReleaseHidden(object? sender, EventArgs e)
    {
        _release?.Stop();
        if (!_context.IsVisible || Layer.GetValue(ShortcutBackground.OpacityProperty) <= 0) ShowImage(null, default);
    }

    private async Task LoadAsync(PixelSize target, bool defer)
    {
        using var request = new CancellationTokenSource();
        _loading = request;
        try
        {
            if (defer) await Task.Delay(125, request.Token);
            var next = await Task.Run(() => ShortcutAppearance.LoadBackground(_context.DataDirectory, _context.ShortcutId, target), request.Token);
            if (_disposed || request.IsCancellationRequested) next?.Dispose();
            else ShowImage(next, target);
        }
        finally { if (_loading == request) _loading = null; }
    }

    private void ShowImage(Bitmap? next, PixelSize size)
    {
        _loadedSize = size;
        if (next is null && _bitmap is null) return;
        _image.Source = next;
        _bitmap?.Dispose();
        _bitmap = next;
        _image.IsVisible = next is not null;
        if (!_disposed) Changed?.Invoke();
    }

    private void Clicked()
    {
        if (_context.IsPreview || _disposed) return;
        if (!_stored) { UiOperation.Start(PickAsync, () => _disposed); return; }
        BuildMenu().ShowAt(Button);
    }

    /// <summary>The replace or clear menu shown once a background exists.</summary>
    internal MenuFlyout BuildMenu()
    {
        var flyout = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedLeft };
        var replace = new MenuItem { Header = Tr("更换背景图…") };
        AutomationProperties.SetName(replace, Tr("更换面板背景图"));
        replace.Click += (_, _) => UiOperation.Start(PickAsync, () => _disposed);
        var clear = new MenuItem { Header = Tr("清除背景图") };
        AutomationProperties.SetName(clear, Tr("清除面板背景图"));
        clear.Click += (_, _) => Clear();
        flyout.Items.Add(replace);
        flyout.Items.Add(clear);
        return flyout;
    }

    private async Task PickAsync()
    {
        if (TopLevel.GetTopLevel(Button)?.StorageProvider is not { CanOpen: true } storage) return;
        var selection = BeginSelection();
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Tr("选择面板背景图"), AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType(Tr("图片")) { Patterns = ["*.png", "*.jpg", "*.jpeg", "*.webp", "*.bmp", "*.gif"],
                MimeTypes = ["image/png", "image/jpeg", "image/webp", "image/bmp", "image/gif"] }]
        });
        if (_disposed || selection != _selection || files.FirstOrDefault() is not { } file) return;
        using var chosen = file;
        using var memory = new MemoryStream();
        await using (var stream = await file.OpenReadAsync())
        {
            var buffer = new byte[81920];
            int read;
            while ((read = await stream.ReadAsync(buffer)) != 0)
            {
                if (_disposed || selection != _selection) return;
                if (memory.Length + read > ShortcutAppearance.MaximumSourceBytes) { ToolTip.SetTip(Button, Tr("图片过大，请选择 24 MiB 以内的图片")); return; }
                memory.Write(buffer, 0, read);
            }
        }
        if (!_disposed && selection == _selection) await ApplyAsync(memory.ToArray(), selection);
    }

    private int BeginSelection()
    {
        _saving?.Cancel();
        return ++_selection;
    }

    internal Task<bool> ApplyAsync(byte[] image) => ApplyAsync(image, BeginSelection());

    private async Task<bool> ApplyAsync(byte[] image, int selection)
    {
        if (_disposed || _context.IsPreview) return false;
        using var save = new CancellationTokenSource();
        _saving = save;
        try
        {
            using var staged = await Task.Run(() => ShortcutAppearance.PrepareBackground(
                _context.DataDirectory, _context.ShortcutId, image, save.Token));
            if (_disposed || selection != _selection || save.IsCancellationRequested) return false;
            if (staged?.Commit(overwrite: true) != true)
            {
                ToolTip.SetTip(Button, Tr("无法使用这张图片，请选择常见格式且边长不超过 8192 像素的图片"));
                return false;
            }
            _stored = true;
            _loading?.Cancel();
            _loadedSize = default;
            Refresh();
            UpdateImage();
            return true;
        }
        finally { if (_saving == save) _saving = null; }
    }

    internal void Clear()
    {
        if (_disposed || _context.IsPreview) return;
        BeginSelection();
        if (!ShortcutAppearance.ClearBackground(_context.DataDirectory, _context.ShortcutId)) return;
        _stored = false;
        _loading?.Cancel();
        _release?.Stop();
        ShowImage(null, default);
        Refresh();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        BeginSelection();
        _context.VisibilityChanged -= UpdateImage;
        Detach();
        Changed = null;
    }
}
