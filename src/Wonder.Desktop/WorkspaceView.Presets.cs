// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Wonder.Workspace;
using Wonder.Desktop.Components;
using static Wonder.Core.LauncherText;

namespace Wonder.Desktop;

public sealed partial class WorkspaceView
{
    private static readonly FilePickerFileType PresetFileType = new(Tr("Wonder 布局预设")) { Patterns = ["*.wonderlayout"] };
    private static readonly FilePickerFileType DesktopPackageType = new(Tr("Wonder 桌面布局包")) { Patterns = ["*" + DesktopLayoutPackage.Extension] };
    private bool _choosingPreset;

    private async Task RestoreDefaultHomeAsync()
    {
        if (_choosingPreset || TopLevel.GetTopLevel(this) is not MainWindow owner) return;
        _choosingPreset = true;
        try
        {
            ContextMenu?.Close();
            CancelGesture();
            EndPanelEditing();
            var source = Document;
            var package = await Task.Run(() => DefaultHomePreset.Package);
            if (!CanConfirm(source, owner)) return;
            await ConfirmPresetAsync(package.Layout, owner, Tr("恢复默认主页"), package);
        }
        finally { _choosingPreset = false; }
    }

    private async Task ChooseLaunchPresetAsync()
    {
        if (_choosingPreset || TopLevel.GetTopLevel(this) is not Window owner) return;
        _choosingPreset = true;
        try
        {
            ContextMenu?.Close();
            CancelGesture();
            var layout = WorkspaceDocument.CreateEmpty();
            var instances = layout.AddArea();
            instances.Title = Tr("实例管理");
            var launch = layout.AddArea(instances.Id);
            launch.Title = Tr("启动");
            layout.Root!.Ratio = .6;
            Add(instances, layout.CreateApplication(ComponentIds.Instances), ComponentVariant.Panel, 0);
            Add(launch, layout.CreateApplication(ComponentIds.Launch), ComponentVariant.Bar, -45);
            Add(launch, layout.Library.Single(item => item.DefinitionId == ComponentIds.Settings), ComponentVariant.Icon, 50);
            await ConfirmPresetAsync(WorkspacePreset.Capture(Tr("启动与实例"), layout), owner, Tr("使用内置布局"));

            void Add(Area area, ComponentItem application, ComponentVariant variant, double y)
            {
                var shortcut = layout.CreateShortcut(application);
                shortcut.RequestedVariant = variant;
                shortcut.Y = y;
                area.Components.Add(shortcut);
            }
        }
        finally { _choosingPreset = false; }
    }

