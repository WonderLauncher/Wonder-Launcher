// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.Buffers.Binary;
using System.Text.Json;
using Wonder.ToolSdk;
using Wonder.Extensibility.Packages;

namespace Wonder.Extensibility.Workers;

internal sealed record WorkerCall(long Id, ToolSnapshot? Input = null, string? Command = null,
    string? OperationId = null, string? Value = null, string? Service = null, ImportFile? Import = null, InstanceFacts? Diagnose = null,
    ShelfQuery? Search = null);
internal sealed record WorkerResponse(long Id, ToolView? View = null, ToolResult? Result = null, string? Error = null,
    ImportReport? Imported = null, DiagnosticReport? Diagnosis = null, ShelfPage? Page = null);

/// <summary>Two inherited, dedicated pipes. Standard output and error are not part of this channel.</summary>
internal static class WorkerWire
{
    private const int MaxBytes = 256 * 1024;
    private static readonly JsonSerializerOptions Json = new(ExtensionArchive.Json) { WriteIndented = false };

    internal static void Send<T>(Stream stream, T message) =>
        Write(stream, JsonSerializer.SerializeToUtf8Bytes(message, Json), MaxBytes);
    internal static T Receive<T>(Stream stream) where T : class =>
        JsonSerializer.Deserialize<T>(Read(stream, MaxBytes), Json) ?? throw new InvalidDataException("Missing tool message.");

    internal static void Write(Stream stream, byte[] body, int max)
    {
        if (body.Length == 0 || body.Length > max) throw new InvalidDataException("Tool message is too large.");
        Span<byte> header = stackalloc byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(header, body.Length);
        stream.Write(header);
        stream.Write(body);
        stream.Flush();
    }

    internal static byte[] Read(Stream stream, int max)
    {
        Span<byte> header = stackalloc byte[4];
        stream.ReadExactly(header);
        var length = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (length <= 0 || length > max) throw new InvalidDataException("Invalid tool frame size.");
        var body = new byte[length];
        stream.ReadExactly(body);
        return body;
    }
}
