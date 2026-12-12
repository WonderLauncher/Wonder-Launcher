// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Avalonia;
using Avalonia.Media.Imaging;
using SkiaSharp;
using Wonder.Core;

namespace Wonder.Desktop.Components;

/// <summary>
/// Per-shortcut appearance choices kept under WonderData. The panel background is the first one: a single PNG per
/// shortcut, re-encoded from whatever the person picked, so the stored file is always a bounded, decodable image.
/// </summary>
internal static class ShortcutAppearance
{
    internal const int MaximumSourceBytes = 24 * 1024 * 1024;
    internal const int MaximumSourceEdge = 8192, MaximumStoredEdge = 1920;
    private const string BackgroundName = "background.png";

    /// <summary>The folder of one shortcut's appearance files; null when the host has no data directory or the shortcut has no id.</summary>
    internal static string? DirectoryFor(string? dataDirectory, string? shortcutId)
    {
        if (string.IsNullOrWhiteSpace(dataDirectory) || string.IsNullOrWhiteSpace(shortcutId)) return null;
        // Shortcut ids are ours, but a hand-edited layout may hold anything; never let one escape the folder.
        var name = shortcutId.Length <= 64 && shortcutId.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_')
            ? shortcutId : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(shortcutId)))[..32];
        return Path.Combine(dataDirectory, "appearance", "shortcuts", name);
    }

    internal static string? BackgroundPath(string? dataDirectory, string? shortcutId) =>
        DirectoryFor(dataDirectory, shortcutId) is { } folder ? Path.Combine(folder, BackgroundName) : null;

    internal static bool HasBackground(string? dataDirectory, string? shortcutId) =>
        BackgroundPath(dataDirectory, shortcutId) is { } path && File.Exists(path);

    /// <summary>The stored background, or null when none was chosen or the file cannot be decoded.</summary>
    internal static Bitmap? LoadBackground(string? dataDirectory, string? shortcutId, PixelSize? viewport = null)
    {
        if (BackgroundPath(dataDirectory, shortcutId) is not { } path || !File.Exists(path)) return null;
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (stream.Length is <= 0 or > MaximumSourceBytes) return null;
            using var codec = SKCodec.Create(stream);
            if (codec is null || codec.Info.Width is <= 0 or > MaximumStoredEdge || codec.Info.Height is <= 0 or > MaximumStoredEdge)
                return null;
            var width = codec.Info.Width;
            var height = codec.Info.Height;
            var edge = MaximumStoredEdge;
            if (viewport is { Width: > 0, Height: > 0 } pixels)
            {
                // UniformToFill must cover both dimensions even when the source aspect ratio is very different.
                var ratio = Math.Min(1, Math.Max((double)pixels.Width / width, (double)pixels.Height / height));
                edge = Math.Clamp((int)Math.Ceiling(Math.Max(width, height) * ratio), 1, MaximumStoredEdge);
            }
            stream.Position = 0;
            return DecodeBackground(stream, width, height, edge);
        }
        catch (Exception error)
        {
            LauncherDiagnostics.Warn("ShortcutBackground.Load", error);
            return null;
        }
    }

    // A selected image is prepared off the UI thread. Only the latest live selection may publish its file.
    internal sealed class StagedBackground(string path) : IDisposable
    {
        private readonly string _temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        private bool _committed;

        internal Stream Create()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            return new FileStream(_temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        }

        internal bool Commit(bool overwrite)
        {
            try
            {
                // MoveFileEx cannot overwrite an open destination even with FileShare.Delete.
                // ReplaceFile lets the decoder finish on its original handle.
                if (OperatingSystem.IsWindows() && overwrite && File.Exists(path))
                    File.Replace(_temporary, path, destinationBackupFileName: null);
                else
                    File.Move(_temporary, path, overwrite);
                _committed = true;
                return true;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                LauncherDiagnostics.Warn("ShortcutBackground.Commit", error);
                return false;
            }
        }

        public void Dispose()
        {
            if (_committed) return;
            try { File.Delete(_temporary); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            { LauncherDiagnostics.Warn("ShortcutBackground.Cleanup", error); }
        }
    }

    internal static bool SaveBackground(string? dataDirectory, string? shortcutId, byte[] source, bool overwrite = true)
    {
        using var staged = PrepareBackground(dataDirectory, shortcutId, source);
        return staged?.Commit(overwrite) == true;
    }

    // Only the embedded, validated PNG takes this path. User files and external packages are always normalized.
    internal static bool InstallBuiltIn(string dataDirectory, string shortcutId, byte[] png)
    {
        if (BackgroundPath(dataDirectory, shortcutId) is not { } path) return false;
        using var staged = new StagedBackground(path);
        using (var output = staged.Create()) output.Write(png);
        return staged.Commit(overwrite: false);
    }

    internal static bool Matches(string dataDirectory, string shortcutId, byte[] png)
    {
        if (BackgroundPath(dataDirectory, shortcutId) is not { } path || !File.Exists(path)) return false;
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            if (file.Length != png.Length) return false;
            Span<byte> buffer = stackalloc byte[8192];
            for (var offset = 0; offset < png.Length; offset += buffer.Length)
            {
                var part = buffer[..Math.Min(buffer.Length, png.Length - offset)];
                file.ReadExactly(part);
                if (!part.SequenceEqual(png.AsSpan(offset, part.Length))) return false;
            }
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; }
    }

    internal static StagedBackground? PrepareBackground(string? dataDirectory, string? shortcutId, byte[] source,
        CancellationToken cancellation = default)
    {
        if (BackgroundPath(dataDirectory, shortcutId) is not { } path || source.Length is 0 or > MaximumSourceBytes) return null;
        var staged = new StagedBackground(path);
        try
        {
            cancellation.ThrowIfCancellationRequested();
            using var probe = new MemoryStream(source, writable: false);
            using var codec = SKCodec.Create(probe);
            if (codec is null || codec.Info.Width is <= 0 or > MaximumSourceEdge || codec.Info.Height is <= 0 or > MaximumSourceEdge)
                return null;
            using var input = new MemoryStream(source, writable: false);
            using var bitmap = DecodeBackground(input, codec.Info.Width, codec.Info.Height, MaximumStoredEdge);
            cancellation.ThrowIfCancellationRequested();
            using (var output = staged.Create())
                bitmap.Save(output, new PngBitmapEncoderOptions { CompressionLevel = CompressionLevel.Fastest });
            return staged;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            staged.Dispose();
            return null;
        }
        catch (Exception error)
        {
            staged.Dispose();
            LauncherDiagnostics.Warn("ShortcutBackground.Save", error);
            return null;
        }
    }

    private static Bitmap DecodeBackground(Stream source, int width, int height, int edge)
    {
        var longest = Math.Max(width, height);
        if (longest <= edge) return new Bitmap(source);
        // Keep a one-pixel strip when the decoder would round the other axis down to zero.
        if (Math.Min(width, height) * edge < longest)
        {
            using var strip = new Bitmap(source);
            return strip.CreateScaledBitmap(width >= height ? new(edge, 1) : new(1, edge));
        }
        return width >= height ? Bitmap.DecodeToWidth(source, edge) : Bitmap.DecodeToHeight(source, edge);
    }

    /// <summary>Removes the background so the panel returns to its transparent base. A missing file counts as cleared.</summary>
    internal static bool ClearBackground(string? dataDirectory, string? shortcutId)
    {
        if (BackgroundPath(dataDirectory, shortcutId) is not { } path) return false;
        try
        {
            if (File.Exists(path)) File.Delete(path);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            LauncherDiagnostics.Warn("ShortcutBackground.Clear", error);
            return false;
        }
    }
}
