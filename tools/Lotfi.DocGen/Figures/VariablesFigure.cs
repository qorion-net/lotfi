namespace Lotfi.DocGen;

/// <summary>
/// The tipper's three linguistic variables as small multiples: membership functions as 1.5 px lines in series colours
/// over their tints, each term named directly. Colours follow the rules (see <see cref="TipperModel.Colours"/>).
/// </summary>
internal static class VariablesFigure
{
    private const double Width = 760;
    private const double Height = 214;
    private const double PlotWidth = 200;
    private const double Gap = 44;
    private const double Top = 46.5;
    private const double PlotHeight = 118;

    public static string Render(Theme theme, List<string> problems)
    {
        var system = TipperModel.Build();
        var colours = TipperModel.Colours(system);
        var svg = new Svg(
            Width,
            Height,
            "The tipper's linguistic variables",
            "Three panels: service (Gaussian terms poor, good, excellent on 0 to 10), food (trapezoid terms rancid and delicious on 0 to 10) and tip (triangular terms cheap, average, generous on 0 to 30), membership from 0 to 1.");

        var variables = new (Variable Variable, string Title, double Step)[]
        {
            (system.Inputs["service"], "service", 5),
            (system.Inputs["food"], "food", 5),
            (system.Outputs["tip"], "tip (%)", 10),
        };
        for (var i = 0; i < variables.Length; i++)
        {
            var (variable, title, step) = variables[i];
            var left = 58.5 + (i * (PlotWidth + Gap));
            var ax = new Axes(svg, theme, left, Top, PlotWidth, PlotHeight, variable.Min, variable.Max, 0, 1);
            ax.Letter(((char)('a' + i)).ToString(), i == 0 ? 12 : left - 22, 24);

            var curves = variable.Terms.Select(t => Sets.Extend(Sets.Curve(t.Function, variable.Min, variable.Max), variable.Min, variable.Max)).ToList();
            for (var k = 0; k < curves.Count; k++)
            {
                ax.Area(curves[k], theme.Tint(colours[(variable.Name, variable.Terms[k].Name)]));
            }

            for (var k = 0; k < curves.Count; k++)
            {
                ax.Line(Sets.Trim(curves[k]), theme.Series[colours[(variable.Name, variable.Terms[k].Name)]]);
            }

            ax.Spines();
            ax.XTicks(Sets.Steps(variable.Min, variable.Max, step));
            ax.YTicks([0, 0.5, 1], i == 0 ? Fmt.N : _ => null);
            ax.XTitle(title);
            if (i == 0)
            {
                ax.YTitle("membership", 38);
            }

            // Each term named over its peak (the middle of its plateau), kept inside the panel.
            for (var k = 0; k < curves.Count; k++)
            {
                var top = curves[k].Max(p => p.Y);
                var peak = curves[k].Where(p => p.Y >= top - 1e-9).Average(p => p.X);
                Axes.LineLabel(svg, theme, ax.X(peak), ax.Y(top) - 8, theme.Series[colours[(variable.Name, variable.Terms[k].Name)]], variable.Terms[k].Name, ax.Left, ax.Right);
            }
        }

        problems.AddRange(svg.LayoutProblems().Select(p => "tipper-variables: " + p));
        return svg.ToString();
    }
}
