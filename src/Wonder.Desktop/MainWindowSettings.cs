// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.Themes.Fluent;
using Wonder.Core;
using Wonder.Workspace;
using static Wonder.Core.LauncherText;

namespace Wonder.Desktop;

public sealed partial class MainWindow
{
    private readonly string _settingsPath;
    private readonly LauncherSettingsStore _settingsStore;
    private LauncherSettings _settings = new();
    private LauncherSettings _lastStoredSettings = new();
    private SettingsWindow? _settingsWindow;
    private string? _settingsError;
    private bool _settingsLoadFailed;
    private LauncherSettings? _appliedSettings;
    private readonly DispatcherTimer _rangeSaveTimer = new() { Interval = TimeSpan.FromMilliseconds(220) };

    private bool ReadStartupSettings(LauncherStartupPreferences? startup)
    {
        if (startup is not null) LauncherText.Language = startup.SystemLanguage;
        var missing = false;
        ReadSettings(() =>
        {
            missing = true;
            return new LauncherSettings();
        });
        if (startup is not null)
        {
            LauncherText.Language = _settings.Language ?? startup.SystemLanguage;
            CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.CurrentUICulture = LauncherText.Culture;
            _settings = _settings with { Language = LauncherText.Language };
        }
        return missing;
    }

    private void InitializeSettings(bool newDefaultHome, bool missing, LauncherStartupPreferences? startup)
    {
        if (missing && newDefaultHome)
            _settings = DefaultHomePreset.CreateSettings() with { Language = _settings.Language };
        if (missing && startup is not null)
            _settings = _settings with { Theme = startup.ReadSystemTheme() ?? LauncherTheme.Dark };

        _rangeSaveTimer.Tick += (_, _) => CommitRange();
        ActualThemeVariantChanged += (_, _) => ApplyPalette();
        ApplySettings();
        if (!_settingsLoadFailed && ((missing && (newDefaultHome || startup is not null)) || _settings.Language != _lastStoredSettings.Language))
            SaveSettings();
    }

    private void ReadSettings(Func<LauncherSettings>? createDefault = null)
    {
        if (ReadStoredSettings(createDefault) is not { } stored) return;
        _settings = _lastStoredSettings = stored;
        _settingsLoadFailed = false;
        _settingsError = null;
    }

    private LauncherSettings? ReadStoredSettings(Func<LauncherSettings>? createDefault = null)
    {
        try
        {
            return createDefault is null ? _settingsStore.Load() : _settingsStore.Load(createDefault);
        }
        catch (Exception ex) when (IsSettingsStorageError(ex))
        {
            Wonder.Core.LauncherDiagnostics.Warn("ReadSettings", ex);
            _rangeSaveTimer.Stop();
            _settingsLoadFailed = true;
            _settingsError = TrFormat($"设置读取失败，原文件已保留。\n{ex.Message}\n可修复文件后重试，或确认恢复默认设置。");
            return null;
        }
    }

    private void OpenSettings()
    {
        _workspace.CancelGesture();
        if (_settingsWindow != null)
        {
            if (_settingsWindow.WindowState == WindowState.Minimized) _settingsWindow.WindowState = WindowState.Normal;
            _settingsWindow.Activate();
            return;
        }
        _settingsWindow = new SettingsWindow(_settings, _settingsPath, ChangeSettings, ResetSettings, RetrySettings, _instances,
            SetCurseForgeSessionKey, !string.IsNullOrWhiteSpace(GetCurseForgeApiKey()), telemetry: _telemetry,
            launcherUpdates: _launcherUpdates, restartToInstall: RestartToInstallLauncherUpdate)
        {
            FontFamily = FontFamily
        };
        _settingsWindow.FeedbackRequested += (_, _) => OpenTelemetryFeedback(_settingsWindow);
        _settingsWindow.UpdateStatus(_settingsError, _settingsLoadFailed);
        _settingsWindow.RangePreviewed += PreviewRange;
        _settingsWindow.RangeCommitted += CommitRange;
        _settingsWindow.Closed += (_, _) => { _settingsWindow = null; CommitRange(); };
        _settingsWindow.Show(this);
    }

    private void PreviewRange(LauncherSettings settings)
    {
        if (_settingsLoadFailed || _workspaceStorageClosed) return;
        _settings = settings;
        ApplySettings();
        // The slider and its label already hold the new value. Do not rebind the
        // entire dialog or synchronously replace the file at every intermediate tick.
        _rangeSaveTimer.Stop();
        if (_settings != _lastStoredSettings || _settingsError is not null) _rangeSaveTimer.Start();
    }

    private void CommitRange()
    {
        if (!_rangeSaveTimer.IsEnabled) return;
        _rangeSaveTimer.Stop();
        if (!_settingsLoadFailed && !_workspaceStorageClosed) SaveSettings();
    }

    private void ChangeSettings(LauncherSettings settings)
    {
        if (_settingsLoadFailed) return;
        _settings = settings;
        _settingsWindow?.SetValues(_settings);
        ApplySettings();
        SaveSettings();
    }

    internal WorkspacePresetAppearance? GetPresetAppearance(WorkspaceView view) =>
        view == _workspace && !_settingsLoadFailed ? new(_settings.Theme, _settings.Accent, _settings.InterfaceStyle) : null;

    internal LauncherSettings? GetDesktopPersonalization(WorkspaceView view) =>
        view == _workspace && !_settingsLoadFailed ? _settings : null;

    internal string? ApplyPresetAppearance(WorkspaceView view, WorkspacePresetAppearance appearance) =>
        ApplyPresetSettings(view, appearance.ApplyTo);

