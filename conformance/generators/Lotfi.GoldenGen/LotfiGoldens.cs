using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Lotfi.IO;

namespace Lotfi.Conformance;

/// <summary>
/// Writes <c>conformance/golden/lotfi-*.json</c>: Lotfi's own results (exact or automatic integration) for a
/// representative set of <c>.fll</c> models, which pin the C++ port to the C# reference. Deterministic: the inputs come
/// from a fixed grid and a seeded generator, and no environment detail is written, so a re-run on the same machine
/// rewrites identical files.
/// </summary>
internal static class LotfiGoldens
{
    /// <summary>The relative tolerance: <c>|Δ| ≤ 1e-12 · max(1, |expected|)</c>.</summary>
    public const double Tolerance = 1e-12;

    private static readonly LotfiSuite[] Suites =
    [
        // Mamdani, exact pipeline -----------------------------------------------------------------------------------
        Mamdani("lotfi-tipper-centroid", "models/tipper.fll", "exact", "Tipper: Minimum/Maximum, centroid of the exact aggregated set.", ["mamdani", "centroid", "exact"], extra: TipperBreakpoints()),
        Mamdani("lotfi-tipper-bisector", "models/generated/tipper.bisector-1000.fll", "exact", "Tipper: exact bisector (gap midpoint when the half area ends on a zero-membership gap).", ["mamdani", "bisector", "exact", "bisector-gap"], extra: TipperBreakpoints()),
        Mamdani("lotfi-tipper-mom", "models/generated/tipper.mom-1000.fll", "exact", "Tipper: exact mean of maxima (length-weighted over plateaus).", ["mamdani", "mean-of-maximum", "exact"], extra: TipperBreakpoints()),
        Mamdani("lotfi-tipper-som", "models/generated/tipper.som-1000.fll", "exact", "Tipper: exact smallest of maxima.", ["mamdani", "smallest-of-maximum", "exact"], extra: TipperBreakpoints()),
        Mamdani("lotfi-tipper-lom", "models/generated/tipper.lom-1000.fll", "exact", "Tipper: exact largest of maxima.", ["mamdani", "largest-of-maximum", "exact"], extra: TipperBreakpoints()),
        Mamdani("lotfi-tipper-prodimp", "models/generated/tipper.centroid-1000.prodimp.fll", "exact", "Tipper with AlgebraicProduct implication (scaled terms), exact centroid.", ["mamdani", "centroid", "product-implication", "exact"], extra: TipperBreakpoints()),
        Mamdani("lotfi-fan", "models/fan.fll", "exact", "Fan controller, Minimum/Maximum, exact centroid; no rule fires in a corner (NaN default).", ["mamdani", "centroid", "exact", "no-rule-fires"]),
        Mamdani("lotfi-fan-ops-a", "models/generated/fan.ops-a.fll", "exact", "Fan controller: AlgebraicProduct/AlgebraicSum antecedents, AlgebraicProduct implication, Maximum aggregation, exact.", ["mamdani", "centroid", "product-implication", "exact"]),
        Mamdani("lotfi-fan-ops-b", "models/generated/fan.ops-b.fll", "exact", "Fan controller: BoundedDifference implication with BoundedSum aggregation, exact.", ["mamdani", "centroid", "bounded-difference-implication", "bounded-sum-aggregation", "exact"]),
        Mamdani("lotfi-fan-ops-c", "models/generated/fan.ops-c.fll", "exact", "Fan controller: DrasticProduct/DrasticSum antecedents, Minimum implication with UnboundedSum aggregation, exact.", ["mamdani", "centroid", "unbounded-sum-aggregation", "exact"]),
        Mamdani("lotfi-fan-ops-g", "models/generated/fan.ops-g.fll", "exact", "Fan controller: Minimum/Maximum antecedents, AlgebraicProduct implication, Maximum aggregation, exact.", ["mamdani", "centroid", "product-implication", "exact"]),
        Mamdani("lotfi-npc-brain", "models/npc_brain.fll", "exact", "Three outputs: Maximum+Centroid, BoundedSum+Bisector, Maximum+LargestOfMaximum over Rectangles (jumps); hedges, weights, parentheses.", ["mamdani", "multiple-outputs", "bounded-sum-aggregation", "bisector", "largest-of-maximum", "rectangle", "hedges", "exact"], grid: 5, random: 60),
        Mamdani("lotfi-default-lock", "models/default_lock.fll", "exact", "Defaults (42, NaN, 150 clamped by lock-range, -20), lock-range on an input, coverage gaps; exact.", ["mamdani", "default-value", "lock-range", "no-rule-fires", "exact"]),
        Mamdani("lotfi-unicode", "models/restauracja.fll", "exact", "Polish identifiers and a weighted rule; exact centroid.", ["mamdani", "unicode-identifiers", "rule-weight", "exact"], extra: TipperBreakpoints()),
        Mamdani("lotfi-product-sum", "models/lotfi/product_sum.fll", "exact", "Original model: AlgebraicProduct implication with UnboundedSum aggregation (the set can exceed 1); centroid, bisector and mean of maxima.", ["mamdani", "product-implication", "unbounded-sum-aggregation", "centroid", "bisector", "mean-of-maximum", "infinite-shoulders", "exact"]),
        Mamdani("lotfi-lukasiewicz", "models/lotfi/lukasiewicz_boundedsum.fll", "exact", "Original model: BoundedDifference implication with BoundedSum aggregation; infinite shoulder, Rectangle with height, Discrete, vertical edge, term beyond the range; empty implied sets give the default.", ["mamdani", "bounded-difference-implication", "bounded-sum-aggregation", "centroid", "bisector", "smallest-of-maximum", "largest-of-maximum", "rectangle", "discrete", "exact"]),
        Mamdani("lotfi-unity-npc-brain", "../unity/net.qorion.lotfi/Samples~/NpcBrain/Resources/npc-brain.fll", "auto", "The showcase brain of the Unity and Unreal samples (single-sourced in the Unity package; its outputs carry '# lotfi: integration Auto'): three inputs, two outputs, hedged and three-proposition rules; all terms are piecewise-linear, so Auto integrates exactly.", ["mamdani", "centroid", "multiple-outputs", "hedges", "lock-range", "auto", "showcase"], grid: 7, random: 60),
        Mamdani("lotfi-edge-cases", "models/lotfi/edge_cases.fll", "exact", "Original model: twin plateaus (mean of maxima), a bisector on a gap, terms cut by the range, zero-area sets (default), a clamped default.", ["mamdani", "mean-of-maximum", "bisector-gap", "zero-area", "lock-range", "exact"], grid: 81, random: 40, extra: [.. new[] { 4.0, 4.5, 5.0, 5.5, 6.0 }.Select(x => ("breakpoint", new[] { x }))]),

        // Mamdani, automatic integration ----------------------------------------------------------------------------
        Mamdani("lotfi-thermostat-auto", "models/thermostat.fll", "auto", "Smooth output terms (Gaussian, PiShape, Bell, SigmoidDifference) with Minimum/Maximum: Auto integrates their piecewise-linear interpolants exactly.", ["mamdani", "centroid", "smooth-output-terms", "auto"], grid: 11),
        Mamdani("lotfi-smooth-auto", "models/lotfi/smooth_auto.fll", "auto", "Original model: every smooth output term type, AlgebraicProduct implication, Maximum and BoundedSum aggregation; Auto interpolants, centroid, bisector, largest of maxima.", ["mamdani", "smooth-output-terms", "product-implication", "bounded-sum-aggregation", "auto"]),
        Mamdani("lotfi-fan-ops-d-auto", "models/generated/fan.ops-d.fll", "auto", "EinsteinProduct implication with NormalizedSum aggregation have no exact form: Auto falls back to Midpoint(1024) sampling.", ["mamdani", "centroid", "auto", "sampling-fallback"]),
        Mamdani("lotfi-fan-ops-e-auto", "models/generated/fan.ops-e.fll", "auto", "AlgebraicSum aggregation has no exact form: Auto falls back to Midpoint(1024) sampling.", ["mamdani", "centroid", "auto", "sampling-fallback"]),

        // Weighted (Sugeno, Tsukamoto) -------------------------------------------------------------------------------
        Weighted("lotfi-sugeno-const", "models/sugeno_const.fll", "Takagi-Sugeno, constant consequents: WeightedAverage / WeightedSum over every fired consequent, defaults, lock-range.", ["sugeno", "constant", "weighted-average", "weighted-sum", "no-rule-fires"]),
        Weighted("lotfi-sugeno-linear", "models/sugeno_linear.fll", "Takagi-Sugeno, linear consequents, lock-range on the weighted sum.", ["sugeno", "linear", "weighted-average", "weighted-sum", "no-rule-fires"]),
        Weighted("lotfi-tsukamoto-valve", "models/tsukamoto_valve.fll", "Tsukamoto: ZShape, SShape and Ramp inverses.", ["tsukamoto", "zshape", "sshape", "ramp", "no-rule-fires"], grid: 11),
        Weighted("lotfi-tsukamoto-smooth", "models/tsukamoto_smooth.fll", "Tsukamoto: Sigmoid, Concave and Ramp inverses.", ["tsukamoto", "sigmoid", "concave", "ramp"], grid: 21),
        Weighted("lotfi-tsukamoto-heights", "models/lotfi/tsukamoto_heights.fll", "Original model: Tsukamoto inverses of terms with height below 1, degrees beyond the height, asymptotic shapes mapped to range ends; default and lock-range.", ["tsukamoto", "term-heights", "sigmoid", "concave", "weighted-sum", "no-rule-fires"]),

        // Probes: membership functions, hedges, operators -------------------------------------------------------------
        Probe("lotfi-terms", "models/generated/probe_terms.fll", "Membership of every term type (18 types, several heights) at x, including outside the range (Discrete keeps its end values).", ["membership-functions", "term-heights", "out-of-range-input"]),
        Probe("lotfi-hedges", "models/generated/probe_hedges.fll", "Hedges not, very, somewhat, extremely, seldom and chains.", ["hedges", "hedge-chains"]),
        .. new[] { "minmax", "algebraic", "bounded", "drastic", "einstein", "hamacher", "nilpotent", "min-normalizedsum", "min-unboundedsum" }
            .Select(key => Weighted($"lotfi-logic-{key}", $"models/generated/probe_logic.{key}.fll", $"Antecedent probe ({key}): precedence, parentheses, chains, hedges and weights.", ["conjunction", "disjunction", "precedence", "rule-weight"], grid: 5, random: 60, outOfRange: false)),
    ];

