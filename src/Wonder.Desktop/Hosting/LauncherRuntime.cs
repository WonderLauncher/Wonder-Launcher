// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Threading;
using Wonder.Application;
using Wonder.Core;
using Wonder.Infrastructure;
using Wonder.Extensibility.Packages;
using Wonder.Extensibility.Games;
using Wonder.Workspace;
using static Wonder.Core.LauncherText;

namespace Wonder.Desktop.Hosting;

/// <summary>One owner for the launcher services. No window is required to construct them.</summary>
public sealed class LauncherRuntime : IDisposable
{
    private readonly List<IDisposable> _resources = [];
    private string? _curseForgeSessionKey;
    private Window? _primary, _desktop;
    private bool _started, _stopping, _disposed;

    public string DataDirectory { get; }
    public AccountService Accounts { get; }
    public InstanceService Instances { get; }
    public DownloadService Downloads { get; }
    public GameSessions Games { get; } = new(error => LauncherDiagnostics.Warn("GameObserver", error));
    internal bool IsDisposed => _disposed;
    internal bool SafeMode { get; }
    internal ExtensionStore Extensions { get; }
    internal WorkerTools Tools { get; }
    public ToolHandle? OpenTool(string definitionId) => Tools.Open(definitionId);
    public event Action ToolsChanged
    {
        add => Tools.Changed += value;
        remove => Tools.Changed -= value;
    }
    internal Func<MainWindow>? OpenDesktop { get; set; }
    internal string? RecoveryReason { get; set; }
    private ExtensionManagerWindow? _manager;
    private MainWindow? Desktop => _desktop as MainWindow ?? _primary as MainWindow;

    internal void RefreshCourses() => Desktop?.RefreshCourses();
    private MainWindow RequireDesktop() => Desktop ?? OpenDesktop?.Invoke() ??
        throw new InvalidOperationException(Tr("原生桌面尚未就绪。"));
    internal void OpenCourse(string id) => RequireDesktop().OpenCourse(id);
    internal void OpenResourceSource(string id)
    {
        var source = Downloads.Sources?.Available.FirstOrDefault(s => s.Id == id)
            ?? throw new InvalidOperationException(Tr("扩展资源来源未启用。"));
        RequireDesktop().OpenDownloadCenter(source);
    }

    internal void OpenToolInstances(bool diagnose) => RequireDesktop().OpenToolInstances(diagnose);

    internal void OpenToolWindow(string definitionId) => RequireDesktop().OpenToolWindow(definitionId);

    internal void ManageExtensions(Window owner)
    {
        if (_manager is not null)
        {
            if (_manager.WindowState == WindowState.Minimized) _manager.WindowState = WindowState.Normal;
            _manager.Activate();
            return;
        }
        _manager = new ExtensionManagerWindow(Extensions, RecoveryReason, this)
            { FontFamily = owner.FontFamily };
        _manager.Closed += (_, _) => _manager = null;
        _manager.Show(owner);
    }

    internal LauncherRuntime(string dataDirectory, KernelBuilder? kernel = null, bool safeMode = false,
        FabricModule[]? modules = null, WorkerPackage[]? companions = null)
    {
        DataDirectory = dataDirectory;
        SafeMode = safeMode;
        kernel ??= new KernelBuilder();
        try
        {
            Accounts = new AccountService(AccountStoreFactory.Create(dataDirectory),
                new MicrosoftAuthenticator(), new YggdrasilAuthenticator(),
                new AuthenticationServerDirectory(),
                new AuthenticationAdapterProvider(Path.Combine(dataDirectory, "cache", "authentication")),
                loadImmediately: false);
            var files = new GameFileOperationCoordinator();
            var engine = kernel.DownloadEngine.Resolve(() => new DownloadEngine(), Own);
            var catalog = new MinecraftDownloadCatalog(engine, GetCurseForgeApiKey);
            Own(Games);
            Extensions = new ExtensionStore(dataDirectory, LauncherHost.BuildId);
            Tools = new WorkerTools(this, companions ?? []);
            Own(Tools);
            Downloads = kernel.Downloads.Resolve(() => new DownloadService(catalog,
                Path.Combine(dataDirectory, "downloads.json"), ImportDownloadedInstanceAsync, files, new ToolResourceSources(Tools)), Own);
            var local = new LocalGameLauncher(launcherVersion: LauncherBuildInfo.Version, linkGame: Games.Prepare,
                fabricMods: instance => !safeMode && Games.EnabledFor(instance.Id)
                    ? FabricModule.Prepare(Extensions, [.. modules ?? [], .. Tools.LinkedModules(instance.Id)], instance) : []);
            var launcher = kernel.GameLauncher.Resolve(() => local, Own);
            var discovery = kernel.InstanceDiscovery.Resolve(() => new InstanceDiscovery(), Own);
            Instances = new InstanceService(new InstanceStore(Path.Combine(dataDirectory, "instances.json")),
                discovery, launcher, Path.Combine(dataDirectory, "cache"),
                new InstanceFileOperations(), Accounts, offerCrashReport: OfferCrashAsync, loadImmediately: false,
                fileCoordinator: files, repair: catalog, repairOptions: () => Downloads.Options,
                integrityVerifier: launcher as IGameIntegrityVerifier ?? local, confirmLaunchRepair: ConfirmRepairAsync);
        }
        catch
        {
            DisposeResources();
            throw;
        }
    }

    private void Own(IDisposable resource)
    {
        if (!_resources.Contains(resource, ReferenceEqualityComparer.Instance)) _resources.Add(resource);
    }

