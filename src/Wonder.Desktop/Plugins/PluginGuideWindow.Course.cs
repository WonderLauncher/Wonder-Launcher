// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Wonder.Extensibility.Contracts;
using static Wonder.Core.LauncherText;

namespace Wonder.Desktop;

internal sealed partial class PluginGuideWindow
{
    private void BuildCourse(PluginGuideCourse course, Func<System.IO.FileStream>? openVideo)
    {
        CanResize = true;
        SizeToContent = SizeToContent.Manual;
        MaxWidth = double.PositiveInfinity;
        MinWidth = 860; MinHeight = 600; Width = 1230; Height = 786;
        PageStyles.ApplyWindowTheme(this);
        var view = new GuideCourseView(this, course);
        Content = view;
        Opened += (_, _) => view.Start(openVideo);
        Closed += (_, _) => view.Dispose();
    }

    // One cursor drives video, notes, manual navigation and the smaller companion window.
    private sealed class GuideCourseView : Grid, IDisposable
    {
        private readonly PluginGuideWindow _window;
        private readonly PluginGuideRegistration _guide;
        private readonly PluginGuideCourse _course;
        private readonly GuideContents _contents;
        private readonly TextBlock _title = PageStyles.PageTitle("");
        private readonly TextBlock _hint = PageStyles.Body("", TextTone.Accent);
        private readonly TextBlock _notesTitle = PageStyles.DialogTitle("");
        private readonly TextBlock _notes = PageStyles.Body("", selectable: true);
        private readonly TextBlock _videoStatus = PageStyles.Hint();
        private readonly ProgressBar _bar = PageStyles.ProgressBar(Tr("课程进度"));
        private readonly Grid _main = new() { RowDefinitions = new("Auto,*,Auto,Auto") };
        private readonly Grid _stage = new();
        private readonly StackPanel _transport = new() { Orientation = Orientation.Horizontal, Spacing = 10 };
        private readonly CheckBox _pause = new() { Content = PageStyles.Body(Tr("每步暂停")) };
        private readonly Button _previous, _mode, _compact;
        private readonly ScrollViewer _reading;
        private CourseVideoView? _video;
        private Rect _beforeCompact;
        private bool _small, _read = true, _closed, _started, _maximized;
        private int _chapter = -1;
        private PluginGuideStep Step => _guide.Steps[_window.StepIndex];

        internal GuideCourseView(PluginGuideWindow window, PluginGuideCourse course)
        {
            _window = window;
            _guide = window._guide;
            _course = course;
            Margin = new Thickness(20);
            ColumnDefinitions = new("282,18,*");
            _contents = new GuideContents(_guide, index => Select(index, true));
            Children.Add(_contents);
            SetColumn(_main, 2); Children.Add(_main);
            var header = new Grid { ColumnDefinitions = new("*,Auto"), Margin = new Thickness(0, 0, 0, 13) };
            header.Children.Add(new StackPanel { Spacing = 4, Children = { window._progress, _title } });
            _title.FontSize = 23; _title.MaxLines = 2; _title.TextTrimming = TextTrimming.CharacterEllipsis;
            var exit = PageStyles.Button(Tr("关闭"), Tr("结束教程"), () => window.Finish(PluginGuideResult.Skipped), default(Thickness));
            _mode = PageStyles.Button(Tr("本章讲义"), Tr("切换视频与讲义"), () => SetReading(!_read), default(Thickness));
            _compact = PageStyles.Button(Tr("跟练小窗"), Tr("切换跟练小窗"), ToggleCompact, default(Thickness));
            var tools = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center,
                Spacing = 7, Children = { _mode, _compact, exit } };
            SetColumn(tools, 1); header.Children.Add(tools);
            _main.Children.Add(header);
            _reading = new ScrollViewer
            {
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = PageStyles.Card(new StackPanel { Spacing = 15, Children = { _notesTitle, _notes, _videoStatus } }, new Thickness(24))
            };
            _notes.FontSize = 15; _notes.LineHeight = 26;
            _stage.Children.Add(_reading);
            SetRow(_stage, 1); _main.Children.Add(_stage);
            BuildTransport();
            _previous = PageStyles.Button(Tr("上一步"), Tr("上一步"), () => Select(window.StepIndex - 1, true), default(Thickness));
            window._next.Click += (_, _) =>
            {
                if (window._completionFailed is { } pending) { window.Finish(pending); return; }
                if (window._stepSaveFailed) { Select(window.StepIndex, false); return; }
                if (window.StepIndex == _guide.Steps.Count - 1) window.Finish(PluginGuideResult.Completed);
                else Select(window.StepIndex + 1, true);
            };
            window._open.Click += (_, _) => { _video?.Pause(); window.OpenTarget(); };
            var buttons = new WrapPanel { Orientation = Orientation.Horizontal };
            foreach (var button in new[] { window._open, _previous, window._next })
            {
                button.Margin = new Thickness(0, 0, 8, 3);
                buttons.Children.Add(button);
            }
            _bar.Height = 3;
            window._message.FontSize = 15;
            var detail = new StackPanel { Spacing = 8, Children =
                { _bar, _hint, window._message, window._status, buttons } };
            var bottom = new ScrollViewer { Content = detail, Margin = new Thickness(0, 12, 0, 0), VerticalAlignment = VerticalAlignment.Top,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, MaxHeight = 185 };
            SetRow(bottom, 3); _main.Children.Add(bottom);
            _mode.IsVisible = _transport.IsVisible = window._status.IsVisible = false;
            window.KeyDown += Shortcuts;
        }

