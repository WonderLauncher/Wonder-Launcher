// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.Reflection;
using static Wonder.Core.LauncherText;

namespace Wonder.Core;

public static class LauncherBuildInfo
{
    // Use a known Wonder assembly so tests and alternate hosts cannot supply their own version.
    public static string Version { get; } = typeof(LauncherBuildInfo).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0]
        ?? throw new InvalidOperationException(Tr("缺少 Wonder 构建版本元数据。"));

    // Keep the full three-part version for update comparisons, filenames and release identifiers.
    public static string DisplayVersion { get; } = System.Version.TryParse(Version, out var number) ? ForDisplay(number) : Version;

    public static string ForDisplay(System.Version number) =>
        number is { Build: 0, Revision: -1 } ? number.ToString(2) : number.ToString();
}
