// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia.Controls;
using Wonder.Extensibility.Packages;
using static Wonder.Core.LauncherText;

namespace Wonder.Desktop.Hosting;

internal sealed partial class ExtensionManagerWindow
{
    private void ListWorkers(WorkerTools tools)
    {
        if (tools.Errors.TryGetValue("", out var diagnostic)) _details.Children.Add(PageStyles.Error(diagnostic));
        var bundled = tools.Active.Where(s => tools.Bundled(s.Package.Reference.Id) &&
            !tools.Installed.Any(r => r.Current.Id == s.Package.Reference.Id)).ToArray();
        if (!tools.Installed.Any() && bundled.Length == 0) return;
        _details.Children.Add(PageStyles.SectionTitle(Tr("独立工具")));
        if (_runtime?.SafeMode == true)
            _details.Children.Add(PageStyles.Hint(Tr("本次恢复启动已暂停工具。启停选择会在下次正常启动时生效。")));
        foreach (var slot in bundled)
        {
            var row = new StackPanel { Spacing = 6 };
            row.Children.Add(PageStyles.SectionTitle(slot.Package.Reference.Name + "  ·  " + Tr("随当前内核启用")));
            row.Children.Add(PageStyles.Hint(slot.Package.Manifest.Description));
            row.Children.Add(PageStyles.Hint(Tr("单独安装这个工具后，可以独立更新或停用。")));
            var actions = new WrapPanel();
            AddToolActions(slot, row, actions);
            row.Children.Add(actions);
            _details.Children.Add(PageStyles.Card(row));
        }
        foreach (var selected in tools.Installed)
        {
            var entry = selected.Current;
            var id = entry.Id;
            var panel = new StackPanel { Spacing = 7 };
            panel.Children.Add(PageStyles.SectionTitle(entry.Name + "  " + entry.Version));
            var state = selected.Enabled ? Tr("已启用") : Tr("已停用");
            panel.Children.Add(PageStyles.Hint(id + "   ·   " + state));
            var buttons = new WrapPanel();
            if (tools.Errors.TryGetValue(id, out var error)) panel.Children.Add(PageStyles.Error(error));
            var active = tools.Active.FirstOrDefault(s => s.Package.Reference.Id == id);
            if (active is not null)
            {
                panel.Children.Add(PageStyles.Body(active.Package.Manifest.Description));
                if (selected.Trial is not null)
                    panel.Children.Add(PageStyles.Hint(Tr("等待首次使用验证。若首次运行失败，将自动恢复上一个可用版本。")));
                DescribeServices(panel, active.Package.Manifest.Contributions);
                AddToolActions(active, panel, buttons);
            }
            var toggle = selected.Enabled ? Tr("停用") : Tr("启用");
            buttons.Children.Add(PageStyles.Button(toggle, toggle + " " + entry.Name,
                () => Run(async () => { await tools.SetEnabledAsync(id, !selected.Enabled); Refresh(); })));
            if (selected.Previous is { } backup)
                buttons.Children.Add(Button(Tr("恢复版本") + " " + backup.Version,
                    () => ConfirmTool(backup, Tr("恢复此版本"), () => tools.RestoreAsync(id))));
            buttons.Children.Add(Button(tools.Bundled(id) ? Tr("移除独立版本并恢复随附工具") : Tr("移除工具"),
                () => ConfirmTool(entry, Tr("确认移除"), () =>
            {
                tools.Remove(id);
                return Task.CompletedTask;
            })));
            panel.Children.Add(buttons);
            _details.Children.Add(PageStyles.Card(panel));
        }
    }

    private void AddToolActions(WorkerSlot active, StackPanel panel, WrapPanel buttons)
    {
        if (active.Error is { } problem)
        {
            panel.Children.Add(PageStyles.Error(problem));
            buttons.Children.Add(Button(Tr("重试工具"), () => { active.Retry(); Refresh(); }));
        }
        var contributions = active.Package.Manifest.Contributions;
        void Link(string text, Action action) => buttons.Children.Add(Button(text, () =>
            ReviewAction(() => { action(); Close(); })));
        if (contributions.Importers.Length > 0)
            Link(Tr("打开实例导入"), () => _runtime!.OpenToolInstances(false));
        if (contributions.Diagnostics.Length > 0)
            Link(Tr("打开实例诊断"), () => _runtime!.OpenToolInstances(true));
        foreach (var source in contributions.Sources)
            Link(Tr("浏览") + " " + source.Title, () => _runtime!.OpenResourceSource(active.Package.Reference.Id + "." + source.Id));
        foreach (var app in contributions.Applications)
        {
            var label = Tr("打开") + " " + app.Title;
            buttons.Children.Add(Button(label, () => ReviewAction(() =>
            {
                _runtime!.OpenToolWindow(active.Package.Reference.Id + "." + app.Id);
                Close();
            })));
        }
    }

