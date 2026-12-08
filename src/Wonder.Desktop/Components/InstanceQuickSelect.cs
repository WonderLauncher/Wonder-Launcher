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
    private (string Id, string Name, string Version, string Root, string? Icon)[] _shown = [];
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
        Menu.Chosen += id => { if (id != _shownSelection) Selected?.Invoke(id); };
    }

    /// <summary>Shows the current instance and rebuilds the menu rows only when the list or the selection changed.</summary>
    internal void Update(IReadOnlyList<GameInstance> available, string? selectedId, string placeholder, bool enabled)
    {
        var current = available.FirstOrDefault(item => item.Id == selectedId);
        _icon.SetInstance(current);
        _name.Text = current?.Name ?? placeholder;
        var tip = current is null ? placeholder : current.Name + " · " + current.VersionLabel;
        ToolTip.SetTip(Selector, tip);
        ToolTip.SetTip(Frame, tip);
        AutomationProperties.SetHelpText(Selector, tip);
        var keys = available.Select(GameComponents.ChoiceKey).ToArray();
        if (!keys.SequenceEqual(_shown) || _shownSelection != current?.Id)
        {
            _shown = keys;
            _shownSelection = current?.Id;
            Menu.SetItems(available.Select(item =>
                new DropUpItem(item.Id, GameComponents.InstanceChoice(item), item.Id == current?.Id, item.Name)).ToArray());
        }
        Selector.IsEnabled = enabled && available.Count > 0;
    }

    private void Paint()
    {
        var theme = WonderThemeResources.Find(Frame) ?? Palette.Root;
        _rim.BorderBrush = theme.Materials.GlassRim;
        _chevron.Foreground = theme.Accent;
    }

    public void Dispose() => Menu.Close();
}
