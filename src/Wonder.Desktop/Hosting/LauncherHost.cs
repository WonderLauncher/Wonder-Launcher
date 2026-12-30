// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.Globalization;
using System.Reflection;
using System.Runtime.Loader;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Styling;
using Avalonia.Threading;
using Wonder.Core;
using Wonder.Extensibility.Packages;
using Wonder.Workspace;
using static Wonder.Core.LauncherText;

namespace Wonder.Desktop.Hosting;

/// <summary>Builds the selected shell exactly once, after the portable directory lock has been acquired.</summary>
internal sealed class LauncherHost(string directory, LauncherStartupPreferences preferences, bool normalProfile = true)
{
    // The kernel contract includes private implementation details. A marketing version is insufficient.
    internal static string BuildId => typeof(LauncherHost).Assembly.ManifestModule.ModuleVersionId.ToString("N");
    internal ExtensionStore Store { get; } = new(directory, BuildId);
    internal LauncherRuntime Runtime { get; private set; } = null!;
    internal string? RecoveryReason { get; private set; }
    private readonly KernelBuilder _kernel = new();
    private string? WorkspacePath => normalProfile ? null : Path.Combine(directory, "workspace.json");

    internal Window CreateWindow(bool safeMode)
    {
        var profile = KernelProfile.Empty;
        KernelPackage[] packages = [];
        try
        {
            if (safeMode) RecoveryReason = Tr("本次已跳过外部插件。");
            else if (Store.Pending is { } pending)
                RecoveryReason = TrFormat($"上次接管未完成，本次已跳过外部插件。上次阶段：{pending}");
            else
            {
                profile = Store.Active;
                packages = Store.Resolve(profile);
                foreach (var package in packages) Validate(package);
            }
        }
        catch (Exception error) when (ExtensionStore.IsPackageError(error))
        {
            LauncherDiagnostics.Warn("KernelPreflight", error);
            RecoveryReason = Tr("扩展预检失败，本次已跳过外部插件。") + error.Message;
            packages = [];
        }

        // Failure after entering trusted code must leave the boot marker for a clean next process.
        foreach (var package in packages)
        {
            var manifest = package.Manifest;
            Store.Begin("Configure " + manifest.Id);
            var module = manifest.Kernel;
            var entry = new KernelLoadContext(package).Create(package);
            _kernel.Configure(entry, module.Replaces, module.Decorates, module.Modifies);
        }

        if (packages.Length != 0) Store.Begin("LauncherRuntime");
        Runtime = new LauncherRuntime(directory, _kernel, RecoveryReason is not null,
            packages.SelectMany(p => p.Modules).ToArray(),
            packages.Select(p => p.Companion).OfType<WorkerPackage>().ToArray());
        try
        {
            Runtime.RecoveryReason = RecoveryReason;
            if (packages.Length != 0) Store.Begin("Shell");
            Window window;
            if (_kernel.Shell is { } create)
            {
                ApplyShellPreferences();
                var context = new ShellContext(Runtime, () => CreateDesktop(secondary: true), Runtime.ManageExtensions);
                window = context.Attach(create(context));
            }
            else window = CreateDesktop(secondary: false);

            if (packages.Length != 0 || RecoveryReason is not null)
            {
                window.Opened += Ready;
                void Ready(object? sender, EventArgs args)
                {
                    window.Opened -= Ready;
                    Dispatcher.UIThread.Post(() =>
                    {
                        if (Runtime.IsDisposed || !window.IsVisible) return;
                        if (RecoveryReason is not null) Runtime.ManageExtensions(window);
                        else
                        {
                            try { Store.Confirm(profile); }
                            catch (Exception error) when (ExtensionStore.IsPackageError(error))
                            {
                                LauncherDiagnostics.Warn("ConfirmKernelStartup", error);
                                Runtime.RecoveryReason = Tr("无法记录启动成功，下次会进入恢复模式。") + error.Message;
                                Runtime.ManageExtensions(window);
                            }
                        }
                    }, DispatcherPriority.Background);
                }
            }
            return window;
        }
        catch
        {
            Runtime.Dispose();
            throw;
        }
    }

    private MainWindow CreateDesktop(bool secondary)
    {
        var window = new MainWindow(WorkspacePath, null, null, preferences, Runtime, secondary);
        _kernel.InitializeDesktop(window);
        if (!secondary && RecoveryReason is null) window.PrepareDailyStartupLogo();
        return window;
    }

    private void ApplyShellPreferences()
    {
        LauncherSettings settings;
        try
        {
            settings = new LauncherSettingsStore(Path.Combine(directory, "settings.json")).Load(() =>
                DefaultHomePreset.CreateSettings() with { Theme = preferences.ReadSystemTheme() ?? LauncherTheme.Dark });
        }
        catch (Exception error) when (ExtensionStore.IsPackageError(error))
        {
            LauncherDiagnostics.Warn("KernelSettings", error);
            settings = new LauncherSettings();
        }
        LauncherText.Language = settings.Language ?? preferences.SystemLanguage;
        CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.CurrentUICulture = LauncherText.Culture;
        Runtime.ApplyDownloadSettings(settings);
        WonderMotion.Configure(settings.MotionMode, settings.MotionSpeedPercent);
        if (Avalonia.Application.Current is { } application)
            application.RequestedThemeVariant = settings.Theme switch
            {
                LauncherTheme.Light => ThemeVariant.Light,
                LauncherTheme.Dark => ThemeVariant.Dark,
                _ => ThemeVariant.Default
            };
        Palette.Apply(Avalonia.Application.Current?.ActualThemeVariant == ThemeVariant.Light, settings.Accent, settings.InterfaceStyle);
    }

    internal static void Validate(KernelPackage package)
    {
        var module = package.Manifest.Kernel;
        var unsupported = module.Replaces.Except([KernelBuilder.ShellRole]).Concat(module.Decorates)
            .Except(KernelBuilder.ServiceRoles).FirstOrDefault();
        if (unsupported is not null)
            throw new InvalidDataException(TrFormat($"此构建没有内核接管点 {unsupported}。"));
        if (!string.Equals(module.HostBuild, BuildId, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException(Tr("内核包需要另一个 Wonder 构建。"));
    }

    // Only the approved in-memory images are private to this context. Shared assemblies resolve in the host.
    private sealed class KernelLoadContext(KernelPackage package) : AssemblyLoadContext(package.Manifest.Id, isCollectible: false)
    {
        private readonly IReadOnlyDictionary<string, byte[]> _images = package.Assemblies;

        internal IKernelExtension Create(KernelPackage source)
        {
            var dll = LoadFromAssemblyName(new AssemblyName(source.EntryName));
            var type = dll.GetType(source.Manifest.Kernel.Type, throwOnError: true)!;
            if (!type.IsVisible || type.IsAbstract || !typeof(IKernelExtension).IsAssignableFrom(type))
                throw new InvalidDataException(Tr("内核入口必须是实现 IKernelExtension 的公共类。"));
            return (IKernelExtension)Activator.CreateInstance(type)!;
        }

        protected override Assembly? Load(AssemblyName name)
        {
            if (name.Name is not { } id || !_images.TryGetValue(id, out var bytes)) return null;
            using var stream = new MemoryStream(bytes, writable: false);
            return LoadFromStream(stream);
        }
    }
}