    /// <summary>Writes every Lotfi golden file.</summary>
    /// <param name="data">The conformance folder.</param>
    /// <param name="log">Receives one line per suite.</param>
    public static void Write(ConformanceData data, TextWriter log)
    {
        var version = typeof(FuzzySystem).Assembly.GetName().Version!;
        foreach (var spec in Suites)
        {
            var path = Path.Combine(data.Root, spec.Model.Replace('/', Path.DirectorySeparatorChar));
            var text = File.ReadAllText(path);
            var system = FllFormat.Read(text, new FllReadOptions { Integration = spec.Integration switch { "exact" => Integration.Exact, "auto" => Integration.Auto, _ => null } });
            var inputs = Inputs(spec, system);
            var cases = new List<(string Tag, double[] In, double[] Out)>();
            foreach (var (tag, vector) in inputs)
            {
                cases.Add((tag, vector, system.Evaluate(vector).Values.ToArray()));
            }

            var file = Path.Combine(data.GoldenFolder, spec.Name + ".json");
            File.WriteAllText(file, Json(spec, system, $"{version.Major}.{version.Minor}.{version.Build}", cases), new UTF8Encoding(false));
            log.WriteLine($"{spec.Name}: {cases.Count} cases");
        }
    }

    // ------------------------------------------------------------------------------------------------------------
    // Suite definitions.
    // ------------------------------------------------------------------------------------------------------------

