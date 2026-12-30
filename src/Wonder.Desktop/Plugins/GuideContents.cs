// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Threading;
using Wonder.Extensibility.Contracts;
using static Wonder.Core.LauncherText;

namespace Wonder.Desktop;

/// <summary>Chapter directory, per-chapter index and transcript search share one selection.</summary>
internal sealed class GuideContents : Grid
{
    private readonly PluginGuideRegistration _guide;
    private readonly Action<int> _navigate;
    private readonly TextBox _search = new() { PlaceholderText = Tr("搜索全部步骤  ·  Ctrl+F"), MaxLength = 128 };
    private readonly TextBlock _summary = PageStyles.Hint();
    private readonly StackPanel _rows = new() { Spacing = 7 };
    private readonly Dictionary<int, NavigationCardButton> _entries = [];
    private readonly Button _chapters, _steps;
    private int _chapter = -1, _index;
    private bool _detail;
    private IReadOnlyList<PluginGuideChapter> Chapters => _guide.Course!.Chapters;

    internal GuideContents(PluginGuideRegistration guide, Action<int> navigate)
    {
        _guide = guide;
        _navigate = navigate;
        RowDefinitions = new("Auto,*,Auto");
        var top = new StackPanel { Spacing = 10, Margin = new Thickness(0, 0, 0, 12) };
        var tabs = new Grid { ColumnDefinitions = new("*,8,*") };
        _chapters = PageStyles.Button(Tr("章节目录"), Tr("章节目录"), () => Show(false), default(Thickness));
        _steps = PageStyles.Button(Tr("本章步骤"), Tr("本章步骤"), () => Show(true), default(Thickness));
        _chapters.HorizontalAlignment = _steps.HorizontalAlignment = HorizontalAlignment.Stretch;
        SetColumn(_steps, 2); tabs.Children.Add(_chapters); tabs.Children.Add(_steps);
        top.Children.Add(tabs); top.Children.Add(_search);
        AutomationProperties.SetName(_search, Tr("搜索教程步骤"));
        _search.TextChanged += (_, _) => { if (_chapter >= 0) Render(); };
        _search.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && _entries.Count > 0) { _navigate(_entries.Keys.First()); e.Handled = true; }
            else if (e.Key == Key.Escape && !string.IsNullOrEmpty(_search.Text)) { _search.Clear(); e.Handled = true; }
        };
        Children.Add(top);
        var scroll = new ScrollViewer { Content = _rows, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        SetRow(scroll, 1); Children.Add(scroll);
        _summary.Margin = new Thickness(0, 8, 0, 0);
        SetRow(_summary, 2); Children.Add(_summary);
    }

    internal void FocusSearch() { _search.Focus(); _search.SelectAll(); }

    internal void Locate(int chapter, int index)
    {
        var rebuild = _chapter < 0 || _detail && _chapter != chapter && string.IsNullOrWhiteSpace(_search.Text);
        var changed = chapter != _chapter || (_detail && _index != index);
        _chapter = chapter; _index = index;
        if (rebuild) Render();
        else Mark(changed && !_rows.IsPointerOver && !_rows.IsKeyboardFocusWithin);
    }

    private void Show(bool detail)
    {
        _detail = detail;
        _search.Clear();
        Render();
    }

    private void Render()
    {
        var words = (_search.Text ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        _rows.Children.Clear(); _entries.Clear();
        _chapters.IsEnabled = _detail || words.Length > 0;
        _steps.IsEnabled = !_detail || words.Length > 0;
        if (!_detail && words.Length == 0)
        {
            for (var c = 0; c < Chapters.Count; c++)
            {
                var chapter = Chapters[c];
                Add(chapter.FirstStep, $"{c + 1:00}   {chapter.Title}", chapter.Summary);
            }
            _summary.Text = Chapters.Count + Tr(" 章") + "   ·   " + _guide.Steps.Count + Tr(" 步");
        }
        else
        {
            var start = Chapters[_chapter].FirstStep;
            var end = _chapter + 1 < Chapters.Count ? Chapters[_chapter + 1].FirstStep : _guide.Steps.Count;
            for (int index = 0, ch = 0; index < _guide.Steps.Count; index++)
            {
                if (ch + 1 < Chapters.Count && index == Chapters[ch + 1].FirstStep) ch++;
                var s = _guide.Steps[index];
                if (words.Length == 0 && (index < start || index >= end)) continue;
                var content = $"{Chapters[ch].Title} {s.Hint} {s.Title} {s.Text}";
                if (!words.All(word => content.Contains(word, StringComparison.OrdinalIgnoreCase))) continue;
                Add(index, s.Title, words.Length == 0 ? s.Hint : s.Text);
            }
            _summary.Text = _entries.Count + Tr(" 个步骤");
            if (_entries.Count == 0) _rows.Children.Add(PageStyles.Hint(Tr("没有匹配的步骤。请试试更短的关键词。")));
        }
        Mark(true);
    }

    private void Add(int index, string title, string caption)
    {
        var ms = _guide.Steps[index].StartMilliseconds;
        var time = _guide.Course?.VideoFile is null ? "" : $"{ms / 60000:00}:{ms / 1000 % 60:00}   ";
        var button = new NavigationCardButton(WonderMotion.Clock, title, title, time + caption, null, () => _navigate(index));
        button.SetCompact(true); button.MinHeight = 66;
        _entries.Add(index, button); _rows.Children.Add(button);
    }

    private void Mark(bool scroll)
    {
        var match = !_detail && string.IsNullOrWhiteSpace(_search.Text) ? Chapters[_chapter].FirstStep : _index;
        foreach (var (key, row) in _entries) if (row.Selected != (key == match)) row.Selected = key == match;
        if (scroll && _entries.TryGetValue(match, out var active))
            Dispatcher.UIThread.Post(() => active.BringIntoView(), DispatcherPriority.Loaded);
    }
}
