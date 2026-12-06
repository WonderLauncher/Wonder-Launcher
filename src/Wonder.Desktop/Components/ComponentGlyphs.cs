// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia.Controls;

namespace Wonder.Desktop.Components;

/// <summary>The marks every shortcut variant draws with: one per meaning, shared by icons, bars, compact entries and panel headers.</summary>
internal enum ShortcutGlyph { Settings, Note, Download, Play, Pulse, Preparing, Failed, Log, Account, Plugin, Instance, Add, Check }

/// <summary>
/// 16×16 drawn glyphs. Font symbols such as ✎ ↓ ⚙ ▶ ● change weight and shape between fonts and fade at small sizes, so each mark
/// here is geometry whose stroke or fill follows the owning button's Foreground and therefore every style, theme and accent.
/// </summary>
internal static class ComponentGlyphs
{
    private const string SettingsData =
        "M4.4,8 a3.6,3.6 0 1,0 7.2,0 a3.6,3.6 0 1,0 -7.2,0 M6.6,8 a1.4,1.4 0 1,0 2.8,0 a1.4,1.4 0 1,0 -2.8,0 " +
        "M8,1.8 V3.6 M8,12.4 V14.2 M1.8,8 H3.6 M12.4,8 H14.2 M3.6,3.6 L4.9,4.9 M11.1,11.1 L12.4,12.4 M3.6,12.4 L4.9,11.1 M11.1,4.9 L12.4,3.6";
    private const string NoteData = "M3,2.5 H10 L13,5.5 V13.5 H3 Z M10,2.5 V5.5 H13 M5.5,8 H10.5 M5.5,10.5 H9";
    private const string DownloadData = "M8,2.5 V10 M4.5,6.8 L8,10.3 L11.5,6.8 M3,13 H13";
    private const string PlayData = "M5,3 L13,8 L5,13 Z";
    private const string PulseData = "M2,8 H5 L6.8,3.8 L9.4,12.2 L11,8 H14";
    private const string PreparingData = "M13.2,8 A5.2,5.2 0 1,1 8,2.8";
    private const string FailedData = "M8,3.2 V9.2 M8,12.4 V12.6";
    private const string LogData = "M2.5,3 H13.5 V13 H2.5 Z M5,6.5 L7,8.5 L5,10.5 M8.5,10.5 H11";
    private const string AccountData = "M5.5,5.5 a2.5,2.5 0 1,0 5,0 a2.5,2.5 0 1,0 -5,0 M3,13.5 Q3,9.5 8,9.5 Q13,9.5 13,13.5";
    private const string PluginData = "M6,2.5 V5.5 M10,2.5 V5.5 M4,5.5 H12 V8.5 Q12,11.5 8,11.5 Q4,11.5 4,8.5 Z M8,11.5 V14";
    private const string InstanceData = "M8,2 L13.5,5 V11 L8,14 L2.5,11 V5 Z M2.5,5 L8,8 L13.5,5 M8,8 V14";
    private const string AddData = "M8,3 V13 M3,8 H13";
    private const string CheckData = "M3.5,8.5 L6.8,11.5 L12.5,4.5";

    internal static Control Create(ShortcutGlyph glyph, double size = 16) => glyph switch
    {
        ShortcutGlyph.Settings => Line(SettingsData, size, 1.3),
        ShortcutGlyph.Note => Line(NoteData, size, 1.3),
        ShortcutGlyph.Download => Line(DownloadData, size, 1.6),
        ShortcutGlyph.Play => PanelGlyphs.Glyph(PlayData, size, stroke: 0, fill: true),
        ShortcutGlyph.Pulse => Line(PulseData, size, 1.6),
        ShortcutGlyph.Preparing => Line(PreparingData, size, 1.6),
        ShortcutGlyph.Failed => Line(FailedData, size, 1.8),
        ShortcutGlyph.Log => Line(LogData, size, 1.3),
        ShortcutGlyph.Account => Line(AccountData, size, 1.4),
        ShortcutGlyph.Plugin => Line(PluginData, size, 1.4),
        ShortcutGlyph.Instance => Line(InstanceData, size, 1.3),
        ShortcutGlyph.Add => Line(AddData, size, 1.7),
        ShortcutGlyph.Check => Line(CheckData, size, 1.8),
        _ => throw new ArgumentOutOfRangeException(nameof(glyph))
    };

    private static Control Line(string data, double size, double stroke) => PanelGlyphs.Glyph(data, size, stroke, fill: false);
}