    private static LotfiSuite Mamdani(string name, string model, string integration, string description, string[] features, int grid = 0, int random = 40, (string, double[])[]? extra = null) =>
        new(name, model, integration, description, features, grid, random, OutOfRange: true, extra ?? []);

    private static LotfiSuite Weighted(string name, string model, string description, string[] features, int grid = 0, int random = 40, bool outOfRange = true) =>
        new(name, model, "none", description, features, grid, random, outOfRange, []);

    private static LotfiSuite Probe(string name, string model, string description, string[] features) =>
        new(name, model, "none", description, features, Grid: 81, Random: 60, OutOfRange: true, [.. new[] { -5.0, -0.5, 10.5, 15.0 }.Select(x => ("oor", new[] { x }))]);

    private static (string, double[])[] TipperBreakpoints() =>
        [.. new[] { 0.0, 2, 4, 5, 6, 8, 10 }.SelectMany(s => new[] { 0.0, 5, 10 }.Select(f => ("breakpoint", new[] { s, f })))];

    // ------------------------------------------------------------------------------------------------------------
    // Inputs: grid (both ends), seeded random points rounded to 6 decimals, {min, mid, max} edges, suite extras and one
    // input at a time 10 % outside its range. Duplicates are dropped (first tag wins).
    // ------------------------------------------------------------------------------------------------------------

