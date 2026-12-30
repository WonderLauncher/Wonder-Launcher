# Wonder Launcher

[简体中文](README.md) · **English**

Wonder is an independent desktop launcher for Minecraft Java Edition. Put your favorite instances, launch buttons, logs, and notes on the same workspace. Open the Component Library on its own when you need a tool for a moment.

**Wonder 0.11 dev** brings extensions to the Component Library, Instance Manager and Download Center. Keep separate play profiles for the same game version, launch the instance you just checked or send a note to your Minecraft single-player HUD.

[Download 0.11 dev](https://github.com/WonderLauncher/Wonder-Launcher/releases/tag/v0.11.0) · [First launch guide](Wonder.md) · [Extensions](Guides/35-plugins.md) · [Source guide](Guides/38-source-and-editions.md) · [Help](Guides/README.md) (guides in Chinese)

The `dev` branch includes the extension host and public tool contracts. The [main branch](https://github.com/WonderLauncher/Wonder-Launcher/tree/main) ships built-in components on its own update channel.

## Download Wonder

The interface displays **0.11**. Release filenames and update checks use the full version number `0.11.0`.

| Platform | Portable, with .NET included | Standard lightweight, with .NET on demand |
| --- | --- | --- |
| Windows x64 | Run `Wonder-0.11.0-win-x64.exe` | Run `Wonder-0.11.0-win-x64-lightweight.exe` |
| Linux x64 | Make `Wonder-0.11.0-linux-x64` executable, then run it | Make `Wonder-0.11.0-linux-x64-lightweight` executable, then run it |
| macOS Intel / Apple Silicon | Build the matching `.app` from source and sign it locally on a Mac | — |

The portable edition includes .NET. The standard lightweight edition uses an installed .NET 10 x64 runtime when available. Otherwise, it downloads the runtime from Microsoft, checks its SHA-512 hash, and installs it for the current user. Linux requires a desktop session and an unlocked system keyring to save accounts. [Native builds](Guides/32-native-cross-platform.md) · [Linux help](Guides/31-linux-trial.md) · [Lightweight edition](Guides/37-lightweight-distribution.md) (Chinese)

On first launch, the default home shows your launch panel and shortcuts for instances, accounts, downloads, settings, and plugins. With the original layout, resizing the window or scaling up components keeps the launch controls clear. In tight spaces the five shortcuts temporarily appear as a row of icons. Use **WONDER → Component Library** to open other tools. Install Minecraft in **Downloads** or add an existing game folder in **Instance Management**. Choose a profile in **Account Management**, then select **Launch game**. [First launch guide (Chinese)](Wonder.md)

Wonder reads the system display language and appearance on first launch. It uses Simplified Chinese and a dark theme when the corresponding setting is unavailable. Change the interface language under **Settings → Launcher settings → Interface language**, then restart Wonder. Change the theme under **Personalization**. [Launcher settings (Chinese)](Guides/14-settings-component.md)

To restore the default home, open the **WONDER** menu and select **Restore default home**. You can choose which appearance settings and backgrounds to apply. The workspace context menu also offers a two-area layout for launching and managing instances, and tools to import or export a `.wonderdesktop` package. [Desktop layout packages (Chinese)](Guides/13-wonder-ui-foundation.md#导入和导出桌面布局包)

To try the eight optional extensions, download [Wonder-0.11.0-extensions.zip](https://github.com/WonderLauncher/Wonder-Launcher/releases/download/v0.11.0/Wonder-0.11.0-extensions.zip). Extract its `Extensions/` folder next to the downloaded launcher. Choose **WONDER → Extensions… → Bundled extensions** and review a package before enabling it. Pocket Quest works without a game installation.

## What you can do

Right-click a shortcut to change its style. You can tile panels, fold an area into a sidebar and place several shortcuts to the same app. Use **New** in the Component Library to keep independent drafts in two copies of Paper Plane. [Component styles and shared state](Guides/16-component-system.md)

- **Arrange your desktop.** Split areas, collapse them into sidebars, and move controls inside panels in edit mode. Anchor shortcuts to the center or keep their positions proportional to the edges. Adjust background opacity for all shortcuts or for an individual shortcut. Both frosted glass and flat styles support light and dark themes and accent colors. [Workspace controls](Guides/13-wonder-ui-foundation.md) · [Personalization](Guides/14-settings-component.md) (Chinese)
- **Manage instances and game files.** Add existing game folders, install Minecraft and mod loaders, and set Java, memory, and the game directory per instance. Instance details include mods, resource packs, shader packs, saves, and screenshots. Wonder checks game files before launch by default. Choose **Repair and continue** to repair supported missing or damaged files and check them again before launch. [Instance management and launch (Chinese)](Guides/18-instance-management-and-launch.md)
- **Find and share content.** Filter mods, modpacks, resource packs, shader packs, and data packs by category, keyword, and Minecraft version. Install a data pack into a selected world or save its release file. Export a `.mrpack` and choose which settings, mods, resources, and personal files to include. The Download Center can preview and roll back supported resource updates. [Downloads and modpacks (Chinese)](Guides/33-download-center.md)
- **Choose a game account.** Wonder supports Microsoft, offline, and third-party Yggdrasil accounts. Drag a supported authentication site's import link into Wonder, review the address, and add it. Third-party accounts can use the service's skins and capes. Microsoft sign-in checks game ownership. The maintainer verified Microsoft sign-in and Minecraft Services AppID access with a real account in Wonder 0.5. Offline profiles provide a local game identity. [Accounts and authentication](Guides/26-account-management.md) · [Privacy](PRIVACY.md) (Chinese)
- **Use plugins.** Browse the online registry or import a ZIP in **Plugins**. Review the static analysis and author notes before enabling a package. Plugins can add tools or interactive guides to the Component Library. If Wonder reports that it could not disable a plugin, restart Wonder before updating or uninstalling that plugin. [Plugin registry](https://github.com/WonderLauncher/Wonder-Plugins) · [Plugin guide (Chinese)](Guides/35-plugins.md)
- In a dev build, choose **WONDER → Extensions…**. Open **Bundled extensions** when the optional catalog is present, browse a local or HTTPS catalog, or import a ZIP directly. Draw a challenge in Pocket Quest, send a note to the game with Paper Plane, or open the East Gate from a desktop card. These tools are available as soon as you enable them. Separate processes still run with your user permissions. Check the source first.
- Travel Book imports multiple profiles for one installed game. Camp Check inspects the instance you are viewing. Star Shelf adds an offline resource pack source to Download Center. Each runs on demand. An interrupted first activation of an update can restore the last working program and its saved app data.
- The optional East Gate control room replaces the main window, wraps the launch service and changes a desktop interaction. Enable a trusted kernel package for your exact build and restart. Use `--safe-mode` for recovery. [Setup and recovery in Chinese](Guides/35-plugins.md#新版扩展)
- **Follow a course.** Import the Chinese tutorial content pack (3.0) in **Extensions…** and choose **Install and enable course**. Open it from the manager or the Component Library. Search by topic, pause after each step, read the notes, or use the mini guide. Your bookmark stays on this computer.

Instance Management can clone instances, create or restore backups, and import local modpacks. Use **Unregister** or **Stop tracking** to remove an entry from Wonder and keep the files. New Minecraft installs start with the launcher interface language when the game version supports it. Existing shared game directories keep the player's language setting. [Instance management (Chinese)](Guides/18-instance-management-and-launch.md) · [Downloads (Chinese)](Guides/33-download-center.md)

## Updates, feedback, and telemetry

Check for a new version under **Settings → Launcher settings → Launcher updates**. The standard lightweight edition can download and verify an update in the background and install it when Wonder exits. In the portable edition, open the download link and replace the executable after closing Wonder. Updates continue to use the same `WonderData/` and game folders. [Launcher updates](Guides/14-settings-component.md#更新启动器) · [Portable data and migration](Guides/15-portable-data-and-motion.md) (Chinese)

Send feedback from **Settings → Launcher settings → Feedback and telemetry**. Telemetry is off by default and can be enabled separately. [Privacy details (Chinese)](PRIVACY.md#反馈与遥测)

## Source packages

| Goal | Release assets |
| --- | --- |
| Build the launcher and extension host | [Launcher source](https://github.com/WonderLauncher/Wonder-Launcher/releases/download/v0.11.0/Wonder-0.11.0-source.tar.gz) |
| Write a tool | [Tool SDK 1.1](https://github.com/WonderLauncher/Wonder-Launcher/releases/download/v0.11.0/Wonder-0.11.0-tool-sdk-1.1.zip) · [SDK source](https://github.com/WonderLauncher/Wonder-Launcher/releases/download/v0.11.0/Wonder-0.11.0-tool-sdk-1.1-source.zip) |
| Modify the examples, kernel, Fabric bridge or tutorial | [Extension sources and course media](https://github.com/WonderLauncher/Wonder-Launcher/releases/download/v0.11.0/Wonder-0.11.0-extensions-source.zip) |

GitHub’s automatic source archives reflect the launcher tag. The SDK and optional extension sources have separate versioned archives. Kernel packages must match the exact build. After upgrading, use the matching catalog to review and activate a new kernel. Start with `--safe-mode` to recover.

## Build from source

From the repository root, use the .NET 10 SDK to build and run the desktop app against the installed runtime.

```powershell
dotnet build Wonder.slnx -c Release
dotnet run --project src/Wonder.Desktop/Wonder.Desktop.csproj
```

Producing a portable build requires PowerShell 7.4 or later. The following command builds the Windows x64 edition and places it in `artifacts/Wonder-win-x64/`.

```powershell
pwsh -File packaging/Wonder.Publish.ps1 -Runtime win-x64
```

The other targets are `linux-x64`, `osx-x64`, and `osx-arm64`. Omit `-Runtime` to build all four. The script writes application files, corresponding source, and a SHA-256 manifest to `artifacts/`. The macOS targets each produce a `Wonder Launcher.app` bundle. [Platform builds and signing (Chinese)](Guides/32-native-cross-platform.md)

To build portable and lightweight editions from the same source snapshot, install Go 1.23 or later as well.

```powershell
& ./packaging/Wonder.Publish.ps1 -Runtime @('win-x64','linux-x64') -IncludeLightweight
```

The 0.11 build produces `Wonder-0.11.0-source.tar.gz` and `Wonder-0.11.0-SHA256SUMS`. With a source archive, you can rebuild the lightweight edition separately using `packaging/Wonder.PublishLightweight.ps1`. [Build and verification guide (Chinese)](Guides/37-lightweight-distribution.md)

## License and contact

Wonder's original code and documentation are licensed under **GPL-3.0-only**, with attribution, modification-marking, and trademark terms permitted by GPLv3 sections 7(b), 7(c), and 7(e). Compliant commercial use is allowed. Distributors must provide the corresponding source and retain the applicable project and third-party notices. This independent project is unaffiliated with Mojang or Microsoft. [License](LICENSE) · [Additional terms](ADDITIONAL_TERMS.md) · [Brand policy](BRANDING.md) · [Third-party notices](THIRD-PARTY-NOTICES.md)

Maintained by TouristH. Use GitHub Issues for general questions or suggestions, and email for account or security matters. [Organization](https://github.com/WonderLauncher) · [Issues](https://github.com/WonderLauncher/Wonder-Launcher/issues) · [Email the maintainer](mailto:radiafidw@gmail.com)
