// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using Wonder.Core;
using static Wonder.Core.LauncherText;

namespace Wonder.Desktop;

internal sealed class LauncherUpdateInstaller(LauncherInstallation installation, string dataDirectory)
{
    internal const string Command = "--apply-launcher-update";
    private const string TemporaryPrefix = ".wonder-launcher-update-";

    internal sealed record Staged(Guid Id, Version Version, LauncherReleaseAsset Asset, long InstalledLength, long InstalledWriteTicks);

    internal string StagePath(Guid id) => Path.Combine(installation.Directory, $"{TemporaryPrefix}{id:N}.tmp");

    internal Staged Prepare(LauncherRelease release)
    {
        var current = new FileInfo(installation.Executable);
        if (!installation.IsLightweight || (current.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new IOException(Tr("请直接从轻量版文件启动 Wonder 后再更新。"));
        return new(Guid.NewGuid(), release.Version, release.Asset!, current.Length, current.LastWriteTimeUtc.Ticks);
    }

    internal void Start(Staged update, bool restart)
    {
        using var parent = Process.GetCurrentProcess();
        // The lightweight entry and its cached .NET payload are separate executables. The
        // payload can act as the installer after it has released the normal instance lock.
        var start = new ProcessStartInfo(installation.Payload) { WorkingDirectory = installation.Directory };
        start.Environment[LauncherInstallation.PortableRootVariable] = Path.GetDirectoryName(dataDirectory)!;
        foreach (var value in new[]
        {
            Command, update.Id.ToString("N"), update.Version.ToString(), update.Asset.Sha256,
            Invariant(update.Asset.Size), Invariant(update.InstalledLength), Invariant(update.InstalledWriteTicks),
            Invariant(parent.Id), Invariant(parent.StartTime.ToUniversalTime().Ticks), restart ? "restart" : "exit"
        }) start.ArgumentList.Add(value);
        using var worker = Process.Start(start) ?? throw new IOException(Tr("无法启动轻量版更新进程。"));
    }

    internal static int Run(string[] args)
    {
        var installation = LauncherInstallation.Detect();
        if (installation is not { IsLightweight: true } || args.Length != 10 ||
            !Guid.TryParseExact(args[1], "N", out var id) || !Version.TryParse(args[2], out var version) ||
            !Version.TryParse(LauncherBuildInfo.Version, out var current) || version <= current ||
            !LauncherReleaseClient.IsSha256(args[3]) ||
            !long.TryParse(args[4], NumberStyles.None, CultureInfo.InvariantCulture, out var size) ||
            size is <= 0 or > LauncherReleaseClient.MaximumAssetBytes ||
            !long.TryParse(args[5], NumberStyles.None, CultureInfo.InvariantCulture, out var originalSize) ||
            !long.TryParse(args[6], NumberStyles.None, CultureInfo.InvariantCulture, out var originalStamp) ||
            !int.TryParse(args[7], NumberStyles.None, CultureInfo.InvariantCulture, out var parentId) || parentId <= 0 ||
            !long.TryParse(args[8], NumberStyles.None, CultureInfo.InvariantCulture, out var parentStamp) ||
            args[9] is not ("restart" or "exit")) return 2;
        var installer = new LauncherUpdateInstaller(installation, LauncherDataPaths.RootDirectory);
        return installer.Install(id, version, args[3], size, originalSize, originalStamp, parentId, parentStamp, args[9] == "restart");
    }

    private int Install(Guid id, Version version, string sha256, long size, long originalSize, long originalStamp,
        int parentId, long parentStamp, bool restart)
    {
        var staged = StagePath(id);
        var backup = Path.ChangeExtension(staged, ".backup");
        var replaced = false;
        try
        {
            WaitForParent(parentId, parentStamp);
            using (var guard = AcquireProfile())
            {
                Replace(staged, backup, sha256, size, originalSize, originalStamp, restart);
                replaced = true;
                SaveResult(dataDirectory, TrFormat($"已更新到 {LauncherBuildInfo.ForDisplay(version)}。"));
            }
            if (restart) Launch();
            DeleteTemporary(backup);
            return 0;
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException
            or Win32Exception or InvalidOperationException or TimeoutException)
        {
            LauncherDiagnostics.Warn("InstallLauncherUpdate", error);
            if (replaced && restart)
            {
                try
                {
                    using var guard = AcquireProfile();
                    File.Move(backup, installation.Executable, overwrite: true);
                    replaced = false;
                }
                catch (Exception rollbackError) when (rollbackError is IOException or UnauthorizedAccessException)
                { LauncherDiagnostics.Warn("RestoreLauncherExecutable", rollbackError); }
            }
            var result = replaced
                ? Tr("新版已安装，未能自动启动。请双击轻量版文件。")
                : Tr("更新未能安装，当前启动器仍可使用。可以重新检查更新。");
            SaveResult(dataDirectory, result);
            if (!replaced && restart)
            {
                try { Launch(); }
                catch (Exception launchError) when (launchError is Win32Exception or IOException or InvalidOperationException)
                { LauncherDiagnostics.Warn("RestartLauncherAfterFailedUpdate", launchError); }
            }
            if (!replaced) DeleteTemporary(backup);
            return 1;
        }
        finally { DeleteTemporary(staged); }
    }

    internal void Replace(string staged, string backup, string sha256, long size, long originalSize, long originalStamp, bool keepBackup)
    {
        if ((File.GetAttributes(staged) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException(Tr("临时更新文件已改变。"));
        using (var input = File.OpenRead(staged))
        {
            if (input.Length != size || !Convert.ToHexString(SHA256.HashData(input)).Equals(sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException(Tr("安装前的 SHA-256 校验失败。"));
        }
        if (OperatingSystem.IsLinux()) File.SetUnixFileMode(staged, File.GetUnixFileMode(installation.Executable));

        for (var attempt = 0; ; attempt++)
        {
            var original = new FileInfo(installation.Executable);
            if (!original.Exists || original.Length != originalSize || original.LastWriteTimeUtc.Ticks != originalStamp ||
                (original.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException(Tr("启动器文件已改变，请从当前版本重新检查更新。"));
            try
            {
                if (keepBackup && !File.Exists(backup)) File.Copy(installation.Executable, backup);
                File.Move(staged, installation.Executable, overwrite: true);
                return;
            }
            catch (Exception error) when (OperatingSystem.IsWindows() && attempt < 20 &&
                error is IOException or UnauthorizedAccessException)
            {
                // On Windows the Go entry process exits just after its .NET child.
                Thread.Sleep(150);
            }
        }
    }

    private LauncherInstanceGuard AcquireProfile()
    {
        if (LauncherInstanceGuard.TryAcquire(dataDirectory, out var guard, out _)) return guard!;
        throw new IOException(Tr("此 Wonder 数据目录仍在使用。"));
    }

    private static void WaitForParent(int id, long startTicks)
    {
        Process parent;
        try { parent = Process.GetProcessById(id); }
        catch (ArgumentException) { return; }
        using (parent)
        {
            try
            {
                if (!parent.HasExited && parent.StartTime.ToUniversalTime().Ticks == startTicks && !parent.WaitForExit(45_000))
                    throw new TimeoutException(Tr("等待旧启动器退出超时。"));
            }
            catch (InvalidOperationException) when (parent.HasExited) { }
        }
    }

    private void Launch()
    {
        var start = new ProcessStartInfo(installation.Executable) { WorkingDirectory = installation.Directory };
        using var process = Process.Start(start) ?? throw new IOException(Tr("无法重新打开 Wonder。"));
    }

    internal static string PreferenceDirectory(string dataDirectory) => Path.Combine(dataDirectory, "launcher-updates");

    internal static void SaveResult(string directory, string message)
    {
        try
        {
            var preferences = Directory.CreateDirectory(PreferenceDirectory(directory)).FullName;
            File.WriteAllText(Path.Combine(preferences, "last-result.txt"), message);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        { LauncherDiagnostics.Warn("SaveLauncherUpdateResult", error); }
    }

    internal static void DeleteTemporary(string path)
    {
        try { File.Delete(path); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        { LauncherDiagnostics.Warn("RemoveLauncherUpdateFile", error); }
    }

    private static string Invariant(long number) => number.ToString(CultureInfo.InvariantCulture);
}
