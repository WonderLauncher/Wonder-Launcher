// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.Globalization;
using System.Text.Json;

namespace Wonder.Core;

public enum LauncherLanguage { Chinese, English }

public static class LauncherText
{
    // The Chinese source doubles as the key and the fallback for each message.
    private static readonly Lazy<Dictionary<string, string>> English = new(ReadEnglish);
    private static volatile LauncherLanguage _language;

    internal static LauncherLanguage Language { get => _language; set => _language = value; }

    internal static CultureInfo Culture => CultureInfo.GetCultureInfo(
        Language == LauncherLanguage.English ? "en-US" : "zh-CN");

    public static string Tr(string text) =>
        Language == LauncherLanguage.English && English.Value.TryGetValue(text, out var translated) ? translated : text;

    public static string TrFormat(FormattableString text, IFormatProvider? formatProvider = null) =>
        string.Format(formatProvider ?? CultureInfo.CurrentCulture, Tr(text.Format), text.GetArguments());

    private static Dictionary<string, string> ReadEnglish()
    {
        using var source = typeof(LauncherText).Assembly.GetManifestResourceStream("Wonder.Localization.English")
            ?? throw new InvalidOperationException("The English launcher catalog is missing.");
        return JsonSerializer.Deserialize<Dictionary<string, string>>(source)
            ?? throw new InvalidDataException("The English launcher catalog is empty.");
    }
}
