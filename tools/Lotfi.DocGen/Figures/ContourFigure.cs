namespace Lotfi.DocGen;

/// <summary>
/// The tipper's response surface as a filled contour plot: at most seven bands of the sequential ramp, thin ink contour
/// lines with a few inline level labels, a labelled colour bar, and the worked example (3, 8) as an open circle with
/// its value. Every value is the library's output at a grid node.
/// </summary>
internal static class ContourFigure
{
    private const double Width = 760;
    private const double Height = 370;
    private const double Side = 300;
    private const double Left = 210.5;
    private const double Top = 16.5;
    private const int Cells = 100;
    private const double LabelSize = 10.5;

    private static readonly Lazy<ResponseSurface> Surface = new(() => ResponseSurface.Compute(Cells));

    public static string Render(Theme theme, List<string> problems)
    {
        var surface = Surface.Value;
        var answer = surface.At(TipperModel.Service, TipperModel.Food);
        var levels = Levels(surface.Min, surface.Max);
        var ramp = theme.Ramp(levels.Length + 1);
        var svg = new Svg(
            Width,
            Height,
            "Response surface of the tipper",
            $"Filled contour plot of the tip over service (horizontal, 0 to 10) and food (vertical, 0 to 10), from {Fmt.F(surface.Min, "0.0")} to {Fmt.F(surface.Max, "0.0")} percent, with contour lines at {string.Join(", ", levels.Select(Fmt.N))}; service {Fmt.N(TipperModel.Service)}, food {Fmt.N(TipperModel.Food)} is marked at {Fmt.F(answer, "0.000")}.");
        var ax = new Axes(svg, theme, Left, Top, Side, Side, 0, 10, 0, 10);

        (double X, double Y) Map((double X, double Y) g) => (ax.Left + (g.X / Cells * Side), ax.Bottom - (g.Y / Cells * Side));
        (double X, double Y)[] corners = [(ax.Left, ax.Bottom), (ax.Right, ax.Bottom), (ax.Right, ax.Top), (ax.Left, ax.Top)];

        // Bands: the lowest fills the window, each higher one is the region above its level, painted over it.
        svg.Path(PathData.FromPoints(corners, close: true), ramp[0]);
        var lines = new List<(double Level, List<List<(double X, double Y)>> Polylines)>();
        for (var k = 0; k < levels.Length; k++)
        {
            var contours = Contours.Trace(surface.Values, levels[k])
                .Select(c => c with { Points = Axes.Simplify([.. c.Points.Select(Map)]) })
                .ToList();
            var region = new PathData();
            foreach (var ring in Contours.Region(contours, Cells, corners, surface.Values[0, 0] > levels[k]))
            {
                region.Polyline(ring).Close();
            }

            svg.Path(region, ramp[k + 1], evenOdd: true);
            lines.Add((levels[k], contours.Select(c => c.Points).ToList()));
        }

        // The worked example's label goes where no contour line passes; then a few level labels, cut into their lines.
        var marker = ax.P(TipperModel.Service, TipperModel.Food);
        var value = Fmt.F(answer, "0.000");
        (double X, double Y, Anchor Anchor)[] spots =
        [
            (marker.X + 7, marker.Y + 4, Anchor.Start),
            (marker.X - 7, marker.Y + 4, Anchor.End),
            (marker.X, marker.Y - 8, Anchor.Middle),
            (marker.X, marker.Y + 16, Anchor.Middle),
        ];
        var (vx, vy, vAnchor) = spots.FirstOrDefault(c => !Crosses(Svg.Measure(c.X, c.Y, value, 11, c.Anchor).Inflate(1.5), lines.SelectMany(l => l.Polylines)), spots[0]);
        var placed = new List<Box> { Svg.Measure(vx, vy, value, 11, vAnchor), new Box(marker.X - 4, marker.Y - 4, marker.X + 4, marker.Y + 4) };
        var labels = new List<(double X, double Y, string Text)>();
        foreach (var k in Labelled(levels.Length))
        {
            var others = lines.Where((_, i) => i != k).SelectMany(l => l.Polylines).ToList();
            var line = lines[k].Polylines.MaxBy(p => p.Count)!;
            var text = Fmt.N(levels[k]);
            var middle = line.Count / 2;
            foreach (var i in Enumerable.Range(0, line.Count).OrderBy(i => Math.Abs(i - middle)))
            {
                var box = Svg.Measure(line[i].X, line[i].Y + 3.7, text, LabelSize, Anchor.Middle);
                if (box.Inside(new Box(ax.Left + 6, ax.Top + 6, ax.Right - 6, ax.Bottom - 6)) && !Crosses(box.Inflate(1.5), others) && !placed.Any(p => p.Inflate(6).Overlaps(box)))
                {
                    placed.Add(box);
                    labels.Add((line[i].X, line[i].Y + 3.7, text));
                    break;
                }
            }
        }

        var cuts = labels.Select(l => Svg.Measure(l.X, l.Y, l.Text, LabelSize, Anchor.Middle).Inflate(1.5)).ToList();
        var stroke = new PathData();
        foreach (var polyline in lines.SelectMany(l => l.Polylines))
        {
            foreach (var piece in Cut(polyline, cuts))
            {
                stroke.Polyline(piece);
            }
        }

        svg.Path(stroke, null, theme.Ink, 0.75);
        foreach (var (x, y, text) in labels)
        {
            svg.Text(x, y, text, LabelSize, theme.Ink, Anchor.Middle);
        }

        svg.Circle(marker.X, marker.Y, 3.2, null, theme.Ink, 1.25);
        svg.Text(vx, vy, value, 11, theme.Ink, vAnchor);

        ax.Spines();
        ax.XTicks(Sets.Steps(0, 10, 2));
        ax.YTicks(Sets.Steps(0, 10, 2));
        ax.XTitle("service");
        ax.YTitle("food", 34);

        DrawColourBar(svg, theme, ax, levels, ramp);

        problems.AddRange(svg.LayoutProblems().Select(p => "response-surface: " + p));
        return svg.ToString();
    }