    private static void DescribeServices(StackPanel panel, WorkerContributions contributions)
    {
        foreach (var importer in contributions.Importers)
            panel.Children.Add(PageStyles.Hint(TrFormat($"目录识别 · {importer.Title}   选择游戏目录时读取 {importer.FileName}。")));
        foreach (var source in contributions.Sources)
            panel.Children.Add(PageStyles.Hint(TrFormat($"下载来源 · {source.Title}   读取搜索词和游戏版本筛选，提供 {source.Archives.Length} 个随包文件。")));
        foreach (var diagnostic in contributions.Diagnostics)
            panel.Children.Add(PageStyles.Hint(TrFormat($"实例诊断 · {diagnostic.Title}   从实例详情运行，读取版本、加载器、内存与模组摘要。")));
    }

    internal void Review(WorkerPackage package)
    {
        if (_runtime is null || _runtime.SafeMode) throw new InvalidOperationException(Tr("请在正常启动后安装工具。"));
        var manifest = package.Manifest;
        _details.Children.Clear();
        _scroll.Offset = default;
        _details.Children.Add(PageStyles.SectionTitle(manifest.Name + "   " + manifest.Version));
        _details.Children.Add(PageStyles.Body(manifest.Description));
        _details.Children.Add(PageStyles.Hint(manifest.Author + "   ·   " + manifest.Id));
        _details.Children.Add(PageStyles.Code("SHA-256  " + package.Reference.Sha256, selectable: true));
        _details.Children.Add(PageStyles.Error(Tr("该工具会在独立进程中运行。它仍能以当前系统用户的权限读写文件、联网和启动程序。请只启用可信来源的代码。")));
        var previous = _runtime.Tools.Installed.FirstOrDefault(x => x.Current.Id == manifest.Id);
        if (previous is not null && previous.Current != package.Reference)
            _details.Children.Add(PageStyles.Body(TrFormat($"此操作将替换 {previous.Current.Name} {previous.Current.Version}。新版本沿用当前数据作为起点。可以一起恢复上一个程序和它的应用数据。")));
        if (_runtime.Tools.Bundled(manifest.Id))
            _details.Children.Add(PageStyles.Hint(Tr("安装后，桌面和当前内核都会优先使用这份独立工具。")));
        if (package.Payload.Modules.Length != 0)
            _details.Children.Add(PageStyles.Hint(Tr("为实例开启联动后，这些模组将随游戏在 Java 进程中执行。不会写入实例的 mods 目录。")));
        DescribeServices(_details, manifest.Contributions);
        foreach (var app in manifest.Contributions.Applications)
        {
            var item = new StackPanel { Spacing = 5 };
            item.Children.Add(PageStyles.SectionTitle(app.Title));
            item.Children.Add(PageStyles.Body(app.Description));
            item.Children.Add(PageStyles.Hint(string.Join(" · ", app.Variants)));
            if (app.TextInput) item.Children.Add(PageStyles.Hint(Tr("输入的草稿随应用保存在本机工作区。")));
            if (app.Game is { } link)
            {
                item.Children.Add(PageStyles.Hint(Tr("可读取所选实例的摘要。开启联动后可读取本通道的游戏状态并请求以下操作。")));
                item.Children.Add(PageStyles.Code(link.Protocol + " v" + link.Major + "   /   " + string.Join(", ", link.Actions)));
            }
            _details.Children.Add(PageStyles.Card(item));
        }
        foreach (var module in package.Payload.Modules)
            _details.Children.Add(PageStyles.Body(Tr("可选游戏联动") + "  ·  " + module.Id + "   /   " + module.Minecraft));
        _details.Children.Add(PageStyles.SectionTitle(Tr("作者的风险说明")));
        _details.Children.Add(PageStyles.Body(package.Payload.Risk, selectable: true));
        var confirm = Tr("信任并启用工具");
        ToolChoices(confirm, () => _runtime.Tools.InstallAsync(package));
        _status.Text = manifest.Contributions.Applications.Length > 0
            ? Tr("确认后工具会加入组件库。首次使用时才启动进程。")
            : Tr("确认后工具会在对应的功能页按需运行，不会添加桌面应用。");
    }

    private void ConfirmTool(ExtensionReference entry, string text, Func<Task> apply)
    {
        _details.Children.Clear();
        _scroll.Offset = default;
        _details.Children.Add(PageStyles.SectionTitle(entry.Name + "   " + entry.Version));
        _details.Children.Add(PageStyles.Code(entry.Sha256, selectable: true));
        _details.Children.Add(PageStyles.Hint(Tr("桌面位置保留。恢复时使用该版本保存的应用数据，已运行的游戏需退出后才能更换模组。")));
        ToolChoices(text, apply);
    }

    private void ToolChoices(string label, Func<Task> apply)
    {
        var accept = Button(label, () => Run(async () =>
        {
            await apply();
            if (!_closed) Refresh(Tr("工具状态已更新。"));
        }));
        accept.Background = Palette.Accent;
        accept.Foreground = Palette.OnAccent;
        _details.Children.Add(new WrapPanel { Children = { Button(Tr("取消"), () => Refresh()), accept } });
    }
}
