namespace Lotfi.DocGen;

/// <summary>
/// The textbook Mamdani figure for service 3, food 8. a: fuzzification — the input terms, the input values and the
/// degrees read off them; b: the tip terms clipped at their rules' activations; c: the aggregated set and its centroid.
/// Every number comes from <see cref="FuzzySystem.Explain(System.ReadOnlySpan{double})"/>; colours follow the rules.
/// </summary>
internal static class InferenceFigure
{
    private const double Width = 760;
    private const double Height = 334;
    private const double Top = 44.5;
    private const double Bottom = 284.5;
    private const double ColumnWidth = 190;
    private const double SmallHeight = 80;

    public static string Render(Theme theme, List<string> problems)
    {
        var system = TipperModel.Build();
        var colours = TipperModel.Colours(system);
        var explanation = TipperModel.Explain(system);
        var output = explanation.Outputs[0];
        var svg = new Svg(
            Width,
            Height,
            "Mamdani inference for service 3 and food 8",
            $"a: service {Fmt.N(TipperModel.Service)} is poor to {D(Degree(explanation, 0, "poor"))} and good to {D(Degree(explanation, 0, "good"))}; food {Fmt.N(TipperModel.Food)} is delicious to {D(Degree(explanation, 1, "delicious"))}. b: the tip terms cheap, average and generous clipped at their rule activations {string.Join(", ", output.Activations.Select(a => D(a.Degree)))}. c: the aggregated set and its centroid, {Fmt.F(output.Value, "0.000")}.");

        DrawInput(svg, theme, colours, explanation.Inputs[0], Top, letter: true);
        DrawInput(svg, theme, colours, explanation.Inputs[1], Bottom - SmallHeight, letter: false);
        svg.Text(18, (Top + Bottom) / 2, "membership", Axes.TitleSize, theme.Ink, Anchor.Middle, angle: -90);
        DrawClipped(svg, theme, colours, output);
        DrawAggregate(svg, theme, output);

        problems.AddRange(svg.LayoutProblems().Select(p => "inference: " + p));
        return svg.ToString();
    }

    private static string D(double value) => Fmt.F(value, "0.000");

    private static double Degree(Explanation explanation, int input, string term) =>
        explanation.Inputs[input].Degrees.Single(d => d.Term.Name == term).Degree;

    private static void DrawInput(Svg svg, Theme theme, Dictionary<(string, string), int> colours, InputExplanation input, double top, bool letter)
    {
        var variable = input.Variable;
        var ax = new Axes(svg, theme, 58.5, top, ColumnWidth, SmallHeight, variable.Min, variable.Max, 0, 1);
        if (letter)
        {
            ax.Letter("a", 12, 24);
        }

        var curves = variable.Terms.Select(t => Sets.Trim(Sets.Extend(Sets.Curve(t.Function, variable.Min, variable.Max), variable.Min, variable.Max))).ToList();
        for (var k = 0; k < curves.Count; k++)
        {
            ax.Line(curves[k], theme.Series[colours[(variable.Name, variable.Terms[k].Name)]]);
        }

        // The input value: a 1 px ink line, and its value as an extra tick label in ink.
        ax.Vertical(input.Value, 1, theme.Ink);
        ax.Spines();
        ax.XTicks(Sets.Steps(variable.Min, variable.Max, 5));
        ax.YTicks([0, 1]);
        svg.Line(ax.X(input.Value), ax.Bottom, ax.X(input.Value), ax.Bottom + Axes.Tick, theme.Ink);
        svg.Text(ax.X(input.Value), ax.Bottom + Axes.Tick + 12, Fmt.N(input.Value), Axes.TickSize, theme.Ink, Anchor.Middle);
        ax.XTitle(variable.Name, 34);

        for (var k = 0; k < curves.Count; k++)
        {
            var high = curves[k].Max(p => p.Y);
            var peak = curves[k].Where(p => p.Y >= high - 1e-9).Average(p => p.X);
            Axes.LineLabel(svg, theme, ax.X(peak), ax.Top - 6, theme.Series[colours[(variable.Name, variable.Terms[k].Name)]], variable.Terms[k].Name, ax.Left, ax.Right);
        }

        // The degrees, where the input line meets each term; vanishing ones (below 0.005) are left out.
        foreach (var degree in input.Degrees.Where(d => d.Degree >= 0.005))
        {
            var (x, y) = ax.P(input.Value, degree.Degree);
            ax.Mark(Marker.Circle, input.Value, degree.Degree, theme.Series[colours[(variable.Name, degree.Term.Name)]]);
            Place(svg, theme, x, y, D(degree.Degree));
        }
    }

