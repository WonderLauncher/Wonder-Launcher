// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia.Media;
using Avalonia.Controls;
using System.Runtime.CompilerServices;

namespace Wonder.UI.Avalonia;

public sealed class WonderThemeResources
{
    internal static readonly object SourceKey = new();
    public const string ElevationKey = "Wonder.Elevation";
    public const string BackgroundKey = "Wonder.Background";
    public const string TextKey = "Wonder.Text", MutedKey = "Wonder.Muted", AccentKey = "Wonder.Accent", ErrorKey = "Wonder.Error";
    public const string AccentInkKey = "Wonder.AccentInk", FocusKey = "Wonder.Focus", OnErrorKey = "Wonder.OnError";
    internal static readonly Color DefaultAccent = WonderAccent.Mint.Dark;
    private readonly ConditionalWeakTable<IResourceDictionary, object> _owners = new();
    public bool IsLight { get; private set; }
    public Color LightAccent { get; private set; }
    public Color DarkAccent { get; private set; }
    public long Version { get; private set; }
    public event Action? Changed;

    public WonderSurfaceMaterials Materials { get; }
    public WonderThemeResources()
    {
        Materials = new WonderSurfaceMaterials(this);
        Apply(false, Accent.Color, true);
    }

    /// <summary>Returns the installed palette nearest to the control or resource host.</summary>
    public static WonderThemeResources? Find(IResourceHost host) => host.FindResource(SourceKey) as WonderThemeResources;

    /// <summary>Install on an application or subtree. Dynamic resources resolve at the nearest owner.</summary>
    public void Install(IResourceDictionary resources)
    {
        _owners.GetOrCreateValue(resources);
        resources[BackgroundKey] = Background;
        resources["Wonder.Surface"] = Surface;
        resources["Wonder.Header"] = Header;
        resources["Wonder.Line"] = Line;
        resources[TextKey] = Text;
        resources[MutedKey] = Muted;
        resources[AccentKey] = Accent;
        resources[AccentInkKey] = AccentInk;
        resources[FocusKey] = Focus;
        resources[OnErrorKey] = OnError;
        resources["Wonder.AccentHover"] = AccentHover;
        resources["Wonder.AccentPressed"] = AccentPressed;
        resources["Wonder.Active"] = Active;
        resources["Wonder.Hover"] = Hover;
        resources["Wonder.Pressed"] = Pressed;
        resources["Wonder.Emphasis"] = Emphasis;
        resources[ErrorKey] = Error;
        resources["Wonder.PluginVerified"] = PluginVerified;
        resources["Wonder.PluginUnverified"] = PluginUnverified;
        resources["Wonder.Raised"] = Raised;
        resources["Wonder.Sunken"] = Sunken;
        resources["Wonder.LineStrong"] = LineStrong;
        resources["Wonder.AccentSoft"] = AccentSoft;
        resources["Wonder.AccentLine"] = AccentLine;
        resources["Wonder.OnAccent"] = OnAccent;
        resources["Wonder.MarkTop"] = MarkTop;
        resources["Wonder.MarkLeft"] = MarkLeft;
        resources["Wonder.MarkRight"] = MarkRight;
        resources["Wonder.MarkCore"] = MarkCore;
        resources["Wonder.MarkTrail"] = MarkTrail;
        resources[ElevationKey] = Elevation;
        Materials.Install(resources);
        WonderFluentResources.Install(resources, this);
        resources[SourceKey] = this;
    }