    private static List<(string Tag, double[] Vector)> Inputs(LotfiSuite spec, FuzzySystem system)
    {
        var ranges = system.Inputs.Select(v => (v.Min, v.Max)).ToArray();
        var grid = spec.Grid > 0 ? spec.Grid : ranges.Length switch { 1 => 41, 2 => 9, _ => 5 };
        var cases = new List<(string, double[])>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        void Add(string tag, double[] vector)
        {
            if (seen.Add(string.Join(",", vector.Select(v => v.ToString("R", CultureInfo.InvariantCulture)))))
            {
                cases.Add((tag, vector));
            }
        }

        foreach (var vector in Product(ranges.Select(r => Linspace(r.Min, r.Max, grid)).ToArray()))
        {
            Add("grid", vector);
        }

        var random = new SplitMix64(Fnv1a(spec.Name));
        for (var i = 0; i < spec.Random; i++)
        {
            Add("random", ranges.Select(r => Math.Round(r.Min + ((r.Max - r.Min) * random.NextDouble()), 6)).ToArray());
        }

        foreach (var vector in Product(ranges.Select(r => new[] { r.Min, 0.5 * (r.Min + r.Max), r.Max }).ToArray()))
        {
            Add("edge", vector);
        }

        foreach (var (tag, vector) in spec.Extra)
        {
            Add(tag, vector);
        }

        if (spec.OutOfRange && system.Inputs.All(v => v.OutOfRange != OutOfRangePolicy.Throw))
        {
            for (var i = 0; i < ranges.Length; i++)
            {
                foreach (var value in new[] { ranges[i].Min - (0.1 * (ranges[i].Max - ranges[i].Min)), ranges[i].Max + (0.1 * (ranges[i].Max - ranges[i].Min)) })
                {
                    var vector = ranges.Select(r => 0.5 * (r.Min + r.Max)).ToArray();
                    vector[i] = value;
                    Add("oor", vector);
                }
            }
        }

        return cases;
    }

    private static double[] Linspace(double lo, double hi, int n) =>
        n == 1 ? [lo] : [.. Enumerable.Range(0, n).Select(i => lo + ((hi - lo) * i / (n - 1)))];

    private static IEnumerable<double[]> Product(double[][] axes)
    {
        var index = new int[axes.Length];
        while (true)
        {
            yield return axes.Select((axis, i) => axis[index[i]]).ToArray();
            var k = axes.Length - 1;
            while (k >= 0 && ++index[k] == axes[k].Length)
            {
                index[k--] = 0;
            }

            if (k < 0)
            {
                yield break;
            }
        }
    }

    private static ulong Fnv1a(string text)
    {
        var hash = 14695981039346656037UL;
        foreach (var b in Encoding.UTF8.GetBytes(text))
        {
            hash = (hash ^ b) * 1099511628211UL;
        }

        return hash;
    }

    // ------------------------------------------------------------------------------------------------------------
    // JSON in the layout of the Python generators (common.write_golden): one case per line, 17 significant digits.
    // ------------------------------------------------------------------------------------------------------------

