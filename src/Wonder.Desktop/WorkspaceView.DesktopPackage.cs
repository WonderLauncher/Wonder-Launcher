// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.Text.Json;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Wonder.Desktop.Components;
using Wonder.Workspace;
using static Wonder.Core.LauncherText;

namespace Wonder.Desktop;

public sealed partial class WorkspaceView
{
    internal async Task ImportDesktopPackageAsync(Stream input, Window owner)
    {
        var source = Document;
        var package = await Task.Run(() => DesktopLayoutPackage.ReadAsync(input));
        if (CanConfirm(source, owner)) await ConfirmPresetAsync(package.Layout, owner, Tr("导入桌面布局包"), package);
    }

    internal async Task ExportDesktopPackageAsync(string path, Window owner)
    {
        if (!path.EndsWith(DesktopLayoutPackage.Extension, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException(Tr("请使用 .wonderdesktop 文件扩展名。"));
        var source = Document;
        var dialog = PresetDialog(owner, Tr("导出桌面布局包"));
        dialog.Height = 620;
        var grid = new Grid { Margin = new Thickness(20), RowDefinitions = new RowDefinitions("Auto,*,Auto"), RowSpacing = 12 };
        var header = new StackPanel { Spacing = 6, Children =
        {
            PageStyles.DialogTitle(Tr("导出桌面布局包")),
            PageStyles.Hint(Tr("取消勾选不随包导出的项目。"))
        } };
        grid.Children.Add(header);
        var fields = new StackPanel { Spacing = 5 };
        fields.Children.Add(PageStyles.SectionTitle(Tr("桌面布局")));
        var layout = CheckField(fields, Tr("功能区、侧栏和快捷方式"), true);
        var placements = CheckField(fields, Tr("面板控件自定义位置"), true);
        var opacity = CheckField(fields, Tr("单个组件的背景不透明度"), true);

        Dictionary<string, CheckBox> images = new(StringComparer.Ordinal);
        foreach (var area in source.Areas)
        {
            for (var index = 0; index < area.Components.Count; index++)
            {
                var shortcut = area.Components[index];
                if (!ShortcutAppearance.HasBackground(Components.DataDirectory, shortcut.Id)) continue;
                var label = $"{area.Title} · {Components.GetDefinition(shortcut).Title}";
                if (area.Components.Count(item => item.DefinitionId == shortcut.DefinitionId) > 1) label += TrFormat($"（快捷方式 {index + 1}）");
                if (images.Count == 0) fields.Children.Add(PageStyles.SectionTitle(Tr("面板背景图")));
                images.Add(shortcut.Id, CheckField(fields, label, true));
            }
        }
        var settings = owner is MainWindow main && main.GetDesktopPersonalization(this) is { } personalization
            ? new PersonalizationChoices(fields, personalization, DesktopPersonalization.Fields) : null;
        var scroll = new ScrollViewer { Content = fields };
        Grid.SetRow(scroll, 1);
        grid.Children.Add(scroll);
        var cancel = PageStyles.Button(Tr("取消"), Tr("取消导出桌面布局包"), () => dialog.Close());
        cancel.IsCancel = true;
        var export = PageStyles.Button(Tr("导出"), Tr("确认导出桌面布局包"), () => dialog.Close(true));
        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8,
            Children = { cancel, export }
        };
        Grid.SetRow(actions, 2);
        grid.Children.Add(actions);
        dialog.Content = grid;
        layout.IsCheckedChanged += (_, _) => UpdateChoices();
        if (settings is not null) settings.Changed += UpdateChoices;
        UpdateChoices();
        if (!await dialog.ShowDialog<bool>(owner) || !CanConfirm(source, owner)) return;

        WorkspacePreset? preset = null;
        Dictionary<int, byte[]> backgrounds = [];
        var name = Path.GetFileNameWithoutExtension(path);
        if (layout.IsChecked == true)
        {
            var snapshot = WorkspaceStore.CaptureSnapshot(source);
            var shortcuts = DesktopLayoutPackage.Shortcuts(snapshot);
            long imageBytes = 0;
            for (var i = 0; i < shortcuts.Length; i++)
            {
                var item = shortcuts[i];
                if (placements.IsChecked != true) item.PanelLayout = null;
                if (opacity.IsChecked != true) item.OpacityPercent = null;
                if (images.GetValueOrDefault(item.Id)?.IsChecked != true ||
                    ShortcutAppearance.BackgroundPath(Components.DataDirectory, item.Id) is not { } imagePath) continue;
                await using var file = new FileStream(imagePath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 81920, FileOptions.Asynchronous);
                if (file.Length is <= 0 or > ShortcutAppearance.MaximumSourceBytes)
                    throw new InvalidDataException(Tr("面板背景图超过导出布局包的大小限制。"));
                imageBytes += file.Length;
                if (imageBytes > DesktopLayoutPackage.MaximumPackageBytes)
                    throw new InvalidDataException(Tr("桌面布局包超过 128 MiB，请减少导出的背景图。"));
                var bytes = new byte[(int)file.Length];
                await file.ReadExactlyAsync(bytes);
                await Task.Run(() => DesktopLayoutPackage.CheckBackground(bytes));
                backgrounds.Add(i, bytes);
            }
            preset = WorkspacePreset.Capture(name, snapshot, includeLocalApplicationIds: true);
        }
        if (CanConfirm(source, owner))
            await new DesktopLayoutPackage(name, preset, settings?.Selected ?? [], backgrounds).SaveAsync(path);

        void UpdateChoices()
        {
            var includeLayout = layout.IsChecked == true;
            placements.IsEnabled = opacity.IsEnabled = includeLayout;
            foreach (var image in images.Values) image.IsEnabled = includeLayout;
            export.IsEnabled = includeLayout || settings?.HasSelection == true;
        }
    }

    private static CheckBox CheckField(StackPanel parent, string label, bool enabledByDefault)
    {
        var box = new CheckBox { Content = label, IsChecked = enabledByDefault };
        AutomationProperties.SetName(box, label);
        parent.Children.Add(box);
        return box;
    }

    private sealed class PersonalizationChoices
    {
        private readonly LauncherSettings _settings;
        private readonly List<(DesktopPersonalization.Field Field, CheckBox Box)> _fields = [];
        internal event Action? Changed;

        internal PersonalizationChoices(StackPanel parent, LauncherSettings settings, IEnumerable<DesktopPersonalization.Field> fields)
        {
            _settings = settings;
            parent.Children.Add(PageStyles.SectionTitle(Tr("个性化设置")));
            var select = PageStyles.Button(Tr("全选"), Tr("全选个性化设置"), () => SetAll(true), new Thickness(0));
            var clear = PageStyles.Button(Tr("清空选择"), Tr("清空个性化设置选择"), () => SetAll(false), new Thickness(0));
            parent.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { select, clear } });
            foreach (var group in fields.GroupBy(x => x.Section))
            {
                parent.Children.Add(PageStyles.Hint(group.Key));
                foreach (var field in group)
                {
                    var box = CheckField(parent, $"{field.Label} · {field.Display(settings)}", true);
                    _fields.Add((field, box));
                    box.IsCheckedChanged += (_, _) => Changed?.Invoke();
                }
            }
        }

        internal bool HasSelection => _fields.Any(item => item.Box.IsChecked == true);

        internal Dictionary<string, JsonElement> Selected => _fields.Where(item => item.Box.IsChecked == true)
            .ToDictionary(item => item.Field.Key, item => item.Field.Read(_settings), StringComparer.Ordinal);

        private void SetAll(bool value)
        {
            foreach (var (_, box) in _fields) box.IsChecked = value;
        }
    }
}
