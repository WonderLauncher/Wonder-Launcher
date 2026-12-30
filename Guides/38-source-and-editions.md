# 选对版本和源码

[返回帮助](README.md) · [0.11 dev 预发布页](https://github.com/WonderLauncher/Wonder-Launcher/releases/tag/v0.11.0) · [插件与扩展](35-plugins.md)

## 先选要用的版本

| 你想做什么 | 选择 | 拿到什么 |
| --- | --- | --- |
| 直接运行本版启动器 | 按系统选择 `Wonder-0.11.0-win-x64.exe` 或 `Wonder-0.11.0-linux-x64` | 自带 .NET 的 dev 启动器，含新版扩展管理和原有插件入口 |
| 减小首次下载体积 | 选择文件名含 `lightweight` 的同平台版本 | 同一 dev 功能，运行库按需准备。[首次运行和缓存](37-lightweight-distribution.md) |
| 只使用内置组件 | 另看 [main 分支](https://github.com/WonderLauncher/Wonder-Launcher/tree/main)及标签带 `-main` 的独立发行版 | 主线的应用和版本号独立，本页的扩展功能适用于 dev |
| 构建或审查 0.11.0 启动器 | 下载 [Wonder-0.11.0-source.tar.gz](https://github.com/WonderLauncher/Wonder-Launcher/releases/download/v0.11.0/Wonder-0.11.0-source.tar.gz)，或检出 [v0.11.0 标签](https://github.com/WonderLauncher/Wonder-Launcher/tree/v0.11.0) | 与本版程序对应的源码、构建脚本、公开帮助和许可 |
| 开发一个普通工具 | [SDK 1.1 开发包](https://github.com/WonderLauncher/Wonder-Launcher/releases/download/v0.11.0/Wonder-0.11.0-tool-sdk-1.1.zip) · [SDK 源码](https://github.com/WonderLauncher/Wonder-Launcher/releases/download/v0.11.0/Wonder-0.11.0-tool-sdk-1.1-source.zip) | 开发包里直接引用 `lib/Wonder.ToolSdk.dll`。源码包可重建契约、游戏桥和开发包 |
| 玩扩展或修改作品 | [可选扩展包](https://github.com/WonderLauncher/Wonder-Launcher/releases/download/v0.11.0/Wonder-0.11.0-extensions.zip) · [作品源码](https://github.com/WonderLauncher/Wonder-Launcher/releases/download/v0.11.0/Wonder-0.11.0-extensions-source.zip) | 八件作品的发行目录与独立源工程。含六个工具、控制室内核、游戏桥接和教程课件 |

`dev` 和 `main` 是不同的发布通道。便携版与轻量版是同一通道内不同的运行方式。仅凭文件名无法判断以前下载的程序来自哪个通道。请核对发布页、标签及同页的校验清单。

## 启动器源码包含什么

`Wonder.slnx` 是发行构建入口。表中的目录均位于源码根下面的 `src/`。

| 模块 | 负责的工作 |
| --- | --- |
| `Wonder.Desktop` | 窗口和工作区、原生控件、扩展管理、内核接管和游戏联动入口 |
| `Wonder.Application`、`Wonder.Core`、`Wonder.Infrastructure` | 实例、账户、下载、启动和存储 |
| `Wonder.Workspace`、`Wonder.UI`、`Wonder.UI.Avalonia` | 布局、应用与快捷方式、主题和交互 |
| `Wonder.Extensibility` | 扩展包检查、程序版本选择、工作进程通信和游戏会话 |
| `Wonder.ToolSdk` | 普通工具使用的公开类型、命令、视图、导入、诊断和资源来源契约 |
| `Wonder.Extensibility.Contracts` | 本体沿用的组件、原有插件和课程模型。新建普通工具请使用 `Wonder.ToolSdk` |

下载源码后，先进入含 `Wonder.slnx` 的目录。安装 .NET 10 SDK，在该目录执行以下命令。

```powershell
dotnet build Wonder.slnx -c Release
dotnet run --project src/Wonder.Desktop/Wonder.Desktop.csproj -c Release --no-build
```

只需要普通工具接口时，单独执行 `dotnet build src/Wonder.ToolSdk/Wonder.ToolSdk.csproj -c Release`。输出位于 `src/Wonder.ToolSdk/bin/Release/net10.0/`。开发时引用 DLL，发布自己的工具时由宿主提供这份契约。SDK 的接口版本、扩展包的 `schemaVersion` 和启动器的版本各自独立。

## 按用途解压附件

**玩家**先下载适合自己系统的单文件。可选扩展包是分发容器，把里面的 `Extensions/` 目录放到程序旁。Windows 与 Linux 都保留目录名的大小写。点 **WONDER → 扩展管理… → 随包扩展**。也可只解压到其他位置，在「打开扩展目录」选择其中的 `Extensions/index.json`。同一作品可能有多个内核构建，目录会在当前版本下优先显示匹配项。初次体验可从「口袋奇想」开始。

**普通工具作者**解压 SDK 开发包，使用 .NET 10 SDK 和 PowerShell 7.4 或更高版本。进入包含 `packaging/` 的开发包根目录，运行以下命令。

```powershell
./packaging/Wonder.NewTool.ps1 -Template Counter -Name MyCounter -Title "我的计数器"
./packaging/Wonder.PackageTool.ps1 -ProjectDirectory ./examples/Wonder.MyCounter
```

将脚本输出的单个 ZIP 从「导入扩展 ZIP」安装。SDK 源码包中含契约工程、模板、打包脚本、目录生成器和示例所需的 Java 源码。只修改 C# 工具可以直接使用开发包内的 DLL 和 JAR。

**修改作品的作者**进入扩展源码包的 `src/`，按工程名寻找工具。改控制室时需要同版启动器源码和实际发布用的 `Wonder.Desktop.dll`。改 Java 桥接时需要 JDK 21 和 Gradle 9.2.1。教程在 `src/Wonder.Plugin.WorkspaceTutorial/`，课程素材、编制与书签迁移脚本均保存在该目录。各源码包根目录的 `README.md` 有具体构建步骤。

## 识别另外几类源码与文件

| 文件或目录 | 用途 |
| --- | --- |
| GitHub 自动生成的 `Source code (zip)` 和 `Source code (tar.gz)` | 指向同一标签的 Git 文件树。归档前缀、压缩方式和摘要可以不同。要按发布页的 SHA-256 校验，请使用名称带版本号的对应源码包 |
| 普通工具工程与 SDK 开发包 | 编写和打包作者自己的应用。开发包本身不能作为单个扩展导入 |
| 单个扩展 ZIP | 根目录有 `plugin.json`。工具可以带工作进程程序集，课程只含声明与课件，内核需要与实际启动器构建匹配。导入前核对来源、能力和摘要 |
| `Extensions/index.json` 及同目录的 ZIP | 可选分发目录，供 Wonder 浏览。将目录放到下载的程序旁，或在「打开扩展目录」选择索引。打开目录不会自动启用代码 |
| `WonderData/` | 本机设置、账户、布局、安装选择和学习进度。升级时保留整个目录，不要把它放入源码或分享包 |

普通工具和课程可以独立更新。内核包按内部构建标识绑定，即使同为 0.11.0，换操作系统、换发行方式或自行重建后也应先核对「扩展管理」显示的标识。启动失败时，先退出同一数据目录下的 Wonder，从程序目录用 `--safe-mode` 启动，再选「使用内置组合」。[恢复步骤](35-plugins.md#内核扩展和恢复启动)

## 核对发布文件

从同一发布页下载 `Wonder-0.11.0-SHA256SUMS`。在 PowerShell 中可运行 `Get-FileHash ./Wonder-0.11.0-source.tar.gz -Algorithm SHA256`，将结果与清单中同名文件的值对照。Linux 可在下载目录运行 `sha256sum --ignore-missing -c Wonder-0.11.0-SHA256SUMS`。

维护者可在源码根运行 `./packaging/Wonder.ReleaseFiles.ps1` 查看对应源码的输入清单。运行 `./packaging/Wonder.Publish.ps1 -Runtime @('win-x64','linux-x64') -IncludeLightweight` 可从同一份快照生成两个平台的程序、对应源码和校验清单。依赖与签名说明见[各平台的构建方法](32-native-cross-platform.md)。
