// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using static Wonder.Core.LauncherText;

namespace Wonder.Extensibility.Packages;

internal static class PackagePaths
{
    internal static string[] SplitRelativePath(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 512)
            throw new InvalidDataException(Tr("插件文件路径无效。"));
        var segments = value.Split('/');
        if (!segments.All(IsPathSegment))
            throw new InvalidDataException(Tr("插件文件路径无效：") + value);
        return segments;
    }

    internal static bool IsPathSegment(string segment)
    {
        if (segment.Length is 0 or > 255 || segment.EndsWith('.') || segment.EndsWith(' ') ||
            segment.Any(character => char.IsControl(character) || "<>:\"/\\|?*".Contains(character)))
            return false;
        var stem = segment.Split('.', 2)[0].TrimEnd(' ').ToUpperInvariant();
        return stem is not ("CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$") &&
            !(stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal) || stem.StartsWith("LPT", StringComparison.Ordinal)) &&
                "123456789¹²³".Contains(stem[3]));
    }
}
