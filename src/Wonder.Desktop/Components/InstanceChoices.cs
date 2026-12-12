// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Wonder.Application;
using Wonder.Core;

namespace Wonder.Desktop.Components;

/// <summary>One read-only projection per desktop registration. Open menus and selection controls remain local to each view.</summary>
internal sealed class InstanceChoices(InstanceService service)
{
    private long _revision = -1;
    private (GameInstance[] Available, string? Directory, string? Selected) _current;

    internal (GameInstance[] Available, string? Directory, string? Selected) Read()
    {
        var revision = service.CatalogRevision;
        if (revision == _revision) return _current;
        var catalog = service.Catalog;
        var directory = service.SelectedGameDirectory;
        var items = catalog.Instances.Where(i => WonderPath.Comparer.Equals(i.GameDirectoryGroup, directory)).ToArray();
        _current = (items, directory, catalog.SelectedInstanceId);
        _revision = revision;
        return _current;
    }
}
