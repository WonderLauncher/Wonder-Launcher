// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.Text.Json;
using System.Text.Json.Serialization;
using Wonder.Workspace;
using static Wonder.Core.LauncherText;

namespace Wonder.Desktop;

/// <summary>The settings shown in Personalization, with their portable representation and display labels.</summary>
internal static class DesktopPersonalization
{
    internal sealed record Field(string Key, string SectionText, string LabelText, Func<LauncherSettings, string> Display,
        Func<LauncherSettings, JsonElement> Read, Func<LauncherSettings, JsonElement, LauncherSettings> Apply)
    {
        internal string Section => Tr(SectionText);
        internal string Label => Tr(LabelText);
    }

    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        AllowDuplicateProperties = false,
        NumberHandling = JsonNumberHandling.Strict,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) }
    };

    internal static IReadOnlyList<Field> Fields { get; } =
    [
        Option("theme", "外观", "主题", x => x.Theme, (x, value) => x with { Theme = value }, value => SettingsWindow.ThemeNames[(int)value]),
        Option("interfaceStyle", "外观", "界面风格", x => x.InterfaceStyle, (x, value) => x with { InterfaceStyle = value }, value => SettingsWindow.StyleNames[(int)value]),
        Option("accent", "外观", "强调色", x => x.Accent, (x, value) => x with { Accent = value }, value => SettingsWindow.AccentNames[(int)value]),
        Option("motionMode", "外观", "动效模式", x => x.MotionMode, (x, value) => x with { MotionMode = value },
            value => value switch { Wonder.UI.MotionMode.Off => Tr("关闭动画"), Wonder.UI.MotionMode.Reduced => Tr("减少动态"), _ => Tr("标准") }),
        Option("motionSpeedPercent", "外观", "动画速度", x => x.MotionSpeedPercent, (x, value) => x with { MotionSpeedPercent = value }, Percent),
        Option("showDailyStartupLogo", "外观", "每日首次启动显示 Logo", x => x.ShowDailyStartupLogo, (x, value) => x with { ShowDailyStartupLogo = value }, Toggle),
        Option("startupLogoAnimation", "外观", "开场动画样式", x => x.StartupLogoAnimation, (x, value) => x with { StartupLogoAnimation = value },
            value => value == StartupLogoAnimation.FragmentRelease ? Tr("碎星剥落") : Tr("停稳闪星")),
        Option("showAreaNumbers", "工作区", "显示功能区序号", x => x.ShowAreaNumbers, (x, value) => x with { ShowAreaNumbers = value }, Toggle),
        Option("snapComponentsToGrid", "工作区", "组件网格对齐", x => x.SnapComponentsToGrid, (x, value) => x with { SnapComponentsToGrid = value }, Toggle),
        Option("componentPositionMode", "工作区", "组件布局方式", x => x.ComponentPositionMode, (x, value) => x with { ComponentPositionMode = value },
            value => value == ComponentPositionMode.BorderProportional ? Tr("按边框比例") : Tr("按中心点距离")),
        Option("componentScalePercent", "工作区", "组件整体大小", x => x.ComponentScalePercent, (x, value) => x with { ComponentScalePercent = value }, Percent),
        Option("componentOpacityPercent", "工作区", "组件整体背景不透明度", x => x.ComponentOpacityPercent,
            (x, value) => x with { ComponentOpacityPercent = value }, Percent),
        Option("workspacePadding", "工作区", "工作区留白", x => x.WorkspacePadding, (x, value) => x with { WorkspacePadding = value }, Dip),
        Option("holdDelayMilliseconds", "工作区交互", "长按拖动时间", x => x.HoldDelayMilliseconds, (x, value) => x with { HoldDelayMilliseconds = value }, Milliseconds),
        Option("sidebarExtent", "侧边栏", "侧边栏展开尺寸", x => x.SidebarExtent, (x, value) => x with { SidebarExtent = value }, Dip),
        Option("sidebarCloseDelayMilliseconds", "侧边栏", "侧边栏收起延迟", x => x.SidebarCloseDelayMilliseconds,
            (x, value) => x with { SidebarCloseDelayMilliseconds = value }, Milliseconds)
    ];

    internal static LauncherSettings Apply(LauncherSettings settings, IReadOnlyDictionary<string, JsonElement> values)
    {
        if (values.Keys.Any(key => !Fields.Any(field => field.Key == key)))
            throw new InvalidDataException(Tr("桌面布局包包含未知的个性化设置。"));
        foreach (var field in Fields)
            if (values.TryGetValue(field.Key, out var value)) settings = field.Apply(settings, value);
        settings.Validate();
        return settings;
    }

    private static Field Option<T>(string key, string section, string label, Func<LauncherSettings, T> read,
        Func<LauncherSettings, T, LauncherSettings> apply, Func<T, string> describe) where T : struct =>
        new(key, section, label, settings => describe(read(settings)), settings => JsonSerializer.SerializeToElement(read(settings), Json),
            (settings, value) => apply(settings, value.Deserialize<T>(Json)));

    private static string Percent(int value) => $"{value}%";
    private static string Dip(int value) => $"{value} DIP";
    private static string Milliseconds(int value) => TrFormat($"{value} 毫秒");
    private static string Toggle(bool value) => value ? Tr("开启") : Tr("关闭");
}
