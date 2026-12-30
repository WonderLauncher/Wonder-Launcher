# 奇想启动器 · Wonder Launcher

**简体中文** · [English](README.en.md)

Wonder 是一款面向 Minecraft Java 版的独立桌面启动器。你可以把常用实例、启动按钮、日志和便笺摆在同一个工作区，也可以单独打开组件库，临时使用其中的工具。

**0.11 dev 预览版**把扩展接入了组件库、实例管理和下载中心。你可以给同一版本准备不同玩法档案，从诊断结果启动游戏，或者把桌面便笺发到自己的 Minecraft 单人世界。

[下载 0.11 dev](https://github.com/WonderLauncher/Wonder-Launcher/releases/tag/v0.11.0) · [第一次启动游戏](Wonder.md) · [八件可选扩展](Guides/35-plugins.md#新版扩展) · [选对版本和源码](Guides/38-source-and-editions.md) · [帮助目录](Guides/README.md)

这个仓库的 `dev` 分支包含扩展宿主与普通工具接口。[main 分支](https://github.com/WonderLauncher/Wonder-Launcher/tree/main)面向只使用内置组件的玩家，发行与更新通道独立。

可从「设置 → 启动器设置」发送意见或管理可选遥测。[反馈与遥测](PRIVACY.md#反馈与遥测)

## 下载哪个文件

界面显示 **0.11**，发布文件和更新检查使用完整版本号 `0.11.0`。

| 使用环境 | 便携版（自带 .NET） | 轻量版（按需下载 .NET） |
| --- | --- | --- |
| Windows x64 | 双击 `Wonder-0.11.0-win-x64.exe` | 双击 `Wonder-0.11.0-win-x64-lightweight.exe` |
| Linux x64 | 为 `Wonder-0.11.0-linux-x64` 添加执行权限后运行 | 为 `Wonder-0.11.0-linux-x64-lightweight` 添加执行权限后运行 |
| macOS Intel / Apple Silicon | 从源码构建对应架构的 `.app`，在 Mac 上完成本地签名后试用 | — |

便携版在打包时封入 .NET，适合首次离线使用。标准轻量版先查找兼容的 .NET 10 x64，缺少时从微软下载，校验 SHA-512 后安装到当前用户目录，再打开 Wonder。Linux 需要图形桌面，保存账户还需要已解锁的系统密钥环。[原生发行说明](Guides/32-native-cross-platform.md) · [Linux 帮助](Guides/31-linux-trial.md) · [轻量版帮助](Guides/37-lightweight-distribution.md)

想试扩展时，另下 [Wonder-0.11.0-extensions.zip](https://github.com/WonderLauncher/Wonder-Launcher/releases/download/v0.11.0/Wonder-0.11.0-extensions.zip)。把里面的 `Extensions/` 解压到程序旁，打开 **WONDER → 扩展管理… → 随包扩展**。第一件可以试「口袋奇想」，不用安装游戏。请仅启用可信代码，逐个核对风险说明。单独下载启动器也可以直接使用内置功能。

首次打开 Wonder，点击左上角 **WONDER → 组件库**。从「下载」安装游戏，或从「实例管理」添加已有游戏目录。接着在「账户管理」选择身份，点击「启动游戏」。[完整启动步骤与常见问题](Wonder.md)

首次启动会打开「默认主页」，其中包含启动面板和实例、账户、下载、设置、插件快捷方式。保留出厂排布时，缩小窗口或放大组件会自动为启动信息和按钮留出位置。空间很小时，五个快捷方式会临时排成一行图标。左上角 **WONDER** 菜单中的「恢复默认主页…」可重新应用布局、背景图和选中的个性化设置。右键工作区还可选内置双区布局「启动与实例」，或导入、导出自己选中的布局和外观。[桌面布局包](Guides/13-wonder-ui-foundation.md#导入和导出桌面布局包)

首次启动时读取系统显示语言和深浅主题，读取不到时采用简体中文和深色主题。可在「设置 → 启动器设置 → 界面语言」更改语言，重启后生效。主题可在「个性化设置」中随时调整。[启动器设置](Guides/14-settings-component.md)

## 在工作区里做什么

右键快捷方式可以在图标、横条、卡片等形态间切换。适合常驻的启动、管理或下载面板可以铺满功能区，收成侧栏后只显示紧凑入口。同一应用的多个入口共享数据。想同时保留两份不同的纸飞机草稿，在组件库点「新建」。[组件形态与共享状态](Guides/16-component-system.md)

- **布置自己的桌面。** 拆分功能区、收成侧栏，或右键编辑面板内各个控件的位置。个性化设置可选择按中心点距离或按边框比例布局。组件背景的不透明度可全局统一调整，也可从快捷方式右键菜单单独调整。两套界面风格都可搭配明暗主题和强调色。[工作区操作](Guides/13-wonder-ui-foundation.md) · [外观设置](Guides/14-settings-component.md)
- **管理实例和资源。** 登记已有目录、安装游戏和加载器，为实例单独指定 Java、内存和游戏目录。在实例详情中管理模组、资源包、光影、存档和截图。Wonder 默认在每次启动前校验本地游戏文件。遇到缺失或损坏时，点「修复并继续启动」，Wonder 会修复当前实例，重新校验通过后继续启动。[实例与启动](Guides/18-instance-management-and-launch.md) · [下载中心](Guides/33-download-center.md)
- **按分类找资源。** 下载中心可按内容分类、关键词和 Minecraft 版本筛选模组、整合包、资源包、光影包和数据包。下载数据包时可以直接安装到选中的世界，也可以只保存发布文件。[资源筛选与数据包安装](Guides/33-download-center.md#按内容分类查找资源)
- **选择游戏身份。** 账户中心支持微软、离线和第三方 Yggdrasil 账户。把认证网站的「拖动导入」入口拖进 Wonder，核对地址后即可保存服务器。登录后，Wonder 自动加载该服务提供的第三方皮肤和披风。微软登录检查玩家的游戏权限。维护者已在 0.5 用真实账户验证正版登录及 Minecraft Services AppID 访问。离线身份用于本地启动，不能证明微软游戏所有权。[账户与认证](Guides/26-account-management.md) · [0.7.2 README 勘误](Guides/26-account-management.md#版本记录) · [隐私说明](PRIVACY.md)
- **代码插件。** 在「插件」中浏览仓库或导入原有格式的 ZIP，查看代码分析结果后决定是否启用。插件可以向组件库加入工具或交互教程。若提示停用失败，退出并重启 Wonder 后再更新或卸载该插件。[插件使用](Guides/35-plugins.md)
- 在 dev 构建选 **WONDER → 扩展管理…**。放好可选扩展目录后可点「随包扩展」浏览八件作品，也可打开本地或 HTTPS 目录，或直接导入单个 ZIP。先试「口袋奇想」抽一个建造小目标。装「纸飞机」可以把便笺送到游戏，装「东闸开关」可以在桌面开门、回到世界踩板点灯。这三件工具启用后即可打开。独立进程仍有当前用户的系统权限，请先核对来源。
- 「旅行手册」可为同一游戏导入不同玩法档案。「行前检查」在实例详情给出配置建议。「星图小铺」通过下载中心安装原创菜单和标题文字。这些工具从对应功能页按需运行。普通工具升级后首次运行失败时可尝试恢复原版，手动切换版本也能取回相应草稿。[扩展使用指南](Guides/35-plugins.md#新版扩展)
- 「东闸控制室」是可选的内核扩展，能接管主窗、包装启动服务并改变内部交互。信任匹配当前构建的包并重启后生效。遇到问题用 `--safe-mode` 启动。[安装、联动与恢复](Guides/35-plugins.md#新版扩展)
- **边看边练。** 从「扩展管理」安装「启动器使用教程」3.0 课程包，点「使用教程」，或在组件库打开同名卡片。可搜索步骤、逐步跟练、回看讲义并续学。[安装与书签](Guides/35-plugins.md#启动器使用教程-30)

在「实例管理」可克隆实例、创建或还原备份，以及导入本地整合包。导出 `.mrpack` 时，可以分组或逐项勾选游戏设置、模组、资源包、光影及个人内容。要保留游戏文件并整理列表，可在实例卡片点「取消登记」，或在目录卡片点「停止跟踪」。下载中心支持预览已安装模组和整合包的版本变更及还原。新安装的游戏会按当前启动器界面语言初始化。[实例管理](Guides/18-instance-management-and-launch.md) · [下载与整合包](Guides/33-download-center.md)

在 **设置 → 启动器设置 → 启动器更新** 检查新版。标准轻量版可以开启自动更新，后台下载并校验后于正常退出时安装。便携版可以从同一页面打开下载链接，退出后手动替换程序。更新后继续使用原来的 `WonderData/` 和游戏目录。[启动器更新](Guides/14-settings-component.md#更新启动器) · [便携数据与迁移](Guides/15-portable-data-and-motion.md)

## 获取对应源码

| 要做的事 | 发行附件 |
| --- | --- |
| 构建启动器和宿主接口 | [启动器源码](https://github.com/WonderLauncher/Wonder-Launcher/releases/download/v0.11.0/Wonder-0.11.0-source.tar.gz) |
| 写自己的扩展 | [工具 SDK 1.1](https://github.com/WonderLauncher/Wonder-Launcher/releases/download/v0.11.0/Wonder-0.11.0-tool-sdk-1.1.zip) · [SDK 源码](https://github.com/WonderLauncher/Wonder-Launcher/releases/download/v0.11.0/Wonder-0.11.0-tool-sdk-1.1-source.zip) |
| 修改示例工具、控制室、游戏桥接或课程 | [扩展源码和课件](https://github.com/WonderLauncher/Wonder-Launcher/releases/download/v0.11.0/Wonder-0.11.0-extensions-source.zip) |

GitHub 自动生成的两个 Source code 归档对应启动器标签。完整的作者开发包和可选作品单独提供。各包的目录结构、依赖和校验方法见[源码说明](Guides/38-source-and-editions.md)。

## 从源码构建

在源码根目录使用 .NET 10 SDK 构建并运行桌面应用。这是依赖已安装 .NET 的基础轻量版，只有发布脚本会额外封装运行库或加入运行库引导程序。

```powershell
dotnet build Wonder.slnx -c Release
dotnet run --project src/Wonder.Desktop/Wonder.Desktop.csproj
```

### 三端原生发行

发布需要 PowerShell 7.4 或更高版本。以下命令生成 Windows x64 便携版。

```powershell
pwsh -File packaging/Wonder.Publish.ps1 -Runtime win-x64
```

其他目标使用 `linux-x64`、`osx-x64` 或 `osx-arm64`。省略 `-Runtime` 可一次构建四个目标。脚本会在 `artifacts/` 生成应用产物、该版本的源码包和 SHA-256 校验清单。Windows 本地发行目录为 `artifacts/Wonder-win-x64/`，macOS 两种架构的目录中各有一份 `Wonder Launcher.app`。[各平台的构建、签名与试用](Guides/32-native-cross-platform.md)

### 便携版与轻量版一并发布

准备 .NET 10 SDK、PowerShell 7.4+ 和 Go 1.23 或更高版本。在源码根目录运行以下命令，让 Windows 和 Linux 的两种发行文件使用同一份源码快照。

```powershell
& ./packaging/Wonder.Publish.ps1 -Runtime @('win-x64','linux-x64') -IncludeLightweight
```

对应的源码包为 `Wonder-0.11.0-source.tar.gz`，校验清单为 `Wonder-0.11.0-SHA256SUMS`。已有源码包时，也可以用 `packaging/Wonder.PublishLightweight.ps1` 单独重建轻量版。[轻量版构建与校验](Guides/37-lightweight-distribution.md)

## 许可与联系

Wonder 的原创代码和文档采用 GPL-3.0-only，附有 GPLv3 第 7(b)、7(c)、7(e) 条允许的署名、修改标识和商标条款。允许合规商业使用。分发程序时，须按许可提供该版本的对应源码，并保留适用的项目及第三方声明。Wonder 由社区独立开发，与 Mojang、Microsoft 无官方隶属或背书关系。[许可全文](LICENSE) · [中文分发说明](LICENSE.zh-CN.md) · [附加条款](ADDITIONAL_TERMS.md) · [品牌政策](BRANDING.md) · [第三方声明](THIRD-PARTY-NOTICES.md)

维护者为 TouristH。一般问题和改进建议可提交到 Issues，涉及账户或安全的问题请通过邮箱联系。[GitHub 组织主页](https://github.com/WonderLauncher) · [项目 Issues](https://github.com/WonderLauncher/Wonder-Launcher/issues) · [联系维护者](mailto:radiafidw@gmail.com)
