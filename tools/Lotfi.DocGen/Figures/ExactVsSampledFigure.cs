namespace Lotfi.DocGen;

/// <summary>
/// Exact versus sampled defuzzification. a: the tipper's aggregated output set for service 3, food 8 with its exact
/// breakpoints, the 12 samples a Midpoint(12) scheme integrates instead, and both centroids. b: the largest centroid
/// error of the Midpoint, Riemann and Trapezoid schemes against the number of samples (log–log). Everything is
/// measured with the library as it is.
/// </summary>
internal static class ExactVsSampledFigure
{
    private const double Width = 760;
    private const double Height = 316;
    private const int ShownSamples = 12;

    private static readonly int[] Resolutions = [8, 16, 32, 64, 128, 256, 512, 1024, 2048, 4096];

    // The error study is the same for both themes, so it runs once per process.
    private static readonly Lazy<Study> Result = new(Study.Run);

    /// <summary>The numbers behind the error plot, one line per scheme, for the console.</summary>
    public static string Summary()
    {
        var study = Result.Value;
        var lines = new List<string> { "max |sampled - exact| of the tip at resolutions " + string.Join(", ", Resolutions) };
        lines.AddRange(study.Series.Select(s => $"  {s.Name,-9} " + string.Join("  ", s.Errors.Select(e => Fmt.F(e, "0.0e+00")))));
        lines.Add($"  max |Riemann - Trapezoid| over all inputs and resolutions: {Fmt.F(study.RiemannTrapezoidGap, "0.0e+00")}");
        return string.Join('\n', lines);
    }

    public static string Render(Theme theme, List<string> problems)
    {
        var study = Result.Value;
        if (study.RiemannTrapezoidGap > 1e-9)
        {
            throw new InvalidOperationException($"Riemann and Trapezoid differ by {study.RiemannTrapezoidGap} on the tipper; the figure draws them as one curve.");
        }

        var svg = new Svg(
            Width,
            Height,
            "Exact versus sampled defuzzification",
            $"a: the tipper's aggregated output set for service {Fmt.N(TipperModel.Service)} and food {Fmt.N(TipperModel.Food)} with its {Fmt.I(study.Breakpoints.Count)} exact breakpoints and the {Fmt.I(ShownSamples)} midpoint samples; exact centroid {Fmt.F(study.ExactValue, "0.000")}, midpoint centroid {Fmt.F(study.SampledValue, "0.000")}. b: maximum centroid error of Midpoint, Riemann and Trapezoid sampling against the number of samples, log-log; Riemann and Trapezoid coincide.");

        DrawSet(svg, theme, study);
        DrawErrors(svg, theme, study);

        problems.AddRange(svg.LayoutProblems().Select(p => "exact-vs-sampled: " + p));
        return svg.ToString();
    }