        private void BuildTransport()
        {
            var speed = new ComboBox { ItemsSource = new[] { "0.75 ×", "1 ×", "1.25 ×", "1.5 ×", "2 ×" }, SelectedIndex = 1, MinWidth = 90 };
            AutomationProperties.SetName(speed, Tr("播放速度"));
            speed.SelectionChanged += (_, _) =>
            {
                if (speed.SelectedIndex >= 0) _video?.SetSpeed(new[] { .75, 1, 1.25, 1.5, 2 }[speed.SelectedIndex]);
            };
            AutomationProperties.SetName(_pause, Tr("每步暂停"));
            _pause.IsCheckedChanged += (_, _) => _video?.SetPractice(_pause.IsChecked == true);
            _transport.Children.Add(PageStyles.Button(Tr("重看这一步"), Tr("重看这一步"),
                () => _video?.Seek(_window.StepIndex, true), default(Thickness)));
            _transport.Children.Add(speed);
            _transport.Children.Add(_pause);
            _transport.Margin = new Thickness(0, 10, 0, 0);
            SetRow(_transport, 2); _main.Children.Add(_transport);
        }

        internal void Start(Func<System.IO.FileStream>? openVideo)
        {
            if (_course.VideoFile is { } file && openVideo is not null && OperatingSystem.IsWindows() &&
                _window.TryGetPlatformHandle()?.HandleDescriptor == "HWND")
            {
                _video = new CourseVideoView(openVideo, file, _guide.Steps.Select(x => x.StartMilliseconds).ToArray(),
                    index => Select(index, false), ShowFallback);
                try
                {
                    _stage.Children.Add(_video);
                    SetReading(false);
                }
                catch (Exception error) when (error is InvalidOperationException or PlatformNotSupportedException)
                {
                    Wonder.Core.LauncherDiagnostics.Warn("CourseVideoSurface", error);
                    _video.Dispose();
                    _stage.Children.Remove(_video);
                    _video = null;
                    ShowFallback();
                }
            }
            else ShowFallback();
            Select(_window.StepIndex, true);
        }

        private void ShowFallback()
        {
            if (_closed) return;
            _videoStatus.Text = _course.VideoFile is null ? "" :
                Tr("视频暂不可用。可以继续阅读讲义、搜索步骤和跟练，进度照常保存。");
            SetReading(true);
        }

        private void SetReading(bool value)
        {
            _read = value;
            _reading.IsVisible = value;
            _mode.Content = value ? Tr("回到视频") : Tr("本章讲义");
            _mode.IsVisible = !_small && _video is not null && string.IsNullOrEmpty(_videoStatus.Text);
            _transport.IsVisible = !_small && !value;
            _video?.ShowVideo(!_small && !value);
        }

