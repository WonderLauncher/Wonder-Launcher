// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.Security.Cryptography;
using System.Text.Json;
using static Wonder.Core.LauncherText;

namespace Wonder.Extensibility.Packages;

internal sealed partial class ExtensionStore
{
    private const int MaxIndexBytes = 4 * 1024 * 1024;
    internal IReadOnlyList<CourseInstallation> ReadCourses(Action<string> report)
    {
        var folder = Path.GetDirectoryName(Location("courses", "index"))!;
        if (!Directory.Exists(folder)) return [];
        var records = new List<CourseInstallation>();
        foreach (var file in Directory.EnumerateFiles(folder, "*.json").Order(StringComparer.Ordinal))
        {
            try
            {
                var key = Path.GetFileNameWithoutExtension(file);
                if (!ExtensionArchive.ValidId(key)) throw new InvalidDataException(Tr("课程标识无效。"));
                var content = ExtensionArchive.ReadFile(Location("courses", key + ".json"), MaxIndexBytes);
                var entry = JsonSerializer.Deserialize<CourseInstallation>(content, CoursePackage.DocumentJson);
                if (entry is null || entry.Manifest.Id != key)
                    throw new InvalidDataException(Tr("课程标识与文件不匹配。"));
                entry.Validate();
                records.Add(entry);
            }
            catch (Exception error) when (IsPackageError(error)) { report(Path.GetFileName(file) + " · " + error.Message); }
        }
        return records;
    }

    internal void InstallCourse(CoursePackage package)
    {
        var course = package.Installation;
        course.Validate();
        Retain(package);
        if (course.VideoHash is { } hash && package.Video is { } bytes)
        {
            var path = Location("media", hash + ".video");
            if (!File.Exists(path) || !Matches(path, hash)) WriteBytes(path, bytes);
        }
        SetCourse(course);
    }

    internal void SetCourse(CourseInstallation course)
    {
        course.Validate();
        var bytes = JsonSerializer.SerializeToUtf8Bytes(course, CoursePackage.DocumentJson);
        if (bytes.Length > MaxIndexBytes) throw new InvalidDataException(Tr("课程目录内容过大。"));
        Write("courses", course.Manifest.Id + ".json", bytes);
    }

    internal void RemoveCourse(CourseInstallation course)
    {
        course.Validate();
        File.Delete(Location("courses", course.Manifest.Id + ".json"));
    }

    internal FileStream OpenCourseMedia(CourseInstallation source)
    {
        if (source.VideoHash is not { } hash) throw new FileNotFoundException(Tr("此课程没有视频。"));
        var stream = new FileStream(Location("media", hash + ".video"), FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        try
        {
            if (stream.Length > ExtensionArchive.MaxZipBytes || Convert.ToHexString(SHA256.HashData(stream)) != hash)
                throw new InvalidDataException(Tr("课程视频已变化，请重新导入原包。"));
            stream.Position = 0;
            return stream;
        }
        catch { stream.Dispose(); throw; }
    }

    private static bool Matches(string path, string digest)
    {
        using var stream = File.OpenRead(path);
        return stream.Length <= ExtensionArchive.MaxZipBytes && Convert.ToHexString(SHA256.HashData(stream)) == digest;
    }

    internal CourseBookmark ReadBookmark(CourseInstallation course)
    {
        try
        {
            var path = Location("bookmarks", course.Manifest.Id + ".json");
            var bookmark = JsonSerializer.Deserialize<CourseBookmark>(ExtensionArchive.ReadFile(path, 4096), ExtensionArchive.Json);
            if (bookmark is not null && bookmark.Step >= 0 && bookmark.Step < course.Book.Steps.Length)
                return bookmark;
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException) { }
        catch (Exception error) when (IsPackageError(error))
        {
            throw new InvalidDataException(Tr("无法读取课程书签，请检查书签文件。"), error);
        }
        return new(0, false);
    }

    internal void SaveBookmark(CourseInstallation course, CourseBookmark bookmark) =>
        Write("bookmarks", course.Manifest.Id + ".json", JsonSerializer.SerializeToUtf8Bytes(bookmark, ExtensionArchive.Json));
}

internal sealed record CourseBookmark(int Step, bool Completed);