    // Keep brush identities stable so open windows and drag previews update in place.
    // The first group predates the 0.8 refresh and is still referenced across the desktop;
    // the second group adds the tonal steps the refresh needs for real hierarchy.
    public readonly SolidColorBrush Background = new(Color.Parse("#101416"));
    public readonly SolidColorBrush Surface = new(Color.Parse("#1A2128"));
    public readonly SolidColorBrush Header = new(Color.Parse("#151B20"));
    public readonly SolidColorBrush Line = new(Color.Parse("#2A333C"));
    public readonly SolidColorBrush Text = new(Color.Parse("#E9EEF4"));
    public readonly SolidColorBrush Muted = new(Color.Parse("#93A1B1"));
    public readonly SolidColorBrush Accent = new(DefaultAccent);
    public readonly SolidColorBrush AccentInk = new(DefaultAccent);
    public readonly SolidColorBrush Focus = new(DefaultAccent);
    public readonly SolidColorBrush AccentHover = new(DefaultAccent);
    public readonly SolidColorBrush AccentPressed = new(DefaultAccent);
    public readonly SolidColorBrush OnError = new(Colors.Black);
    public readonly SolidColorBrush Active = new(Color.Parse("#1A2B27"));
    public readonly SolidColorBrush Hover = new(Color.Parse("#223731"));
    public readonly SolidColorBrush Pressed = new(Color.Parse("#2A453C"));
    public readonly SolidColorBrush Emphasis = new(Color.Parse("#8CE0BC"));
    public readonly SolidColorBrush Error = new(Color.Parse("#FFB48A"));
    public readonly SolidColorBrush PluginVerified = new(Color.Parse("#7ED9A4"));
    public readonly SolidColorBrush PluginUnverified = new(Color.Parse("#FF9B9B"));

    /// <summary>A card sitting above an area surface.</summary>
    public readonly SolidColorBrush Raised = new(Color.Parse("#242C36"));
    /// <summary>An input well, chip or toolbar recessed into a surface.</summary>
    public readonly SolidColorBrush Sunken = new(Color.Parse("#0E1316"));
    /// <summary>A hairline that separates structure from structure.</summary>
    public readonly SolidColorBrush LineStrong = new(Color.Parse("#7C8CA0"));
    /// <summary>The quietest tint of the accent, for fills behind accent text.</summary>
    public readonly SolidColorBrush AccentSoft = new(Color.Parse("#18231F"));
    /// <summary>A tinted border that hints at the accent without claiming to be interactive.</summary>
    public readonly SolidColorBrush AccentLine = new(Color.Parse("#33604F"));
    /// <summary>Text and glyphs drawn on top of a solid accent fill.</summary>
    public readonly SolidColorBrush OnAccent = new(Color.Parse("#08120F"));
    /// <summary>The three tones of the Wonder mark, derived from the active accent.</summary>
    public readonly SolidColorBrush MarkTop = new(Color.Parse("#8CE0BC"));
    public readonly SolidColorBrush MarkLeft = new(Color.Parse("#5FA98C"));
    public readonly SolidColorBrush MarkRight = new(Color.Parse("#3E7763"));
    /// <summary>The bright core inside the mark's head.</summary>
    public readonly SolidColorBrush MarkCore = new(Color.Parse("#DFFBEF"));
    /// <summary>The comet trail: a paler wash than the head, so the two read as separate parts.</summary>
    public readonly SolidColorBrush MarkTrail = new(Color.Parse("#BFEEDC"));

    /// <summary>Shadow colour for BoxShadow declarations; brushes cannot travel through BoxShadow.</summary>
    public Color ShadowColor { get; private set; } = Color.Parse("#66050A0E");

    /// <summary>
    /// The single elevation layer, rebuilt on every read so a theme change cannot leave a stale shadow behind.
    /// </summary>
    public BoxShadows Elevation => new(new BoxShadow { OffsetX = 0, OffsetY = 1, Blur = 6, Spread = 0, Color = ShadowColor });

    public void Apply(bool light, Color accent, bool glass) => Apply(light, accent, accent, glass);

