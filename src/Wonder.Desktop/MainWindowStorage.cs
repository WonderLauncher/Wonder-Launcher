// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia.Controls;
using Avalonia.Threading;
using Wonder.Core;
using Wonder.Workspace;
using static Wonder.Core.LauncherText;

namespace Wonder.Desktop;

public sealed partial class MainWindow
{
    private readonly DispatcherTimer _workspaceSaveTimer = new() { Interval = TimeSpan.FromMilliseconds(350) };
    private WorkspaceSaveQueue _workspaceSaves = null!;
    private long _workspaceRevision;
    private bool _workspaceStorageClosed;
    private bool _waitingToClose;
    private bool _forceClose;
    private string? _closeError;

    private void InitializeWorkspaceStorage(Action<WorkspaceDocument> saveWorkspace)
    {
        _workspaceSaves = new WorkspaceSaveQueue(saveWorkspace);
        _workspaceSaves.Changed += WorkspaceSaveCompleted;
        _workspaceSaveTimer.Tick += SaveWorkspaceAfterDelay;
    }

    private void WorkspaceChanged(object? sender, EventArgs args)
    {
        if (_loadFailed || _workspaceStorageClosed) return;
        _workspaceRevision++;
        _workspaceSaveTimer.Stop();
        _workspaceSaveTimer.Start();
    }

    private void SaveWorkspaceAfterDelay(object? sender, EventArgs args)
    {
        // Keep the dirty revision pending while a divider or other layout gesture is a preview.
        // Cancellation rolls back without Changed; the next tick captures only committed state.
        if (_workspace.HasPendingGesture) return;
        _workspaceSaveTimer.Stop();
        QueueWorkspaceSave();
    }

    private bool QueueWorkspaceSave()
    {
        if (_loadFailed || _workspaceStorageClosed) return false;
        try
        {
            var snapshot = WorkspaceStore.CaptureSnapshot(_workspace.Document);
            _workspaceSaves.Enqueue(_workspaceRevision, snapshot);
            return true;
        }
        catch (Exception exception) when (IsWorkspaceStorageError(exception))
        {
            LauncherDiagnostics.Warn("CaptureWorkspace", exception);
            _error = TrFormat($"布局尚未保存。\n{exception.Message}");
            UpdateStorageStatus();
            return false;
        }
    }

    private void RetryWorkspaceSave()
    {
        if (_loadFailed || _workspaceStorageClosed) return;
        _workspace.CancelGesture();
        _workspaceSaveTimer.Stop();
        _workspaceRevision++;
        QueueWorkspaceSave();
    }

    private void WorkspaceSaveCompleted(object? sender, EventArgs args) => Dispatcher.UIThread.Post(() =>
    {
        if (!_workspaceStorageClosed) ApplyWorkspaceSaveStatus();
    });

    private void ApplyWorkspaceSaveStatus()
    {
        var status = _workspaceSaves.Status;
        if (status.Error is not null) _error = TrFormat($"布局尚未保存。\n{status.Error.Message}");
        else if (status.SavedRevision >= _workspaceRevision)
        {
            _error = null;
            _workspace.Document.Version = _workspace.Document.StorageVersion;
        }
        UpdateStorageStatus();
    }

