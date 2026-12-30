// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.IO;
using System.Net.Http.Headers;
using Microsoft.Win32.SafeHandles;

namespace Wonder.Desktop;

/// <summary>Each WebView request has an independent cursor. The window owns the shared file handle.</summary>
internal sealed class CourseMedia(SafeFileHandle handle, long start, long count) : Stream
{
    public static (long Start, long Length)? SelectRange(string? value, long length)
    {
        if (length <= 0) return null;
        if (string.IsNullOrEmpty(value)) return (0, length);
        if (!RangeHeaderValue.TryParse(value, out var range) || range.Ranges.Count != 1 ||
            !range.Unit.Equals("bytes", StringComparison.OrdinalIgnoreCase)) return null;
        var part = range.Ranges.Single();
        var first = part.From ?? Math.Max(0, length - part.To!.Value);
        var last = part.From is null ? length - 1 : Math.Min(length - 1, part.To ?? length - 1);
        return first > last ? null : (first, last - first + 1);
    }

    public override long Length => count;
    public override long Position { get; set; }
    public override bool CanRead => true;
    public override bool CanSeek => true;
    public override bool CanWrite => false;
    public override int Read(byte[] buffer, int offset, int size) => Read(buffer.AsSpan(offset, size));
    public override int Read(Span<byte> buffer)
    {
        if (Position >= Length || handle.IsClosed) return 0;
        try
        {
            var read = RandomAccess.Read(handle, buffer[..(int)Math.Min(buffer.Length, Length - Position)], start + Position);
            Position += read;
            return read;
        }
        catch (ObjectDisposedException) { return 0; }
    }
    public override long Seek(long offset, SeekOrigin origin)
    {
        var next = checked(offset + (origin switch
        {
            SeekOrigin.Begin => 0, SeekOrigin.Current => Position, SeekOrigin.End => Length,
            _ => throw new ArgumentOutOfRangeException(nameof(origin))
        }));
        if (next < 0) throw new IOException();
        return Position = next;
    }
    public override void Flush() { }
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int size) => throw new NotSupportedException();
}
