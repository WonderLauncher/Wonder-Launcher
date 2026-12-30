// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;
using static Wonder.Core.LauncherText;

namespace Wonder.Extensibility.Packages;

internal interface IExtensionPackage
{
    ExtensionReference Reference { get; }
    byte[] Archive { get; }
}

internal static class ExtensionArchive
{
    internal const int MaxZipBytes = 64 * 1024 * 1024;
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = false, AllowDuplicateProperties = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true,
        MaxDepth = 16, WriteIndented = true
    };

    internal static IExtensionPackage Inspect(string path) => Inspect(ReadFile(path, MaxZipBytes));

    internal static IExtensionPackage Inspect(byte[] bytes, bool toolOnly = false)
    {
        using var zip = new ZipArchive(new MemoryStream(bytes, writable: false), ZipArchiveMode.Read);
        if (zip.Entries.Count is 0 or > 2048) throw new InvalidDataException(Tr("扩展包的文件数量无效。"));
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long remaining = MaxZipBytes * 2L;
        foreach (var entry in zip.Entries)
        {
            var name = entry.FullName.TrimEnd('/');
            if (entry.Length > remaining || name.Length > 320 || !files.Add(name) ||
                name.Contains('\\') || name.Contains(':') || name.Any(char.IsControl) ||
                name.Split('/').Any(s => s is "" or "." or ".." || s.EndsWith('.') || s.EndsWith(' ')) ||
                ((entry.ExternalAttributes >> 16) & 0xf000) == 0xa000 ||
                (entry.ExternalAttributes & (int)FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException(Tr("扩展包包含无效路径、链接、重名文件或超限内容。"));
            remaining -= entry.Length;
        }

        var json = ReadEntry(zip, "plugin.json", 64 * 1024);
        using var meta = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 16, AllowDuplicateProperties = false });
        var root = meta.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("schemaVersion", out var format) ||
            format.ValueKind != JsonValueKind.Number || !format.TryGetInt32(out var version) || version != 2)
            throw new InvalidDataException(Tr("请选择新版扩展包。旧版 DLL 不能作为新版扩展载入。"));
        if (root.TryGetProperty("worker", out _)) return WorkerPackage.Parse(zip, bytes, json);
        if (toolOnly) throw new InvalidDataException(Tr("内核包附带的组件必须是普通工具。"));
        if (root.TryGetProperty("kernel", out _)) return KernelPackage.Parse(zip, bytes, json);
        if (root.TryGetProperty("contributions", out _)) return CoursePackage.Parse(zip, bytes, json);
        throw new InvalidDataException(Tr("无法识别扩展包的贡献类型。"));
    }

    internal static byte[] ReadFile(string path, int limit)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (file.Length > limit) throw new InvalidDataException(Tr("扩展文件过大。"));
        var bytes = new byte[(int)file.Length];
        file.ReadExactly(bytes);
        return bytes;
    }

    internal static byte[] ReadEntry(ZipArchive archive, string name, int limit)
    {
        var entry = archive.GetEntry(name) ?? throw new InvalidDataException(TrFormat($"扩展包缺少 {name}。"));
        if (entry.Length > limit) throw new InvalidDataException(TrFormat($"扩展包文件过大：{name}"));
        using var stream = entry.Open();
        var bytes = new byte[(int)entry.Length];
        stream.ReadExactly(bytes);
        if (stream.ReadByte() != -1) throw new InvalidDataException(Tr("扩展文件长度不一致。"));
        return bytes;
    }

    internal static bool ValidId(string id) => ValidText(id, 100) && PackagePaths.IsPathSegment(id) && char.IsAsciiLetterOrDigit(id[0]) &&
        id.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '.' or '-' or '_');
    internal static bool ValidText(string? value, int length) => !string.IsNullOrWhiteSpace(value) &&
        value.Length <= length && !value.Any(char.IsControl);
    internal static bool ValidList(string[] values) => values.Length <= 64 &&
        values.All(value => ValidText(value, 384)) && values.Distinct(StringComparer.Ordinal).Count() == values.Length;
}
