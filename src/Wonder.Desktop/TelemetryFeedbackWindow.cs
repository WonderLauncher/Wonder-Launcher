// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using static Wonder.Core.LauncherText;

namespace Wonder.Desktop;

internal sealed class TelemetryFeedbackWindow : ToolWindow
{
    internal static string TelemetryDetails => Tr("启用后，Wonder 会向 Sentry 发送启动器版本、系统类型，以及打开启动器、创建游戏进程和游戏失败的记录。");

    internal TelemetryFeedbackWindow(SentryTelemetry telemetry)
    {
        Title = Tr("反馈与遥测 · Wonder Launcher");
        Width = 600;
        Height = 540;
        MinWidth = 440;
        MinHeight = 370;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        PageStyles.ApplyWindowTheme(this);
        WonderMark.ApplyIcon(this);

        var lifetime = new CancellationTokenSource();
        var page = new StackPanel { Spacing = 14, Margin = new Thickness(24) };
        page.Children.Add(PageStyles.PageTitle(Tr("反馈与遥测")));
        var message = new TextBox
        {
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 105,
            MaxLength = SentryTelemetry.MaximumFeedbackLength,
            PlaceholderText = Tr("你遇到了什么问题，或者希望改进什么？")
        };
        AutomationProperties.SetName(message, Tr("反馈内容"));
        var feedbackStatus = PageStyles.Hint("");
        var send = new Button { Content = Tr("发送反馈"), IsEnabled = false };
        message.TextChanged += (_, _) => send.IsEnabled = !string.IsNullOrWhiteSpace(message.Text) && message.IsEnabled;
        send.Click += (_, _) => UiOperation.Start(async () =>
        {
            if (string.IsNullOrWhiteSpace(message.Text)) return;
            send.IsEnabled = message.IsEnabled = false;
            feedbackStatus.Text = Tr("正在发送…");
            var accepted = await telemetry.SendFeedbackAsync(message.Text, lifetime.Token);
            if (lifetime.IsCancellationRequested) return;
            feedbackStatus.Text = accepted ? Tr("反馈已发送。") : Tr("发送失败，内容已保留。可以重试。");
            if (accepted) message.Text = string.Empty;
            message.IsEnabled = true;
            send.IsEnabled = !string.IsNullOrWhiteSpace(message.Text);
        }, () => lifetime.IsCancellationRequested);
        page.Children.Add(PageStyles.Card(new StackPanel
        {
            Spacing = 8,
            Children =
            {
                PageStyles.SectionTitle(Tr("给 Wonder 留条反馈")),
                PageStyles.Hint(Tr("手动发送的反馈会单独提交给 Sentry。请勿填写密码、令牌或个人路径。")),
                message, send, feedbackStatus
            }
        }));

        var consentStatus = PageStyles.Hint("");
        var allow = PageStyles.Button(Tr("同意遥测"), Tr("同意遥测"), () => SetConsent(true));
        var decline = PageStyles.Button(Tr("关闭遥测"), Tr("关闭遥测"), () => SetConsent(false));
        UpdateConsent();
        telemetry.ConsentChanged += UpdateConsent;
        page.Children.Add(PageStyles.Card(new StackPanel
        {
            Spacing = 8,
            Children =
            {
                PageStyles.SectionTitle(Tr("是否同意遥测？")),
                PageStyles.Hint(TelemetryDetails),
                new StackPanel { Spacing = 8, Orientation = Orientation.Horizontal, Children = { allow, decline } },
                consentStatus
            }
        }));
        var close = PageStyles.Button(Tr("关闭"), Tr("关闭反馈窗口"), Close);
        close.IsCancel = true;
        close.HorizontalAlignment = HorizontalAlignment.Right;
        page.Children.Add(close);
        Content = new ScrollViewer { Content = page };
        Closed += (_, _) =>
        {
            telemetry.ConsentChanged -= UpdateConsent;
            lifetime.Cancel();
            lifetime.Dispose();
        };

        void UpdateConsent() => consentStatus.Text = telemetry.IsEnabled ? Tr("遥测已开启，可在启动器设置中关闭。") : Tr("遥测已关闭。");

        void SetConsent(bool enabled)
        {
            if (!telemetry.SetEnabled(enabled))
                consentStatus.Text = enabled ? Tr("无法保存选择，遥测仍为关闭状态。") : Tr("本次运行已关闭遥测，无法保存选择，请重试。");
        }
    }
}