    internal string? ApplyDesktopPersonalization(WorkspaceView view, IReadOnlyDictionary<string, System.Text.Json.JsonElement> values) =>
        ApplyPresetSettings(view, current => DesktopPersonalization.Apply(current, values));

    private string? ApplyPresetSettings(WorkspaceView view, Func<LauncherSettings, LauncherSettings> change)
    {
        if (GetPresetAppearance(view) is null) return Tr("当前无法安全写入外观设置，可以单独应用布局。");
        var stored = ReadStoredSettings();
        if (stored is null)
        {
            _settingsWindow?.UpdateStatus(_settingsError, _settingsLoadFailed);
            UpdateStorageStatus();
            return Tr("外观未应用。可以取消勾选外观后单独应用布局。\n") + _settingsError;
        }
        var hasUnsavedChanges = _settings != _lastStoredSettings;
        if (hasUnsavedChanges && stored != _lastStoredSettings && stored != _settings)
            return Tr("本机有尚未保存的设置，磁盘设置也已更改。外观未应用。可以取消勾选外观后单独应用布局。");
        var candidate = change(hasUnsavedChanges ? _settings : stored);
        if (!SaveSettings(candidate)) return Tr("外观未应用。可以取消勾选外观后单独应用布局。\n") + _settingsError;
        _settings = candidate;
        _settingsWindow?.SetValues(candidate);
        ApplySettings();
        return null;
    }

    private void ApplySettings()
    {
        var previous = _appliedSettings;
        _appliedSettings = _settings;
        WonderMotion.Configure(_settings.MotionMode, _settings.MotionSpeedPercent);
        if (previous?.DownloadSource != _settings.DownloadSource ||
            previous.ConcurrentDownloads != _settings.ConcurrentDownloads ||
            previous.DownloadConnections != _settings.DownloadConnections ||
            previous.DownloadRetries != _settings.DownloadRetries)
        {
            _downloads.SetOptions(new DownloadOptions
            {
                Source = _settings.DownloadSource, ConcurrentFiles = _settings.ConcurrentDownloads,
                ConnectionsPerFile = _settings.DownloadConnections, RetryCount = _settings.DownloadRetries
            });
        }
        if (previous?.DefaultResourceProvider != _settings.DefaultResourceProvider)
            _downloadCenter?.SetResourceProvider(_settings.DefaultResourceProvider);
        if (previous?.Theme != _settings.Theme && Avalonia.Application.Current is { } application)
        {
            application.RequestedThemeVariant = _settings.Theme switch
            {
                LauncherTheme.Light => ThemeVariant.Light,
                LauncherTheme.Dark => ThemeVariant.Dark,
                _ => ThemeVariant.Default
            };
        }
        if (previous?.Theme != _settings.Theme || previous.Accent != _settings.Accent || previous.InterfaceStyle != _settings.InterfaceStyle)
            ApplyPalette();
        _workspace.ApplySettings(_settings);
        if (previous?.InstanceLayout != _settings.InstanceLayout)
            _instanceManager?.SetLayout(_settings.InstanceLayout);
        if (previous?.WorkspacePadding != _settings.WorkspacePadding)
            _workspace.Margin = new Thickness(_settings.WorkspacePadding);
    }

    private void ApplyPalette()
    {
        Palette.Apply(ActualThemeVariant == ThemeVariant.Light, _settings.Accent, _settings.InterfaceStyle,
            batchIcons: IsVisible && WonderMotion.DecorationsEnabled);
        if (Avalonia.Application.Current is not { } application) return;
        foreach (var theme in application.Styles.OfType<FluentTheme>())
            foreach (var variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
            {
                if (!theme.Palettes.TryGetValue(variant, out var palette))
                    theme.Palettes[variant] = palette = new ColorPaletteResources();
                palette.Accent = Palette.AccentFor(_settings.Accent, variant == ThemeVariant.Light);
            }
    }

    private bool SaveSettings(LauncherSettings? candidate = null)
    {
        _rangeSaveTimer.Stop();
        try
        {
            var settings = candidate ?? _settings;
            _settingsStore.Save(settings);
            _lastStoredSettings = settings;
            _settingsLoadFailed = false;
            _settingsError = null;
        }
        catch (Exception ex) when (IsSettingsStorageError(ex))
        {
            Wonder.Core.LauncherDiagnostics.Warn("SaveSettings", ex);
            _settingsError = TrFormat($"设置尚未保存。检查文件和目录的写入权限后点击重试。\n{ex.Message}");
        }
        _settingsWindow?.UpdateStatus(_settingsError, _settingsLoadFailed);
        UpdateStorageStatus();
        return _settingsError is null;
    }

    private void RetrySettings()
    {
        if (_settingsLoadFailed)
        {
            ReadSettings();
            ApplySettings();
            _settingsWindow?.SetValues(_settings);
            _settingsWindow?.UpdateStatus(_settingsError, _settingsLoadFailed);
            UpdateStorageStatus();
        }
        else SaveSettings();
    }

    private void ResetSettings()
    {
        // The window asks for confirmation before replacing an unreadable file.
        // From this point Retry means retry the confirmed write, not reload the bad file.
        _settingsLoadFailed = false;
        _settings = new LauncherSettings { Language = _settings.Language, LastStartupLogoDate = _settings.LastStartupLogoDate };
        ApplySettings();
        _settingsWindow?.SetValues(_settings);
        SaveSettings();
    }

    private static bool IsSettingsStorageError(Exception ex) => ex is System.IO.IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException or ArgumentException;
}
