# 奇想启动器 · Wonder Launcher

**简体中文** · [English](README.en.md)

Wonder 是一款面向 Minecraft Java 版的独立桌面启动器。你可以把常玩的实例、启动按钮、日志和便笺摆在同一张桌面上，也可以从组件库单独打开这些工具。

最新公开发行是 **0.9.2 开发预览**。发行页提供 Windows 和 Linux 的 x64 下载、SHA-256 校验清单与对应源码。macOS 可以从源码构建并在本机签名。[下载与更新说明][release] · [第一次启动][first-run] · [使用指南][guides] · [组织首页与截图][organization]

## 下载哪个版本

| 平台 | 便携版（自带 .NET） | 标准轻量版（按需安装 .NET） |
| --- | --- | --- |
| Windows x64 | [下载 EXE][win-portable] | [下载轻量 EXE][win-light] |
| Linux x64 | [下载程序][linux-portable] | [下载轻量程序][linux-light] |

便携版已封装 .NET。标准轻量版在缺少兼容 .NET 10 x64 时从微软下载运行库并校验。Linux 上请先赋予程序执行权限。打开 **设置 → 启动器设置 → 启动器更新** 可检查新版，标准轻量版还可以开启自动更新。[发行版使用手册][first-run]

## 发行版特色

- 在桌面上拖动和排列快捷方式，拆分功能区或将其收成侧栏。可以编辑面板控件的位置、设置背景，按需导出桌面布局与个性化设置。[桌面使用指南][workspace]
- 安装游戏与加载器，或登记已有实例。启动前默认检查游戏文件，发现缺失或损坏会询问是否修复。可以按实例调整 Java、内存和游戏目录。[实例与启动][instances]
- 按类型和游戏版本查找模组、整合包、资源包、光影包和数据包。导出整合包时，可以勾选随包分发的文件。[下载与整合包][downloads]
- 支持微软、离线和第三方 Yggdrasil 账户。微软登录检查游戏权限。[账户与认证][accounts]

更新程序后，Wonder 继续使用应用旁的 `WonderData/`。游戏和存档位于各实例的游戏目录。[便携数据与迁移][data]

## 从源码构建

本仓库提供桌面启动器源码。构建某个发行版本时，请使用发行页上的对应源码或标签。

在源码根目录用 .NET 10 SDK 构建并运行。

```powershell
dotnet build Wonder.slnx -c Release
dotnet run --project src/Wonder.Desktop/Wonder.Desktop.csproj
```

使用 PowerShell 7.4 或更新版本发布便携版。例如，`pwsh -File packaging/Wonder.Publish.ps1 -Runtime win-x64` 可生成 Windows x64 应用，保存在 `artifacts/Wonder-win-x64/`。其他目标为 `linux-x64`、`osx-x64` 和 `osx-arm64`。[平台构建与签名][platform]

## 许可与联系

Wonder 独立开发，与 Mojang、Microsoft 无官方隶属关系。原创代码和文档采用 **GPL-3.0-only**，附 GPLv3 第 7(b)、7(c)、7(e) 条允许的署名、修改标识和商标条款。允许合规商业使用。分发时须提供对应源码，并保留适用的项目和第三方声明。[许可](LICENSE) · [中文分发说明](LICENSE.zh-CN.md) · [附加条款](ADDITIONAL_TERMS.md) · [品牌政策](BRANDING.md) · [第三方声明](THIRD-PARTY-NOTICES.md)

维护者 TouristH · [贡献指南](CONTRIBUTING.md) · [问题反馈](https://github.com/WonderLauncher/Wonder-Launcher/issues) · [邮件联系](mailto:radiafidw@gmail.com)

[release]: https://github.com/WonderLauncher/Wonder-Launcher/releases/tag/v0.9.2
[first-run]: https://github.com/WonderLauncher/Wonder-Launcher/blob/v0.9.2/Wonder.md
[guides]: https://github.com/WonderLauncher/Wonder-Launcher/blob/v0.9.2/Guides/README.md
[organization]: https://github.com/WonderLauncher
[win-portable]: https://github.com/WonderLauncher/Wonder-Launcher/releases/download/v0.9.2/Wonder-0.9.2-win-x64.exe
[win-light]: https://github.com/WonderLauncher/Wonder-Launcher/releases/download/v0.9.2/Wonder-0.9.2-win-x64-lightweight.exe
[linux-portable]: https://github.com/WonderLauncher/Wonder-Launcher/releases/download/v0.9.2/Wonder-0.9.2-linux-x64
[linux-light]: https://github.com/WonderLauncher/Wonder-Launcher/releases/download/v0.9.2/Wonder-0.9.2-linux-x64-lightweight
[workspace]: https://github.com/WonderLauncher/Wonder-Launcher/blob/v0.9.2/Guides/13-wonder-ui-foundation.md
[instances]: https://github.com/WonderLauncher/Wonder-Launcher/blob/v0.9.2/Guides/18-instance-management-and-launch.md
[downloads]: https://github.com/WonderLauncher/Wonder-Launcher/blob/v0.9.2/Guides/33-download-center.md
[accounts]: https://github.com/WonderLauncher/Wonder-Launcher/blob/v0.9.2/Guides/26-account-management.md
[data]: https://github.com/WonderLauncher/Wonder-Launcher/blob/v0.9.2/Guides/15-portable-data-and-motion.md
[platform]: Guides/32-native-cross-platform.md
