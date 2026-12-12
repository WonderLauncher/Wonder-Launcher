// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Wonder.Application;
using static Wonder.Core.LauncherText;

namespace Wonder.Desktop;

public sealed partial class MainWindow
{
    private LauncherUpdates? _launcherUpdates;
    private bool _restartForUpdate;

    private void InitializeLauncherUpdates(string dataDirectory, bool normalProfile)
    {
        if (!normalProfile) return;
        var updates = new LauncherUpdates(dataDirectory, LauncherInstallation.Detect(), LauncherReleaseClient.Official);
        _launcherUpdates = updates;
        Opened += (_, _) => UiOperation.Start(updates.CheckAtStartupAsync, () => _workspaceStorageClosed);
        Closed += (_, _) => updates.Close(install: !_forceClose, restart: _restartForUpdate);
    }

    private bool CanRestartForUpdate() => _launcherUpdates?.Ready == true &&
        _instances.LaunchPhase is not (LaunchPhase.Preparing or LaunchPhase.Running);

    private string? RestartToInstallLauncherUpdate()
    {
        if (_launcherUpdates?.Ready != true || _waitingToClose || _workspaceStorageClosed || _exitSavedRevision.HasValue)
            return Tr("当前无法重启，请稍后重试。");
        if (!CanRestartForUpdate())
            return Tr("请先结束当前的游戏启动或关闭游戏。");
        _restartForUpdate = true;
        RequestClose();
        return null;
    }
}
