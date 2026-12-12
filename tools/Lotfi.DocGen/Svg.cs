using System.Globalization;
using System.Text;

namespace Lotfi.DocGen;

/// <summary>Invariant, compact number formatting: at most two decimals, no trailing zeros, no negative zero.</summary>
internal static class Fmt
{
    public static string N(double value)
    {
        var rounded = Math.Round(value, 2, MidpointRounding.AwayFromZero);
        if (rounded == 0)
        {
            rounded = 0;
        }

        return rounded.ToString("0.##", CultureInfo.InvariantCulture);
    }

    /// <summary>A number for display, with an explicit .NET format string, in the invariant culture.</summary>
    public static string F(double value, string format) => value.ToString(format, CultureInfo.InvariantCulture);

    public static string I(int value) => value.ToString(CultureInfo.InvariantCulture);

    public static string Escape(string text) =>
        text.Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal).Replace(">", "&gt;", StringComparison.Ordinal);
}

internal enum Anchor
{
    Start,
    Middle,
    End,
}

/// <summary>An axis-aligned rectangle in image pixels.</summary>
internal readonly record struct Box(double X0, double Y0, double X1, double Y1)
{
    public bool Overlaps(Box other) => X0 < other.X1 && other.X0 < X1 && Y0 < other.Y1 && other.Y0 < Y1;

    public bool Inside(Box outer) => X0 >= outer.X0 && Y0 >= outer.Y0 && X1 <= outer.X1 && Y1 <= outer.Y1;

    public Box Inflate(double by) => new(X0 - by, Y0 - by, X1 + by, Y1 + by);

    /// <summary>Whether the segment from (ax, ay) to (bx, by) touches the box.</summary>
    public bool Crosses(double ax, double ay, double bx, double by)
    {
        var (t0, t1) = Clip(ax, ay, bx, by);
        return t0 <= t1;
    }

    /// <summary>The part of the segment from (ax, ay) to (bx, by) inside the box, as parameters; empty when T0 &gt; T1 (Liang–Barsky).</summary>
    public (double T0, double T1) Clip(double ax, double ay, double bx, double by)
    {
        double t0 = 0, t1 = 1, dx = bx - ax, dy = by - ay;
        foreach (var (p, q) in new[] { (-dx, ax - X0), (dx, X1 - ax), (-dy, ay - Y0), (dy, Y1 - ay) })
        {
            if (p == 0 && q < 0)
            {
                return (1, 0);
            }

            if (p < 0)
            {
                t0 = Math.Max(t0, q / p);
            }
            else if (p > 0)
            {
                t1 = Math.Min(t1, q / p);
            }
        }

        return (t0, t1);
    }

    public override string ToString() => $"[{Fmt.N(X0)}, {Fmt.N(Y0)} .. {Fmt.N(X1)}, {Fmt.N(Y1)}]";
}

/// <summary>Path data with fixed-precision coordinates; it also keeps its segments for the layout check.</summary>
internal sealed class PathData
{
    private readonly StringBuilder _text = new();
    private (double X, double Y) _current;
    private (double X, double Y) _start;

    public bool IsEmpty => _text.Length == 0;

    public List<(double X0, double Y0, double X1, double Y1)> Segments { get; } = [];

    public static PathData FromPoints(IEnumerable<(double X, double Y)> points, bool close = false)
    {
        var path = new PathData().Polyline(points);
        return close ? path.Close() : path;
    }

    public PathData Move(double x, double y)
    {
        _current = _start = (x, y);
        return Append('M', x, y);
    }

    public PathData Line(double x, double y)
    {
        Segments.Add((_current.X, _current.Y, x, y));
        _current = (x, y);
        return Append('L', x, y);
    }

    public PathData Close()
    {
        Segments.Add((_current.X, _current.Y, _start.X, _start.Y));
        _current = _start;
        _text.Append('Z');
        return this;
    }

    /// <summary>Appends a polyline as a new subpath.</summary>
    public PathData Polyline(IEnumerable<(double X, double Y)> points)
    {
        var first = true;
        foreach (var (x, y) in points)
        {
            _ = first ? Move(x, y) : Line(x, y);
            first = false;
        }

        return this;
    }

