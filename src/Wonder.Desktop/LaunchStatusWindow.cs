// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Wonder.Application;
using Wonder.Core;
using static Wonder.Core.LauncherText;

namespace Wonder.Desktop;

internal sealed class LaunchStatusWindow : ToolWindow, IDisposable
{
    private readonly InstanceService _service;
    private readonly StatusTextBlock _status = new();
    private readonly TextBox _logs = new() { IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, FontSize = 12 };
    private readonly Button _cancel = new() { Content = Tr("取消启动准备") };
    private int _pending;
    private bool _disposed;

    public LaunchStatusWindow(InstanceService service)
    {
        _service = service;
        Title = Tr("启动状态 · Wonder"); Width = 740; Height = 520; MinWidth = 480; MinHeight = 320;
        PageStyles.ApplyWindowTheme(this);
        WonderMark.ApplyIcon(this);
        var layout = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto"), Margin = new Thickness(24), RowSpacing = 14 };
        var header = new StackPanel { Spacing = 8 };
        header.Children.Add(PageStyles.PageTitle(Tr("启动状态")));
        AutomationProperties.SetName(_status, Tr("当前启动状态")); header.Children.Add(_status);
        layout.Children.Add(header);
        AutomationProperties.SetName(_logs, Tr("最近启动日志"));
        Grid.SetRow(_logs, 1); layout.Children.Add(_logs);
        var footer = new StackPanel { Spacing = 10 };
        footer.Children.Add(PageStyles.Hint(Tr("保留最近 200 行日志。关闭此窗口后，启动准备和游戏继续运行。")));
        AutomationProperties.SetName(_cancel, Tr("取消启动准备"));
        _cancel.HorizontalAlignment = HorizontalAlignment.Left;
        _cancel.Click += (_, _) => _service.CancelPreparation(); footer.Children.Add(_cancel);
        Grid.SetRow(footer, 2); layout.Children.Add(footer); Content = layout;
        service.Changed += ServiceChanged;
        service.LogChanged += ServiceChanged;
        PropertyChanged += (_, args) =>
        {
            if ((args.Property == WindowStateProperty || args.Property == IsVisibleProperty) &&
                IsVisible && WindowState != WindowState.Minimized) Refresh();
        };
        Closed += (_, _) => Dispose();
        Refresh();
    }

    private void ServiceChanged(object? sender, EventArgs args)
    {
        if (Dispatcher.UIThread.CheckAccess()) Refresh();
        else if (Interlocked.Exchange(ref _pending, 1) == 0) Dispatcher.UIThread.Post(() =>
        {
            Interlocked.Exchange(ref _pending, 0);
            Refresh();
        });
    }

    private void Refresh()
    {
        if (_disposed || WindowState == WindowState.Minimized) return;
        _status.Text = _service.Error is { } error ? _service.StatusMessage + "\n" + error : _service.StatusMessage;
        _status.IsError = _service.Error is not null;
        var text = _service.LogText;
        if (_logs.Text != text) { _logs.Text = text; _logs.CaretIndex = text.Length; }
        _cancel.IsVisible = _service.LaunchPhase == LaunchPhase.Preparing;
        _cancel.IsEnabled = _cancel.IsVisible;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _service.Changed -= ServiceChanged;
        _service.LogChanged -= ServiceChanged;
    }
}
