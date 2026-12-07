// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.Reflection;
using System.Runtime.InteropServices;

namespace Wonder.Desktop;

internal sealed record LauncherInstallation(string Executable, string Payload, string AssetSuffix)
{
    internal const string LightweightEntryVariable = "WONDER_LIGHTWEIGHT_ENTRY";
    internal const string PortableRootVariable = "WONDER_PORTABLE_ROOT";
    internal string Directory => Path.GetDirectoryName(Executable)!;
    internal bool IsLightweight => Executable != Payload;

    internal static LauncherInstallation? Detect()
    {
        var distribution = typeof(LauncherInstallation).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(attribute => attribute.Key == "WonderDistribution")?.Value;
        var payload = Environment.ProcessPath;
        if (payload is null) return null;
        if (distribution == "portable" && OperatingSystem.IsMacOS())
            return new(payload, payload, RuntimeInformation.ProcessArchitecture == Architecture.Arm64
                ? "osx-arm64-preview.tar.gz" : "osx-x64-preview.tar.gz");
        if (RuntimeInformation.ProcessArchitecture != Architecture.X64) return null;
        var platform = OperatingSystem.IsWindows() ? "win-x64" : OperatingSystem.IsLinux() ? "linux-x64" : null;
        if (platform is null) return null;

        var extension = OperatingSystem.IsWindows() ? ".exe" : "";
        if (distribution == "portable") return new(payload, payload, platform + extension);
        if (distribution != "lightweight") return null;
        var entry = Environment.GetEnvironmentVariable(LightweightEntryVariable);
        var portable = Environment.GetEnvironmentVariable(PortableRootVariable);
        if (entry is null || !Path.IsPathFullyQualified(entry) || portable is null || !Path.IsPathFullyQualified(portable)) return null;
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (!string.Equals(Path.GetDirectoryName(Path.GetFullPath(entry)), Path.TrimEndingDirectorySeparator(Path.GetFullPath(portable)), comparison))
            return null;
        return new(Path.GetFullPath(entry), payload, platform + "-lightweight" + extension);
    }
}
