namespace Lotfi.DocGen;

/// <summary>Marker shapes: BRAND.md gives series 1, 2, 3 a filled circle, filled square and open triangle; exact breakpoints are open circles in ink.</summary>
internal enum Marker
{
    Circle,
    Square,
    Triangle,
    Breakpoint,
}

/// <summary>
/// One plot area: a data window mapped (linearly or logarithmically) onto a pixel rectangle, with the furniture of a
/// journal figure — left and bottom spines, outward ticks, tick labels in <c>soft</c>, axis titles in <c>ink</c> —
/// and the data marks BRAND.md specifies.
/// </summary>
internal sealed class Axes
{
    public const double Tick = 4;
    public const double TickSize = 11;
    public const double TitleSize = 12;
    public const double LabelSize = 11;
    public const double DataWidth = 1.5;
    public const double MarkerRadius = 2.6;

    private readonly double _x0;
    private readonly double _x1;
    private readonly double _y0;
    private readonly double _y1;
    private readonly bool _logX;
    private readonly bool _logY;

    public Axes(Svg svg, Theme theme, double left, double top, double width, double height, double xMin, double xMax, double yMin, double yMax, bool logX = false, bool logY = false)
    {
        Svg = svg;
        Theme = theme;
        Left = left;
        Top = top;
        Width = width;
        Height = height;
        _logX = logX;
        _logY = logY;
        _x0 = logX ? Math.Log10(xMin) : xMin;
        _x1 = logX ? Math.Log10(xMax) : xMax;
        _y0 = logY ? Math.Log10(yMin) : yMin;
        _y1 = logY ? Math.Log10(yMax) : yMax;
    }

    public Svg Svg { get; }

    public Theme Theme { get; }

    public double Left { get; }

    public double Top { get; }

    public double Width { get; }

    public double Height { get; }

    public double Right => Left + Width;

    public double Bottom => Top + Height;

    public double X(double value) => Left + (((_logX ? Math.Log10(value) : value) - _x0) / (_x1 - _x0) * Width);

    public double Y(double value) => Bottom - (((_logY ? Math.Log10(value) : value) - _y0) / (_y1 - _y0) * Height);

    public (double X, double Y) P(double x, double y) => (X(x), Y(y));

    public List<(double X, double Y)> Map(IEnumerable<(double X, double Y)> points) => [.. points.Select(p => P(p.X, p.Y))];

    // ------------------------------------------------------------------ furniture

    /// <summary>The left and bottom spines (or the bottom one alone), 1 px ink; no box.</summary>
    public void Spines(bool left = true) =>
        Svg.Path(left ? new PathData().Move(Left, Top).Line(Left, Bottom).Line(Right, Bottom) : new PathData().Move(Left, Bottom).Line(Right, Bottom), null, Theme.Ink);

    /// <summary>Outward ticks under the bottom spine, labelled in <c>soft</c> unless the label is null.</summary>
    public void XTicks(IEnumerable<double> values, Func<double, string?>? label = null, bool decades = false, double tick = Tick)
    {
        var ticks = new PathData();
        foreach (var v in values)
        {
            var x = X(v);
            ticks.Move(x, Bottom).Line(x, Bottom + tick);
            if (decades)
            {
                Svg.Text(x, Bottom + tick + 12.5, "10", TickSize, Theme.Soft, Anchor.Middle, superscript: Exponent(v));
            }
            else if ((label ?? Fmt.N)(v) is { } text)
            {
                Svg.Text(x, Bottom + tick + 12, text, TickSize, Theme.Soft, Anchor.Middle);
            }
        }

        Svg.Path(ticks, null, Theme.Ink);
    }

    /// <summary>Outward ticks left of the left spine, labelled in <c>soft</c>.</summary>
    public void YTicks(IEnumerable<double> values, Func<double, string?>? label = null, bool decades = false)
    {
        var ticks = new PathData();
        foreach (var v in values)
        {
            var y = Y(v);
            ticks.Move(Left, y).Line(Left - Tick, y);
            if (decades)
            {
                Svg.Text(Left - Tick - 4, y + 4, "10", TickSize, Theme.Soft, Anchor.End, superscript: Exponent(v));
            }
            else if ((label ?? Fmt.N)(v) is { } text)
            {
                Svg.Text(Left - Tick - 4, y + 4, text, TickSize, Theme.Soft, Anchor.End);
            }
        }

        Svg.Path(ticks, null, Theme.Ink);
    }

    public void XTitle(string text, double offset = 36) => Svg.Text((Left + Right) / 2, Bottom + offset, text, TitleSize, Theme.Ink, Anchor.Middle);

