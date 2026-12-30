// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia.Controls;
using Wonder.Core;
using Wonder.Desktop.Components;
using Wonder.Extensibility.Contracts;
using Wonder.Extensibility.Packages;
using static Wonder.Core.LauncherText;

namespace Wonder.Desktop;

public sealed partial class MainWindow
{
    private readonly Dictionary<string, CourseApplication> _courses = new(StringComparer.Ordinal);

    internal void RefreshCourses()
    {
        if (_workspaceStorageClosed || Runtime.SafeMode) return;
        var changed = RegisterCourses(_workspace.Components.Registry);
        // Keep absent definitions in the layout so reactivation restores all their shortcuts.
        if (changed.Count != 0) _workspace.RefreshPluginComponents(changed, new HashSet<string>());
    }

    private HashSet<string> RegisterCourses(ComponentRegistry registry)
    {
        var changed = new HashSet<string>(StringComparer.Ordinal);
        IReadOnlyList<CourseInstallation> installed;
        try { installed = Runtime.Extensions.ReadCourses(Report); }
        catch (Exception error) when (ExtensionStore.IsPackageError(error)) { Report(error.Message); return changed; }

        var selected = installed.Where(c => c.Enabled).ToDictionary(c => c.Manifest.Id, StringComparer.Ordinal);
        foreach (var (id, previous) in _courses.ToArray())
        {
            if (selected.TryGetValue(id, out var replacement) && previous.Source.PackageHash == replacement.PackageHash)
                continue;
            previous.Dispose();
            _courses.Remove(id);
            registry.Unregister(previous.Source.DefinitionId);
            changed.Add(previous.Source.DefinitionId);
        }
        foreach (var (id, course) in selected)
        {
            if (_courses.ContainsKey(id)) continue;
            if (registry.Find(course.DefinitionId) is not null)
            {
                Report(TrFormat($"组件标识已占用：{course.DefinitionId}"));
                continue;
            }
            try
            {
                var app = new CourseApplication(course, Runtime.Extensions, this);
                app.Register(registry);
                _courses.Add(id, app);
                changed.Add(course.DefinitionId);
            }
            catch (Exception error) when (ExtensionStore.IsPackageError(error)) { Report(error.Message); }
        }
        return changed;
        void Report(string message) => LauncherDiagnostics.Warn("CourseContent", new InvalidDataException(message));
    }

    internal void OpenCourse(string id)
    {
        if (!_courses.TryGetValue(id, out var app))
            throw new InvalidOperationException(Tr("课程未启用或组件标识正在使用中。"));
        app.Open();
    }

    private void CloseCourses()
    {
        foreach (var app in _courses.Values) app.Dispose();
        _courses.Clear();
    }
}

internal sealed class CourseApplication : IDisposable
{
    private readonly ExtensionStore _store;
    private readonly MainWindow _owner;
    private CourseBookmark _progress;
    private PluginGuideWindow? _window;
    private bool _disposed;
    private event EventHandler? ProgressChanged;
    internal CourseInstallation Source { get; }

    internal CourseApplication(CourseInstallation source, ExtensionStore store, MainWindow owner)
    {
        Source = source;
        _store = store;
        _owner = owner;
        _progress = store.ReadBookmark(source);
    }

    internal void Register(ComponentRegistry registry)
    {
        var entry = Source.Manifest.Contributions.Course;
        var card = new ComponentCard
        {
            Title = entry.Header,
            Rows = [new(Tr("打开教程"), "action") { ActionId = "learn", AccentColor = "#74DFD1", SeparatorBefore = true }],
            Style = new() { Background = "#102537", Border = "#36536A", TitleColor = "#8CDDD3",
                FooterColor = "#ACC7DD", TextFontSize = 15, TextLineHeight = 22, CornerRadius = 14, Padding = 15 }
        };
        registry.Register(new(Source.DefinitionId, Source.Manifest.Name, entry.Summary, 300, 142),
            _ => new CardRuntime(this), context => PluginCardPresenter.Present(card, context),
            sidebarEntry: new ComponentSidebarEntry(ActionId: "learn"));
    }

    internal void Open()
    {
        if (_disposed || !_owner.IsVisible) return;
        if (_window is not null)
        {
            if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
            _window.Activate();
            return;
        }
        var book = Source.Book;
        var guide = new PluginGuideRegistration(Source.Manifest.Name, book.Steps, result =>
        {
            var completed = result == PluginGuideResult.Completed;
            Save(new(completed ? book.Steps.Length - 1 : _progress.Step, completed));
        })
        {
            Course = book.Course, StartStep = _progress.Completed ? 0 : _progress.Step,
            StepChanged = index => Save(new(index, false))
        };
        var window = new PluginGuideWindow(guide, target => _owner.NavigatePluginGuide(Source.Manifest.Id, target),
            guide.Complete, () => _store.OpenCourseMedia(Source)) { FontFamily = _owner.FontFamily };
        _window = window;
        window.Closed += (_, _) => _window = null;
        try { window.Show(_owner); }
        catch
        {
            _window = null;
            window.Withdraw();
            throw;
        }
    }

    private void Save(CourseBookmark next)
    {
        if (_disposed || next == _progress) return;
        _store.SaveBookmark(Source, next);
        _progress = next;
        ProgressChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Dispose()
    {
        _disposed = true;
        _window?.Withdraw();
        ProgressChanged = null;
    }

    private sealed class CardRuntime(CourseApplication app) : IComponentRuntime
    {
        private bool _disposed;
        public event EventHandler? Changed;
        public IReadOnlyDictionary<string, string> Values
        {
            get
            {
                var progress = app._progress;
                var book = app.Source.Book;
                var chapter = book.Course.Chapters.Last(ch => ch.FirstStep <= progress.Step);
                return new Dictionary<string, string>
                {
                    ["text"] = progress.Completed ? Tr("课程已完成 · 随时可以回看") : chapter.Title + " · " + book.Steps[progress.Step].Title,
                    ["action"] = progress.Completed ? Tr("重新学习  ›") : progress.Step == 0 ? Tr("开始学习  ›") : Tr("继续学习  ›"),
                    ["footer"] = TrFormat($"{book.Course.Chapters.Count} 章    /    {progress.Step + 1} · {book.Steps.Length} 步")
                };
            }
        }
        private void Refresh(object? sender, EventArgs e) => Changed?.Invoke(this, EventArgs.Empty);
        public void Resume()
        {
            app.ProgressChanged -= Refresh;
            app.ProgressChanged += Refresh;
            Changed?.Invoke(this, EventArgs.Empty);
        }
        public void Suspend() => app.ProgressChanged -= Refresh;
        public void Invoke(string actionId, string? value)
        {
            if (!_disposed && actionId == "learn") app.Open();
        }
        public void Dispose() { _disposed = true; Suspend(); Changed = null; }
    }
}
