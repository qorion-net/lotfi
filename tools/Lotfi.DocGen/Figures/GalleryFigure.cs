namespace Lotfi.DocGen;

/// <summary>
/// The 18 membership-function types as small multiples on a 6 × 3 grid, each on [0, 10] × [0, 1]: the type name above,
/// the curve as a 1.5 px ink line over the neutral fill, a thin axis, and the builder call beneath. The piecewise-linear
/// (exactly integrable) types show their breakpoints as open circles; nothing else marks them.
/// </summary>
internal static class GalleryFigure
{
    private const double Width = 760;
    private const int Columns = 6;
    private const double Margin = 8;
    private const double Pitch = (Width - (2 * Margin)) / Columns;
    private const double PlotWidth = 100;
    private const double PlotHeight = 46;
    private const double FirstRow = 20;
    private const double RowPitch = 112;
    private const double CodeSize = 10;
    private const double CodeLeading = 12.5;

    /// <summary>The characters a code line may hold: one pitch minus 6 px of air, at the monospace reserve of 0.61 em.</summary>
    private static readonly int CodeLimit = (int)Math.Floor((Pitch - 6) / (0.61 * CodeSize));

    private static readonly MembershipFunction[] Items =
    [
        MembershipFunction.Triangle(1, 4, 9),
        MembershipFunction.Trapezoid(1, 3, 6, 9),
        MembershipFunction.Gaussian(5, 1.5),
        MembershipFunction.GaussianProduct(3, 1, 6, 1.5),
        MembershipFunction.Bell(5, 2, 3),
        MembershipFunction.Sigmoid(5, 2),
        MembershipFunction.SigmoidDifference(2, 3, 2, 7),
        MembershipFunction.SigmoidProduct(2, 3, -2, 7),
        MembershipFunction.ZShape(2, 8),
        MembershipFunction.SShape(2, 8),
        MembershipFunction.PiShape(1, 3.5, 6.5, 9),
        MembershipFunction.Ramp(2, 8),
        MembershipFunction.Rectangle(3, 7),
        MembershipFunction.Cosine(5, 6),
        MembershipFunction.Concave(4, 8),
        MembershipFunction.Spike(5, 4),
        MembershipFunction.Binary(5, 10),
        MembershipFunction.Discrete((1, 0), (3, 1), (6, 0.4), (9, 0)),
    ];

    public static string Render(Theme theme, List<string> problems)
    {
        var rows = (Items.Length + Columns - 1) / Columns;
        var calls = Items.Select(f => Wrap(Call(f))).ToList();
        var lastLines = calls.Skip((rows - 1) * Columns).Max(c => c.Count);
        var height = Math.Ceiling(FirstRow + ((rows - 1) * RowPitch) + PlotHeight + 20 + ((lastLines - 1) * CodeLeading) + 3 + Svg.Edge + 6);
        var svg = new Svg(
            Width,
            height,
            "Membership functions in Lotfi",
            $"Small multiples of the {Fmt.I(Items.Length)} membership-function types, each on 0 to 10 with membership 0 to 1, named above and with the builder call beneath; the {Fmt.I(Items.Count(f => f.IsPiecewiseLinear))} piecewise-linear types show their breakpoints as open circles.");

        for (var i = 0; i < Items.Length; i++)
        {
            var x = Margin + ((i % Columns) * Pitch) + 0.5;
            var y = FirstRow + ((i / Columns) * RowPitch);
            DrawSpecimen(svg, theme, Items[i], calls[i], x, y);
        }

        problems.AddRange(svg.LayoutProblems().Select(p => "membership-gallery: " + p));
        return svg.ToString();
    }

    private static void DrawSpecimen(Svg svg, Theme theme, MembershipFunction function, List<string> call, double x, double y)
    {
        svg.Text(x, y, function.TypeName, Axes.LabelSize, theme.Ink);
        var ax = new Axes(svg, theme, x, Math.Round(y + 8) + 0.5, PlotWidth, PlotHeight, 0, 10, 0, 1);
        var points = Sets.Extend(Sets.Curve(function, 0, 10), 0, 10);
        ax.Area(points, theme.Fill);
        ax.Line(Sets.Trim(points), theme.Ink);
        ax.Spines(left: false);
        ax.XTicks([0, 5, 10], _ => null, tick: 3);
        if (function.IsPiecewiseLinear)
        {
            foreach (var (bx, by) in Sets.Breakpoints(Sets.Points(function.ToPiecewiseLinear(0, 10, 1)), 0, 10))
            {
                ax.Mark(Marker.Breakpoint, bx, by, theme.Ink);
            }
        }

        var line = ax.Bottom + 3 + 13;
        foreach (var text in call)
        {
            svg.Text(x, line, text, CodeSize, theme.Soft, mono: true);
            line += CodeLeading;
        }
    }

    /// <summary>The builder call as users write it, from the function's own type name and parameters.</summary>
    private static (string Head, List<string> Arguments) Call(MembershipFunction function)
    {
        var arguments = function is Membership.Discrete discrete
            ? discrete.Points.Select(p => $"({Fmt.N(p.X)}, {Fmt.N(p.Y)})").ToList()
            : function.Parameters.Select(Fmt.N).ToList();
        return ($".{function.TypeName}(", ["name", .. arguments]);
    }

    /// <summary>
    /// Breaks a call into lines of at most <see cref="CodeLimit"/> characters: the head with <c>name,</c> when it fits,
    /// then the arguments, filled greedily and broken only after a comma.
    /// </summary>
    private static List<string> Wrap((string Head, List<string> Arguments) call)
    {
        var lines = new List<string>();
        var first = call.Head + call.Arguments[0] + ",";
        var rest = call.Arguments.Skip(1).ToList();
        if (first.Length <= CodeLimit)
        {
            lines.Add(first);
        }
        else
        {
            lines.Add(call.Head);
            rest.Insert(0, call.Arguments[0]);
        }

        var current = string.Empty;
        for (var i = 0; i < rest.Count; i++)
        {
            var piece = rest[i] + (i == rest.Count - 1 ? ")" : ",");
            var candidate = current.Length == 0 ? piece : current + " " + piece;
            if (candidate.Length > CodeLimit && current.Length > 0)
            {
                lines.Add(current);
                candidate = piece;
            }

            current = candidate;
        }

        lines.Add(current);
        if (lines.Any(l => l.Length > CodeLimit))
        {
            throw new InvalidOperationException($"'{string.Join(' ', lines)}' does not fit {CodeLimit} characters per line.");
        }

        return lines;
    }
}
