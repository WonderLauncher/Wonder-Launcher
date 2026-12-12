// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Wonder.Core;
using static Wonder.Core.LauncherText;

namespace Wonder.Desktop;

internal sealed partial class SettingsWindow
{
    private Control CreateUpdateSection(LauncherUpdates updates, Func<string?>? restartToInstall)
    {
        var section = Section(Tr("启动器更新"), TrFormat($"当前版本 {LauncherBuildInfo.DisplayVersion} · {updates.Edition}"));
        var automatic = new ToggleSwitch { OffContent = Tr("关闭"), OnContent = Tr("开启"), IsChecked = updates.Automatic };
        var synchronizing = false;
        if (updates.CanInstall)
        {
            AutomationProperties.SetName(automatic, Tr("自动更新启动器"));
            section.Children.Add(ChoiceRow(Tr("自动更新"), automatic));
            section.Children.Add(PageStyles.Hint(Tr("开启后每次启动时检查更新。新版在后台下载，校验通过后于正常退出时安装。")));
            automatic.IsCheckedChanged += (_, _) =>
            {
                if (!synchronizing) updates.SetAutomatic(automatic.IsChecked == true);
            };
        }
        else
        {
            section.Children.Add(PageStyles.Hint(updates.IsSourceBuild
                ? Tr("可打开发行说明，下载新版源码后重新编译。")
                : Tr("下载新版后请先关闭 Wonder，再把新版程序放回原来的 WonderData 旁。")));
        }

        var status = PageStyles.Hint(updates.Status);
        var lastResult = PageStyles.Hint(updates.LastResult ?? "");
        lastResult.IsVisible = !string.IsNullOrWhiteSpace(updates.LastResult);
        var progress = new ProgressBar { Minimum = 0, Maximum = 100, HorizontalAlignment = HorizontalAlignment.Stretch };
        section.Children.Add(lastResult);
        section.Children.Add(status);
        section.Children.Add(progress);

        var actions = new WrapPanel { ItemSpacing = 8, LineSpacing = 6 };
        var closed = false;
        var check = PageStyles.Button(Tr("检查更新"), Tr("检查启动器更新"), () => UiOperation.Start(() => updates.CheckAsync(), () => closed));
        var release = PageStyles.Button(Tr("发行说明"), Tr("查看启动器发行说明"),
            () => OpenRelease(updates.Release?.Notes ?? LauncherReleaseClient.ReleasesPage));
        var download = PageStyles.Button(Tr("下载更新"), Tr("下载启动器更新"), () =>
        {
            if (updates.CanInstall) UiOperation.Start(updates.DownloadAsync, () => closed);
            else if (updates.Release?.Asset is { } asset) OpenRelease(asset.Url);
        });
        var restart = PageStyles.Button(Tr("重启并更新"), Tr("重启并更新启动器"), () =>
        {
            if (restartToInstall?.Invoke() is { } error) status.Text = error;
        });
        actions.Children.Add(check);
        actions.Children.Add(download);
        actions.Children.Add(restart);
        actions.Children.Add(release);
        section.Children.Add(actions);

        updates.Changed += Refresh;
        Closed += (_, _) =>
        {
            closed = true;
            updates.Changed -= Refresh;
        };
        Refresh();
        return PageStyles.Card(section);

        void OpenRelease(Uri url) => UiOperation.Start(async () =>
        {
            if (!await Launcher.LaunchUriAsync(url) && !closed) status.Text = Tr("无法打开 GitHub 发行地址。");
        }, () => closed);

        void Refresh()
        {
            synchronizing = true;
            automatic.IsChecked = updates.Automatic;
            synchronizing = false;
            status.Text = updates.Status;
            progress.IsVisible = updates.Progress.HasValue;
            progress.Value = updates.Progress.GetValueOrDefault();
            check.IsEnabled = !updates.IsBusy && !updates.Ready;
            download.IsVisible = updates.Release?.Asset is not null && !updates.Ready;
            download.IsEnabled = !updates.IsBusy;
            restart.IsVisible = updates.Ready && restartToInstall is not null;
        }
    }
}
