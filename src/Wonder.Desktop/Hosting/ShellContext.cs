// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia.Controls;
using Avalonia.Threading;
using Wonder.Core;
using static Wonder.Core.LauncherText;

namespace Wonder.Desktop.Hosting;

/// <summary>A trusted shell can request the native desktop without starting a second launcher.</summary>
public sealed class ShellContext
{
    private readonly Func<MainWindow> _createDesktop;
    private readonly Action<Window> _manage;
    private MainWindow? _desktop;
    private Window? _shell;
    private bool _waiting;

    internal ShellContext(LauncherRuntime runtime, Func<MainWindow> createDesktop, Action<Window> manage)
        => (Runtime, _createDesktop, _manage) = (runtime, createDesktop, manage);

    public LauncherRuntime Runtime { get; }

    public MainWindow OpenDesktop()
    {
        Dispatcher.UIThread.VerifyAccess();
        var shell = RequireShell();
        if (_desktop is null)
        {
            var desktop = _createDesktop();
            _desktop = desktop;
            desktop.Closed += (_, _) => _desktop = null;
            desktop.Show(shell);
        }
        else
        {
            if (_desktop.WindowState == WindowState.Minimized) _desktop.WindowState = WindowState.Normal;
            _desktop.Activate();
        }
        return _desktop;
    }

    public void ManageExtensions() => _manage(RequireShell());

    private Window RequireShell() => !_waiting && _shell is { IsVisible: true } shell
        ? shell : throw new InvalidOperationException("The custom shell is not active.");

    internal Window Attach(Window shell)
    {
        ArgumentNullException.ThrowIfNull(shell);
        if (shell.IsVisible || shell is MainWindow || shell.Owner is not null)
            throw new InvalidOperationException("A replacement shell must be a new, unowned window.");
        _shell = shell;
        Runtime.OpenDesktop = OpenDesktop;
        Runtime.Attach(shell, secondary: false);
        shell.Closing += OnClosing;
        shell.Closed += (_, _) =>
        {
            _shell = null;
            Runtime.Dispose();
        };
        return shell;
    }

    private void OnClosing(object? sender, WindowClosingEventArgs args)
    {
        if (args.Cancel || _shell is null) return;
        if (_waiting) { args.Cancel = true; return; }
        try
        {
            var pending = Runtime.PrepareShutdownAsync();
            if (pending.IsCompletedSuccessfully)
            {
                // A later Closing observer can still veto this request.
                Dispatcher.UIThread.Post(() =>
                {
                    if (_shell is not null && !_waiting && args.Cancel) Runtime.CancelShutdown();
                });
                return;
            }
            args.Cancel = _waiting = true;
            UiOperation.Start(() => DrainAndCloseAsync(pending));
        }
        catch (Exception error)
        {
            args.Cancel = true;
            CancelClose(error);
        }
    }

    private async Task DrainAndCloseAsync(Task pending)
    {
        try
        {
            await pending;
            await Dispatcher.Yield();
            _waiting = false;
            _shell?.Close();
        }
        catch (Exception error) { CancelClose(error); }
        finally
        {
            _waiting = false;
            if (_shell is not null) Runtime.CancelShutdown();
        }
    }

    private void CancelClose(Exception error)
    {
        Runtime.CancelShutdown();
        LauncherDiagnostics.Warn("CloseCustomShell", error);
        if (_shell is { } shell) shell.Title = Tr("关闭失败，请检查本地存储后重试。");
    }
}
