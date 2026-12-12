// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.VisualTree;
using Wonder.Core;
using Wonder.Infrastructure;
using static Wonder.Core.LauncherText;

namespace Wonder.Desktop;

/// <summary>Uses bounded shared thumbnails for local artwork and application-wide embedded defaults.</summary>
internal sealed class InstanceIconView : Image
{
    private static readonly Dictionary<string, Bitmap> Defaults = new(StringComparer.Ordinal);
    private const int MaximumIdleIcons = 24;
    private static readonly Dictionary<string, Thumbnail> Presets = new(StringComparer.Ordinal);
    private static readonly LinkedList<Thumbnail> Idle = new();
    private Thumbnail? _preset;

    // Views and the small idle list are both confined to the dispatcher thread. An in-use bitmap cannot be evicted.
    private sealed class Thumbnail(string stamp, Bitmap image)
    {
        internal string Stamp { get; } = stamp;
        internal Bitmap Image { get; } = image;
        internal int References;
        internal LinkedListNode<Thumbnail>? Node;
    }
    private string? _path, _stamp;
    private string _key = "minecraft";

    public InstanceIconView(double size = 40)
    {
        Width = Height = size; Stretch = Stretch.Uniform;
        AttachedToVisualTree += (_, _) => Update();
        DetachedFromVisualTree += (_, _) => { Release(); _stamp = null; };
    }

    public void SetInstance(GameInstance? instance) => SetIcon(instance is null ? null : InstanceIcons.FindPreset(instance),
        instance is null ? "minecraft" : InstanceIcon.DefaultKey(instance));

    public void SetIcon(string? path, string key)
    {
        _path = string.IsNullOrWhiteSpace(path) ? null : path;
        _key = key is "fabric" or "quilt" or "forge" or "neoforge" ? key : "minecraft";
        if (_path is null || this.IsAttachedToVisualTree()) Update();
    }

    private void Release()
    {
        Source = null;
        var previous = _preset;
        _preset = null;
        if (previous is null || --previous.References != 0) return;
        previous.Node = Idle.AddFirst(previous);
        if (Idle.Count <= MaximumIdleIcons) return;
        var expired = Idle.Last!.Value;
        Idle.RemoveLast();
        Presets.Remove(expired.Stamp);
        expired.Image.Dispose();
    }

    private static Bitmap? Decode(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (stream.Length is <= 0 or > 4 * 1024 * 1024) return null;
        using var codec = SkiaSharp.SKCodec.Create(stream);
        if (codec is null || codec.Info.Width is <= 0 or > 4096 || codec.Info.Height is <= 0 or > 4096) return null;
        stream.Position = 0;
        var width = codec.Info.Width;
        var height = codec.Info.Height;
        if (Math.Max(width, height) <= 128) return new Bitmap(stream);
        if (Math.Min(width, height) * 128 < Math.Max(width, height))
        {
            using var strip = new Bitmap(stream);
            return strip.CreateScaledBitmap(width >= height ? new(128, 1) : new(1, 128));
        }
        return width >= height ? Bitmap.DecodeToWidth(stream, 128) : Bitmap.DecodeToHeight(stream, 128);
    }

    private void Update()
    {
        string stamp = _key;
        try
        {
            if (_path is not null)
            {
                var file = new FileInfo(_path);
                stamp += "|" + _path + "|" + (file.Exists ? file.LastWriteTimeUtc.Ticks + ":" + file.Length : "missing");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { stamp += "|unavailable"; }
        if (_stamp == stamp) return;
        _stamp = stamp;
        Release();
        if (_path is not null)
        {
            try
            {
                if (Presets.TryGetValue(stamp, out _preset))
                {
                    if (_preset.Node is { } node) Idle.Remove(node);
                    _preset.Node = null;
                }
                else if (Decode(_path) is { } bitmap)
                    Presets[stamp] = _preset = new Thumbnail(stamp, bitmap);
                if (_preset is not null) _preset.References++;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or InvalidOperationException)
            { LauncherDiagnostics.Warn("LoadInstanceIcon", ex); }
        }
        if (_preset is not null) Source = _preset.Image;
        else
        {
            if (!Defaults.TryGetValue(_key, out var bitmap))
            {
                using var resource = AssetLoader.Open(new Uri($"avares://Wonder.Desktop/Assets/InstanceIcons/{_key}.png"));
                Defaults[_key] = bitmap = new Bitmap(resource);
            }
            Source = bitmap;
        }
        AutomationProperties.SetName(this, _preset is not null ? Tr("实例预设图标") : _key + Tr(" 官方图标"));
    }
}