    public void YTitle(string text, double offset) => Svg.Text(Left - offset, (Top + Bottom) / 2, text, TitleSize, Theme.Ink, Anchor.Middle, angle: -90);

    /// <summary>Horizontal reference lines in <c>grid</c>, where reading values off matters.</summary>
    public void GridY(IEnumerable<double> values)
    {
        var path = new PathData();
        foreach (var v in values)
        {
            path.Move(Left, Y(v)).Line(Right, Y(v));
        }

        Svg.Path(path, null, Theme.Grid, guard: false);
    }

    /// <summary>The panel letter, 14 px bold ink, at the top left outside the plot area.</summary>
    public void Letter(string letter, double x, double y) => Svg.Text(x, y, letter, 14, Theme.Ink, bold: true);

    // ------------------------------------------------------------------ marks

    /// <summary>A data line (data units), 1.5 px, round joins.</summary>
    public void Line(IEnumerable<(double X, double Y)> points, string colour, double width = DataWidth, string? dash = null) =>
        Svg.Path(PathData.FromPoints(Simplify(Map(points))), null, colour, width, dash);

    /// <summary>The flat area between a curve (data units) and the bottom of the window.</summary>
    public void Area(IReadOnlyList<(double X, double Y)> points, string fill)
    {
        var pixels = Simplify(Map(points));
        var path = new PathData().Move(pixels[0].X, Bottom);
        foreach (var (x, y) in pixels)
        {
            path.Line(x, y);
        }

        Svg.Path(path.Line(pixels[^1].X, Bottom).Close(), fill);
    }

    /// <summary>A vertical line at data x from the bottom of the window to data y.</summary>
    public void Vertical(double x, double yTo, string colour, double width = 1, string? dash = null) =>
        Svg.Line(X(x), Bottom, X(x), Y(yTo), colour, width, dash);

    public void Mark(Marker marker, double x, double y, string colour) => Draw(Svg, Theme, marker, X(x), Y(y), colour);

    /// <summary>Draws a marker at a pixel position.</summary>
    public static void Draw(Svg svg, Theme theme, Marker marker, double x, double y, string colour)
    {
        switch (marker)
        {
            case Marker.Circle:
                svg.Circle(x, y, MarkerRadius, colour);
                break;
            case Marker.Square:
                svg.Mark(new PathData().Move(x - 2.2, y - 2.2).Line(x + 2.2, y - 2.2).Line(x + 2.2, y + 2.2).Line(x - 2.2, y + 2.2).Close(), colour);
                break;
            case Marker.Triangle:
                // Large enough to frame a filled square at the same point (Riemann under Trapezoid).
                svg.Mark(new PathData().Move(x, y - 5.6).Line(x + 4.85, y + 2.8).Line(x - 4.85, y + 2.8).Close(), null, colour, 1.1);
                break;
            default:
                svg.Circle(x, y, MarkerRadius, theme.Surface, theme.Ink, 1.2);
                break;
        }
    }

    /// <summary>
    /// A direct label for a line series: a short swatch of the line in its colour, then the name in ink. The group is
    /// centred on <paramref name="x"/> but kept within [<paramref name="min"/>, <paramref name="max"/>].
    /// </summary>
    public static void LineLabel(Svg svg, Theme theme, double x, double baseline, string colour, string text, double min, double max)
    {
        const double Swatch = 10;
        const double Gap = 4;
        var width = Swatch + Gap + Metrics.Width(text, LabelSize);
        var left = Math.Clamp(x - (width / 2), min, max - width);
        svg.Line(left, baseline - 3.5, left + Swatch, baseline - 3.5, colour, 2);
        svg.Text(left + Swatch + Gap, baseline, text, LabelSize, theme.Ink);
    }

    /// <summary>Douglas–Peucker in pixel space: drops vertices that move the line by less than 0.1 px.</summary>
    public static List<(double X, double Y)> Simplify(List<(double X, double Y)> points, double tolerance = 0.1)
    {
        if (points.Count < 3)
        {
            return points;
        }

        var keep = new bool[points.Count];
        keep[0] = keep[^1] = true;
        var stack = new Stack<(int, int)>();
        stack.Push((0, points.Count - 1));
        while (stack.Count > 0)
        {
            var (a, b) = stack.Pop();
            var (ax, ay) = points[a];
            var (bx, by) = points[b];
            var length = Math.Sqrt(((bx - ax) * (bx - ax)) + ((by - ay) * (by - ay)));
            var worst = -1;
            var distance = tolerance;
            for (var i = a + 1; i < b; i++)
            {
                var (px, py) = points[i];
                var d = length == 0
                    ? Math.Sqrt(((px - ax) * (px - ax)) + ((py - ay) * (py - ay)))
                    : Math.Abs(((bx - ax) * (ay - py)) - ((ax - px) * (by - ay))) / length;
                if (d > distance)
                {
                    distance = d;
                    worst = i;
                }
            }

            if (worst >= 0)
            {
                keep[worst] = true;
                stack.Push((a, worst));
                stack.Push((worst, b));
            }
        }

        return [.. points.Where((_, i) => keep[i])];
    }