    public override string ToString() => _text.ToString();

    private PathData Append(char command, double x, double y)
    {
        _text.Append(command).Append(Fmt.N(x)).Append(' ').Append(Fmt.N(y));
        return this;
    }
}

/// <summary>
/// Text widths. Helvetica, Arial and Liberation Sans share Arial's advance widths, so the sans-serif estimate is
/// Arial's table (in thousandths of an em); the monospace stack is reserved at 0.61 em, its widest face.
/// </summary>
internal static class Metrics
{
    public const string Sans = "Helvetica, Arial, 'Liberation Sans', sans-serif";
    public const string Mono = "ui-monospace, 'Cascadia Mono', Menlo, Consolas, monospace";

    /// <summary>Arial regular advances for ' ' (32) to '~' (126).</summary>
    private static readonly int[] Advance =
    [
        278, 278, 355, 556, 556, 889, 667, 191, 333, 333, 389, 584, 278, 333, 278, 278, // space ! " # $ % & ' ( ) * + , - . /
        556, 556, 556, 556, 556, 556, 556, 556, 556, 556, 278, 278, 584, 584, 584, 556, // 0-9 : ; < = > ?
        1015, 667, 667, 722, 722, 667, 611, 778, 722, 278, 500, 667, 556, 833, 722, 778, // @ A-O
        667, 778, 722, 667, 611, 722, 667, 944, 667, 667, 611, 278, 278, 278, 469, 556, // P-Z [ \ ] ^ _
        333, 556, 556, 500, 556, 556, 278, 556, 556, 222, 222, 500, 222, 833, 556, 556, // ` a-o
        556, 556, 333, 500, 278, 556, 500, 722, 500, 500, 500, 334, 260, 334, 584, // p-z { | } ~
    ];

    /// <summary>The advance of a text, plus 3 % for safety (bold adds 8 %).</summary>
    public static double Width(string text, double size, bool bold = false, bool mono = false)
    {
        if (mono)
        {
            return text.Length * 0.61 * size;
        }

        var units = 0.0;
        foreach (var c in text)
        {
            units += c is >= ' ' and <= '~' ? Advance[c - ' '] : c == '−' ? 584 : 600;
        }

        return units / 1000 * size * (bold ? 1.11 : 1.03);
    }
}

/// <summary>
/// A tiny SVG writer with deterministic output and a layout check: it records the box of every text and every stroke
/// and marker it writes, so that <see cref="LayoutProblems"/> can prove that no text overlaps another text or a mark,
/// and that none comes closer than <see cref="Edge"/> to the edge of the image.
/// </summary>
internal sealed class Svg
{
    /// <summary>Clearance every text keeps from the edge of the image.</summary>
    public const double Edge = 4;

    private readonly StringBuilder _body = new();
    private readonly List<(Box Box, string Text)> _texts = [];
    private readonly List<(double X0, double Y0, double X1, double Y1, double Half)> _strokes = [];
    private readonly List<Box> _marks = [];
    private readonly string _title;
    private readonly string _description;

    public Svg(double width, double height, string title, string description)
    {
        Width = width;
        Height = height;
        _title = title;
        _description = description;
    }

    public double Width { get; }

    public double Height { get; }

    /// <summary>
    /// A path. Strokes are recorded for the layout check unless <paramref name="guard"/> is false (used only where a
    /// text is meant to sit on the line, which then has a gap cut for it).
    /// </summary>
    public void Path(PathData data, string? fill, string? stroke = null, double strokeWidth = 1, string? dash = null, bool guard = true, bool evenOdd = false)
    {
        if (data.IsEmpty)
        {
            return;
        }

        _body.Append("<path d=\"").Append(data).Append('"');
        Paint(fill, stroke, strokeWidth, dash);
        if (evenOdd)
        {
            _body.Append(" fill-rule=\"evenodd\"");
        }

        _body.Append("/>\n");
        if (stroke is not null && guard)
        {
            _strokes.AddRange(data.Segments.Select(s => (s.X0, s.Y0, s.X1, s.Y1, strokeWidth / 2)));
        }
    }

