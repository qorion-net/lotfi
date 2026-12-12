using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Lotfi.Conformance;

/// <summary>Validates Lotfi's exact results for a suite's model against <see cref="BruteForce"/> on a spread of the suite's cases.</summary>
internal sealed class BruteForceValidation
{
    private readonly List<BruteForceValue> _values = [];

    private BruteForceValidation(GoldenSuite suite) => Suite = suite;

    /// <summary>The suite whose model and inputs were used.</summary>
    public GoldenSuite Suite { get; }

    /// <summary>Every compared value.</summary>
    public IReadOnlyList<BruteForceValue> Values => _values;

    /// <summary>The values outside their bound.</summary>
    public IReadOnlyList<BruteForceValue> Failures => _values.Where(v => !(v.Delta <= v.Bound)).ToList();

    /// <summary>The largest |exact − brute force| per defuzzifier kind.</summary>
    public IReadOnlyDictionary<DefuzzifierKind, double> MaxDelta =>
        _values.GroupBy(v => v.Kind).ToDictionary(g => g.Key, g => g.Max(v => v.Delta));

    /// <summary>
    /// The bound for one value, in brute-force sample spacings <c>h</c>: the midpoint rule is second-order for the
    /// centroid of a piecewise-linear set (a kink inside a cell costs O(h²) of a cell's mass) and the bisector spreads
    /// each cell's mass uniformly, so both are far below <c>h</c>; the maxima are refined by bisection on the membership
    /// function. Bounds: <c>10⁻³h</c> for centroid and maxima, <c>5·10⁻²h</c> for the bisector (about 10⁻⁸ and 10⁻⁶ of
    /// the range at 2·10⁶ samples).
    /// </summary>
    /// <param name="kind">The defuzzifier.</param>
    /// <param name="h">The brute-force sample spacing.</param>
    /// <returns>The bound.</returns>
    public static double Bound(DefuzzifierKind kind, double h) => kind == DefuzzifierKind.Bisector ? 0.05 * h : 1e-3 * h;

    /// <summary>
    /// The part of the error the midpoint samples cannot resolve. A segment of the exact set narrower than one cell
    /// (the ramp of a term clipped at a tiny activation: 1.5·10⁻⁸ reached within 1.5·10⁻⁷) is judged by one sample,
    /// which misjudges that cell's mass by up to the segment's width times its rise. A misjudged mass <c>m</c> moves the
    /// centroid by at most <c>m · range / area</c> and the bisector by at most <c>m / μ(bisector)</c>. 0 when the set
    /// has no such segment, so the bound of <see cref="Bound"/> is unchanged for every other set.
    /// </summary>
    /// <param name="kind">The defuzzifier (the maxima are refined on the membership function: 0).</param>
    /// <param name="set">Lotfi's exact aggregated set.</param>
    /// <param name="h">The brute-force sample spacing.</param>
    /// <param name="range">The output range's width.</param>
    /// <param name="exact">Lotfi's exact result.</param>
    /// <returns>The allowance added to the bound.</returns>
    public static double SubCellAllowance(DefuzzifierKind kind, PiecewiseLinear? set, double h, double range, double exact)
    {
        if (set is null || kind is not (DefuzzifierKind.Centroid or DefuzzifierKind.Bisector))
        {
            return 0;
        }

        ReadOnlySpan<double> x = set.X, y = set.Y;
        var mass = 0.0;
        for (var i = 1; i < x.Length; i++)
        {
            var width = x[i] - x[i - 1];
            if (width > 0 && width < h)
            {
                mass += width * Math.Abs(y[i] - y[i - 1]);
            }
        }

        if (mass == 0)
        {
            return 0;
        }

        var density = kind == DefuzzifierKind.Centroid ? set.Area() / range : set.Evaluate(exact);
        return density > 0 ? mass / density : double.PositiveInfinity;
    }