    private async Task ChoosePresetFileAsync(bool export, bool desktop = false)
    {
        if (_choosingPreset || TopLevel.GetTopLevel(this) is not Window owner) return;
        _choosingPreset = true;
        ContextMenu?.Close();
        CancelGesture();
        EndPanelEditing();
        var source = Document;
        var displayName = desktop ? Tr("桌面布局包") : Tr("布局预设");
        bool StillOpen() => !_disposed && owner.IsVisible && Document == source && TopLevel.GetTopLevel(this) == owner;
        try
        {
            if (export)
            {
                using var file = await owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
                {
                    Title = TrFormat($"导出{displayName}"), SuggestedFileName = desktop ? Tr("我的工作区.wonderdesktop") : Tr("我的工作区.wonderlayout"),
                    DefaultExtension = desktop ? "wonderdesktop" : "wonderlayout",
                    FileTypeChoices = [desktop ? DesktopPackageType : PresetFileType], ShowOverwritePrompt = true
                });
                if (file is null || !StillOpen()) return;
                var path = file.TryGetLocalPath() ?? throw new IOException(Tr("请选择本机或已挂载目录中的文件。"));
                if (desktop) await ExportDesktopPackageAsync(path, owner);
                else await ExportPresetAsync(path, owner);
                return;
            }

            var files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = TrFormat($"导入{displayName}"), FileTypeFilter = [desktop ? DesktopPackageType : PresetFileType], AllowMultiple = false
            });
            using var selected = files.FirstOrDefault();
            if (selected is null || !StillOpen()) return;
            await using var stream = await selected.OpenReadAsync();
            if (!StillOpen()) return;
            if (desktop) await ImportDesktopPackageAsync(stream, owner);
            else await ImportPresetAsync(stream, owner);
        }
        catch (OperationCanceledException) { }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or
            ArgumentException or InvalidOperationException or NotSupportedException or System.Security.SecurityException)
        {
            if (!StillOpen()) return;
            var dialog = PresetDialog(owner, export ? TrFormat($"导出{displayName}失败") : TrFormat($"导入{displayName}失败"));
            var close = PageStyles.Button(Tr("关闭"), Tr("关闭预设错误提示"), () => dialog.Close());
            close.IsCancel = close.IsDefault = true;
            dialog.Height = 220;
            dialog.Content = new StackPanel { Margin = new Thickness(20), Spacing = 16, Children = { PageStyles.Hint(error.Message), close } };
            await dialog.ShowDialog(owner);
        }
        finally { _choosingPreset = false; }
    }

    private sealed record PresetBindingOption(string? Id, string Label)
    {
        public override string ToString() => Label;
    }

    internal async Task ImportPresetAsync(Stream input, Window owner)
    {
        var source = Document;
        var preset = await WorkspacePreset.ReadAsync(input);
        if (CanConfirm(source, owner)) await ConfirmPresetAsync(preset, owner);
    }

    private bool CanConfirm(WorkspaceDocument source, Window owner) =>
        !_disposed && owner.IsVisible && Document == source && TopLevel.GetTopLevel(this) == owner;

    internal async Task ExportPresetAsync(string path, Window owner)
    {
        if (!path.EndsWith(".wonderlayout", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException(Tr("请使用 .wonderlayout 文件扩展名。"));
        var source = Document;
        WorkspacePresetAppearance? appearance = null;
        if (owner is MainWindow main && main.GetPresetAppearance(this) is { } current)
        {
            var dialog = PresetDialog(owner, Tr("导出布局预设"));
            dialog.Height = 315;
            var fields = new StackPanel { Margin = new Thickness(20), Spacing = 8 };
            fields.Children.Add(PageStyles.DialogTitle(Tr("一并保存的外观")));
            fields.Children.Add(PageStyles.Hint(Tr("仅导出勾选的项目。全部留空时，只保存布局。")));
            var choices = new AppearanceChoices(fields, current);
            var cancel = PageStyles.Button(Tr("取消"), Tr("取消导出布局预设"), () => dialog.Close());
            cancel.IsCancel = true;
            var export = PageStyles.Button(Tr("导出"), Tr("确认导出布局预设"), () => dialog.Close(true));
            fields.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8,
                HorizontalAlignment = HorizontalAlignment.Right, Children = { cancel, export } });
            dialog.Content = fields;
            if (!await dialog.ShowDialog<bool>(owner) || !CanConfirm(source, owner)) return;
            appearance = choices.Selected;
        }
        if (CanConfirm(source, owner))
            await WorkspacePreset.Capture(Path.GetFileNameWithoutExtension(path), source, appearance: appearance).SaveAsync(path);
    }

    private sealed class AppearanceChoices
    {
        private readonly WorkspacePresetAppearance _available;
        private readonly CheckBox? _theme, _accent, _style;
        public event Action? Changed;

        public AppearanceChoices(StackPanel parent, WorkspacePresetAppearance available)
        {
            _available = available;
            if (available.Theme is { } theme) _theme = Add(Tr("主题"), SettingsWindow.ThemeNames[(int)theme]);
            if (available.Accent is { } accent) _accent = Add(Tr("强调色"), SettingsWindow.AccentNames[(int)accent]);
            if (available.InterfaceStyle is { } style) _style = Add(Tr("界面风格"), SettingsWindow.StyleNames[(int)style]);

            CheckBox Add(string name, string value)
            {
                var box = new CheckBox { Content = name + " · " + value, IsChecked = false };
                AutomationProperties.SetName(box, name + " · " + value);
                box.IsCheckedChanged += (_, _) => Changed?.Invoke();
                parent.Children.Add(box);
                return box;
            }
        }

        public WorkspacePresetAppearance? Selected
        {
            get
            {
                var selection = new WorkspacePresetAppearance(_theme?.IsChecked == true ? _available.Theme : null,
                    _accent?.IsChecked == true ? _available.Accent : null, _style?.IsChecked == true ? _available.InterfaceStyle : null);
                return selection is { Theme: null, Accent: null, InterfaceStyle: null } ? null : selection;
            }
        }
    }

    internal async Task ConfirmPresetAsync(WorkspacePreset? preset, Window owner, string? titleText = null,
        DesktopLayoutPackage? package = null)
    {
        var source = Document;
        var dialog = PresetDialog(owner, titleText ?? Tr("导入布局预设"));
        var grid = new Grid { Margin = new Thickness(20), RowDefinitions = new RowDefinitions("Auto,*,Auto"), RowSpacing = 12 };
        var title = new StackPanel { Spacing = 6 };
        var restoringDefault = DefaultHomePreset.IsBuiltIn(package);
        title.Children.Add(PageStyles.DialogTitle(restoringDefault ? Tr("默认主页") : package?.Name ?? preset!.Name));
        if (preset is not null)
            title.Children.Add(PageStyles.Hint(TrFormat($"应用后替换当前布局，共 {preset.Areas.Count} 个功能区、{preset.Areas.Sum(a => a.ApplicationReferences.Count)} 个快捷方式。")));
        grid.Children.Add(title);

        var fields = new StackPanel { Spacing = 8 };
        AppearanceChoices? appearance = null;
        if (preset?.Appearance is { } visual)
        {
            if (owner is MainWindow main && main.GetPresetAppearance(this) is not null)
            {
                fields.Children.Add(PageStyles.Hint(Tr("勾选要同时应用的外观，其余项目沿用当前设置。")));
                appearance = new AppearanceChoices(fields, visual);
            }
            else
            {
                fields.Children.Add(PageStyles.Hint(owner is MainWindow
                    ? Tr("设置文件无法安全写入。本次可单独应用布局，请在设置中修复文件后再导入外观。")
                    : Tr("此窗口仅应用布局。要应用预设外观，请在启动器主窗口导入。")));
            }
        }
        PersonalizationChoices? personalization = null;
        if (package is { Personalization.Count: > 0 })
        {
            if (owner is MainWindow main && main.GetDesktopPersonalization(this) is { } current)
                personalization = new PersonalizationChoices(fields, DesktopPersonalization.Apply(current, package.Personalization),
                    DesktopPersonalization.Fields.Where(field => package.Personalization.ContainsKey(field.Key)));
            else
                fields.Children.Add(PageStyles.Hint(Tr("当前窗口无法应用包内的个性化设置。")));
        }
        var importBackgrounds = package is { Backgrounds.Count: > 0 }
            ? CheckField(fields, TrFormat($"面板背景图 · {package.Backgrounds.Count} 张"), Components.DataDirectory is not null) : null;
        if (importBackgrounds is not null) importBackgrounds.IsEnabled = Components.DataDirectory is not null;
        var locations = source.Areas.SelectMany(area => area.Components.Select(item => (item.ApplicationId, area.Title)))
            .ToLookup(pair => pair.ApplicationId, pair => pair.Title);
        var options = source.Library.GroupBy(item => item.DefinitionId).ToDictionary(group => group.Key,
            group => group.Select((item, i) =>
            {
                var areas = string.Join(Tr("、"), locations[item.Id].Distinct());
                return new PresetBindingOption(item.Id, TrFormat($"库中应用 {i + 1} · {(areas.Length == 0 ? Tr("仅在组件库") : areas)}"));
            }).Prepend(new PresetBindingOption(null, Tr("创建空白应用"))).ToArray());
        var applications = preset?.Applications ?? [];
        var references = applications.ToLookup(reference => reference.DefinitionId);
        var areaByReference = (preset?.Areas ?? []).SelectMany(area => area.ApplicationReferences.Select(id => (Id: id, area.Title)))
            .ToLookup(pair => pair.Id, pair => pair.Title);
        var inputs = new Dictionary<string, ComboBox>();
        foreach (var reference in applications)
        {
            var definition = Components.Registry.Find(reference.DefinitionId)?.Definition;
            var label = $"{definition?.Title ?? reference.DefinitionId} · {reference.Id} · {string.Join(Tr("、"), areaByReference[reference.Id].Distinct())}";
            fields.Children.Add(PageStyles.Hint(definition is null ? label + Tr("（本机缺少组件定义）") : label));
            var choices = options.GetValueOrDefault(reference.DefinitionId) ?? [new PresetBindingOption(null, Tr("创建空白应用"))];
            var input = new ComboBox { ItemsSource = choices, HorizontalAlignment = HorizontalAlignment.Stretch, PlaceholderText = Tr("选择本机应用或创建空白应用") };
            input.SelectedItem = choices.FirstOrDefault(choice => choice.Id is not null && choice.Id == reference.LocalApplicationId);
            if (input.SelectedItem is null)
            {
                if (choices.Length == 1) input.SelectedIndex = 0;
                else if (choices.Length == 2 && references[reference.DefinitionId].Count() == 1) input.SelectedIndex = 1;
            }
            AutomationProperties.SetName(input, label);
            inputs.Add(reference.Id, input);
            fields.Children.Add(input);
        }
        var scroll = new ScrollViewer { Content = fields };
        Grid.SetRow(scroll, 1);
        grid.Children.Add(scroll);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8 };
        var cancel = PageStyles.Button(Tr("取消"), Tr("取消导入布局预设"), () => dialog.Close());
        cancel.IsCancel = true;
        var validation = PageStyles.Hint("");
        var applying = false;
        var apply = new Button { Content = Tr("应用布局") };
        AutomationProperties.SetName(apply, Tr("应用布局预设"));
        apply.Click += (_, _) => UiOperation.Start(ApplyAsync);
        async Task ApplyAsync()
        {
            if (applying) return;
            if (!CanConfirm(source, owner)) { dialog.Close(); return; }
            var selected = inputs.Where(pair => pair.Value.SelectedItem is PresetBindingOption { Id: not null })
                .ToDictionary(pair => pair.Key, pair => ((PresetBindingOption)pair.Value.SelectedItem!).Id!);
            var appearanceSelection = appearance?.Selected;
            var personalizationSelection = personalization?.Selected;
            var includeImages = importBackgrounds?.IsChecked == true;
            string[] installed = [];
            applying = true;
            apply.IsEnabled = cancel.IsEnabled = fields.IsEnabled = false;
            try
            {
                var candidate = preset?.Prepare(source, selected, useLocalAssociations: false);
                if (restoringDefault && candidate is not null) DefaultHomePreset.LocalizeWorkspace(candidate);
                if (includeImages && candidate is not null && package is not null)
                    installed = await package.InstallBackgroundsAsync(candidate, Components.DataDirectory,
                        restoringDefault ? DesktopLayoutPackage.Shortcuts(source) : []);
                if (!dialog.IsVisible || !CanConfirm(source, owner))
                {
                    applying = false;
                    if (dialog.IsVisible) dialog.Close();
                    return;
                }
                if (owner is MainWindow main)
                {
                    var error = appearanceSelection is null ? null : main.ApplyPresetAppearance(this, appearanceSelection);
                    if (error is null && personalizationSelection is { Count: > 0 })
                        error = main.ApplyDesktopPersonalization(this, personalizationSelection);
                    if (error is not null) throw new InvalidDataException(error);
                }
                if (candidate is not null) ReplaceDocument(candidate);
                installed = [];
                applying = false;
                dialog.Close();
            }
            catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                validation.Text = error.Message;
                validation.IsVisible = true;
            }
            finally
            {
                DesktopLayoutPackage.RemoveBackgrounds(Components.DataDirectory, installed);
                applying = false;
                cancel.IsEnabled = fields.IsEnabled = true;
                apply.IsEnabled = CanApply();
            }
        }
        dialog.Closing += (_, args) =>
        {
            if (applying && args.CloseReason == WindowCloseReason.WindowClosing) args.Cancel = true;
        };
        bool CanApply()
        {
            var selected = inputs.Values.Select(input => input.SelectedItem as PresetBindingOption).ToArray();
            var ids = selected.Where(option => option?.Id is not null).Select(option => option!.Id).ToArray();
            return selected.All(option => option is not null) && ids.Distinct().Count() == ids.Length &&
                (preset is not null || personalization?.HasSelection == true);
        }
        void Validate()
        {
            var selected = inputs.Values.Select(input => input.SelectedItem as PresetBindingOption).ToArray();
            var ids = selected.Where(option => option?.Id is not null).Select(option => option!.Id);
            var complete = selected.All(option => option is not null);
            var distinct = ids.Distinct().Count() == ids.Count();
            apply.IsEnabled = !applying && CanApply();
            apply.Content = package is not null ? Tr("应用桌面布局包") : appearance?.Selected is null ? Tr("应用布局") : Tr("应用布局和外观");
            validation.Text = !complete ? Tr("请选择每个引用使用的本机应用。") : !distinct ? Tr("独立引用需要绑定到不同的应用。") : null;
            validation.IsVisible = !apply.IsEnabled;
        }
        foreach (var input in inputs.Values) input.SelectionChanged += (_, _) => Validate();
        if (appearance is not null) appearance.Changed += Validate;
        if (personalization is not null) personalization.Changed += Validate;
        Validate();
        actions.Children.Add(cancel);
        actions.Children.Add(apply);
        var footer = new StackPanel { Spacing = 6, Children = { validation, actions } };
        Grid.SetRow(footer, 2);
        grid.Children.Add(footer);
        dialog.Content = grid;

        await dialog.ShowDialog(owner);
    }

    private static Window PresetDialog(Window owner, string title)
    {
        var dialog = new Window
        {
            Title = title, Width = 510, Height = 440, MinWidth = 300, MinHeight = 180,
            ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Palette.Background, Foreground = Palette.Text, FontFamily = owner.FontFamily
        };
        WonderMark.ApplyIcon(dialog);
        return dialog;
    }
}
