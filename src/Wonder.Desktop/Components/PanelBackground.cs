// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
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
    private bool _disposed;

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
        Load();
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
        ToolTip.SetTip(Button, _bitmap is null ? Tr("选择本地图片作为面板背景") : Tr("更换或清除面板背景图"));
    }

    private void Load()
    {
        var next = ShortcutAppearance.LoadBackground(_context.DataDirectory, _context.ShortcutId);
        _image.Source = next;
        _bitmap?.Dispose();
        _bitmap = next;
        _image.IsVisible = next is not null;
    }

    private void Clicked()
    {
        if (_context.IsPreview || _disposed) return;
        if (_bitmap is null) { UiOperation.Start(PickAsync, () => _disposed); return; }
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
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Tr("选择面板背景图"), AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType(Tr("图片")) { Patterns = ["*.png", "*.jpg", "*.jpeg", "*.webp", "*.bmp", "*.gif"],
                MimeTypes = ["image/png", "image/jpeg", "image/webp", "image/bmp", "image/gif"] }]
        });
        if (_disposed || files.FirstOrDefault() is not { } file) return;
        using var memory = new MemoryStream();
        await using (var stream = await file.OpenReadAsync())
        {
            var buffer = new byte[81920];
            int read;
            while ((read = await stream.ReadAsync(buffer)) != 0)
            {
                if (memory.Length + read > ShortcutAppearance.MaximumSourceBytes) { ToolTip.SetTip(Button, Tr("图片过大，请选择 24 MiB 以内的图片")); return; }
                memory.Write(buffer, 0, read);
            }
        }
        if (_disposed) return;
        Apply(memory.ToArray());
    }

    /// <summary>Stores and shows an image; false leaves the previous background in place.</summary>
    internal bool Apply(byte[] image)
    {
        if (_disposed || !ShortcutAppearance.SaveBackground(_context.DataDirectory, _context.ShortcutId, image))
        {
            ToolTip.SetTip(Button, Tr("无法使用这张图片，请选择常见格式且边长不超过 8192 像素的图片"));
            return false;
        }
        Load();
        Refresh();
        Changed?.Invoke();
        return true;
    }

    internal void Clear()
    {
        if (_disposed || !ShortcutAppearance.ClearBackground(_context.DataDirectory, _context.ShortcutId)) return;
        Load();
        Refresh();
        Changed?.Invoke();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _image.Source = null;
        _bitmap?.Dispose();
        _bitmap = null;
        Changed = null;
    }
}
