using System.Globalization;

namespace Lotfi.DocGen;

/// <summary>
/// The colour tokens of docs/design/BRAND.md ("publication figures") for one theme, plus the two kinds of colour
/// derived from them: series tints and the sequential ramp. Nothing else may introduce a colour.
/// </summary>
internal sealed class Theme
{
    private Theme(string name, string surface, string ink, string soft, string grid, string fill, string[] series)
    {
        Name = name;
        Surface = surface;
        Ink = ink;
        Soft = soft;
        Grid = grid;
        Fill = fill;
        Series = series;
    }

    /// <summary>Drawn for a white page.</summary>
    public static Theme Light { get; } = new("light", "#FFFFFF", "#1A1A1A", "#5F6368", "#E3E5E8", "#E9EBEE", ["#0072B2", "#D55E00", "#009E73"]);

    /// <summary>Drawn for GitHub's dark page.</summary>
    public static Theme Dark { get; } = new("dark", "#0D1117", "#D8DCE1", "#8B949E", "#262C34", "#222830", ["#4A9EDB", "#E66F3D", "#1FAE8C"]);

    public static IReadOnlyList<Theme> All { get; } = [Light, Dark];

    public string Name { get; }

    /// <summary>The page colour the figure is drawn for. Never painted as a background; used to fill open markers.</summary>
    public string Surface { get; }

    public string Ink { get; }

    public string Soft { get; }

    public string Grid { get; }

    public string Fill { get; }

    /// <summary>Series 1, 2, 3 (blue, vermilion, green), in this fixed order.</summary>
    public IReadOnlyList<string> Series { get; }

    /// <summary>The opaque area tint of a series: 18 % series colour over the surface, as BRAND.md specifies.</summary>
    public string Tint(int series) => Colour.Mix(Series[series], Surface, 0.18);

    /// <summary>
    /// The sequential ramp for <paramref name="steps"/> bands: the ramp from the surface to series 1, interpolated in
    /// OKLab so that equal steps look equal, sampled at the middle of each band (fraction (k + ½) / steps). The lowest
    /// band is visibly tinted and every band keeps its distance from both ends.
    /// </summary>
    public IReadOnlyList<string> Ramp(int steps) => [.. Enumerable.Range(0, steps).Select(k => Colour.Blend(Surface, Series[0], (k + 0.5) / steps))];
}

/// <summary>sRGB hex colours: opaque mixing, OKLab interpolation and WCAG contrast.</summary>
internal static class Colour
{
    /// <summary>Alpha compositing of <paramref name="top"/> at <paramref name="amount"/> over <paramref name="bottom"/>, in sRGB, as a browser would.</summary>
    public static string Mix(string top, string bottom, double amount)
    {
        var (r1, g1, b1) = Parse(top);
        var (r0, g0, b0) = Parse(bottom);
        return Hex(r0 + ((r1 - r0) * amount), g0 + ((g1 - g0) * amount), b0 + ((b1 - b0) * amount));
    }

    /// <summary>Interpolation in OKLab from <paramref name="from"/> (t = 0) to <paramref name="to"/> (t = 1).</summary>
    public static string Blend(string from, string to, double t)
    {
        var a = ToOkLab(from);
        var b = ToOkLab(to);
        return FromOkLab(a.L + ((b.L - a.L) * t), a.A + ((b.A - a.A) * t), a.B + ((b.B - a.B) * t));
    }

    /// <summary>The WCAG 2 contrast ratio of two colours.</summary>
    public static double Contrast(string x, string y)
    {
        var lx = Luminance(x);
        var ly = Luminance(y);
        return (Math.Max(lx, ly) + 0.05) / (Math.Min(lx, ly) + 0.05);
    }

    private static double Luminance(string hex)
    {
        var (r, g, b) = Parse(hex);
        return (0.2126 * Linear(r)) + (0.7152 * Linear(g)) + (0.0722 * Linear(b));
    }

    private static (double R, double G, double B) Parse(string hex) =>
        (int.Parse(hex.AsSpan(1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
         int.Parse(hex.AsSpan(3, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
         int.Parse(hex.AsSpan(5, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture));

    private static string Hex(double r, double g, double b)
    {
        static int Byte(double v) => (int)Math.Clamp(Math.Round(v, MidpointRounding.AwayFromZero), 0, 255);
        return "#" + Byte(r).ToString("X2", CultureInfo.InvariantCulture) + Byte(g).ToString("X2", CultureInfo.InvariantCulture) + Byte(b).ToString("X2", CultureInfo.InvariantCulture);
    }

    private static double Linear(double channel)
    {
        var c = channel / 255;
        return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
    }

    private static double Gamma(double c) => 255 * (c <= 0.0031308 ? 12.92 * c : (1.055 * Math.Pow(c, 1 / 2.4)) - 0.055);

    private static (double L, double A, double B) ToOkLab(string hex)
    {
        var (r8, g8, b8) = Parse(hex);
        double r = Linear(r8), g = Linear(g8), b = Linear(b8);
        var l = Math.Cbrt((0.4122214708 * r) + (0.5363325363 * g) + (0.0514459929 * b));
        var m = Math.Cbrt((0.2119034982 * r) + (0.6806995451 * g) + (0.1073969566 * b));
        var s = Math.Cbrt((0.0883024619 * r) + (0.2817188376 * g) + (0.6299787005 * b));
        return ((0.2104542553 * l) + (0.7936177850 * m) - (0.0040720468 * s),
                (1.9779984951 * l) - (2.4285922050 * m) + (0.4505937099 * s),
                (0.0259040371 * l) + (0.7827717662 * m) - (0.8086757660 * s));
    }

    private static string FromOkLab(double lightness, double a, double b)
    {
        var l = Math.Pow(lightness + (0.3963377774 * a) + (0.2158037573 * b), 3);
        var m = Math.Pow(lightness - (0.1055613458 * a) - (0.0638541728 * b), 3);
        var s = Math.Pow(lightness - (0.0894841775 * a) - (1.2914855480 * b), 3);
        return Hex(
            Gamma((4.0767416621 * l) - (3.3077115913 * m) + (0.2309699292 * s)),
            Gamma((-1.2684380046 * l) + (2.6097574011 * m) - (0.3413193965 * s)),
            Gamma((-0.0041960863 * l) - (0.7034186147 * m) + (1.7076147010 * s)));
    }
}
