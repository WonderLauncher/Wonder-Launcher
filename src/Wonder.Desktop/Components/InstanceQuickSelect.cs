// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Wonder.Core;
using Wonder.UI.Avalonia;
using static Wonder.Core.LauncherText;

namespace Wonder.Desktop.Components;

/// <summary>
/// The quick instance selector of the instance panel: a square icon frame, a glass selector that holds the instance name and
/// the dropdown affordance, and the upward menu that lists the instances of the selected directory. The panel places
/// Frame, Selector and Menu itself; this class only keeps them in step with the shared instance selection.
/// </summary>
internal sealed class InstanceQuickSelect : IDisposable
{
    private readonly InstanceIconView _icon = new(40);
    private readonly TextBlock _name = new() { FontSize = 12, FontWeight = FontWeight.SemiBold, MaxLines = 1,
        TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
    // A drawn chevron in its own ContentControl, so it takes the accent rather than the selector's text colour.
    private readonly ContentControl _chevron = new() { Content = PanelGlyphs.ChevronUp(12), VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(4, 0, 0, 0), IsHitTestVisible = false };
    private readonly Border _rim = new() { CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(1), IsHitTestVisible = false };
    private IReadOnlyList<GameInstance> _available = [];
    private string? _shownSelection;

    internal Grid Frame { get; }
    internal GlassButton Selector { get; }
    internal DropUpMenu Menu { get; } = new();
    internal event Action<string>? Selected;

    internal InstanceQuickSelect()
    {
        // The icon fills the frame edge to edge; the rim is drawn over it so it never shrinks the picture.
        _icon.Width = _icon.Height = double.NaN;
        _icon.Stretch = Stretch.UniformToFill;
        Frame = new Grid { Children = { new Border { CornerRadius = _rim.CornerRadius, ClipToBounds = true, Child = _icon }, _rim } };
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { _name, _chevron } };
        Grid.SetColumn(_chevron, 1);
        Selector = new GlassButton(9, new Thickness(8, 0)) { Content = row };
        AutomationProperties.SetName(Selector, Tr("切换当前目录实例"));
        Selector.Click += (_, _) => Menu.Open(Selector);
        Frame.AttachedToVisualTree += (_, _) => Paint();
        Frame.ResourcesChanged += (_, _) => Paint();
        Menu.Opening += BuildRows;
        Menu.Closed += () => Menu.SetItems([]);
        Menu.Chosen += id => { if (Selector.IsEnabled && id != _shownSelection) Selected?.Invoke(id); };
    }

    private void BuildRows()
    {
        var selected = -1;
        for (var i = 0; i < _available.Count; i++)
            if (_available[i].Id == _shownSelection) { selected = i; break; }
        Menu.SetItems(_available.Count, selected, 42, index =>
        {
            var item = _available[index];
            return new DropUpItem(item.Id, GameComponents.InstanceChoice(item), item.Id == _shownSelection,
                ShortcutText.Join(item.Name, item.VersionLabel));
        });
    }

    /// <summary>The closed control and previews only need the selected image and caption.</summary>
    internal void Update(IReadOnlyList<GameInstance> available, string? selectedId, string placeholder, bool enabled)
    {
        var current = available.FirstOrDefault(item => item.Id == selectedId);
        _icon.SetInstance(current);
        _name.Text = current?.Name ?? placeholder;
        var tip = current is null ? placeholder : current.Name + " · " + current.VersionLabel;
        ToolTip.SetTip(Selector, tip);
        ToolTip.SetTip(Frame, tip);
        AutomationProperties.SetHelpText(Selector, tip);
        if (!ReferenceEquals(_available, available) || _shownSelection != current?.Id)
        {
            _available = available;
            _shownSelection = current?.Id;
            if (Menu.IsOpen) BuildRows();
        }
        Selector.IsEnabled = enabled && available.Count > 0;
    }

    private void Paint()
    {
        var theme = WonderThemeResources.Find(Frame) ?? Palette.Root;
        _rim.BorderBrush = theme.Materials.GlassRim;
        _chevron.Foreground = theme.AccentInk;
    }

    public void Dispose() => Menu.Close();
}