    private static string Exponent(double value)
    {
        var k = (int)Math.Round(Math.Log10(value));
        return k < 0 ? "−" + Fmt.I(-k) : Fmt.I(k);
    }
}

/// <summary>Helpers that turn library objects into point lists in data units.</summary>
internal static class Sets
{
    /// <summary>A membership function on [min, max]: its exact breakpoints, or a fine interpolant of a smooth curve.</summary>
    public static List<(double X, double Y)> Curve(MembershipFunction function, double min, double max) =>
        Points(function.ToPiecewiseLinear(min, max, function.IsPiecewiseLinear ? 1 : 600));

    public static List<(double X, double Y)> Points(PiecewiseLinear set)
    {
        var points = new List<(double X, double Y)>(set.Count);
        for (var i = 0; i < set.Count; i++)
        {
            points.Add(set[i]);
        }

        return points;
    }

    /// <summary>The set extended with zeros to [min, max] (it is zero outside its breakpoints).</summary>
    public static List<(double X, double Y)> Extend(List<(double X, double Y)> points, double min, double max)
    {
        var result = new List<(double X, double Y)>(points.Count + 4);
        if (points[0].X > min)
        {
            result.Add((min, 0));
            if (points[0].Y > 0)
            {
                result.Add((points[0].X, 0));
            }
        }

        result.AddRange(points);
        if (points[^1].X < max)
        {
            if (points[^1].Y > 0)
            {
                result.Add((points[^1].X, 0));
            }

            result.Add((max, 0));
        }

        return result;
    }

    /// <summary>Drops the zero stretches at both ends so an outline starts and ends at the foot of the shape.</summary>
    public static List<(double X, double Y)> Trim(List<(double X, double Y)> points)
    {
        var start = 0;
        while (start + 1 < points.Count && points[start].Y == 0 && points[start + 1].Y == 0)
        {
            start++;
        }

        var end = points.Count - 1;
        while (end - 1 > start && points[end].Y == 0 && points[end - 1].Y == 0)
        {
            end--;
        }

        return points[start..(end + 1)];
    }

    /// <summary>
    /// The breakpoints that define a piecewise-linear shape: every vertex except the points at the ends of the range
    /// that only continue the neighbouring value (added when the shape is restricted to the range).
    /// </summary>
    public static List<(double X, double Y)> Breakpoints(List<(double X, double Y)> points, double min, double max)
    {
        var result = new List<(double X, double Y)>();
        for (var i = 0; i < points.Count; i++)
        {
            var (x, y) = points[i];
            var continuation = (x <= min && i + 1 < points.Count && points[i + 1].Y == y)
                || (x >= max && i > 0 && points[i - 1].Y == y);
            if (!continuation)
            {
                result.Add((x, y));
            }
        }

        return result;
    }

    /// <summary>Evenly spaced values from <paramref name="from"/> to <paramref name="to"/> inclusive.</summary>
    public static double[] Steps(double from, double to, double step) =>
        [.. Enumerable.Range(0, (int)Math.Round((to - from) / step) + 1).Select(k => from + (k * step))];

    /// <summary>Puts labels at their wanted positions, then pushes them apart to at least <paramref name="gap"/> (one dimension).</summary>
    public static double[] Spread(IReadOnlyList<double> wanted, double gap)
    {
        var order = Enumerable.Range(0, wanted.Count).OrderBy(i => wanted[i]).ToArray();
        var placed = order.Select(i => wanted[i]).ToArray();
        for (var pass = 0; pass < 50; pass++)
        {
            for (var k = 1; k < placed.Length; k++)
            {
                var overlap = gap - (placed[k] - placed[k - 1]);
                if (overlap > 0)
                {
                    placed[k - 1] -= overlap / 2;
                    placed[k] += overlap / 2;
                }
            }
        }

        var result = new double[wanted.Count];
        for (var k = 0; k < order.Length; k++)
        {
            result[order[k]] = placed[k];
        }

        return result;
    }
}