        private void ToggleCompact()
        {
            var w = _window;
            _small = !_small;
            if (_small)
            {
                _maximized = w.WindowState == WindowState.Maximized;
                if (_maximized) w.WindowState = WindowState.Normal;
                _beforeCompact = new Rect(w.Position.X, w.Position.Y, w.ClientSize.Width, w.ClientSize.Height);
                w.MinWidth = 390; w.MinHeight = 270;
                // Moving the native window can synchronously restore its previous client size on a DPI change.
                if (w.Screens.ScreenFromWindow(w) is { } screen)
                    w.Position = new PixelPoint(screen.WorkingArea.Right - (int)((468 + 26) * screen.Scaling),
                        screen.WorkingArea.Y + (int)(45 * screen.Scaling));
                w.Width = 468; w.Height = 306;
            }
            else
            {
                w.Position = new PixelPoint((int)_beforeCompact.X, (int)_beforeCompact.Y);
                w.MinWidth = 860; w.MinHeight = 600;
                w.Width = _beforeCompact.Width; w.Height = _beforeCompact.Height;
                if (_maximized) w.WindowState = WindowState.Maximized;
            }
            _compact.Content = _small ? Tr("展开课程") : Tr("跟练小窗");
            _title.FontSize = _small ? 18 : 23;
            _contents.IsVisible = _stage.IsVisible = !_small;
            ColumnDefinitions = new(_small ? "0,0,*" : "282,18,*");
            _main.RowDefinitions = new(_small ? "Auto,0,0,*" : "Auto,*,Auto,Auto");
            Margin = new Thickness(_small ? 14 : 20);
            SetReading(_read);
        }

        private void Select(int index, bool seek)
        {
            if (_closed || _window._withdrawn || _window._finished || _window._completionFailed is not null ||
                (uint)index >= _guide.Steps.Count) return;
            var w = _window;
            w.StepIndex = index;
            int chapter = _course.Chapters.Count - 1;
            while (_course.Chapters[chapter].FirstStep > index) chapter--;
            var unit = _course.Chapters[chapter];
            if (chapter != _chapter)
            {
                _chapter = chapter;
                _notesTitle.Text = unit.Title + "   /   " + unit.Summary;
                _notes.Text = string.IsNullOrWhiteSpace(unit.Notes) ? unit.Summary : unit.Notes;
                _reading.Offset = default;
            }
            _contents.Locate(chapter, index);
            w._progress.Text = $"{chapter + 1:00}   /   {unit.Title}     ·     {index + 1} / {_guide.Steps.Count}";
            _title.Text = Step.Title;
            _hint.Text = Step.Hint;
            _hint.IsVisible = Step.Hint.Length > 0;
            _bar.Value = 100d * (index + 1) / _guide.Steps.Count;
            w._message.Text = Step.Text;
            w._status.IsVisible = false;
            _previous.IsEnabled = index > 0;
            w._open.IsVisible = Step.Target != PluginGuideTarget.None;
            w._open.IsEnabled = true;
            w._open.Content = Step.ActionLabel.Length > 0 ? Step.ActionLabel : DefaultAction(Step.Target);
            w._next.Content = index == _guide.Steps.Count - 1 ? Tr("完成教程") : Tr("下一步");
            w._stepSaveFailed = false;
            if (seek) _video?.Seek(index, !_small && !_read && _started);
            _started = true;
            try { _guide.StepChanged?.Invoke(index); }
            catch (Exception error)
            {
                _video?.Pause();
                w._stepSaveFailed = true;
                w._open.IsEnabled = false;
                w._status.Text = Tr("教程进度保存失败：") + error.Message;
                w._status.Foreground = Palette.Error; w._status.IsVisible = true;
                w._next.Content = Tr("重试保存");
            }
        }

        private void Shortcuts(object? sender, KeyEventArgs e)
        {
            if (e.Key == Key.F && e.KeyModifiers == KeyModifiers.Control)
            {
                if (_small) ToggleCompact();
                _contents.FocusSearch(); e.Handled = true;
            }
        }

        public void Dispose()
        {
            _closed = true;
            _window.KeyDown -= Shortcuts;
            _video?.Dispose();
        }
    }
}