    /// <summary>The colour bar: one equal step per band, ticks at the contour levels, titled with the unit.</summary>
    private static void DrawColourBar(Svg svg, Theme theme, Axes ax, double[] levels, IReadOnlyList<string> ramp)
    {
        const double BarWidth = 12;
        var x = ax.Right + 28;
        var step = ax.Height / ramp.Count;
        for (var k = 0; k < ramp.Count; k++)
        {
            var y0 = ax.Bottom - ((k + 1) * step);
            svg.Path(PathData.FromPoints([(x, y0), (x + BarWidth, y0), (x + BarWidth, y0 + step), (x, y0 + step)], close: true), ramp[k]);
        }

        // A hairline frame, so that the lowest step stays visible where it is close to the page colour.
        svg.Path(PathData.FromPoints([(x, ax.Top), (x + BarWidth, ax.Top), (x + BarWidth, ax.Bottom), (x, ax.Bottom)], close: true), null, theme.Ink, 0.75);

        var ticks = new PathData();
        for (var k = 0; k < levels.Length; k++)
        {
            var y = ax.Bottom - ((k + 1) * step);
            ticks.Move(x + BarWidth, y).Line(x + BarWidth + Axes.Tick, y);
            svg.Text(x + BarWidth + Axes.Tick + 4, y + 4, Fmt.N(levels[k]), Axes.TickSize, theme.Soft);
        }

        svg.Path(ticks, null, theme.Ink);
        svg.Text(x + BarWidth + 46, (ax.Top + ax.Bottom) / 2, "tip (%)", Axes.TitleSize, theme.Ink, Anchor.Middle, angle: -90);
    }

    /// <summary>Contour levels at a round step: the finest of 1, 2, 2.5, 3, 4, 5 that gives at most seven bands.</summary>
    private static double[] Levels(double min, double max)
    {
        foreach (var step in new[] { 1, 2, 2.5, 3, 4, 5 })
        {
            var levels = Sets.Steps(Math.Floor(min / step) * step, Math.Ceiling(max / step) * step, step).Where(l => l > min && l < max).ToArray();
            if (levels.Length + 1 <= 7)
            {
                return levels;
            }
        }

        throw new InvalidOperationException("No contour step gives seven bands or fewer.");
    }

    /// <summary>
    /// The levels that get an inline label: those whose two neighbouring bands both keep ink text at 4.5:1 or better in
    /// both themes, so the light and dark figures label the same lines.
    /// </summary>
    private static IEnumerable<int> Labelled(int count) =>
        Enumerable.Range(0, count).Where(k => Theme.All.All(t => Colour.Contrast(t.Ink, t.Ramp(count + 1)[k]) >= 4.5 && Colour.Contrast(t.Ink, t.Ramp(count + 1)[k + 1]) >= 4.5));

    private static bool Crosses(Box box, IEnumerable<List<(double X, double Y)>> polylines) =>
        polylines.Any(p => p.Zip(p.Skip(1)).Any(s => box.Crosses(s.First.X, s.First.Y, s.Second.X, s.Second.Y)));

    /// <summary>A polyline with the parts inside any of the boxes removed (Liang–Barsky per segment).</summary>
    private static List<List<(double X, double Y)>> Cut(List<(double X, double Y)> polyline, List<Box> boxes)
    {
        var pieces = new List<List<(double X, double Y)>>();
        List<(double X, double Y)>? current = null; // null while inside a box
        for (var i = 0; i + 1 < polyline.Count; i++)
        {
            var (a, b) = (polyline[i], polyline[i + 1]);
            var t = 0.0;
            foreach (var (t0, t1) in boxes.Select(box => box.Clip(a.X, a.Y, b.X, b.Y)).Where(s => s.T0 < s.T1).OrderBy(s => s.T0))
            {
                if (t0 > t)
                {
                    current ??= [Lerp(a, b, t)];
                    current.Add(Lerp(a, b, t0));
                }

                if (current is { Count: > 1 })
                {
                    pieces.Add(current);
                }

                current = null;
                t = Math.Max(t, t1);
            }

            if (t < 1)
            {
                current ??= [Lerp(a, b, t)];
                current.Add(b);
            }
        }

        if (current is { Count: > 1 })
        {
            pieces.Add(current);
        }

        return pieces;

        static (double X, double Y) Lerp((double X, double Y) a, (double X, double Y) b, double t) => (a.X + ((b.X - a.X) * t), a.Y + ((b.Y - a.Y) * t));
    }
}
