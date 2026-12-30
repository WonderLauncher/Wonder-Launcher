// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.Text.Json;
using static Wonder.Core.LauncherText;

namespace Wonder.Extensibility.Packages;

internal sealed record KernelProfile(int SchemaVersion, ExtensionReference[] Packages)
{
    internal static KernelProfile Empty => new(1, []);
    internal KernelProfile With(ExtensionReference entry) => new(1, Packages.Where(p => p.Id != entry.Id).Append(entry).ToArray());
    internal KernelProfile Without(string id) => new(1, Packages.Where(p => p.Id != id).ToArray());
}

/// <summary>Only writes the extensions subtree. Approval is bound to an immutable ZIP, never an entry path.</summary>
internal sealed partial class ExtensionStore(string dataDirectory, string hostBuild)
{
    private const int MaxPackages = 32;

    internal static bool IsPackageError(Exception error) => error is IOException or UnauthorizedAccessException
        or InvalidDataException or JsonException or BadImageFormatException or ArgumentException
        or NotSupportedException or FormatException or OverflowException;
    private readonly string _root = Path.Combine(dataDirectory, "extensions");
    internal string HostBuild { get; } = hostBuild;
    internal KernelProfile Active => ReadProfile("active.json");
    internal KernelProfile LastGood => ReadProfile("last-good.json");
    internal string? Pending => Read("state", "startup.pending") is { } bytes
        ? System.Text.Encoding.UTF8.GetString(bytes) : null;

    internal void Begin(string stage) => Write("state", "startup.pending", System.Text.Encoding.UTF8.GetBytes(stage));

    internal void Confirm(KernelProfile profile)
    {
        WriteProfile("last-good.json", profile);
        Retry();
    }

    internal void Retry()
    {
        var file = Location("state", "startup.pending");
        if (File.Exists(file)) File.Delete(file);
    }

    internal void Enable(KernelPackage approved)
    {
        var profile = Active.With(approved.Reference);
        _ = Resolve(profile, approved);
        Retain(approved);
        Set(profile);
    }

    private void Retain(IExtensionPackage approved)
    {
        var target = PackagePath(approved.Reference);
        if (!File.Exists(target)) WriteBytes(target, approved.Archive);
        else if (!ExtensionArchive.ReadFile(target, ExtensionArchive.MaxZipBytes).AsSpan().SequenceEqual(approved.Archive))
            throw new InvalidDataException(Tr("安装目录中存在已改变的同名包。请先检查该文件。"));
    }

    internal void Set(KernelProfile profile)
    {
        _ = Resolve(profile);
        WriteProfile("active.json", profile);
        Retry();
    }

