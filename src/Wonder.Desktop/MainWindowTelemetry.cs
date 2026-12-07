// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using Wonder.Application;

namespace Wonder.Desktop;

public sealed partial class MainWindow
{
    private SentryTelemetry _telemetry = null!;
    private TelemetryFeedbackWindow? _feedbackWindow;
    private DispatcherTimer? _feedbackTimer;
    private int _observedLaunchPhase;

    private void InitializeTelemetry(string directory, bool normalProfile)
    {
        _telemetry = new SentryTelemetry(directory, normalProfile ? SentryTelemetry.DefaultDsn : null);
        Closed += (_, _) =>
        {
            _instances.Changed -= ObserveGameTelemetry;
            _feedbackTimer?.Stop();
            _telemetry.Dispose();
        };
        if (!_telemetry.IsAvailable) return;
        _instances.Changed += ObserveGameTelemetry;
        Opened += (_, _) =>
        {
            _ = _telemetry.RecordAsync(TelemetryEvent.LauncherOpened);
            if (_telemetry.HasOfferedFeedback) return;
            _feedbackTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            var lastTick = Stopwatch.GetTimestamp();
            _feedbackTimer.Tick += (_, _) =>
            {
                var now = Stopwatch.GetTimestamp();
                var seconds = Math.Min(5, (int)Math.Round(Stopwatch.GetElapsedTime(lastTick, now).TotalSeconds));
                lastTick = now;
                if (Avalonia.Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lifetime &&
                    lifetime.Windows.Any(window => window.IsActive && window.WindowState != WindowState.Minimized))
                    _telemetry.AddActiveSeconds(seconds);
                if (_telemetry.ShouldOfferFeedback && IsActive && !_waitingToClose && !_workspace.HasPendingGesture &&
                    !OwnedWindows.Any(window => window.IsVisible))
                    OpenTelemetryFeedback();
            };
            _feedbackTimer.Start();
        };
    }

    private void ObserveGameTelemetry(object? sender, EventArgs args)
    {
        var phase = _instances.LaunchPhase;
        if ((LaunchPhase)Interlocked.Exchange(ref _observedLaunchPhase, (int)phase) == phase || !_telemetry.IsEnabled) return;
        if (phase is not (LaunchPhase.Running or LaunchPhase.Failed)) return;
        var kind = phase == LaunchPhase.Running ? TelemetryEvent.GameProcessStarted : TelemetryEvent.GameFailed;
        Dispatcher.UIThread.Post(() => _ = _telemetry.RecordAsync(kind));
    }

    private void OpenTelemetryFeedback(Window? owner = null)
    {
        if (!_telemetry.IsAvailable || _workspaceStorageClosed) return;
        if (_feedbackWindow is not null)
        {
            if (_feedbackWindow.WindowState == WindowState.Minimized) _feedbackWindow.WindowState = WindowState.Normal;
            _feedbackWindow.Activate();
            return;
        }
        _workspace.CancelGesture();
        var window = new TelemetryFeedbackWindow(_telemetry) { FontFamily = FontFamily };
        _feedbackWindow = window;
        window.Closed += (_, _) => _feedbackWindow = null;
        window.Show(owner ?? this);
        _telemetry.MarkFeedbackOffered();
        _feedbackTimer?.Stop();
    }
}