    public void Line(double x1, double y1, double x2, double y2, string stroke, double strokeWidth = 1, string? dash = null, bool guard = true) =>
        Path(new PathData().Move(x1, y1).Line(x2, y2), null, stroke, strokeWidth, dash, guard);

    /// <summary>A marker shape (circle, square or triangle path) whose box texts must keep clear of.</summary>
    public void Circle(double cx, double cy, double radius, string? fill, string? stroke = null, double strokeWidth = 1)
    {
        _body.Append("<circle cx=\"").Append(Fmt.N(cx)).Append("\" cy=\"").Append(Fmt.N(cy)).Append("\" r=\"").Append(Fmt.N(radius)).Append('"');
        Paint(fill, stroke, strokeWidth);
        _body.Append("/>\n");
        _marks.Add(new Box(cx - radius, cy - radius, cx + radius, cy + radius).Inflate(stroke is null ? 0 : strokeWidth / 2));
    }

    /// <summary>A small closed marker path (square, triangle); recorded as a box.</summary>
    public void Mark(PathData data, string? fill, string? stroke = null, double strokeWidth = 1)
    {
        _body.Append("<path d=\"").Append(data).Append('"');
        Paint(fill, stroke, strokeWidth);
        _body.Append("/>\n");
        var xs = data.Segments.SelectMany(s => new[] { s.X0, s.X1 }).ToList();
        var ys = data.Segments.SelectMany(s => new[] { s.Y0, s.Y1 }).ToList();
        _marks.Add(new Box(xs.Min(), ys.Min(), xs.Max(), ys.Max()).Inflate(stroke is null ? 0 : strokeWidth / 2));
    }

    /// <summary>
    /// One line of text in the sans-serif (or monospace) family. <paramref name="superscript"/> is set after the text,
    /// raised and smaller (powers of ten). <paramref name="angle"/> turns it about (x, y), in degrees clockwise (−90 reads upward).
    /// </summary>
    public Box Text(double x, double y, string text, double size, string fill, Anchor anchor = Anchor.Start, bool bold = false, bool mono = false, double angle = 0, string? superscript = null)
    {
        var supSize = Math.Round(size * 0.73);
        var box = Measure(x, y, text, size, anchor, bold, mono, angle, superscript);
        _texts.Add((box, text + superscript));

        _body.Append("<text x=\"").Append(Fmt.N(x)).Append("\" y=\"").Append(Fmt.N(y)).Append("\" font-size=\"").Append(Fmt.N(size)).Append("\" fill=\"").Append(fill).Append('"');
        if (anchor != Anchor.Start)
        {
            _body.Append(" text-anchor=\"").Append(anchor == Anchor.Middle ? "middle" : "end").Append('"');
        }

        if (bold)
        {
            _body.Append(" font-weight=\"700\"");
        }

        if (mono)
        {
            _body.Append(" font-family=\"").Append(Metrics.Mono).Append('"');
        }

        if (angle != 0)
        {
            _body.Append(" transform=\"rotate(").Append(Fmt.N(angle)).Append(' ').Append(Fmt.N(x)).Append(' ').Append(Fmt.N(y)).Append(")\"");
        }

        _body.Append('>').Append(Fmt.Escape(text));
        if (superscript is not null)
        {
            _body.Append("<tspan dy=\"").Append(Fmt.N(-0.4 * size)).Append("\" font-size=\"").Append(Fmt.N(supSize)).Append("\">").Append(Fmt.Escape(superscript)).Append("</tspan>");
        }

        _body.Append("</text>\n");
        return box;
    }

