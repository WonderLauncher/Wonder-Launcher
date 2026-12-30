// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.
using System.Diagnostics;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Threading;
using Wonder.Core;
using Wonder.Extensibility.Contracts;
using static Wonder.Core.LauncherText;

namespace Wonder.Desktop;

/// <summary>A host-owned, non-modal guide. Targets navigate; only the player confirms a target step.</summary>
internal sealed partial class PluginGuideWindow : Window
{
    private readonly PluginGuideRegistration _guide;
    private readonly Func<PluginGuideTarget, string> _navigate;
    private readonly Action<PluginGuideResult> _complete;
    private readonly Stopwatch _clock = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(25) };
    private readonly TextBlock _message = new() { FontSize = 15, LineHeight = 23, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private readonly TextBlock _progress = PageStyles.Hint("");
    private readonly TextBlock _status = PageStyles.Hint("");
    private readonly Button _open = new() { MinHeight = 34, Padding = new Thickness(14, 7) };
    private readonly Button _next = new() { Content = Tr("继续"), MinHeight = 34, Padding = new Thickness(14, 7) };
    private bool _targetOpened, _finished, _withdrawn, _stepSaveFailed;
    private PluginGuideResult? _completionFailed;
    private double _stepAt, _elapsed;
    internal int StepIndex { get; private set; }

    internal PluginGuideWindow(PluginGuideRegistration guide, Func<PluginGuideTarget, string> navigate,
        Action<PluginGuideResult> complete, Func<System.IO.FileStream>? openVideo = null)
    {
        _guide = guide; _navigate = navigate; _complete = complete;
        StepIndex = guide.StartStep;
        Title = guide.Title; Width = 460; MinWidth = 380; MaxWidth = 600;
        SizeToContent = SizeToContent.Height; CanResize = false; ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Palette.Background; Foreground = Palette.Text;
        WonderMark.ApplyIcon(this);
        AutomationProperties.SetName(_message, Tr("教程内容"));
        AutomationProperties.SetName(_progress, Tr("教程进度"));
        AutomationProperties.SetName(_status, Tr("教程操作说明"));
        AutomationProperties.SetName(_open, Tr("打开教程目标"));
        AutomationProperties.SetName(_next, Tr("继续教程"));
        Closing += (_, args) =>
        {
            if (args.CloseReason is WindowCloseReason.OwnerWindowClosing or WindowCloseReason.ApplicationShutdown or WindowCloseReason.OSShutdown)
                _withdrawn = true;
            if (!_finished && !_withdrawn) args.Cancel = !TryComplete(_completionFailed ?? PluginGuideResult.Skipped);
        };
        KeyDown += (_, args) => { if (args.Key == Key.Escape) { args.Handled = true; Finish(PluginGuideResult.Skipped); } };
        if (guide.Course is { } course)
        {
            BuildCourse(course, openVideo);
            return;
        }
        var body = new StackPanel { Margin = new Thickness(24), Spacing = 16 };
        body.Children.Add(_progress);
        body.Children.Add(_message);
        _message.MinHeight = 48;
        body.Children.Add(_status);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, HorizontalAlignment = HorizontalAlignment.Right };
        var skip = new Button { Content = Tr("结束教程"), MinHeight = 34, Padding = new Thickness(12, 7) };
        AutomationProperties.SetName(skip, Tr("结束教程"));
        skip.Click += (_, _) => Finish(PluginGuideResult.Skipped);
        _open.Click += (_, _) => OpenTarget();
        _next.Click += (_, _) => Continue();
        actions.Children.Add(skip); actions.Children.Add(_open); actions.Children.Add(_next);
        body.Children.Add(actions); Content = body;
        _timer.Tick += Tick;
        Opened += (_, _) => { _clock.Restart(); ShowStep(0); if (!_finished) _timer.Start(); };
        Closed += (_, _) =>
        {
            _timer.Stop(); _timer.Tick -= Tick; _clock.Stop();
        };
    }

    private void Tick(object? sender, EventArgs args) => Advance(_clock.Elapsed.TotalMilliseconds);

    internal void Advance(double elapsedMilliseconds)
    {
        if (_guide.Course is not null || _finished || _withdrawn || _stepSaveFailed || _completionFailed is not null || !IsVisible) return;
        _elapsed = Math.Max(_elapsed, elapsedMilliseconds);
        var step = _guide.Steps[StepIndex];
        if (_elapsed - _stepAt < step.HoldMilliseconds) return;
        if (step.Target == PluginGuideTarget.None) NextStep(_elapsed);
        else _next.IsEnabled = _targetOpened;
    }

    private void ShowStep(double elapsed)
    {
        _stepAt = elapsed; _elapsed = elapsed; _targetOpened = false;
        var step = _guide.Steps[StepIndex];
        _progress.Text = $"{StepIndex + 1} / {_guide.Steps.Count}";
        _message.Text = step.Text;
        _status.Text = "";
        _status.IsVisible = false;
        _open.Content = step.ActionLabel.Length == 0 ? DefaultAction(step.Target) : step.ActionLabel;
        _open.IsVisible = _next.IsVisible = step.Target != PluginGuideTarget.None;
        _open.IsEnabled = true;
        _next.Content = Tr("继续");
        _next.IsEnabled = false;
        _stepSaveFailed = false;
        try { _guide.StepChanged?.Invoke(StepIndex); }
        catch (Exception error)
        {
            LauncherDiagnostics.Warn("PluginGuideStepChanged", error);
            _stepSaveFailed = true;
            _status.Text = Tr("教程进度保存失败：") + error.Message;
            _status.Foreground = Palette.Error; _status.IsVisible = true;
            _open.IsEnabled = false;
            _next.Content = Tr("重试保存"); _next.IsVisible = _next.IsEnabled = true;
        }
    }

    private void OpenTarget()
    {
        if (_finished || _withdrawn || _stepSaveFailed || _completionFailed is not null) return;
        try
        {
            _status.Text = _navigate(_guide.Steps[StepIndex].Target);
            _status.Foreground = Palette.Muted;
            _status.IsVisible = true;
            _targetOpened = true;
            Advance(Math.Max(_elapsed, _clock.Elapsed.TotalMilliseconds));
        }
        catch (Exception error)
        {
            _status.Text = error.Message; _status.Foreground = Palette.Error; _status.IsVisible = true;
        }
    }

    private void Continue()
    {
        if (!_next.IsEnabled || _finished || _withdrawn) return;
        if (_completionFailed is { } result) { Finish(result); return; }
        if (_stepSaveFailed) { ShowStep(Math.Max(_elapsed, _clock.Elapsed.TotalMilliseconds)); return; }
        NextStep(Math.Max(_elapsed, _clock.Elapsed.TotalMilliseconds));
    }

    private void NextStep(double elapsed)
    {
        if (StepIndex + 1 == _guide.Steps.Count) { Finish(PluginGuideResult.Completed); return; }
        StepIndex++;
        ShowStep(elapsed);
    }

    private void Finish(PluginGuideResult result)
    {
        if (_finished || _withdrawn) return;
        if (TryComplete(result)) Close();
    }

    private bool TryComplete(PluginGuideResult result)
    {
        try
        {
            _complete(result);
            _finished = true;
            return true;
        }
        catch (Exception error)
        {
            LauncherDiagnostics.Warn("PluginGuideComplete", error);
            _completionFailed = result;
            _timer.Stop();
            _status.Text = Tr("教程进度保存失败：") + error.Message;
            _status.Foreground = Palette.Error; _status.IsVisible = true;
            _open.IsVisible = false;
            _next.Content = Tr("重试完成"); _next.IsVisible = _next.IsEnabled = true;
            return false;
        }
    }

    internal void Withdraw()
    {
        _withdrawn = true;
        Close();
    }

    private static string DefaultAction(PluginGuideTarget target) => target switch
    {
        PluginGuideTarget.Instances => Tr("打开实例列表"),
        PluginGuideTarget.InstanceMemory => Tr("打开内存设置"),
        PluginGuideTarget.InstanceLaunch => Tr("查看启动按钮"),
        PluginGuideTarget.InstanceLaunchLog => Tr("查看启动日志"),
        PluginGuideTarget.PluginConfiguration => Tr("打开插件设置"),
        PluginGuideTarget.InstanceOverview => Tr("查看实例工作区"),
        _ => Tr("打开")
    };
}