    private static void DrawClipped(Svg svg, Theme theme, Dictionary<(string, string), int> colours, OutputExplanation output)
    {
        var tip = output.Variable;
        var ax = new Axes(svg, theme, 300.5, Top, ColumnWidth, Bottom - Top, tip.Min, tip.Max, 0, 1);
        ax.Letter("b", ax.Left - 34, 24);

        var shapes = new List<(List<(double X, double Y)> Full, List<(double X, double Y)> Clipped, int Colour, double Activation)>();
        for (var k = 0; k < tip.Terms.Count; k++)
        {
            var term = tip.Terms[k];
            var activation = output.Activations.Single(a => a.Term.Name == term.Name).Degree;
            var full = Sets.Trim(Sets.Extend(Sets.Curve(term.Function, tip.Min, tip.Max), tip.Min, tip.Max));
            var clipped = Sets.Trim(Sets.Extend(Sets.Points(term.Function.ToPiecewiseLinear(tip.Min, tip.Max, 1).ClipAt(activation)), tip.Min, tip.Max));
            shapes.Add((full, clipped, colours[("tip", term.Name)], activation));
        }

        foreach (var (_, clipped, colour, _) in shapes)
        {
            ax.Area(clipped, theme.Tint(colour));
        }

        foreach (var (full, clipped, colour, _) in shapes)
        {
            ax.Line(full, theme.Series[colour], 1);
            ax.Line(clipped, theme.Series[colour]);
        }

        ax.Spines();
        ax.XTicks(Sets.Steps(tip.Min, tip.Max, 10));
        ax.YTicks([0, 0.5, 1]);
        ax.XTitle("tip (%)", 34);

        for (var k = 0; k < tip.Terms.Count; k++)
        {
            var (full, clipped, colour, activation) = shapes[k];
            var peak = full.MaxBy(p => p.Y).X;
            Axes.LineLabel(svg, theme, ax.X(peak), ax.Top - 6, theme.Series[colour], tip.Terms[k].Name, ax.Left, ax.Right);

            // The activation, inside the clipped shape just under its cut.
            svg.Text(ax.X(peak), ax.Y(activation) + 13, D(activation), 10.5, theme.Ink, Anchor.Middle);
        }
    }

    private static void DrawAggregate(Svg svg, Theme theme, OutputExplanation output)
    {
        var tip = output.Variable;
        var ax = new Axes(svg, theme, 542.5, Top, ColumnWidth, Bottom - Top, tip.Min, tip.Max, 0, 1);
        ax.Letter("c", ax.Left - 34, 24);

        var points = Sets.Extend(Sets.Points(output.AggregatedSet!), tip.Min, tip.Max);
        ax.Area(points, theme.Fill);
        ax.Line(points, theme.Ink);
        ax.Vertical(output.Value, 0.7, theme.Ink, 1.25);

        ax.Spines();
        ax.XTicks(Sets.Steps(tip.Min, tip.Max, 10));
        ax.YTicks([0, 0.5, 1]);
        ax.XTitle("tip (%)", 34);
        svg.Text(ax.X(output.Value) + 5, ax.Y(0.7) + 8, $"centroid {Fmt.F(output.Value, "0.000")}", 10.5, theme.Ink);
    }

    /// <summary>
    /// A number beside a marker, at the free spot nearest to "right of it, level with it": shifted up or down by a few
    /// pixels or moved a little further out before it goes to the left side.
    /// </summary>
    private static void Place(Svg svg, Theme theme, double x, double y, string text)
    {
        var candidates = (
            from side in new[] { 1, -1 }
            from dx in new[] { 6.0, 9, 12 }
            from dy in new[] { 3.8, 1, 6.5, -1.5, 9, -4 }
            orderby side == 1 ? 0 : 1, Math.Abs(dx - 6) + Math.Abs(dy - 3.8)
            select (X: x + (side * dx), Y: y + dy, Anchor: side == 1 ? Anchor.Start : Anchor.End)).ToList();
        var (cx, cy, anchor) = candidates.FirstOrDefault(c => svg.IsClear(Svg.Measure(c.X, c.Y, text, 10.5, c.Anchor)), candidates[0]);
        svg.Text(cx, cy, text, 10.5, theme.Ink, anchor);
    }
}