    private static string Json(LotfiSuite spec, FuzzySystem system, string version, List<(string Tag, double[] In, double[] Out)> cases)
    {
        var resolution = spec.Integration == "auto" ? Integration.Auto.Resolution : 0;
        var notes = new List<string>
        {
            "Generated by the C# reference implementation (generators/Lotfi.GoldenGen); compare with toleranceMode relative: |actual - expected| <= tolerance * max(1, |expected|).",
            spec.Integration switch
            {
                "exact" => "Read the model with Integration.Exact for every integral defuzzifier (FllReadOptions.Integration); the model's resolution numbers do not apply.",
                "auto" => "Read the model with Integration.Auto for every integral defuzzifier (FllReadOptions.Integration).",
                _ => "Weighted defuzzifiers: no integration.",
            },
        };
        var text = new StringBuilder();
        text.Append("{\n");
        text.Append(CultureInfo.InvariantCulture, $"  \"suite\": {Quote(spec.Name)},\n");
        text.Append(CultureInfo.InvariantCulture, $"  \"reference\": {{\"tool\": \"lotfi\", \"version\": {Quote(version)}, \"generator\": \"generators/Lotfi.GoldenGen\", \"environment\": \"C# reference implementation\"}},\n");
        text.Append(CultureInfo.InvariantCulture, $"  \"model\": {{\"path\": {Quote(spec.Model)}, \"format\": \"fll\"}},\n");
        text.Append(CultureInfo.InvariantCulture, $"  \"integration\": {{\"kind\": {Quote(spec.Integration)}, \"resolution\": {resolution}}},\n");
        text.Append("  \"tolerance\": 1e-12,\n");
        text.Append("  \"toleranceMode\": \"relative\",\n");
        text.Append(CultureInfo.InvariantCulture, $"  \"description\": {Quote(spec.Description)},\n");
        text.Append(CultureInfo.InvariantCulture, $"  \"features\": [{string.Join(", ", spec.Features.Select(Quote))}],\n");
        text.Append(CultureInfo.InvariantCulture, $"  \"notes\": [{string.Join(", ", notes.Select(Quote))}],\n");
        text.Append(CultureInfo.InvariantCulture, $"  \"inputs\": [{string.Join(", ", system.Inputs.Select(v => Quote(v.Name)))}],\n");
        text.Append(CultureInfo.InvariantCulture, $"  \"outputs\": [{string.Join(", ", system.Outputs.Select(v => Quote(v.Name)))}],\n");
        text.Append("  \"cases\": [\n");
        for (var i = 0; i < cases.Count; i++)
        {
            var (tag, input, output) = cases[i];
            text.Append(CultureInfo.InvariantCulture, $"    {{\"in\": [{string.Join(", ", input.Select(Number))}], \"out\": [{string.Join(", ", output.Select(Number))}], \"tag\": {Quote(tag)}}}");
            text.Append(i + 1 < cases.Count ? ",\n" : "\n");
        }

        text.Append("  ]\n}\n");
        return text.ToString();
    }

    /// <summary>17 significant digits like Python's <c>format(x, ".17g")</c>; NaN is <c>null</c>.</summary>
    private static string Number(double value)
    {
        if (double.IsNaN(value))
        {
            return "null";
        }

        if (double.IsInfinity(value))
        {
            throw new InvalidOperationException("Infinite values cannot be stored in a golden file.");
        }

        var text = value.ToString("G17", CultureInfo.InvariantCulture).Replace('E', 'e');
        return text == "-0" ? "0" : text;
    }

    private static string Quote(string text)
    {
        var quoted = new StringBuilder("\"");
        foreach (var c in text)
        {
            _ = c switch
            {
                '"' => quoted.Append("\\\""),
                '\\' => quoted.Append("\\\\"),
                '\n' => quoted.Append("\\n"),
                '\r' => quoted.Append("\\r"),
                '\t' => quoted.Append("\\t"),
                < ' ' => quoted.Append(CultureInfo.InvariantCulture, $"\\u{(int)c:x4}"),
                _ => quoted.Append(c),
            };
        }

        return quoted.Append('"').ToString();
    }

    /// <summary>One Lotfi golden suite.</summary>
    private sealed record LotfiSuite(string Name, string Model, string Integration, string Description, string[] Features, int Grid, int Random, bool OutOfRange, (string Tag, double[] Vector)[] Extra);

    /// <summary>SplitMix64: a small, fully specified generator, so the inputs do not depend on the .NET version.</summary>
    private sealed class SplitMix64(ulong seed)
    {
        private ulong _state = seed;

        public double NextDouble()
        {
            var z = _state += 0x9E3779B97F4A7C15UL;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            z ^= z >> 31;
            return (z >> 11) * (1.0 / (1UL << 53));
        }
    }
}
