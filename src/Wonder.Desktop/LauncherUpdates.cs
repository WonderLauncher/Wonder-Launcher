// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.ComponentModel;
using System.Net;
using System.Text.Json;
using Wonder.Core;
using static Wonder.Core.LauncherText;

namespace Wonder.Desktop;

internal sealed class LauncherUpdates
{
    private readonly LauncherInstallation? _installation;
    private readonly LauncherReleaseClient _releases;
    private readonly LauncherUpdateInstaller? _installer;
    private readonly string _dataDirectory, _automaticPreference;
    private CancellationTokenSource? _operation;
    private LauncherUpdateInstaller.Staged? _staged;
    private bool _automaticOperation, _stagedAutomatically, _closed;

    internal LauncherUpdates(string directory, LauncherInstallation? installation, LauncherReleaseClient releases)
    {
        _dataDirectory = directory;
        _installation = installation;
        _releases = releases;
        if (installation is { IsLightweight: true }) _installer = new LauncherUpdateInstaller(installation, directory);
        var preferences = LauncherUpdateInstaller.PreferenceDirectory(directory);
        _automaticPreference = Path.Combine(preferences, "automatic");
        Automatic = CanInstall && File.Exists(_automaticPreference);
        try
        {
            var result = new FileInfo(Path.Combine(preferences, "last-result.txt"));
            if (result.Exists && result.Length <= 1024) LastResult = File.ReadAllText(result.FullName);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        { LauncherDiagnostics.Warn("ReadLauncherUpdateResult", error); }
    }

    internal event Action? Changed;
    internal bool IsSourceBuild => _installation is null;
    internal bool CanInstall => _installer is not null;
    internal bool Automatic { get; private set; }
    internal bool IsBusy => _operation is not null;
    internal bool Ready => _staged is not null;
    internal LauncherRelease? Release { get; private set; }
    internal int? Progress { get; private set; }
    internal string Edition => IsSourceBuild ? Tr("源码构建 · 基础轻量版") : CanInstall ? Tr("标准轻量版") : Tr("便携版");
    internal string Status { get; private set; } = Tr("尚未检查更新。");
    internal string? LastResult { get; }

    internal bool SetAutomatic(bool enabled)
    {
        if (_closed || !CanInstall) return false;
        try
        {
            if (enabled)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_automaticPreference)!);
                using var preference = File.Create(_automaticPreference);
            }
            else File.Delete(_automaticPreference);
            Automatic = enabled;
            if (!enabled)
            {
                if (_automaticOperation) _operation?.Cancel();
                if (_stagedAutomatically && Ready)
                {
                    DiscardStaged();
                    Status = Tr("自动更新已关闭。可手动下载更新。");
                }
            }
            Changed?.Invoke();
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            LauncherDiagnostics.Warn("SaveLauncherUpdatePreference", error);
            Status = Tr("未能保存自动更新设置，请检查 WonderData 的写入权限。");
            Changed?.Invoke();
            return false;
        }
    }

    internal Task CheckAtStartupAsync() => Automatic ? CheckAsync(automatic: true) : Task.CompletedTask;

    internal Task CheckAsync(bool automatic = false) => RunAsync(automatic, async (operation, stop) =>
    {
        ShowStatus(Tr("正在检查 GitHub Releases…"));
        var current = Version.Parse(LauncherBuildInfo.Version);
        Release = await _releases.CheckAsync(current, _installation?.AssetSuffix, stop);
        stop.ThrowIfCancellationRequested();
        ShowStatus(Release switch
        {
            null => Tr("当前已是最新版本。"),
            _ when IsSourceBuild => TrFormat($"发现新版本 {Release.DisplayVersion}。可从发行页获取源码。"),
            { Asset: null } => TrFormat($"发现 {Release.DisplayVersion}。当前发行类型暂无匹配的可校验下载文件。"),
            _ => TrFormat($"发现新版本 {Release.DisplayVersion}。")
        });
        if (automatic && Release?.Asset is not null) await DownloadCoreAsync(Release, operation, stop);
    });

    internal Task DownloadAsync() => Release is { Asset: not null } release && CanInstall
        ? RunAsync(false, (operation, stop) => DownloadCoreAsync(release, operation, stop))
        : Task.CompletedTask;

    private async Task DownloadCoreAsync(LauncherRelease release, CancellationTokenSource operation, CancellationToken stop)
    {
        var installer = _installer!;
        var staged = installer.Prepare(release);
        Progress = 0;
        ShowStatus(TrFormat($"正在下载 {release.DisplayVersion}，下载完成后会校验 SHA-256。"));
        var progress = new Progress<int>(value =>
        {
            if (_closed || _operation != operation) return;
            Progress = value;
            Changed?.Invoke();
        });
        try
        {
            await _releases.DownloadAsync(staged.Asset, installer.StagePath(staged.Id), progress, stop);
            stop.ThrowIfCancellationRequested();
            _staged = staged;
            _stagedAutomatically = _automaticOperation;
            ShowStatus(TrFormat($"已下载并校验 {release.DisplayVersion}。退出后安装，也可现在重启更新。"));
        }
        finally
        {
            if (_staged != staged) LauncherUpdateInstaller.DeleteTemporary(installer.StagePath(staged.Id));
        }
    }

    private async Task RunAsync(bool automatic, Func<CancellationTokenSource, CancellationToken, Task> action)
    {
        if (_closed || IsBusy || Ready || automatic && !Automatic) return;
        using var operation = new CancellationTokenSource();
        _operation = operation;
        _automaticOperation = automatic;
        try { await action(operation, operation.Token); }
        catch (OperationCanceledException) when (operation.IsCancellationRequested)
        { if (!_closed) ShowStatus(Tr("已取消自动更新。")); }
        catch (Exception error) when (error is HttpRequestException or IOException or InvalidDataException
            or UnauthorizedAccessException or JsonException or OperationCanceledException)
        {
            LauncherDiagnostics.Warn("DownloadLauncherUpdate", error);
            if (!_closed) ShowStatus(error switch
            {
                HttpRequestException { StatusCode: HttpStatusCode.TooManyRequests or HttpStatusCode.Forbidden } =>
                    Tr("GitHub 限制了更新请求，请稍后重试或打开发行页。"),
                HttpRequestException or OperationCanceledException => Tr("暂时无法连接 GitHub，请稍后重试。"),
                InvalidDataException => error.Message,
                JsonException => Tr("GitHub 发行信息格式异常，请稍后重试。"),
                _ => Tr("无法写入更新文件，请检查轻量版所在目录的写入权限和剩余空间。")
            });
        }
        finally
        {
            Progress = null;
            _operation = null;
            _automaticOperation = false;
            if (!_closed) Changed?.Invoke();
        }
    }

    internal void Close(bool install, bool restart)
    {
        if (_closed) return;
        _closed = true;
        _operation?.Cancel();
        if (install && _staged is { } staged)
        {
            try
            {
                _installer!.Start(staged, restart);
                _staged = null;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or Win32Exception or InvalidOperationException)
            {
                LauncherDiagnostics.Warn("StartLauncherUpdate", error);
                LauncherUpdateInstaller.SaveResult(_dataDirectory, Tr("无法启动更新进程。当前启动器仍可使用。"));
            }
        }
        DiscardStaged();
    }

    private void DiscardStaged()
    {
        if (_staged is { } staged) LauncherUpdateInstaller.DeleteTemporary(_installer!.StagePath(staged.Id));
        _staged = null;
    }

    private void ShowStatus(string message)
    {
        Status = message;
        Changed?.Invoke();
    }
}