    /// <summary>Pure planning comes after reading all requested packages, before loading any code.</summary>
    internal KernelPackage[] Resolve(KernelProfile profile, KernelPackage? preview = null)
    {
        Validate(profile);
        long total = 0;
        var packages = new SortedDictionary<string, KernelPackage>(StringComparer.Ordinal);
        foreach (var item in profile.Packages)
        {
            var package = preview?.Reference == item ? preview : KernelPackage.Read(PackagePath(item));
            if (package.Reference != item)
                throw new InvalidDataException(TrFormat($"内核扩展 {item.Id} 的安装内容已改变，请重新确认。"));
            if (!HostBuild.Equals(package.Manifest.Kernel.HostBuild, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException(TrFormat($"扩展 {item.Name} 与当前 Wonder 构建不匹配。"));
            total += package.Archive.Length + package.Assemblies.Values.Sum(a => (long)a.Length) +
                package.Modules.Sum(m => (long)m.Content.Length);
            if (package.Companion is { } companion)
                total += companion.Archive.Length + companion.Payload.Assemblies.Values.Sum(a => (long)a.Length)
                    + companion.Payload.Modules.Sum(m => (long)m.Content.Length);
            if (total > 256L * 1024 * 1024) throw new InvalidDataException(Tr("已选内核扩展总量过大。"));
            packages.Add(item.Id, package);
        }
        foreach (var group in packages.Values.Select(p => p.Companion).OfType<WorkerPackage>().GroupBy(p => p.Reference.Id))
            if (group.DistinctBy(p => p.Reference.Sha256).Count() != 1)
                throw new InvalidDataException(TrFormat($"多个内核包带有不同版本的工具 {group.Key}。"));
        return Plan(packages);
    }

    private static KernelPackage[] Plan(SortedDictionary<string, KernelPackage> packages)
    {
        var result = new List<KernelPackage>();
        var pending = new HashSet<string>(StringComparer.Ordinal);
        var claimed = new Dictionary<string, string>(StringComparer.Ordinal);
        var done = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in packages.Keys) Add(id);
        return result.ToArray();

        void Add(string id)
        {
            if (done.Contains(id)) return;
            if (!pending.Add(id)) throw new InvalidDataException(TrFormat($"内核扩展存在循环依赖：{id}"));
            if (!packages.TryGetValue(id, out var package)) throw new InvalidDataException(TrFormat($"缺少必需的内核扩展：{id}"));
            foreach (var dependency in package.Manifest.Requires.Order(StringComparer.Ordinal)) Add(dependency);
            var module = package.Manifest.Kernel;
            foreach (var key in module.Replaces.Select(role => "replace/" + role)
                .Concat(module.Modifies.Select(target => "modify/" + target)))
            {
                if (!claimed.TryAdd(key, id))
                    throw new InvalidDataException(TrFormat($"内核接管冲突：{claimed[key]} 和 {id} 都要求 {key}。"));
            }
            pending.Remove(id);
            done.Add(id);
            result.Add(package);
        }
    }

    private KernelProfile ReadProfile(string file)
    {
        if (Read("profiles", file) is not { } bytes) return KernelProfile.Empty;
        var profile = JsonSerializer.Deserialize<KernelProfile>(bytes, ExtensionArchive.Json) ??
            throw new InvalidDataException(Tr("内核扩展组合无效。"));
        Validate(profile);
        return profile;
    }

    private static void Validate(KernelProfile profile)
    {
        if (profile.SchemaVersion != 1 || profile.Packages.Length > MaxPackages ||
            profile.Packages.Any(x => x is null || !ExtensionArchive.ValidId(x.Id) ||
                x.Sha256.Length != 64 || !x.Sha256.All(char.IsAsciiHexDigitUpper)) ||
            profile.Packages.DistinctBy(x => x.Id, StringComparer.Ordinal).Count() != profile.Packages.Length)
            throw new InvalidDataException(Tr("内核扩展组合无效。"));
    }

    private byte[]? Read(string directory, string name)
    {
        var path = Location(directory, name);
        try { return ExtensionArchive.ReadFile(path, 128 * 1024); }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException) { return null; }
    }

    internal string Materialize(FabricModule module)
    {
        var path = Location("game", module.Sha256 + ".jar");
        if (!File.Exists(path)) WriteBytes(path, module.Content);
        if (!ExtensionArchive.ReadFile(path, ExtensionArchive.MaxZipBytes).AsSpan().SequenceEqual(module.Content))
            throw new InvalidDataException(TrFormat($"联动模组已被修改，请检查 {path}。"));
        return path;
    }

    private string PackagePath(ExtensionReference reference) => Location("packages", reference.Sha256 + ".zip");

    private string Location(string folder, string name)
    {
        var directory = Path.Combine(_root, folder);
        var file = Path.Combine(directory, name);
        Check(_root);
        Check(directory);
        Check(file);
        return file;

        static void Check(string path)
        {
            try
            {
                if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
                    throw new InvalidDataException(Tr("扩展数据路径中存在链接。"));
            }
            catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException) { }
        }
    }

    private void WriteProfile(string name, KernelProfile profile) =>
        Write("profiles", name, JsonSerializer.SerializeToUtf8Bytes(profile, ExtensionArchive.Json));

    private void Write(string folder, string name, byte[] data) => WriteBytes(Location(folder, name), data);

    private static void WriteBytes(string path, byte[] data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                file.Write(data);
                file.Flush(flushToDisk: true);
            }
            File.Move(temp, path, overwrite: true);
        }
        finally { File.Delete(temp); }
    }
}