    private static void DrawSet(Svg svg, Theme theme, Study study)
    {
        var tip = study.Tip;
        var ax = new Axes(svg, theme, 58.5, 44.5, 334, 222, tip.Min, tip.Max, 0, 0.6);
        ax.Letter("a", 12, 24);

        ax.Area(study.Outline, theme.Fill);
        ax.Line(study.Outline, theme.Ink);

        foreach (var (x, mu) in study.Samples)
        {
            ax.Vertical(x, mu, theme.Series[0], 1.25);
        }

        // The two centroids run to the top of the window; their labels sit above it, clear of the data.
        ax.Vertical(study.SampledValue, 0.6, theme.Series[0], 1.25, "4 3");
        ax.Vertical(study.ExactValue, 0.6, theme.Ink, 1.25);
        svg.Text(ax.X(study.SampledValue) - 5, ax.Top - 7, $"midpoint {Fmt.F(study.SampledValue, "0.000")}", 10.5, theme.Ink, Anchor.End);
        svg.Text(ax.X(study.ExactValue) + 5, ax.Top - 7, $"exact {Fmt.F(study.ExactValue, "0.000")}", 10.5, theme.Ink);

        foreach (var (x, y) in study.Breakpoints)
        {
            ax.Mark(Marker.Breakpoint, x, y, theme.Ink);
        }

        foreach (var (x, mu) in study.Samples)
        {
            ax.Mark(Marker.Circle, x, mu, theme.Series[0]);
        }

        ax.Spines();
        ax.XTicks(Sets.Steps(tip.Min, tip.Max, 5));
        ax.YTicks(Sets.Steps(0, 0.6, 0.2), v => Fmt.F(v, "0.0"));
        ax.XTitle("tip (%)");
        ax.YTitle("membership", 40);

        // Key, top left inside the window, where the set is low.
        var kx = ax.Left + 14;
        Axes.Draw(svg, theme, Marker.Breakpoint, kx, ax.Top + 8, theme.Ink);
        svg.Text(kx + 9, ax.Top + 12, $"exact breakpoints ({Fmt.I(study.Breakpoints.Count)})", 10.5, theme.Ink);
        Axes.Draw(svg, theme, Marker.Circle, kx, ax.Top + 25, theme.Series[0]);
        svg.Text(kx + 9, ax.Top + 29, $"midpoint samples ({Fmt.I(ShownSamples)})", 10.5, theme.Ink);
    }

    private static void DrawErrors(Svg svg, Theme theme, Study study)
    {
        var errors = study.Series.SelectMany(s => s.Errors).ToArray();
        var floor = Math.Pow(10, Math.Floor(Math.Log10(errors.Min())));
        var ceiling = Math.Pow(10, Math.Ceiling(Math.Log10(errors.Max())));
        var ax = new Axes(svg, theme, 478.5, 44.5, 196, 222, Resolutions[0] / 1.3, Resolutions[^1] * 1.3, floor, ceiling, logX: true, logY: true);
        ax.Letter("b", 424, 24);

        var decades = Enumerable.Range(0, (int)Math.Round(Math.Log10(ceiling / floor)) + 1).Select(k => floor * Math.Pow(10, k)).ToArray();
        ax.GridY(decades.Skip(1));

        // Riemann first, Trapezoid (dashed, open triangles) over it: where they coincide both stay visible.
        var styles = new (string Name, int Series, Marker Marker, string? Dash)[]
        {
            ("Midpoint", 0, Marker.Circle, null),
            ("Riemann", 1, Marker.Square, null),
            ("Trapezoid", 2, Marker.Triangle, "4 3"),
        };
        foreach (var (name, series, marker, dash) in styles)
        {
            var errorsOf = study.Series.Single(s => s.Name == name).Errors;
            var points = Resolutions.Select((n, i) => ((double)n, errorsOf[i])).ToList();
            ax.Line(points, theme.Series[series], dash: dash);
            foreach (var (n, e) in points)
            {
                ax.Mark(marker, n, e, theme.Series[series]);
            }
        }

        ax.Spines();
        ax.XTicks([10, 100, 1000], decades: true);
        ax.YTicks(decades, decades: true);
        ax.XTitle("number of samples");
        ax.YTitle("max |error| (tip %)", 44);

        // Direct labels at the right ends, ink text with the series marker beside it.
        var ends = styles.Select(s => ax.Y(study.Series.Single(x => x.Name == s.Name).Errors[^1])).ToArray();
        var ys = Sets.Spread([.. ends.Select(e => Math.Round(e, 1))], 14);
        for (var i = 0; i < styles.Length; i++)
        {
            Axes.Draw(svg, theme, styles[i].Marker, ax.Right + 14, ys[i], theme.Series[styles[i].Series]);
            svg.Text(ax.Right + 24, ys[i] + 3.8, styles[i].Name, 10.5, theme.Ink);
        }
    }

    /// <summary>Everything computed with the real library for this figure.</summary>
    private sealed class Study
    {
        public required OutputVariable Tip { get; init; }

