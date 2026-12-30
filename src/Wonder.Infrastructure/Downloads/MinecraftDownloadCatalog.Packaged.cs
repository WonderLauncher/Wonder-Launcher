// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.IO.Compression;
using System.Security.Cryptography;
using Wonder.Core;
using static Wonder.Core.LauncherText;

namespace Wonder.Infrastructure;

public sealed partial class MinecraftDownloadCatalog
{
    /// <summary>Commit an entire checked shelf selection using the same target policy as network downloads.
    /// No archive is unpacked into the game. An interrupted task may reuse matching files on retry.</summary>
    public static async Task<string> InstallPackagedAsync(ResourceInstallRequest request,
        IReadOnlyDictionary<string, byte[]> archives, IProgress<DownloadProgress> progress, CancellationToken ct)
    {
        if (request.Project.Origin is null || request.Project.Kind != request.Project.Origin.Kind ||
            request.Project.Kind is not (DownloadResourceKind.ResourcePack or DownloadResourceKind.Shader) ||
            !Path.IsPathFullyQualified(request.TargetDirectory) || archives.Count is 0 or > 32)
            throw new InvalidDataException(Tr("此扩展资源不能安装到所选目标。"));
        var root = request.TargetDirectory;
        if (request.DownloadOnly) Directory.CreateDirectory(root);
        if (!Directory.Exists(root)) throw new DirectoryNotFoundException(Tr("请先选择已存在的实例游戏目录。"));
        var folder = request.DownloadOnly ? null : ResourceDirectory(request.Project.Kind);
        var target = folder == null ? root : SafePath(root, folder);
        var pending = new List<(string Relative, string Destination, string Temp, byte[] Data, byte[] Hash)>();
        var committed = new List<(string Path, byte[] Hash)>();
        var total = archives.Values.Sum(file => (long)file.Length);
        progress.Report(new(Tr("检查版本与依赖"), 0, total, 0, archives.Count));
        foreach (var (name, content) in archives)
        {
            ct.ThrowIfCancellationRequested();
            if (!name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) || content.Length is 0 or > 33554432)
                throw new InvalidDataException(Tr("扩展资源需要有效的 ZIP 文件。"));
            using (var zip = new ZipArchive(new MemoryStream(content, writable: false), ZipArchiveMode.Read))
            {
                if (zip.Entries.Count is 0 or > 8192 ||
                    request.Project.Kind == DownloadResourceKind.ResourcePack && zip.GetEntry("pack.mcmeta") == null ||
                    request.Project.Kind == DownloadResourceKind.Shader && !zip.Entries.Any(e => e.FullName.StartsWith("shaders/", StringComparison.Ordinal)))
                    throw new InvalidDataException(Tr("扩展资源归档缺少必要的游戏文件。"));
                var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                long remaining = 256L * 1024 * 1024;
                foreach (var entry in zip.Entries)
                {
                    var key = entry.FullName.TrimEnd('/');
                    if (key.Length > 512 || !paths.Add(key) || key.Contains('\\') ||
                        key.Split('/').Any(part => part is "" or "." or ".." || part.Contains(':') || part.Any(char.IsControl)) ||
                        ((entry.ExternalAttributes >> 16) & 0xf000) == 0xa000 ||
                        (entry.ExternalAttributes & (int)FileAttributes.ReparsePoint) != 0 ||
                        entry.Length > remaining)
                        throw new InvalidDataException(Tr("资源归档内含无效路径、重复项或超限文件。"));
                    remaining -= entry.Length;
                }
            }
            var relative = (folder == null ? "" : folder + "/") + StrictSegment(name);
            var destination = SafePath(root, relative);
            var hash = SHA256.HashData(content);
            if (File.Exists(destination) || Directory.Exists(destination))
            {
                if (File.Exists(destination) && await Matches(destination, hash, ct)) continue;
                throw new IOException(Tr("目标已存在不同文件，未覆盖：") + name);
            }
            pending.Add((relative, destination, destination + "." + Guid.NewGuid().ToString("N") + ".tmp", content, hash));
        }
        try
        {
            Directory.CreateDirectory(target);
            long copied = total - pending.Sum(item => (long)item.Data.Length);
            var done = archives.Count - pending.Count;
            foreach (var file in pending)
            {
                ct.ThrowIfCancellationRequested();
                SafePath(root, file.Relative);
                await using var temp = new FileStream(file.Temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true);
                await temp.WriteAsync(file.Data, ct);
                await temp.FlushAsync(ct);
                copied += file.Data.Length;
                progress.Report(new(Tr("正在写入资源文件"), copied, total, ++done, archives.Count));
            }
            foreach (var file in pending)
            {
                ct.ThrowIfCancellationRequested();
                File.Move(file.Temp, SafePath(root, file.Relative), overwrite: false);
                committed.Add((file.Destination, file.Hash));
            }
            progress.Report(new(Tr("安装完成"), total, total, archives.Count, archives.Count));
            return target;
        }
        catch
        {
            foreach (var entry in committed)
            {
                try
                {
                    var relative = Path.GetRelativePath(root, entry.Path).Replace('\\', '/');
                    if (File.Exists(SafePath(root, relative)) && await Matches(entry.Path, entry.Hash, CancellationToken.None))
                        File.Delete(entry.Path);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
                { System.Diagnostics.Trace.TraceWarning("RollbackPackagedResource " + error.GetType().Name); }
            }
            throw;
        }
        finally
        {
            foreach (var item in pending)
            {
                try
                {
                    var relative = Path.GetRelativePath(root, item.Temp).Replace('\\', '/');
                    File.Delete(SafePath(root, relative));
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
                { System.Diagnostics.Trace.TraceWarning("ReleaseStagedResource " + error.GetType().Name); }
            }
        }

        static async Task<bool> Matches(string path, byte[] hash, CancellationToken token)
        {
            await using var file = File.OpenRead(path);
            return (await SHA256.HashDataAsync(file, token)).AsSpan().SequenceEqual(hash);
        }
    }
}