    /// <summary>Compares exact and brute-force results on up to <paramref name="maxCases"/> evenly spread cases.</summary>
    /// <param name="exact">The suite's model loaded with <see cref="Integration.Exact"/>.</param>
    /// <param name="suite">The suite (its inputs are used).</param>
    /// <param name="maxCases">The number of cases.</param>
    /// <returns>The validation.</returns>
    public static BruteForceValidation Run(FuzzySystem exact, GoldenSuite suite, int maxCases)
    {
        var validation = new BruteForceValidation(suite);
        var brute = new BruteForce(exact);
        var mapping = Mapping.Of(exact, suite);
        var count = Math.Min(maxCases, suite.Cases.Count);
        var results = new BruteForceValue[count][];
        Parallel.For(
            0,
            count,
            () => new double[BruteForce.Samples],
            (k, _, buffer) =>
            {
                var golden = suite.Cases[(int)((long)k * suite.Cases.Count / count)];
                var inputs = new double[exact.Inputs.Count];
                mapping.Arrange(golden.In, inputs);
                results[k] = Compare(exact, brute, golden, inputs, buffer);
                return buffer;
            },
            _ => { });
        foreach (var values in results)
        {
            validation._values.AddRange(values);
        }

        return validation;
    }

    private static BruteForceValue[] Compare(FuzzySystem exact, BruteForce brute, GoldenCase golden, double[] inputs, double[] buffer)
    {
        var explanation = exact.Explain(inputs);
        var values = new BruteForceValue[exact.Outputs.Count];
        for (var o = 0; o < exact.Outputs.Count; o++)
        {
            var variable = exact.Outputs[o];
            var kind = variable.Defuzzifier.Kind;
            var reference = brute.Evaluate(inputs, o, buffer);
            var value = explanation.Outputs[o].Value;
            if (double.IsNaN(reference))
            {
                // No rule fired (or no area): both must give the output default.
                values[o] = new BruteForceValue(golden, variable.Name, kind, value, reference, explanation.Outputs[o].IsDefault ? 0 : double.PositiveInfinity, 0, 0);
                continue;
            }

            if (variable.ClampToRange)
            {
                reference = Math.Min(Math.Max(reference, variable.Min), variable.Max);
            }

            var h = brute.Spacing(o);
            var allowance = SubCellAllowance(kind, explanation.Outputs[o].AggregatedSet, h, variable.Max - variable.Min, value);
            values[o] = new BruteForceValue(golden, variable.Name, kind, value, reference, Math.Abs(value - reference), Bound(kind, h) + allowance, allowance);
        }

        return values;
    }

    /// <summary>A one-line summary.</summary>
    /// <returns>The summary.</returns>
    public string Summary()
    {
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"{Suite.Name}: exact vs brute force ({BruteForce.Samples} midpoint samples) on {_values.Select(v => v.Case.Index).Distinct().Count()} cases, {_values.Count} values;");
        foreach (var (kind, delta) in MaxDelta.OrderBy(p => p.Key))
        {
            text.Append(CultureInfo.InvariantCulture, $" {kind} max |Δ| {Numbers.Short(delta)};");
        }

        return text.ToString().TrimEnd(';') + ".";
    }

    /// <summary>The values outside their bound.</summary>
    /// <returns>The report.</returns>
    public string FailureReport()
    {
        var text = new StringBuilder();
        text.AppendLine(CultureInfo.InvariantCulture, $"{Suite.Name}: {Failures.Count} exact values disagree with the brute-force integration:");
        foreach (var value in Failures.OrderByDescending(v => v.Delta).Take(12))
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"  #{value.Case.Index} ({string.Join(", ", value.Case.In.Select(Numbers.Full))}) -> {value.Output} ({value.Kind}): exact {Numbers.Full(value.Exact)}, brute force {Numbers.Full(value.Reference)}, |Δ| {Numbers.Short(value.Delta)} > {Numbers.Short(value.Bound)}");
        }

        text.Append(Summary());
        return text.ToString();
    }
}

/// <summary>An exact value next to the brute-force value.</summary>
/// <param name="Case">The case.</param>
/// <param name="Output">The output name.</param>
/// <param name="Kind">The defuzzifier.</param>
/// <param name="Exact">Lotfi's exact value.</param>
/// <param name="Reference">The brute-force value (NaN when nothing fired).</param>
/// <param name="Delta">|exact − brute force| (for "nothing fired": 0 when Lotfi used the default, else +∞).</param>
/// <param name="Bound">The allowed difference.</param>
/// <param name="Allowance">The part of <paramref name="Bound"/> for segments narrower than one brute-force cell (see <see cref="BruteForceValidation.SubCellAllowance"/>).</param>
internal sealed record BruteForceValue(GoldenCase Case, string Output, DefuzzifierKind Kind, double Exact, double Reference, double Delta, double Bound, double Allowance);