        /// <summary>The aggregated set, extended with zeros to the range of tip.</summary>
        public required List<(double X, double Y)> Outline { get; init; }

        public required List<(double X, double Y)> Breakpoints { get; init; }

        /// <summary>The Midpoint(12) sample positions and the memberships it integrates.</summary>
        public required List<(double X, double Mu)> Samples { get; init; }

        public required double ExactValue { get; init; }

        public required double SampledValue { get; init; }

        public required List<(string Name, double[] Errors)> Series { get; init; }

        public required double RiemannTrapezoidGap { get; init; }

        public static Study Run()
        {
            var exact = TipperModel.Build();
            TipperModel.VerifiedExact(exact);
            var explanation = TipperModel.Explain(exact);
            var tip = exact.Outputs["tip"];
            var set = explanation.Outputs[0].AggregatedSet!;
            var sampledValue = TipperModel.WithIntegration(exact, Integration.Midpoint(ShownSamples)).Evaluate(("service", TipperModel.Service), ("food", TipperModel.Food)).Value;

            // The samples drawn must be the ones the library integrates: their weighted mean is its answer.
            var dx = (tip.Max - tip.Min) / ShownSamples;
            var samples = Enumerable.Range(0, ShownSamples).Select(i => tip.Min + ((i + 0.5) * dx)).Select(x => (x, set.Evaluate(x))).ToList();
            var check = samples.Sum(s => s.x * s.Item2) / samples.Sum(s => s.Item2);
            if (Math.Abs(check - sampledValue) > 1e-9)
            {
                throw new InvalidOperationException($"The drawn midpoint samples give {check}, the library's Midpoint({ShownSamples}) gives {sampledValue}.");
            }

            // 21 x 21 inputs from 0 to 10 in steps of 0.5.
            var grid = new List<(double Service, double Food)>();
            for (var s = 0; s <= 20; s++)
            {
                for (var f = 0; f <= 20; f++)
                {
                    grid.Add((s * 0.5, f * 0.5));
                }
            }

            var reference = grid.Select(g => exact.Evaluate(("service", g.Service), ("food", g.Food)).Value).ToArray();
            var schemes = new (string Name, Func<int, Integration> Make)[]
            {
                ("Midpoint", Integration.Midpoint),
                ("Riemann", Integration.Riemann),
                ("Trapezoid", Integration.Trapezoid),
            };

            var series = new List<(string Name, double[] Errors)>();
            var values = new Dictionary<string, double[][]>();
            foreach (var (name, make) in schemes)
            {
                var errors = new double[Resolutions.Length];
                values[name] = new double[Resolutions.Length][];
                for (var r = 0; r < Resolutions.Length; r++)
                {
                    var system = TipperModel.WithIntegration(exact, make(Resolutions[r]));
                    values[name][r] = new double[grid.Count];
                    for (var g = 0; g < grid.Count; g++)
                    {
                        var value = system.Evaluate(("service", grid[g].Service), ("food", grid[g].Food)).Value;
                        values[name][r][g] = value;
                        errors[r] = Math.Max(errors[r], Math.Abs(value - reference[g]));
                    }
                }

                series.Add((name, errors));
            }

            var gap = 0.0;
            for (var r = 0; r < Resolutions.Length; r++)
            {
                for (var g = 0; g < grid.Count; g++)
                {
                    gap = Math.Max(gap, Math.Abs(values["Riemann"][r][g] - values["Trapezoid"][r][g]));
                }
            }

            var outline = Sets.Extend(Sets.Points(set), tip.Min, tip.Max);
            return new Study
            {
                Tip = tip,
                Outline = outline,
                Breakpoints = outline,
                Samples = samples,
                ExactValue = explanation.Outputs[0].Value,
                SampledValue = sampledValue,
                Series = series,
                RiemannTrapezoidGap = gap,
            };
        }
    }
}
