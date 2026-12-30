// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;
using Avalonia.Layout;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Wonder.Extensibility.Packages;
using static Wonder.Core.LauncherText;

namespace Wonder.Desktop.Hosting;

internal sealed partial class ExtensionManagerWindow
{
    private CancellationTokenSource? _reading;
    private readonly Button _stopRead;
    private async Task<T> ReadCatalogAsync<T>(Func<CancellationToken, Task<T>> request)
    {
        using var pending = _reading = new CancellationTokenSource();
        _stopRead.IsVisible = true;
        try { return await request(pending.Token); }
        finally { _reading = null; _stopRead.IsVisible = false; }
    }

    // The lightweight entry and its cached .NET process live in different directories.
    private static string BundledCatalog => Path.Combine(
        LauncherInstallation.Detect()?.Directory ?? AppContext.BaseDirectory, "Extensions", "index.json");

    private void CatalogPage()
    {
        _details.Children.Clear();
        _scroll.Offset = default;
        _details.Children.Add(PageStyles.SectionTitle(Tr("打开扩展目录")));
        _details.Children.Add(PageStyles.Hint(Tr("选择本地 index.json。与清单同目录的 ZIP 可以离线查看。")));
        _details.Children.Add(Button(Tr("选择本地目录文件"), () => Run(async () =>
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = Tr("选择扩展目录文件"),
                FileTypeFilter = [new FilePickerFileType(Tr("目录文件")) { Patterns = ["*.json"] }]
            });
            if (files.SingleOrDefault()?.TryGetLocalPath() is { } path)
                ShowCatalog(await ExtensionCatalog.ReadLocalAsync(path, CancellationToken.None));
        })));
        _details.Children.Add(PageStyles.SectionTitle(Tr("在线目录")));
        _details.Children.Add(PageStyles.Hint(Tr("输入发布者提供的 HTTPS 地址。读取时会连接该站点，点击具体版本后才会获取安装包。")));
        var url = new TextBox { PlaceholderText = "https://example.org/public/v2/index.json", MaxLength = 2048 };
        AutomationProperties.SetName(url, Tr("在线扩展目录地址"));
        _details.Children.Add(url);
        _details.Children.Add(Button(Tr("读取在线目录"), () => Run(async () =>
        {
            _status.Text = Tr("正在读取扩展目录…");
            var address = url.Text?.Trim() ?? "";
            ShowCatalog(await ReadCatalogAsync(ct => ExtensionCatalog.ReadOnlineAsync(address, ct)));
        })));
        _details.Children.Add(Button(Tr("返回扩展管理"), () => Refresh()));
        _status.Text = Tr("读取目录不会安装或启用其中的扩展。");
    }

    private void OpenLocal(string path) => Run(async () =>
        ShowCatalog(await ExtensionCatalog.ReadLocalAsync(path, CancellationToken.None)));

    internal void ShowCatalog(ExtensionCatalog catalog)
    {
        if (_closed) return;
        _details.Children.Clear();
        _scroll.Offset = default;
        var title = new WrapPanel();
        title.Children.Add(Button(Tr("返回扩展管理"), () => Refresh()));
        title.Children.Add(Button(Tr("打开其他目录"), CatalogPage));
        _details.Children.Add(title);
        _details.Children.Add(PageStyles.PageTitle(catalog.Name));
        var location = PageStyles.Hint(Uri.TryCreate(catalog.Location, UriKind.Absolute, out var address) && address.Scheme == "https"
            ? catalog.Location : Tr("本机目录") + " · " + Path.GetFileName(catalog.Location));
        ToolTip.SetTip(location, catalog.Location);
        _details.Children.Add(location);
        var present = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (_runtime != null)
            foreach (var tool in _runtime.Tools.Installed) present.Add(tool.Current.Sha256);
        ReviewAction(() =>
        {
            foreach (var item in _store.Active.Packages) present.Add(item.Sha256);
            foreach (var course in _store.ReadCourses(_ => { })) present.Add(course.PackageHash);
        });
        var search = new TextBox { PlaceholderText = Tr("搜索名称、作者或标识") };
        AutomationProperties.SetName(search, Tr("搜索扩展目录"));
        _details.Children.Add(search);
        var list = new StackPanel { Spacing = 12 };
        _details.Children.Add(list);
        var releases = catalog.ForHost(_store.HostBuild).ToArray();
        var offset = 0;
        void Paint()
        {
            var query = search.Text?.Trim() ?? "";
            var rows = releases.Where(item => (item.Name + " " + item.Id + " " + item.Author + " " + item.Description)
                .Contains(query, StringComparison.OrdinalIgnoreCase)).ToArray();
            list.Children.Clear();
            var paging = new WrapPanel();
            if (offset > 0) paging.Children.Add(Button(Tr("上一页"), () => { offset -= 16; Paint(); }));
            if (rows.Length > offset + 16) paging.Children.Add(Button(Tr("下一页"), () => { offset += 16; Paint(); }));
            if (paging.Children.Count > 0) list.Children.Add(paging);
            foreach (var release in rows.Skip(offset).Take(16)) list.Children.Add(Card(release));
            _scroll.Offset = default;
            _status.Text = TrFormat($"匹配 {rows.Length} 个版本，跳过 {catalog.Skipped} 条无效、不兼容或重复记录。");
        }
        search.TextChanged += (_, _) => { offset = 0; Paint(); };
        Paint();

        Control Card(ExtensionCatalog.Release item)
        {
            var body = new StackPanel { Spacing = 5 };
            var kind = item.Kind switch { "worker" => Tr("独立工具"), "course" => Tr("课程内容包"), _ => Tr("内核扩展") };
            var header = new DockPanel();
            var status = present.Contains(item.Sha256) ? Tr("已安装") + " · " : "";
            var tag = PageStyles.Body(status + kind, TextTone.Accent);
            DockPanel.SetDock(tag, Dock.Right);
            header.Children.Add(tag);
            header.Children.Add(PageStyles.SectionTitle(item.Name + "  " + item.Version));
            body.Children.Add(header);
            if (item.Description != null) body.Children.Add(PageStyles.Body(item.Description));
            var size = item.Size >= 1048576 ? $"{item.Size / 1048576d:N1} MiB" : $"{item.Size / 1024d:N1} KiB";
            var meta = PageStyles.Hint(item.Author + " · " + item.Id + " · " + size);
            ToolTip.SetTip(meta, item.File ?? item.DownloadUrl);
            body.Children.Add(meta);
            if (item.DownloadUrl != null) body.Children.Add(PageStyles.Hint(new Uri(item.DownloadUrl).Host));
            var mismatch = item.HostBuild != null && item.HostBuild != _store.HostBuild;
            if (mismatch) body.Children.Add(PageStyles.Error(Tr("该内核需要其他启动器构建。")));
            var footer = new DockPanel();
            Control reviewLabel;
            if (item.Review is { } review)
            {
                var text = review.Status == "verified" ? Tr("目录标注已验证") : Tr("目录标注已撤销验证");
                reviewLabel = PageStyles.Body(text + " · " + review.Reviewer + " · " + review.ReviewedAt.ToString("yyyy-MM-dd"));
            }
            else reviewLabel = PageStyles.Hint(Tr("此版本没有人工验证记录。"));
            var label = TrFormat($"查看扩展 {item.Id} {item.Version}");
            var read = PageStyles.Button(Tr("核对并查看"), label, () => Run(async () =>
            {
                _status.Text = Tr("正在核对安装包…");
                var package = await ReadCatalogAsync(ct => catalog.InspectAsync(item, ct));
                if (_closed) return;
                InspectPackage(package);
                _details.Children.Insert(0, Button(Tr("返回目录"), () => ShowCatalog(catalog)));
                _details.Children.Insert(1, PageStyles.Hint(item.DownloadUrl ?? item.File!));
                if (item.Review?.Status == "revoked")
                    _details.Children.Insert(1, PageStyles.Error(Tr("目录标注已撤销验证。请重新检查来源和风险。")));
            }));
            read.IsEnabled = !mismatch;
            read.Margin = default;
            DockPanel.SetDock(read, Dock.Right);
            footer.Children.Add(read);
            reviewLabel.VerticalAlignment = VerticalAlignment.Center;
            footer.Children.Add(reviewLabel);
            body.Children.Add(footer);
            return PageStyles.Card(body);
        }
    }
}