    internal void Attach(Window window, bool secondary)
    {
        if (secondary) _desktop = window;
        else _primary = window;
        window.Opened += Open;
        window.Closed += Detach;
        void Open(object? sender, EventArgs args)
        {
            window.Opened -= Open;
            if (_started || _disposed) return;
            _started = true;
            UiOperation.Start(Accounts.ReloadAsync);
            UiOperation.Start(LoadInstancesAsync);
        }
        void Detach(object? sender, EventArgs args)
        {
            window.Opened -= Open;
            window.Closed -= Detach;
            if (ReferenceEquals(window, _primary)) _primary = null;
            if (ReferenceEquals(window, _desktop)) _desktop = null;
        }
    }

    private async Task LoadInstancesAsync()
    {
        await Instances.ReloadAsync();
        if (!_disposed && !_stopping) await Instances.ReadRegisteredDirectoriesAsync();
    }

    // Resolve on the UI thread when the prompt is actually shown, including after switching shells.
    private Window? DialogOwner => _desktop is { IsVisible: true, IsActive: true } ? _desktop :
        _primary is { IsVisible: true } ? _primary : _desktop;

    private Task OfferCrashAsync(LaunchCrashReport report)
    {
        Task Show() => DialogOwner is { } owner ? LaunchCrashWindow.OfferAsync(owner, report) : Task.CompletedTask;
        return Dispatcher.UIThread.CheckAccess() ? Show() : Dispatcher.UIThread.InvokeAsync(Show);
    }

    private Task<bool> ConfirmRepairAsync(GameInstance instance, string reason, CancellationToken ct)
    {
        Task<bool> Show() => DialogOwner is { } owner
            ? LaunchRepairConfirmationWindow.ConfirmAsync(owner, instance, reason, ct) : Task.FromResult(false);
        return Dispatcher.UIThread.CheckAccess() ? Show() : Dispatcher.UIThread.InvokeAsync(Show);
    }

    internal void ApplyDownloadSettings(LauncherSettings settings) => Downloads.SetOptions(new DownloadOptions
    {
        Source = settings.DownloadSource, ConcurrentFiles = settings.ConcurrentDownloads,
        ConnectionsPerFile = settings.DownloadConnections, RetryCount = settings.DownloadRetries
    });

    internal Task PrepareShutdownAsync()
    {
        _stopping = true;
        Instances.CancelPreparation();
        var accounts = Accounts.WaitForIdleAsync();
        var instances = DrainAsync(Downloads.PrepareForShutdownAsync());
        if (!accounts.IsCompletedSuccessfully) Accounts.Cancel();
        return Task.WhenAll(accounts, instances);
    }

    private async Task DrainAsync(Task downloads)
    {
        // Download completion may start a late import. Take the instance barrier afterwards.
        await downloads.ConfigureAwait(false);
        await Instances.WaitForPersistenceAsync().ConfigureAwait(false);
    }

    internal void CancelShutdown()
    {
        _stopping = false;
        Downloads.CancelShutdown();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Accounts.Cancel();
        DisposeResources();
        _primary = _desktop = null;
        OpenDesktop = null;
        _curseForgeSessionKey = null;
    }

    private void DisposeResources()
    {
        foreach (var resource in _resources.AsEnumerable().Reverse())
        {
            try { resource.Dispose(); }
            catch (Exception error) { LauncherDiagnostics.Warn("DisposeLauncherService", error); }
        }
        _resources.Clear();
    }

    internal string? GetCurseForgeApiKey() => Volatile.Read(ref _curseForgeSessionKey) ?? Environment.GetEnvironmentVariable("WONDER_CURSEFORGE_API_KEY");

    internal bool SetCurseForgeSessionKey(string? value)
    {
        var key = value?.Trim();
        if (key is not null && (key.Length is 0 or > 1024 || key.Any(ch => ch is < '!' or > '~')))
            throw new ArgumentException(Tr("请输入有效的 CurseForge API 密钥。"));
        Volatile.Write(ref _curseForgeSessionKey, key);
        return !string.IsNullOrWhiteSpace(GetCurseForgeApiKey());
    }

    internal async Task ImportDownloadedInstanceAsync(string path)
    {
        if (Instances.IsReadBlocked) throw new InvalidOperationException(Tr("实例索引读取失败，原文件已保留"));
        await Instances.ImportInstalledAsync(path);
        if (Instances.Error is { } error) throw new InvalidOperationException(error);
        var version = Path.GetFileName(path);
        var root = Path.GetDirectoryName(Path.GetDirectoryName(path))!;
        var installed = Instances.Catalog.Instances.FirstOrDefault(x => x.VersionId == version && WonderPath.Comparer.Equals(x.RootDirectory, root));
        if (installed is null) throw new InvalidOperationException(Tr("实例管理正忙，安装文件已保留"));
        var markerPath = Path.Combine(Path.GetDirectoryName(root)!, ".wonder-complete.json");
        // Native instance configuration is authoritative, including edits made after installation.
        // The completion marker only supplies settings for older downloads without that configuration.
        if (installed.Source != InstanceSource.Wonder && File.Exists(markerPath))
        {
            using var marker = JsonDocument.Parse(await File.ReadAllTextAsync(markerPath));
            var data = marker.RootElement;
            var name = data.TryGetProperty("instanceName", out var title) ? title.GetString() : null;
            var java = data.TryGetProperty("javaPath", out var javaPath) ? javaPath.GetString() : null;
            var updateError = await Instances.UpdateInstanceAsync(installed.Id, name ?? installed.Name,
                installed.Overrides with { JavaPath = java ?? installed.Overrides.JavaPath });
            if (updateError is not null) throw new InvalidOperationException(updateError);
        }
        if (installed.CollectionDirectory is { } collection) await Instances.ReadGameDirectoryAsync(collection);
    }
}