    /// <summary>
    /// The box a text will occupy (with half a pixel of air), for placing it before it is written; for turned text, the
    /// axis-aligned box around the turned one.
    /// </summary>
    public static Box Measure(double x, double y, string text, double size, Anchor anchor = Anchor.Start, bool bold = false, bool mono = false, double angle = 0, string? superscript = null)
    {
        var supSize = Math.Round(size * 0.73);
        var width = Metrics.Width(text, size, bold, mono) + (superscript is null ? 0 : Metrics.Width(superscript, supSize));
        var start = anchor switch
        {
            Anchor.Middle => -width / 2,
            Anchor.End => -width,
            _ => 0,
        };
        var top = superscript is null ? 0.75 * size : Math.Max(0.75 * size, (0.4 * size) + (0.75 * supSize));
        var (cos, sin) = (Math.Cos(angle * Math.PI / 180), Math.Sin(angle * Math.PI / 180));
        var corners = new[] { (start, -top), (start + width, -top), (start + width, 0.22 * size), (start, 0.22 * size) }
            .Select(c => (X: x + (c.Item1 * cos) - (c.Item2 * sin), Y: y + (c.Item1 * sin) + (c.Item2 * cos)))
            .ToList();
        return new Box(corners.Min(c => c.X), corners.Min(c => c.Y), corners.Max(c => c.X), corners.Max(c => c.Y)).Inflate(0.5);
    }

    /// <summary>Whether a box is free of every text, stroke and marker written so far, with <paramref name="air"/> around it.</summary>
    public bool IsClear(Box box, double air = 1)
    {
        var b = box.Inflate(air);
        return b.Inside(new Box(Edge, Edge, Width - Edge, Height - Edge))
            && !_texts.Any(t => t.Box.Overlaps(b))
            && !_marks.Any(m => m.Overlaps(b))
            && !_strokes.Any(s => b.Inflate(s.Half).Crosses(s.X0, s.Y0, s.X1, s.Y1));
    }

    /// <summary>Texts that overlap each other, cross a stroke or marker, or come closer than <see cref="Edge"/> to the image edge.</summary>
    public IEnumerable<string> LayoutProblems()
    {
        var image = new Box(Edge, Edge, Width - Edge, Height - Edge);
        for (var i = 0; i < _texts.Count; i++)
        {
            var (box, text) = _texts[i];
            if (!box.Inside(image))
            {
                yield return $"\"{text}\" {box} is within {Fmt.N(Edge)} px of the image edge";
            }

            for (var j = i + 1; j < _texts.Count; j++)
            {
                if (box.Overlaps(_texts[j].Box))
                {
                    yield return $"\"{text}\" {box} overlaps \"{_texts[j].Text}\" {_texts[j].Box}";
                }
            }

            foreach (var mark in _marks.Where(box.Overlaps))
            {
                yield return $"\"{text}\" {box} overlaps a marker at {mark}";
            }

            foreach (var s in _strokes.Where(s => box.Inflate(s.Half).Crosses(s.X0, s.Y0, s.X1, s.Y1)).Take(1))
            {
                yield return $"\"{text}\" {box} crosses a line near ({Fmt.N(s.X0)}, {Fmt.N(s.Y0)})";
            }
        }
    }

    public override string ToString()
    {
        var text = new StringBuilder();
        text.Append("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"").Append(Fmt.N(Width)).Append("\" height=\"").Append(Fmt.N(Height))
            .Append("\" viewBox=\"0 0 ").Append(Fmt.N(Width)).Append(' ').Append(Fmt.N(Height))
            .Append("\" role=\"img\" aria-labelledby=\"t d\" font-family=\"").Append(Metrics.Sans).Append("\" stroke-linejoin=\"round\">\n");
        text.Append("<title id=\"t\">").Append(Fmt.Escape(_title)).Append("</title>\n");
        text.Append("<desc id=\"d\">").Append(Fmt.Escape(_description)).Append("</desc>\n");
        return text.Append(_body).Append("</svg>\n").ToString();
    }

    private void Paint(string? fill, string? stroke, double strokeWidth, string? dash = null)
    {
        _body.Append(" fill=\"").Append(fill ?? "none").Append('"');
        if (stroke is not null)
        {
            _body.Append(" stroke=\"").Append(stroke).Append('"');
            if (strokeWidth != 1)
            {
                _body.Append(" stroke-width=\"").Append(Fmt.N(strokeWidth)).Append('"');
            }

            if (dash is not null)
            {
                _body.Append(" stroke-dasharray=\"").Append(dash).Append('"');
            }
        }
    }
}
