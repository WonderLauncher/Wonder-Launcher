// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia.Controls;
using Wonder.Application;

namespace Wonder.Desktop.Hosting;

/// <summary>Full-trust, build-specific entry. Called before business services or windows are created.</summary>
public interface IKernelExtension
{
    void Configure(KernelBuilder host);
}

/// <summary>One builder per boot. Only the active entry may register its declared contributions.</summary>
public sealed class KernelBuilder
{
    internal const string ShellRole = "Shell";
    internal static readonly string[] ServiceRoles = [nameof(GameLauncher), nameof(InstanceDiscovery), nameof(DownloadEngine), nameof(Downloads)];
    private readonly HashSet<string> _replaced = new(StringComparer.Ordinal);
    private readonly List<Action<MainWindow>> _desktopActions = [];
    private HashSet<string>? _remaining;
    internal Func<ShellContext, Window>? Shell { get; private set; }
    public ServiceSlot<IGameLauncher> GameLauncher { get; }
    public ServiceSlot<IInstanceDiscovery> InstanceDiscovery { get; }
    public ServiceSlot<IDownloadEngine> DownloadEngine { get; }
    public ServiceSlot<DownloadService> Downloads { get; }

    internal KernelBuilder()
    {
        GameLauncher = new(this, nameof(GameLauncher));
        InstanceDiscovery = new(this, nameof(InstanceDiscovery));
        DownloadEngine = new(this, nameof(DownloadEngine));
        Downloads = new(this, nameof(Downloads));
    }

    public void ReplaceShell(Func<ShellContext, Window> factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        Claim("replace", ShellRole);
        Shell = factory;
    }

    /// <summary>Apply build-bound changes before a native desktop is shown. Never runs in recovery mode.</summary>
    public void OnDesktopCreated(string target, Action<MainWindow> apply)
    {
        ArgumentNullException.ThrowIfNull(apply);
        Claim("modify", target);
        _desktopActions.Add(apply);
    }

    internal void Configure(IKernelExtension entry, IEnumerable<string> replaces,
        IEnumerable<string> decorates, IEnumerable<string> modifies)
    {
        _remaining = replaces.Select(x => "replace/" + x)
            .Concat(decorates.Select(x => "decorate/" + x))
            .Concat(modifies.Select(x => "modify/" + x)).ToHashSet(StringComparer.Ordinal);
        try
        {
            entry.Configure(this);
            if (_remaining.Count != 0)
                throw new InvalidOperationException("Missing kernel contributions: " + string.Join(", ", _remaining));
        }
        finally { _remaining = null; }
    }

    internal void InitializeDesktop(MainWindow window)
    {
        foreach (var apply in _desktopActions) apply(window);
    }

    internal void Claim(string kind, string role)
    {
        if (_remaining?.Remove(kind + "/" + role) != true)
            throw new InvalidOperationException($"Undeclared or late kernel contribution: {kind}/{role}");
        if (kind != "decorate" && !_replaced.Add(kind + "/" + role))
            throw new InvalidOperationException($"Conflicting kernel contribution: {kind}/{role}");
    }
}

public sealed class ServiceSlot<T> where T : class
{
    private readonly KernelBuilder _owner;
    private readonly string _role;
    private Func<T>? _factory;
    private readonly List<Func<T, T>> _decorators = [];

    internal ServiceSlot(KernelBuilder owner, string role) => (_owner, _role) = (owner, role);

    public void Replace(Func<T> create)
    {
        ArgumentNullException.ThrowIfNull(create);
        _owner.Claim("replace", _role);
        _factory = create;
    }

    public void Decorate(Func<T, T> wrap)
    {
        ArgumentNullException.ThrowIfNull(wrap);
        _owner.Claim("decorate", _role);
        _decorators.Add(wrap);
    }

    internal T Resolve(Func<T> fallback, Action<IDisposable> own)
    {
        T Track(T? value)
        {
            if (value is null) throw new InvalidOperationException("Empty kernel implementation: " + _role);
            if (value is IDisposable resource) own(resource);
            return value;
        }
        var current = Track((_factory ?? fallback)());
        for (var i = _decorators.Count - 1; i >= 0; i--) current = Track(_decorators[i](current));
        return current;
    }
}
