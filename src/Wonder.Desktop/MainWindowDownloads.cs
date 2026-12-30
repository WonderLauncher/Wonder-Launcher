// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.
using Avalonia.Controls;
using Wonder.Application;
using Wonder.Core;

namespace Wonder.Desktop;

public sealed partial class MainWindow
{
    private readonly DownloadService _downloads;
    private DownloadCenterWindow? _downloadCenter;

    private void OpenDownloadCenter() => OpenDownloadCenter(null);

    internal void OpenDownloadCenter(ResourceOrigin? source)
    {
        _workspace.CancelGesture();
        if (_downloadCenter is not null)
        {
            if (_downloadCenter.WindowState == WindowState.Minimized) _downloadCenter.WindowState = WindowState.Normal;
            _downloadCenter.Activate();
            if (source != null) _downloadCenter.BrowseSource(source);
            return;
        }
        _downloadCenter = new DownloadCenterWindow(_downloads, _instances, OpenDownloadSettings, _settings.DefaultResourceProvider, initialSource: source) { FontFamily = FontFamily };
        _downloadCenter.Closed += (_, _) => _downloadCenter = null;
        _downloadCenter.Show(this);
    }

    private void OpenDownloadSettings()
    {
        OpenSettings();
        _settingsWindow?.ShowLauncherSettings();
    }
}
