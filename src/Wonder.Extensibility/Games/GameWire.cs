// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.Buffers.Binary;
using System.Text.Json;

namespace Wonder.Extensibility.Games;

/// <summary>Length-delimited JSON. Never log frames: the first exchange contains a launch-only credential.</summary>
internal static class GameWire
{
    internal const int Version = 1;
    private const int MaxFrameLength = 64 * 1024;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        MaxDepth = 20, AllowDuplicateProperties = false
    };

    internal static async Task<JsonElement> ReadAsync(Stream stream, CancellationToken stop)
    {
        var header = new byte[4];
        await stream.ReadExactlyAsync(header, stop).ConfigureAwait(false);
        var length = BinaryPrimitives.ReadInt32BigEndian(header);
        if (length is <= 0 or > MaxFrameLength) throw new InvalidDataException("Game frame size");
        var bytes = new byte[length];
        await stream.ReadExactlyAsync(bytes, stop).ConfigureAwait(false);
        var result = JsonSerializer.Deserialize<JsonElement>(bytes, Json);
        if (result.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Game frame type");
        return result;
    }

    internal static byte[] Frame(object message)
    {
        var body = JsonSerializer.SerializeToUtf8Bytes(message, Json);
        if (body.Length > MaxFrameLength) throw new InvalidDataException("Game frame size");
        var bytes = new byte[body.Length + 4];
        BinaryPrimitives.WriteInt32BigEndian(bytes, body.Length);
        body.CopyTo(bytes, 4);
        return bytes;
    }

    internal static string Field(this JsonElement message, string name) =>
        message.TryGetProperty(name, out var field) && field.ValueKind == JsonValueKind.String &&
        field.GetString() is { Length: > 0 and <= 200 } value && !value.Any(char.IsControl)
            ? value : throw new InvalidDataException("Game message field: " + name);

    internal static long Counter(this JsonElement message, string name) =>
        message.TryGetProperty(name, out var field) && field.ValueKind == JsonValueKind.Number &&
        field.TryGetInt64(out var value) && value >= 0 ? value : throw new InvalidDataException("Game message counter: " + name);
}
