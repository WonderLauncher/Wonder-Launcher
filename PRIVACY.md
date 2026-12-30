# 隐私说明 / Privacy statement

适用于 Wonder Launcher 0.11 dev 预览版，更新于 2026-12-30。维护者为 TouristH。关于个人数据或凭据的问题，请通过邮件联系。[维护者](https://github.com/TouristH) · [radiafidw@gmail.com](mailto:radiafidw@gmail.com)

Wonder 将设置、工作区与账户库保存在本机。登录、下载、查看外观及使用在线插件仓库会访问相应服务。手动反馈和经你同意的遥测由 Sentry 接收。

## 本机保存什么

Windows 和 Linux 的 `WonderData/` 位于可执行文件旁，macOS 的位于 `Wonder Launcher.app` 同级。三个平台共用设置与工作区格式。

| 文件或位置 | 内容和用途 |
| --- | --- |
| `settings.json`、`workspace.json` | 主题、个性化、交互设置，以及功能区、组件快捷方式、便笺等工作区状态。面板背景图另存于 `appearance/shortcuts/`。导出 `.wonderdesktop` 时，勾选的背景图、布局和个性化选项会随文件分享。便笺正文、登录凭据和应用私有状态留在本机。 |
| `telemetry.json` | 遥测开关、用于显示提示的累计前台使用时间，以及是否已展示反馈页。这些设置随本地数据目录保存。 |
| `launcher-updates/` | 标准轻量版的自动更新选择与最近一次安装结果。 |
| `instances.json` | 用户登记的游戏路径、启动参数、所选实例及离线用户名。 |
| 实例内的 `.minecraft/wonder.instance.json` | Wonder 创建署名、实例身份和启动参数。实例内部路径使用相对位置，文件不含账户令牌。 |
| `downloads.json` | 下载任务、资源元数据、安装目标和恢复状态，不含账户凭据。Java、游戏文件、资源及未完成的下载片段保存在所选安装或下载目录附近。 |
| `extensions/` | 新版扩展 ZIP、工具启停和前一版本引用、启用组合、启动恢复记录、课程内容和书签、媒体及游戏端模组缓存。 |
| `plugins/`、`plugin-settings.json`、`plugin-data/` | 插件安装文件、启用状态、对指定文件指纹的同意记录、配置，以及各插件自行保存的数据。 |
| `accounts.dat`（Windows）、`accounts.linux.dat`（Linux）、`accounts.macos.dat`（macOS） | 加密账户库，包括账户资料、所选身份、刷新令牌与游戏令牌、公开 Client ID、皮肤 URL 和模型、自有披风、最近验证时间、认证服务器及第三方适配器路径与哈希。 |
| 缓存、运行日志与 `logs/` | 启动临时内容和本地诊断。游戏输出可能包含用户名、路径等信息。启动器自己的轮转异常日志记录异常类型、错误码及调用方法，省略异常原文和源文件路径。 |
| `CrashReports/` | 经你确认保存的本地 ZIP，可能包含启动及游戏日志、崩溃报告和运行信息。 |

选择游戏目录后，Wonder 在指定位置读取实例发现和启动所需的版本元数据、库及已有启动设置。它不会为此扫描整个磁盘，也不会将官方 profile 的账号字段或其他启动器的令牌导入为凭据。目录设置可实际移动同盘目录或改名。回收实例或目录前，请核对显示范围并输入 `sure`。[实例与目录操作](Guides/22-instance-selection-and-directory-actions.md)

## 登录与凭据

### 微软账户

点击登录后，Wonder 打开微软官方设备码页面。设备码使用启动器内置的公开 Wonder Client ID，请求 Xbox 登录和离线刷新权限。密码与多因素验证由微软网页接收。设备码仅显示在当前窗口，点击“复制设备码”后才进入系统剪贴板，布局和日志不会记录它。取消或关闭账户窗口会结束当前等待。

Wonder 向 Microsoft、Xbox 和 Minecraft Services 交换当前用户的会话，查询游戏所有权和角色。微软令牌只用于对应官方服务。启动在线实例前会刷新所选身份，刷新失败时停止。离线账户无需网络认证，创建离线身份不会验证游戏所有权。

### 第三方 Yggdrasil 账户

1. **发现服务器**。Wonder 向你输入或拖入的 HTTPS 地址发送公开元数据请求，按 HTTPS 重定向或服务器声明找到实际 API 地址。界面显示最终地址，供你确认和保存。这一步没有密码或令牌。
2. **登录**。请使用该第三方服务自己的账号与密码。Wonder 在发送请求前清空密码框，凭据只发送至选定服务的实际 HTTPS API 根地址，带凭据的请求禁止自动跟随 HTTP 重定向。账户库加密保存第三方令牌，不保存密码。
3. **刷新资料**。手动刷新时，该服务的 `validate` 接口接收自己的 access token 和 client token。仍有效时继续使用原令牌，只有服务器明确判定令牌无效才请求刷新。网络或服务错误不会触发令牌轮换。启动前仍会刷新所选会话。

首次使用第三方账户启动游戏时，Wonder 从 `authlib-injector.yushi.moe` 下载固定的 authlib-injector 1.2.8。下载有大小限制，通过预置 SHA-256 校验后原子写入本地缓存，每次使用前继续核验。请求没有认证服务器密码或账户令牌，下载服务可见来源 IP 等请求信息。该 JAR 在第三方游戏进程中执行，微软正版启动使用自己的启动命令。[组件来源与独立许可](THIRD-PARTY-NOTICES.md)

### 本机如何保护账户库

| 平台 | 加密与系统密钥 |
| --- | --- |
| Windows | 整个账户文件由 DPAPI CurrentUser 加密，解密依赖原系统用户。 |
| Linux | AES-GCM 的随机 256 位密钥由 `secret-tool` 交给桌面 Secret Service。条目标记为 `Wonder Launcher account vault`，属性包含应用名、用途和随机库 ID，没有游戏账户或用户名。 |
| macOS | 使用相同的 AES-GCM 库格式，通过原生 Security.framework API 将随机密钥存入当前用户钥匙串的通用密码项。服务名为 `org.wonderlauncher.account-vault`，账户字段为随机库 ID。系统可能要求解锁或授权。 |

AES-GCM 账户文件保存密文、非秘密标识、随机数和验证标签。密钥留在系统密钥服务，不写入程序目录、命令行参数或日志。各平台均原子替换密文，读取或解密失败时保留原文件，阻止覆盖。Linux 或 macOS 密钥服务不可用、拒绝授权或缺失原密钥时，账户操作会停止。复制数据目录只会复制账户文件，跨系统或更换用户需重新登录。

游戏进程需要 Minecraft access token，此令牌会通过启动参数传给游戏。Microsoft refresh token 留在启动器中。运行中会话可能被同用户权限程序、管理员、内存转储、游戏或模组读取。Wonder 展示的输出会过滤当前游戏令牌的原值及 URL 编码值，外部日志、其他秘密及自定义编码仍需使用者检查。

## 角色皮肤与披风

- **正版外观预览**。查看角色外观时，Wonder 从 `textures.minecraft.net` 读取官方皮肤或披风。请求没有账户令牌，服务仍能看到来源 IP 等信息。
- **修改正版外观**。选择本地 PNG 只会打开预览。点击上传后，应用才把图片与皮肤模型发往固定的 Minecraft Services 外观接口。恢复默认皮肤、应用或隐藏自有披风也由相应按钮触发。修改使用经刷新验证的本人游戏会话。如果请求超时，请刷新资料核对，服务器可能已接受修改。
- **第三方外观**。登录或刷新后，Wonder 使用所选 UUID 向认证服务器的公开 session profile 接口查询皮肤和披风属性。启动器自动请求该服务为当前角色返回的 HTTPS 图片地址，地址可以指向局域网或本机。资料查询和图片请求均不附账号密码或令牌，相关服务可见来源 IP。图片请求直接连接，禁用重定向、系统 HTTP 代理、Cookie 和自动凭据，并执行系统 TLS 证书校验。
- **外观资料存储**。纹理 URL、模型和当前披风资料保存在加密账户库。解码图像只在账户详情和账户组件头像的内存中显示，控件关闭时释放。工作区布局不保存这些资料。预览不会上传图片或向游戏注入皮肤。
- **离线皮肤**。默认皮肤选项及对应 UUID 保存在加密账户库。应用前会提示更换 UUID 的影响。预览优先读取已登记实例的客户端 JAR，若缺少纹理，则从 Mojang 固定的 Java 客户端地址请求所需文件片段。请求仅包含公开文件地址与字节范围，通过校验后在内存缓存。
- **打开第三方选肤网站**。按钮把保存的 HTTPS 网站地址交给默认浏览器，登录与上传由该网站处理。

## 下载与插件

**游戏和资源**。打开下载列表、搜索或创建安装任务时，Wonder 访问 Mojang/Microsoft、BMCLAPI、Fabric、Quilt、Forge、NeoForge、OptiFine、Modrinth、CurseForge 及元数据指定的 HTTPS 文件地址。项目图标来自相应平台 CDN，缓存在内存。服务可收到来源 IP、搜索词与请求的版本。下载请求不附 Wonder 账户令牌。镜像、默认平台和并发设置保存在本机。

**分享整合包**。导出 `.mrpack` 时，默认通过所选模组和资源包文件的 SHA-512 摘要向 Modrinth 查询公开下载引用。确认有权分发后，可选择直接打包资源文件。勾选存档、截图、服务器列表、游戏内命令历史或地图路标，会将对应内容写入你保存的整合包，收到该文件的人可以读取。

CurseForge 入口暂时隐藏。继续旧任务时，API 密钥只随 API 请求发送至 `api.curseforge.com`。通过环境变量提供的密钥由用户管理，下载、图标请求与任务记录中均不包含它。

**轻量版运行库**。打开轻量版时，若当前用户和系统中都找不到兼容的 .NET 10 x64，入口会自动连接 `builds.dotnet.microsoft.com` 下载微软 .NET Runtime 10.0.15，核对官方 SHA-512 后安装到当前用户目录。微软或 CDN 可以收到来源 IP 与文件请求。下载请求不携带 Minecraft 账户令牌或 `WonderData/` 内容。已有兼容运行库时直接复用。[安装、重试及移除](Guides/37-lightweight-distribution.md)

**启动器更新**。手动检查更新，或开启标准轻量版的自动更新后启动时，Wonder 会请求官方 GitHub Releases。GitHub 和其文件 CDN 可见来源 IP 和请求的文件。请求包含 Wonder 版本，用于识别客户端，不附账户凭据或本地数据。[更新操作](Guides/14-settings-component.md#更新启动器)

**插件仓库**。刷新时，Wonder 请求所选 HTTPS 索引，默认索引托管于 GitHub。安装时连接索引指定的 HTTPS 文件地址。这些服务可见来源 IP 与文件路径，请求不携带 Wonder 账户凭据。

**新版内容包。** 课程读取本地章节、讲义和媒体。书签仅保存在 `extensions/bookmarks/`。停用和移除保留书签、桌面位置及本地包缓存。内嵌播放器使用宿主自带的本地播放页面，Windows WebView2 的运行数据在当前系统用户的本机应用数据目录中。Wonder 不执行内容包附带的独立 HTML 播放器。

**独立工具**在单独的进程里以当前用户权限执行，可以自行读写文件、联网和启动其他程序。只启用信任的工具。Wonder 通过本机匿名管道发送核对过的包、应用标识、语言、工具自己的状态，以及点击按钮时的输入值。声明游戏通道的工具还能收到所选实例的标识、名称、游戏版本和运行摘要。启用联动并连接后，工具可收到该通道的状态、当前运行标识和世界代次。普通工具接口不传递账户令牌、游戏连接凭据或完整启动参数。进程分开主要用于停用和故障恢复，不能限制恶意代码的系统权限。

**扩展目录与业务工具**按用户操作读取数据。本机目录使用所选索引和相邻 ZIP。打开 HTTPS 索引会连接提供目录的网站。核对具体版本还会请求对应安装包，可能经过其他 HTTPS 站点。站点能看到 IP、请求路径和客户端标识。目录与安装包的读取不发送游戏账号或启动参数。请勿在地址中填写私密信息。目录上的验证标记由其提供者声明。

在选择游戏目录时，已启用的导入器会收到该目录里与声明相符的文件名和 UTF-8 文本，每个文件最多 32 KiB。确认后实例索引保存清单位置、识别器身份与游玩目录。「扩展诊断」只在点击检查时通过接口传递版本、加载器、内存、是否指定 Java、缺失配置数量、模组统计与 Fabric API 检查结果。扩展来源会收到本次搜索关键词、游戏版本和查询的项目，任务记录保存来源、包摘要、文件名和安装目标。作者的独立代码仍可使用当前用户的系统权限。

工具的小型状态和文本草稿保存在本机工作区，可为当前程序与上一版分别保存。即使未点击发送，编辑过的草稿也会保存。停用、移除或恢复旧版程序时保留应用数据。已导入的包可能仍留在本地缓存。分享工作区原始文件前请检查是否含私人文字。

**内核和游戏联动。** 内核扩展在启动器进程内执行，拥有与启动器相同的访问能力，包括更换内部实现及接触敏感信息。确认前请检查来源、整包哈希和声明。启用时只记录本机选择，启动前核对版本与内容。安全启动会跳过外部扩展，不能撤销已执行代码对文件的改动。

游戏联动按工具和实例单独勾选，重启 Wonder 后需重新选择。本次 Java 进程会加载已选工具的配套模组，通过本机回环连接和本次运行的凭据交换世界代次、通道状态、动作及结果。东闸只交换机关状态和操作，不发送存档名和方块坐标。「纸飞机」只在点击「送进游戏」后将那一行文字交给本机单人世界，显示在快捷栏上方。它不替你发聊天消息。其他作者的工具或游戏模组可能自行联网或保存数据。已加载的模组会随本次游戏退出而卸载。

**原有代码插件权限**。首次启用前，Wonder 在本地读取插件及附带程序集的元数据，列出检测到的敏感 API 引用和无法完整分析的部分。扫描既不执行插件，也不上传文件。你同意后，插件在启动器进程内以当前系统用户权限运行。文件变更需要再次确认。扫描结果、作者说明和人工验证供你判断，实际运行权限仍为当前用户权限。插件配置写入本地 JSON，各插件可自行联网并保存数据。

**启动器交互观察**。启用的插件可读取主窗口、组件库、所属窗口和弹出层的内存快照。可见信息包括光标坐标与停留时长、最近五次点击、最近 64 条近期交互、所选实例 ID 与名称、UTC 和单调时钟。交互摘要可包括滚动、拖放、窗口菜单、组件动作及发生过文字输入的标记。快照排除其他程序活动、键盘正文、密码、令牌及组件动作参数正文。指针离开可观测区域或窗口失活后，宿主停止提供位置。

**插件保存的数据**。各插件可在自己的 `WonderData/plugin-data/<id>/` 中保存配置、进度或其他记录。具体内容由插件作者决定。停用或卸载插件后，独立数据目录仍会保留。

## 反馈与遥测

累积约 30 分钟的启动器前台使用时间后，Wonder 会打开一次「反馈与遥测」。遥测默认关闭，可以在「设置 → 启动器设置」随时开启或关闭。启用后，Wonder 向 Sentry 发送启动器版本、系统类型、事件时间，以及打开启动器、创建游戏进程和游戏失败的事件。事件使用各自的随机标识，传输项省略账号、实例标识、文件路径、日志和凭据。Sentry 在接收 HTTPS 请求时仍可看到来源 IP。[Sentry 隐私说明](https://sentry.io/privacy/)

点击「发送反馈」才会提交你在反馈框中填写的文字、启动器版本和提交时间。反馈可以在遥测关闭时单独发送，请勿填写密码、令牌或其他敏感信息。维护者在 Sentry 处理反馈，并可接收新反馈的邮件通知。

## 诊断与分享

启动游戏时，Wonder 会过滤启动记录中的当前游戏访问令牌，记录暂存在系统临时目录，本次启动流程结束后移除。启动失败或游戏崩溃后，只有确认保存才会在本机生成诊断 ZIP。打包时会过滤诊断文本中的当前游戏令牌。

游戏进程、模组和游戏服务器各自处理网络请求、账号及日志。诊断包仍可能包含它们记录的用户名、私人路径和服务器地址。向 Issues 或邮箱主动分享诊断前，请检查文件并移除令牌、存档和其他个人信息。项目没有日志自动上传功能。

## 数据移除

| 想移除什么 | 如何操作与影响 |
| --- | --- |
| 单份诊断包 | 在 `WonderData/CrashReports/` 中删除对应 ZIP。 |
| 本机账户和保存的凭据 | 在账户窗口删除。已启动的游戏会继续运行。对第三方账户，Wonder 同时尝试调用 `invalidate`，网络失败时会提示服务器注销尚未确认。 |
| 微软云端应用授权 | 在微软账户中另行撤销。删除本机账户只移除本地记录。[Microsoft 账户的应用权限](https://account.live.com/consent/Manage) |
| 整个本地工作区 | 关闭 Wonder，先备份要保留的便笺、布局和其他数据，再删除应用旁的 `WonderData/`。外部游戏目录与在线服务账户需分别管理。本地删除不能安全擦除磁盘或其他备份。 |
| Linux/macOS 账户库的系统密钥 | 移除账户或数据目录后，系统密钥条目仍存在。确认弃用该库及其所有备份，再在 Linux 密码管理器中查找 `Wonder Launcher account vault`，或在 macOS“钥匙串访问”查找 `org.wonderlauncher.account-vault`。按随机库 ID 核对条目，删除后原库及备份将无法解密。 |

## English summary

Reading a remote catalog contacts its HTTPS host. Checking a release fetches its archive. Importers can receive a declared text file in the selected directory. On-demand diagnostics receive a configuration summary, and resource sources receive searches, project IDs and game version filters. The workspace can retain separate drafts and state for two tool versions.

Tools use a separate process with your system permissions. They can access files, the network and other programs. Only install trusted tools. The desktop saves app state and drafts locally. The SDK provides the current app snapshot, a summary of the selected instance for tools with a declared game channel, and that channel’s state after you opt in. A linked game loads the selected companion mods for that run. Paper Plane sends the submitted line to the local single-player HUD. Disabling a tool preserves its local data. Kernel extensions can change the launcher itself and run with full access to its process.

Wonder 0.11 dev stores settings, workspace data and encrypted accounts in `WonderData/` beside the executable or the macOS app bundle. Windows uses CurrentUser DPAPI. Linux and macOS use AES-GCM with keys held by Secret Service and Keychain, respectively. An unavailable key store blocks account access. Copying the directory leaves system keys behind. Removing it also leaves the system key entry in place.

Sentry receives optional telemetry after you enable it in Launcher Settings. Events contain the launcher version, OS family, timestamp and whether Wonder opened, started a Minecraft process or saw a game failure. The feedback form sends the text you choose to submit along with the launcher version and timestamp. The service also receives ordinary request metadata such as the source IP. The feedback prompt appears once after about 30 minutes of foreground use, measured locally.

Microsoft device-code login uses the built-in public client ID. Enter your password and multifactor credentials on Microsoft's website. Yggdrasil discovery sends no credentials and asks you to confirm the HTTPS endpoint. Only that service receives its password, which Wonder does not store. Manual profile refresh validates the service's access token and client token, rotating only after an explicit invalid-token response. Online launch refreshes the selected session and stops on failure. Offline accounts do not verify game ownership. Wonder does not import other launchers' tokens.

Official texture requests carry no account token. Skin uploads, resets and cape changes require explicit actions and use fixed Minecraft Services endpoints. Third-party appearance lookup sends the UUID to the service's public session-profile endpoint, then requests textures over HTTPS without tokens or redirects. Texture metadata stays in the encrypted vault and decoded images stay in view memory. Third-party launches download and verify a pinned authlib-injector from its official host. These hosts may receive ordinary request metadata such as the source IP.

Enabled plugins run with the current user's permissions. They can read in-memory snapshots of launcher surfaces including pointer position and idle time, the last five clicks, up to 64 recent interactions, the selected instance and clock values. Snapshots exclude activity in other applications, typed content, passwords, tokens and component action argument text. Each plugin decides what data it stores in its own data directory. Disabling or uninstalling the plugin preserves that directory.

After a launch failure or crash, Wonder asks before saving a local diagnostic ZIP. Game processes receive the game access token. Programs running as the same user, mods and external logs can access information outside the encrypted vault. Review usernames, paths, server addresses and other sensitive data before sharing a ZIP. Deleting an account removes its saved credentials. Microsoft cloud consent must be revoked separately.
