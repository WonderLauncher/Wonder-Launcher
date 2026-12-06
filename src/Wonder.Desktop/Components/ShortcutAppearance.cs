// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.Security.Cryptography;
using System.Text;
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
    internal const long MaximumSourceBytes = 24 * 1024 * 1024;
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
    internal static Bitmap? LoadBackground(string? dataDirectory, string? shortcutId)
    {
        if (BackgroundPath(dataDirectory, shortcutId) is not { } path || !File.Exists(path)) return null;
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return new Bitmap(stream);
        }
        catch (Exception error)
        {
            LauncherDiagnostics.Warn("ShortcutBackground.Load", error);
            return null;
        }
    }

    /// <summary>
    /// Validates an image and stores it as this shortcut's background. Returns false, leaving any previous background
    /// untouched, when the data is not a decodable image within the size limits or the folder is not writable.
    /// </summary>
    internal static bool SaveBackground(string? dataDirectory, string? shortcutId, byte[] source)
    {
        if (BackgroundPath(dataDirectory, shortcutId) is not { } path || source.Length == 0 || source.Length > MaximumSourceBytes) return false;
        try
        {
            int width, height;
            using (var probe = new MemoryStream(source, writable: false))
            using (var codec = SKCodec.Create(probe))
            {
                if (codec is null || codec.Info.Width is <= 0 or > MaximumSourceEdge || codec.Info.Height is <= 0 or > MaximumSourceEdge) return false;
                width = codec.Info.Width;
                height = codec.Info.Height;
            }
            using var decode = new MemoryStream(source, writable: false);
            using var bitmap = DecodeBackground(decode, width, height);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None)) bitmap.Save(output, PngBitmapEncoderOptions.Default);
                File.Move(temporary, path, overwrite: true);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
            return true;
        }
        catch (Exception error)
        {
            // The picked file is arbitrary user input: any decoder or disk failure just means "not stored".
            LauncherDiagnostics.Warn("ShortcutBackground.Save", error);
            return false;
        }
    }

    private static Bitmap DecodeBackground(Stream source, int width, int height)
    {
        var longest = Math.Max(width, height);
        if (longest <= MaximumStoredEdge) return new Bitmap(source);
        // The decoder rounds the other axis. Keep a one-pixel strip when it would shrink to zero.
        if (Math.Min(width, height) * MaximumStoredEdge < longest)
        {
            using var strip = new Bitmap(source);
            return strip.CreateScaledBitmap(width >= height ? new(MaximumStoredEdge, 1) : new(1, MaximumStoredEdge));
        }
        return width >= height
            ? Bitmap.DecodeToWidth(source, MaximumStoredEdge)
            : Bitmap.DecodeToHeight(source, MaximumStoredEdge);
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
