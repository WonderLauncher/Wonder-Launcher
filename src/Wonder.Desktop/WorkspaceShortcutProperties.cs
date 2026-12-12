// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.VisualTree;
using Wonder.Desktop.Components;
using Wonder.Workspace;
using static Wonder.Core.LauncherText;

namespace Wonder.Desktop;

public sealed partial class WorkspaceView
{
    private EditablePanel? _editingPanel;

    private EditablePanel? FindPanelEditor(Area area, ComponentItem item) =>
        _areas.GetValueOrDefault(area.Id)?.Components.GetValueOrDefault(item.Id)?.PanelEditor;

    private IReadOnlyList<MenuItem> PanelEditors(Area area) => area.Components
        .Where(item => FindPanelEditor(area, item) is not null)
        .Select(item => Menu(Components.GetDefinition(item).Title, () => TogglePanelEditing(area, item))).ToArray();

    private void TogglePanelEditing(Area area, ComponentItem item)
    {
        if (FindPanelEditor(area, item) is not { } panel) return;
        var enable = !panel.IsEditing;
        CancelGesture();
        ContextMenu?.Close();
        EndPanelEditing();
        if (!enable) return;
        _areas[area.Id].SelectPanel(item);
        _editingPanel = panel;
        panel.EditingEnded += PanelEditingEnded;
        panel.SetEditing(true, _settings.HoldDelayMilliseconds);
        InvalidateArrange();
        Focus();
    }

    private void EndPanelEditing()
    {
        _editingPanel?.SetEditing(false);
    }

    private void PanelEditingEnded(EditablePanel panel)
    {
        panel.EditingEnded -= PanelEditingEnded;
        if (!ReferenceEquals(_editingPanel, panel)) return;
        _editingPanel = null;
        InvalidateArrange();
    }

    private static bool InPanelEditor(Visual? visual) =>
        visual?.FindAncestorOfType<EditablePanel>()?.IsEditing == true;

    private void StoreComponentOffset(ComponentItem item, Area area, LayoutRect bounds, Size size, Vector offset)
    {
        if (item.LayoutMode == ComponentLayoutMode.Fill) return;
        item.X = offset.X;
        item.Y = offset.Y;
        if (_settings.ComponentPositionMode != ComponentPositionMode.BorderProportional || area.SidebarEdge != SidebarEdge.None)
        {
            item.BorderPosition = null;
            return;
        }

        var areaSize = new Size(bounds.Width, bounds.Height);
        var desktop = Components.GetDefinition(item).Desktop;
        var variant = Components.Registry.ResolveVariant(item.DefinitionId, item.RequestedVariant, sidebar: false).Variant;
        var margin = AreaView.ShortcutMargin(variant, desktop);
        var rect = AreaView.ComponentRect(areaSize, size, offset.X + area.CenterX, offset.Y + area.CenterY, margin);
        item.BorderPosition = AreaView.MakeBorderPosition(areaSize, rect, margin, item.BorderPosition);
    }

    private async Task EditComponentOpacityAsync(ComponentItem item)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner || !ContainsShortcut(item)) return;
        ContextMenu?.Close();
        var slider = new Slider
        {
            Minimum = 0, Maximum = 100, Value = item.OpacityPercent ?? 100,
            TickFrequency = 1, SmallChange = 1, LargeChange = 10, IsSnapToTickEnabled = true, MinHeight = 30
        };
        AutomationProperties.SetName(slider, Tr("组件背景不透明度"));
        var label = PageStyles.Label($"{slider.Value:0}%");
        slider.ValueChanged += (_, _) => label.Text = $"{slider.Value:0}%";
        var dialog = new Window
        {
            Title = Tr("组件背景不透明度"), Width = 420, SizeToContent = SizeToContent.Height, CanResize = false,
            ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterOwner, FontFamily = owner.FontFamily
        };
        PageStyles.ApplyWindowTheme(dialog);
        WonderMark.ApplyIcon(dialog);
        var cancel = new Button { Content = Tr("取消"), IsCancel = true };
        cancel.Click += (_, _) => dialog.Close();
        var apply = new Button { Content = Tr("应用"), IsDefault = true };
        apply.Click += (_, _) => dialog.Close((int)Math.Round(slider.Value));
        dialog.Content = new StackPanel
        {
            Margin = new Thickness(24), Spacing = 10,
            Children =
            {
                PageStyles.SectionTitle(Components.GetDefinition(item).Title), label, slider,
                PageStyles.Hint(Tr("只调整这一处快捷方式的背景，文字、图形和边框保持清晰。")),
                new StackPanel
                {
                    Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
                    Spacing = 10, Children = { cancel, apply }
                }
            }
        };
        if (await dialog.ShowDialog<int?>(owner) is { } percent) SetComponentOpacity(item, percent);
    }

    internal void SetComponentOpacity(ComponentItem item, int percent)
    {
        if (percent is < 0 or > 100) throw new ArgumentOutOfRangeException(nameof(percent));
        if (_disposed || (item.OpacityPercent ?? 100) == percent) return;
        var view = _areas.Values.Select(area => area.Components.GetValueOrDefault(item.Id)).FirstOrDefault(view => view?.Item == item);
        if (view is null) return;
        item.OpacityPercent = percent == 100 ? null : percent;
        view.ApplyOpacity(_settings.ComponentOpacityPercent);
        NotifyChanged();
    }
}