    protected override void OnClosing(WindowClosingEventArgs args)
    {
        // A normal close already approved by observers is pending only its visual exit.
        if (_exitSavedRevision.HasValue && !_forceClose && args.CloseReason == WindowCloseReason.WindowClosing)
        {
            if (!_completingDesktopExit) { args.Cancel = true; return; }
        }
        else base.OnClosing(args);
        if (args.Cancel)
        {
            if (_exitSavedRevision.HasValue) { _desktopMotion?.Stop(); _exitSavedRevision = null; }
            if (!_waitingToClose)
            {
                _restartForUpdate = false;
                CancelRuntimeShutdown();
            }
            return;
        }
        if (_restartForUpdate && !CanRestartForUpdate())
        {
            _restartForUpdate = false;
            args.Cancel = true;
            CancelRuntimeShutdown();
            return;
        }
        if (_forceClose)
        {
            if (!_secondary) _instances.CancelPreparation();
            _restartForUpdate = false;
            return;
        }
        if (_waitingToClose) { args.Cancel = true; return; }

        _closeError = null;
        try
        {
            // An earlier release, debounce or dialog close can already have tried and
            // failed to persist the current value. Retry on every ordinary close.
            var pendingSettings = _rangeSaveTimer.IsEnabled || _settingsError is not null && _settings != _lastStoredSettings;
            if (!_settingsLoadFailed && pendingSettings && !SaveSettings())
            {
                args.Cancel = true;
                CancelRuntimeShutdown();
                SetCloseError(_settingsError!);
                return;
            }
            var pending = _secondary ? Task.CompletedTask : Runtime.PrepareShutdownAsync();
            if (!pending.IsCompletedSuccessfully)
            {
                args.Cancel = true;
                _waitingToClose = true;
                UpdateStorageStatus();
                var skipExit = _skipDesktopExit || _completingDesktopExit || args.CloseReason != WindowCloseReason.WindowClosing;
                UiOperation.Start(() => CloseAfterStorageAsync(pending, skipExit), () => _workspaceStorageClosed);
                return;
            }
            // A background update during the exit still gets a final flush.
            if (_exitSavedRevision != _workspaceRevision) CloseWorkspace(args);
            if (args.Cancel)
            {
                CancelRuntimeShutdown();
                SetCloseError(Tr("布局保存未完成。"));
            }
            else PlayDesktopExit(args);
        }
        catch (Exception error)
        {
            _waitingToClose = false;
            args.Cancel = true;
            CancelRuntimeShutdown();
            LauncherDiagnostics.Warn("CloseLauncher", error);
            SetCloseError(Tr("本地存储操作异常。"));
        }
    }

    private void CancelRuntimeShutdown()
    {
        if (!_secondary) Runtime.CancelShutdown();
    }

    internal void CloseWithHost()
    {
        _skipDesktopExit = true;
        try { Close(); }
        finally { _skipDesktopExit = false; }
    }

    internal async Task CloseAfterStorageAsync(Task pending, bool skipExit = false)
    {
        try
        {
            await pending;
            // The canceled closing event must finish before requesting close again.
            await Dispatcher.Yield();
        }
        catch (Exception error)
        {
            LauncherDiagnostics.Warn("WaitForStorageOnClose", pending.Exception ?? error);
            CancelRuntimeShutdown();
            if (!_workspaceStorageClosed) SetCloseError(Tr("等待下载、账户或实例存储操作时失败。"));
            return;
        }
        finally
        {
            _waitingToClose = false;
            if (!_workspaceStorageClosed) UpdateStorageStatus();
        }
        if (_workspaceStorageClosed) return;
        _skipDesktopExit = skipExit;
        try { RequestClose(); }
        finally { _skipDesktopExit = false; }
    }

    private void RequestClose()
    {
        try { Close(); }
        finally
        {
            // An owned window can veto before OnClosing, including the second close
            // after a storage wait or the desktop exit animation.
            if (!_workspaceStorageClosed && !_waitingToClose && (!_exitSavedRevision.HasValue || _completingDesktopExit))
            {
                _restartForUpdate = false;
                CancelRuntimeShutdown();
            }
        }
    }

    private void SetCloseError(string message)
    {
        _restartForUpdate = false;
        _closeError = message + Tr(" 可以重试关闭，或强制退出。未完成保存的更改可能丢失。");
        UpdateStorageStatus();
    }

    private void ForceClose()
    {
        _forceClose = true;
        try { Close(); }
        finally { _forceClose = false; }
    }

    private void CloseWorkspace(WindowClosingEventArgs args)
    {
        _workspace.CancelGesture();
        if (_loadFailed || args.Cancel) return;
        _workspaceSaveTimer.Stop();
        _workspaceRevision++;
        if (!QueueWorkspaceSave()) { args.Cancel = true; return; }
        try { _workspaceSaves.FlushAsync().GetAwaiter().GetResult(); }
        catch (Exception exception) when (IsWorkspaceStorageError(exception))
        {
            _error = TrFormat($"布局尚未保存。\n{exception.Message}");
            args.Cancel = true;
        }
        ApplyWorkspaceSaveStatus();
    }

    private void DisposeWorkspaceStorage()
    {
        _workspaceStorageClosed = true;
        _rangeSaveTimer.Stop();
        _workspaceSaveTimer.Stop();
        _workspaceSaveTimer.Tick -= SaveWorkspaceAfterDelay;
        _workspace.Changed -= WorkspaceChanged;
        _workspaceSaves.Changed -= WorkspaceSaveCompleted;
        _workspaceSaves.Dispose();
    }

    private static bool IsWorkspaceStorageError(Exception exception) =>
        exception is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException or ArgumentException;
}
