# Wonder Launcher

[简体中文](README.md) · **English**

Wonder is an independent desktop launcher for Minecraft Java Edition. Arrange favorite instances, launch buttons, logs, and notes on one desktop. Open individual tools from the Component Library whenever you need them.

The latest public release is **0.9.2 Preview**. The release page includes Windows and Linux x64 downloads, SHA-256 checksums, and the corresponding source. Build and sign locally from source on macOS. [Downloads and release notes][release] · [First launch guide (Chinese)][first-run] · [Help topics (Chinese)][guides] · [Organization and screenshots][organization]

## Download Wonder

| Platform | Portable, with .NET included | Standard lightweight, with .NET on demand |
| --- | --- | --- |
| Windows x64 | [Download EXE][win-portable] | [Download lightweight EXE][win-light] |
| Linux x64 | [Download executable][linux-portable] | [Download lightweight executable][linux-light] |

The portable edition includes .NET. If no compatible .NET 10 x64 runtime is available, the standard lightweight edition downloads one from Microsoft and verifies it. On Linux, make the downloaded program executable before running it. Check for a new version in **Settings → Launcher settings → Launcher updates**. The standard lightweight edition also supports opt-in automatic updates. [Release user guide (Chinese)][first-run]

## What you can do in the release

- Arrange shortcuts, split areas, or collapse them into sidebars. Move controls within panels, give panels their own background images, and choose which layout and appearance settings to export. [Desktop guide (Chinese)][workspace]
- Install Minecraft and mod loaders, or add an existing instance. Wonder checks game files by default before launch and asks whether to repair missing or damaged files. Set Java, memory, and the game directory per instance. [Instances and launch (Chinese)][instances]
- Find mods, modpacks, resource packs, shader packs, and data packs by content type and game version. Choose which files to include when exporting a modpack. [Downloads and modpacks (Chinese)][downloads]
- Switch between Microsoft, offline, and third-party Yggdrasil accounts. Microsoft sign-in checks game ownership. [Accounts and authentication (Chinese)][accounts]

After an update, Wonder keeps using the `WonderData/` next to the application. Game files and saves live in the game directories of your instances. [Portable data and migration (Chinese)][data]

## Build from source

This repository contains the desktop launcher source. To build a specific release, use the corresponding source archive or tag on the release page.

From the source root, build and run with the .NET 10 SDK.

```powershell
dotnet build Wonder.slnx -c Release
dotnet run --project src/Wonder.Desktop/Wonder.Desktop.csproj
```

Use PowerShell 7.4 or later to publish a portable build. For example, `pwsh -File packaging/Wonder.Publish.ps1 -Runtime win-x64` puts the Windows x64 application in `artifacts/Wonder-win-x64/`. Other targets are `linux-x64`, `osx-x64`, and `osx-arm64`. [Platform builds and signing (Chinese)][platform]

## License and contact

Wonder is an independent project unaffiliated with Mojang or Microsoft. Its original code and documentation are licensed under **GPL-3.0-only**, with attribution, modification-marking, and trademark terms permitted by GPLv3 sections 7(b), 7(c), and 7(e). Compliant commercial use is allowed. Distributors must provide the corresponding source and keep the applicable project and third-party notices. [License](LICENSE) · [Additional terms](ADDITIONAL_TERMS.md) · [Brand policy](BRANDING.md) · [Third-party notices](THIRD-PARTY-NOTICES.md)

Maintained by TouristH · [Contributing](CONTRIBUTING.md) · [Issues](https://github.com/WonderLauncher/Wonder-Launcher/issues) · [Email](mailto:radiafidw@gmail.com)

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