    public void Apply(bool light, Color lightAccent, Color darkAccent, bool glass)
    {
        if (Version > 0 && IsLight == light && LightAccent == lightAccent &&
            DarkAccent == darkAccent && Materials.IsGlass == glass) return;
        var elevationChanged = IsLight != light;
        IsLight = light;
        LightAccent = lightAccent;
        DarkAccent = darkAccent;
        var accent = light ? lightAccent : darkAccent;
        Background.Color = Color.Parse(light ? "#E4EAEE" : "#101416");
        Surface.Color = Color.Parse(light ? "#FFFFFF" : "#1A2128");
        Header.Color = Color.Parse(light ? "#F7FAFB" : "#151B20");
        Line.Color = Color.Parse(light ? "#C9D5DE" : "#2A333C");
        LineStrong.Color = Color.Parse(light ? "#4A5A69" : "#7C8CA0");
        Raised.Color = Color.Parse(light ? "#FFFFFF" : "#242C36");
        Sunken.Color = Color.Parse(light ? "#DCE4EA" : "#0E1316");
        Text.Color = Color.Parse(light ? "#131C24" : "#E9EEF4");
        Muted.Color = Color.Parse(light ? "#4E606F" : "#93A1B1");
        Error.Color = Color.Parse(light ? "#A84210" : "#FFB48A");
        PluginVerified.Color = Color.Parse(light ? "#176B3A" : "#7ED9A4");
        PluginUnverified.Color = Color.Parse(light ? "#B4232C" : "#FF9B9B");
        Accent.Color = accent;
        var fill = accent.A == 255 ? accent : Blend(Surface.Color, accent, accent.A / 255d);
        Active.Color = Blend(Surface.Color, fill, light ? .18 : .13);
        Hover.Color = Blend(Surface.Color, fill, light ? .25 : .21);
        Pressed.Color = Blend(Surface.Color, fill, light ? .32 : .30);
        AccentSoft.Color = Blend(Surface.Color, fill, light ? .12 : .11);
        AccentLine.Color = Blend(Surface.Color, fill, light ? .52 : .40);
        var family = light ? WonderAccent.ForLightFill(accent) : null;
        var neutral = light ? Sunken.Color : Raised.Color;
        AccentInk.Color = family?.Ink ?? WonderAccent.Readable(fill, neutral, Text.Color, 4.5, Pressed.Color);
        Focus.Color = family?.Focus ?? WonderAccent.Readable(fill, neutral, Text.Color, 3, Pressed.Color);
        OnAccent.Color = WonderAccent.Foreground(fill, light ? Text.Color : Darken(fill, .82));
        OnError.Color = WonderAccent.Foreground(Error.Color, light ? Colors.White : Background.Color);
        var paleText = OnAccent.Color == Colors.White;
        Emphasis.Color = accent;
        AccentHover.Color = Blend(fill, paleText ? Colors.Black : Colors.White, .14);
        var down = Darken(fill, .09);
        AccentPressed.Color = WonderAccent.Foreground(down, OnAccent.Color) == OnAccent.Color ? down : fill;
        ShadowColor = light ? Color.Parse("#1F17202A") : Color.Parse("#66050A0E");
        // The title, daily entrance, previews and runtime icon read these same five brushes.
        MarkTop.Color = family?.Mark ?? (light ? WonderAccent.Readable(accent, Background.Color, Text.Color, 3) : accent);
        MarkLeft.Color = light ? Blend(MarkTop.Color, accent, .38) : Blend(Background.Color, accent, .72);
        MarkRight.Color = light ? accent : Blend(Background.Color, accent, .46);
        MarkCore.Color = Blend(MarkTop.Color, Colors.White, light ? .62 : .72);
        MarkTrail.Color = light ? Blend(MarkTop.Color, accent, .59) : Blend(accent, Colors.White, .42);
        Materials.Apply(light, glass);
        // Unlike brushes, a BoxShadows value cannot be recoloured in place.
        if (elevationChanged)
            foreach (var (owner, _) in _owners)
                if (owner.TryGetValue(SourceKey, out var source) && ReferenceEquals(source, this))
                    owner[ElevationKey] = Elevation;
        Version++;
        Changed?.Invoke();
    }

    public static Color Blend(Color background, Color foreground, double amount) => Color.FromRgb(
        (byte)(background.R * (1 - amount) + foreground.R * amount),
        (byte)(background.G * (1 - amount) + foreground.G * amount),
        (byte)(background.B * (1 - amount) + foreground.B * amount));

    private static Color Darken(Color color, double amount) => Color.FromRgb(
        (byte)(color.R * (1 - amount)), (byte)(color.G * (1 - amount)), (byte)(color.B * (1 - amount)));
}
