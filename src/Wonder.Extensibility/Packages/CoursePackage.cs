// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Wonder.Extensibility.Contracts;
using static Wonder.Core.LauncherText;
using static Wonder.Extensibility.Packages.ExtensionArchive;

namespace Wonder.Extensibility.Packages;

internal sealed record CourseContribution(string Document, string ApplicationId, string Header, string Summary);
internal sealed record ContentContributions(CourseContribution Course);
internal sealed record ContentManifest(int SchemaVersion, string Id, string Name, string Version, string Author,
    string Description, ContentContributions Contributions);
internal sealed record LessonBook(PluginGuideCourse Course, PluginGuideStep[] Steps);
internal sealed record CourseInstallation(ContentManifest Manifest, LessonBook Book, string PackageHash, string? VideoHash, bool Enabled)
{
    internal string DefinitionId => Manifest.Id + "." + Manifest.Contributions.Course.ApplicationId;

    internal void Validate()
    {
        var m = Manifest;
        var contribution = m.Contributions.Course;
        if (m.SchemaVersion != 2 || !ValidId(m.Id) || !ValidId(contribution.ApplicationId) || DefinitionId.Length > 160 ||
            !ValidText(m.Name, 128) || !ValidText(m.Author, 256) || !ValidText(m.Description, 2048) ||
            !ValidText(contribution.Header, 128) || !ValidText(contribution.Summary, 512) ||
            !System.Version.TryParse(m.Version, out var version) || version.Build < 0 ||
            version.Revision >= 0 || version.ToString() != m.Version || !Digest(PackageHash) ||
            (VideoHash is not null && !Digest(VideoHash)) || (Book.Course.VideoFile is null) != (VideoHash is null))
            throw new InvalidDataException(Tr("课程包清单无效。"));
        PackagePaths.SplitRelativePath(contribution.Document);
        _ = GuideValidation.Validate(new(m.Name, Book.Steps, _ => { }) { Course = Book.Course });
        if (Book.Steps.Any(s => s.Target == PluginGuideTarget.PluginConfiguration))
            throw new InvalidDataException(Tr("内容包不能打开代码插件的配置。"));
    }

    private static bool Digest(string value) => value.Length == 64 && value.All(char.IsAsciiHexDigitUpper);
}

/// <summary>Version-two content only. No assembly, script or plugin entry point is loaded.</summary>
internal sealed class CoursePackage : IExtensionPackage
{
    internal static readonly JsonSerializerOptions DocumentJson = new(Json)
    {
        Converters = { new JsonStringEnumConverter<PluginGuideTarget>(allowIntegerValues: false) }
    };
    internal CourseInstallation Installation { get; }
    public ExtensionReference Reference { get; }
    public byte[] Archive { get; }
    internal byte[]? Video { get; }

    private CoursePackage(ContentManifest manifest, LessonBook document, byte[] archive, byte[]? video)
    {
        Archive = archive;
        Video = video;
        var hash = Convert.ToHexString(SHA256.HashData(archive));
        Reference = new(manifest.Id, manifest.Name, manifest.Version, hash);
        Installation = new(manifest, document, hash,
            video is null ? null : Convert.ToHexString(SHA256.HashData(video)), true);
        Installation.Validate();
    }

    internal static CoursePackage Parse(ZipArchive zip, byte[] input, byte[] json)
    {
        var manifest = JsonSerializer.Deserialize<ContentManifest>(json, Json) ??
            throw new InvalidDataException(Tr("课程包清单无效。"));
        var path = manifest.Contributions.Course.Document;
        PackagePaths.SplitRelativePath(path);
        if (!path.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException(Tr("课程目录应为 JSON 文件。"));
        var document = JsonSerializer.Deserialize<LessonBook>(ReadEntry(zip, path, 1024 * 1024), DocumentJson) ??
            throw new InvalidDataException(Tr("无法读取课程内容。"));
        // Supplementary references are inert. Only the validated local movie can reach the native player.
        foreach (var entry in zip.Entries)
        {
            if (entry.Name.Length == 0 || entry.FullName is "LICENSE" or "NOTICE") continue;
            if (Path.GetExtension(entry.Name).ToLowerInvariant() is not
                (".json" or ".md" or ".txt" or ".srt" or ".png" or ".jpg" or ".pdf" or ".html" or ".webm" or ".mp4"))
                throw new InvalidDataException(TrFormat($"课程包不支持此文件：{entry.FullName}"));
        }
        if (ReadEntry(zip, "LICENSE", 1024 * 1024).Length == 0)
            throw new InvalidDataException(Tr("课程包缺少许可证。"));
        var video = document.Course.VideoFile is { } file ? ReadEntry(zip, file, MaxZipBytes) : null;
        if (video is { Length: 0 }) throw new InvalidDataException(Tr("课程视频为空。"));
        return new(manifest, document, input, video);
    }
}
