// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia.Media;

namespace Wonder.UI.Avalonia;

/// <summary>One accent family. Light themes use separate pigments for large fills, text, thin outlines and the mark.</summary>
public readonly record struct WonderAccent(Color Light, Color Dark, Color Ink, Color Focus, Color Mark)
{
    public static readonly WonderAccent Blue = Create("#71B9FF", "#A5CEFF", "#1763AD", "#246FC1", "#2989E8");
    public static readonly WonderAccent Mint = Create("#56D5A8", "#8CE0BC", "#0B7053", "#167F69", "#119970");
    public static readonly WonderAccent Amber = Create("#FFC25C", "#F5CF8C", "#8E5700", "#A46400", "#C37305");
    public static readonly WonderAccent Rose = Create("#FF97B8", "#F3B8CB", "#B13360", "#BF3B6E", "#E15784");

    private static WonderAccent Create(string light, string dark, string ink, string focus, string mark) =>
        new(Color.Parse(light), Color.Parse(dark), Color.Parse(ink), Color.Parse(focus), Color.Parse(mark));

    internal static WonderAccent? ForLightFill(Color color) =>
        color == Blue.Light ? Blue : color == Mint.Light ? Mint :
        color == Amber.Light ? Amber : color == Rose.Light ? Rose : null;

    internal static Color Foreground(Color fill, Color preferred)
    {
        if (Contrast(fill, preferred) >= 4.5) return preferred;
        return Contrast(fill, Colors.White) > Contrast(fill, Colors.Black) ? Colors.White : Colors.Black;
    }

    // Local accent overrides are unrestricted. Keep their hue and move toward a legible foreground only as far as needed.
    internal static Color Readable(Color color, Color surface, Color text, double minimum, Color? pressed = null)
    {
        for (var step = 0; step < 20; step++)
        {
            var candidate = WonderThemeResources.Blend(color, text, step / 20d);
            if (Contrast(candidate, surface) >= minimum && (pressed is null || Contrast(candidate, pressed.Value) >= minimum))
                return candidate;
        }
        return text;
    }

    private static double Contrast(Color foreground, Color background)
    {
        static double Channel(byte value)
        {
            var c = value / 255d;
            return c <= .04045 ? c / 12.92 : Math.Pow((c + .055) / 1.055, 2.4);
        }
        static double Luminance(Color color) => .2126 * Channel(color.R) + .7152 * Channel(color.G) + .0722 * Channel(color.B);
        var a = Luminance(foreground);
        var b = Luminance(background);
        return (Math.Max(a, b) + .05) / (Math.Min(a, b) + .05);
    }
}
