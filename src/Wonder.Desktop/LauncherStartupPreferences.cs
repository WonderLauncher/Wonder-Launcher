// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.Globalization;
using System.Runtime.InteropServices;
using System.Security;
using Avalonia.Platform;
using Microsoft.Win32;
using Tmds.DBus.Protocol;
using Wonder.Core;
using Wonder.Workspace;

namespace Wonder.Desktop;

internal sealed record LauncherStartupPreferences(LauncherLanguage SystemLanguage, Func<LauncherTheme?> ReadSystemTheme)
{
    internal static LauncherLanguage DetectLanguage()
    {
        try { return ChooseLanguage(CultureInfo.CurrentUICulture); }
        catch (CultureNotFoundException) { return LauncherLanguage.Chinese; }
    }

    internal static LauncherLanguage ChooseLanguage(CultureInfo? culture) =>
        culture is null || culture.Name.Length == 0 ||
        culture.Name.Equals("en-US-POSIX", StringComparison.OrdinalIgnoreCase) ||
        culture.TwoLetterISOLanguageName is "zh" or "iv"
            ? LauncherLanguage.Chinese
            : LauncherLanguage.English;

    internal static LauncherTheme? DetectTheme(IPlatformSettings? platform)
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
                return key?.GetValue("AppsUseLightTheme") switch
                {
                    0 => LauncherTheme.Dark,
                    1 => LauncherTheme.Light,
                    _ => null,
                };
            }
            if (OperatingSystem.IsLinux())
            {
                if (DBusAddress.Session is not { Length: > 0 } address) return null;
                using var connection = new DBusConnection(address);
                return ReadPortalThemeAsync(connection).WaitAsync(TimeSpan.FromMilliseconds(650)).GetAwaiter().GetResult();
            }
            if (OperatingSystem.IsMacOS())
                return platform?.GetColorValues().ThemeVariant switch
                {
                    PlatformThemeVariant.Dark => LauncherTheme.Dark,
                    PlatformThemeVariant.Light => LauncherTheme.Light,
                    _ => null,
                };
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException or
            NotSupportedException or InvalidOperationException or TimeoutException or DBusExceptionBase or ArgumentException or ExternalException)
        {
            LauncherDiagnostics.Warn("ReadSystemAppearance", ex);
            return null;
        }
    }

    internal static LauncherTheme? ChoosePortalTheme(uint value) => value switch
    {
        1 => LauncherTheme.Dark,
        2 => LauncherTheme.Light,
        _ => null,
    };

    private static async Task<LauncherTheme?> ReadPortalThemeAsync(DBusConnection connection)
    {
        await connection.ConnectAsync().ConfigureAwait(false);
        Task<LauncherTheme?> response;
        using (var request = connection.GetMessageWriter())
        {
            request.WriteMethodCallHeader("org.freedesktop.portal.Desktop", "/org/freedesktop/portal/desktop",
                "org.freedesktop.portal.Settings", "Read", "ss");
            request.WriteString("org.freedesktop.appearance");
            request.WriteString("color-scheme");
            response = connection.CallMethodAsync(request.CreateMessage(), static (reply, _) =>
            {
                var value = reply.GetBodyReader().ReadVariantValue();
                // The v1 Settings portal wraps the returned value in another variant.
                if (value.Type == VariantValueType.Variant) value = value.GetVariantValue();
                return value.Type == VariantValueType.UInt32 ? ChoosePortalTheme(value.GetUInt32()) : null;
            });
        }
        return await response.ConfigureAwait(false);
    }
}
