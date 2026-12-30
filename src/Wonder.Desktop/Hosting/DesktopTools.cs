// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia.Controls;
using Wonder.Desktop.Components;
using Wonder.Desktop.Hosting;
using Wonder.Extensibility.Contracts;

namespace Wonder.Desktop;

public sealed partial class MainWindow
{
    private readonly Dictionary<string, Window> _openedTools = new(StringComparer.Ordinal);

    internal void OpenToolWindow(string id)
    {
        if (_openedTools.TryGetValue(id, out var window))
        {
            if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
            window.Activate();
            return;
        }
        var application = _workspace.Document.Library.First(item => item.DefinitionId == id);
        var details = ComponentView.ShowDetails(application, _workspace.Components, this);
        _openedTools[id] = details;
        details.Closed += (_, _) => _openedTools.Remove(id);
    }

    private readonly Dictionary<string, WorkerSlot> _toolDefinitions = new(StringComparer.Ordinal);

    private void RegisterTools(ComponentRegistry registry)
    {
        if (Runtime.SafeMode) return;
        Synchronize(registry);
        Runtime.Tools.Changed += Refresh;
        Closed += (_, _) => Runtime.Tools.Changed -= Refresh;

        void Refresh()
        {
            if (_workspaceStorageClosed) return;
            var changed = Synchronize(registry);
            if (changed.Count != 0) _workspace.RefreshPluginComponents(changed, new HashSet<string>());
        }
    }

    private HashSet<string> Synchronize(ComponentRegistry registry)
    {
        var changed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (id, slot) in _toolDefinitions.ToArray())
        {
            if (!slot.Revoked) continue;
            _toolDefinitions.Remove(id);
            if (_openedTools.Remove(id, out var details)) details.Close();
            registry.Unregister(id);
            changed.Add(id);
        }
        foreach (var slot in Runtime.Tools.Active)
        foreach (var app in slot.Package.Manifest.Contributions.Applications)
        {
            var id = slot.Package.Manifest.Id + "." + app.Id;
            if (registry.Find(id) is not null) continue;
            _toolDefinitions.Add(id, slot);
            changed.Add(id);
            var rows = 1 + (app.TextInput ? 2 : 0) + (app.Game is null ? 0 : 2);
            registry.Register(new(id, app.Title, app.Description, ShortcutMetrics.Card.Width + 2 * ComponentGrid.Unit,
                    ShortcutMetrics.Card.Height + rows * ComponentGrid.Unit),
                state => Runtime.Tools.Open(id, state) ?? throw new InvalidOperationException(),
                context => ToolPresenter.Present(context, app), allowNewApplication: true);
            ToolPresenter.AddVariants(registry, id, app);
        }
        return changed;
    }
}
