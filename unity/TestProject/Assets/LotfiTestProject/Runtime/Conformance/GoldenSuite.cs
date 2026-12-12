using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace Lotfi.TestProject.Conformance
{
    /// <summary>
    /// One golden file, <c>conformance/golden/&lt;suite&gt;.json</c> (format: <c>docs/design/SPEC.md</c> §4 and
    /// <c>conformance/README.md</c>). Mirrors <c>tests/Lotfi.Conformance.Tests/Harness/GoldenSuite.cs</c> without
    /// System.Text.Json, which Unity does not ship.
    /// </summary>
    public sealed class GoldenSuite
    {
        private GoldenSuite()
        {
        }

        /// <summary>The suite name (the file name without extension).</summary>
        public string Name { get; private set; }

        /// <summary>The tool that produced the numbers (<c>pyfuzzylite</c>, <c>scikit-fuzzy</c>, <c>matlab-fuzzy-logic-toolbox</c>, <c>octave-fuzzy-logic-toolkit</c> or <c>lotfi</c>).</summary>
        public string Tool { get; private set; }

        /// <summary>The model path relative to the conformance folder.</summary>
        public string ModelPath { get; private set; }

        /// <summary><c>fll</c> or <c>fis</c>.</summary>
        public string ModelFormat { get; private set; }

        /// <summary><c>midpoint</c>, <c>riemann</c>, <c>trapezoid</c>, <c>none</c>, <c>exact</c> or <c>auto</c>.</summary>
        public string IntegrationKind { get; private set; }

        /// <summary>The resolution of the integration, or <c>null</c> when the model's own resolutions apply.</summary>
        public int? Resolution { get; private set; }

        /// <summary>Per-output midpoint resolutions recorded by the generator (<c>fl-npc-brain</c>), else empty.</summary>
        public IReadOnlyDictionary<string, int> PerOutputResolution { get; private set; }

        /// <summary>Whether the suite is compared with Lotfi's exact mode (<c>"compare": "exact"</c>).</summary>
        public bool CompareExact { get; private set; }

        /// <summary>The tolerance.</summary>
        public double Tolerance { get; private set; }

        /// <summary>Whether the tolerance is relative: <c>|Δ| ≤ tolerance · max(1, |expected|)</c>.</summary>
        public bool RelativeTolerance { get; private set; }

        /// <summary>Whether the suite documents a behaviour Lotfi deliberately does not share.</summary>
        public bool Informational { get; private set; }

        /// <summary>The input names, in the order of <see cref="GoldenCase.In"/>.</summary>
        public IReadOnlyList<string> Inputs { get; private set; }

        /// <summary>The output names, in the order of <see cref="GoldenCase.Out"/>.</summary>
        public IReadOnlyList<string> Outputs { get; private set; }

        /// <summary>The cases.</summary>
        public IReadOnlyList<GoldenCase> Cases { get; private set; }

        /// <summary>Reads a golden file.</summary>
        /// <param name="name">The suite name.</param>
        /// <param name="json">The file content.</param>
        /// <returns>The suite.</returns>
        /// <exception cref="InvalidDataException">The file does not match the format.</exception>
        public static GoldenSuite Parse(string name, string json)
        {
            var root = (Dictionary<string, object>)Json.Parse(json);
            var suite = new GoldenSuite { Name = (string)root["suite"] };
            if (suite.Name != name)
            {
                throw new InvalidDataException($"The golden file '{name}' names its suite '{suite.Name}'.");
            }

            suite.Tool = (string)((Dictionary<string, object>)root["reference"])["tool"];
            var model = (Dictionary<string, object>)root["model"];
            suite.ModelPath = (string)model["path"];
            suite.ModelFormat = (string)model["format"];

            var integration = (Dictionary<string, object>)root["integration"];
            suite.IntegrationKind = (string)integration["kind"];
            suite.Resolution = integration.TryGetValue("resolution", out var resolution) && resolution is double r ? (int?)checked((int)r) : null;
            var perOutput = new Dictionary<string, int>(StringComparer.Ordinal);
            if (integration.TryGetValue("perOutput", out var outputs) && outputs is Dictionary<string, object> map)
            {
                foreach (var pair in map)
                {
                    perOutput.Add(pair.Key, checked((int)(double)pair.Value));
                }
            }

            suite.PerOutputResolution = perOutput;
            suite.CompareExact = root.TryGetValue("compare", out var compare) && (string)compare == "exact";
            suite.Tolerance = (double)root["tolerance"];
            suite.RelativeTolerance = root.TryGetValue("toleranceMode", out var mode) && (string)mode == "relative";
            var features = Strings(root, "features");
            var notes = Strings(root, "notes");
            suite.Informational = features.Contains("informational") || notes.Exists(n => n.StartsWith("Informational", StringComparison.OrdinalIgnoreCase));
            suite.Inputs = Strings(root, "inputs");
            suite.Outputs = Strings(root, "outputs");

            var cases = new List<GoldenCase>();
            foreach (Dictionary<string, object> item in (List<object>)root["cases"])
            {
                var inputs = Numbers(item["in"]);
                var expected = Numbers(item["out"]);
                var derived = item.TryGetValue("outDerivedX", out var x) ? Numbers(x) : null;
                if (inputs.Length != suite.Inputs.Count || expected.Length != suite.Outputs.Count || (derived != null && derived.Length != expected.Length))
                {
                    throw new InvalidDataException(string.Format(CultureInfo.InvariantCulture, "{0}: case {1} does not match the declared inputs and outputs.", name, cases.Count));
                }

                cases.Add(new GoldenCase(cases.Count, inputs, expected, derived, (string)item["tag"]));
            }

            suite.Cases = cases;
            return suite;
        }

        /// <summary>
        /// The integration a suite asks for, passed to the reader; <c>null</c> keeps the model's own (Sugeno, Tsukamoto,
        /// probes, and per-output resolutions written in the model). Same rules as the .NET conformance tests.
        /// </summary>
        /// <returns>The integration override.</returns>
        public Integration IntegrationOverride()
        {
            if (CompareExact)
            {
                return Integration.Exact;
            }

            switch (IntegrationKind)
            {
                case "midpoint":
                    return Resolution.HasValue ? Integration.Midpoint(Resolution.Value) : null;
                case "riemann":
                    return Integration.Riemann(Resolution ?? throw Missing());
                case "trapezoid":
                    return Integration.Trapezoid(Resolution ?? throw Missing());
                case "exact":
                    return Integration.Exact;
                case "auto":
                    return Integration.Auto;
                case "none":
                case "model":
                    return null;
                default:
                    throw new InvalidDataException($"{Name}: unknown integration kind '{IntegrationKind}'.");
            }
        }

        /// <summary>The value a case is compared with: <c>outDerivedX</c> when present (Octave bisector), else <c>out</c>.</summary>
        /// <param name="golden">The case.</param>
        /// <param name="output">The output index in the suite.</param>
        /// <returns>The expected value (NaN for <c>null</c>).</returns>
        public static double Expected(GoldenCase golden, int output) => golden.OutDerivedX != null ? golden.OutDerivedX[output] : golden.Out[output];

        /// <summary>The allowed |Δ| for an expected value.</summary>
        /// <param name="expected">The expected value.</param>
        /// <returns>The bound.</returns>
        public double Bound(double expected) => RelativeTolerance && !double.IsNaN(expected) ? Tolerance * Math.Max(1.0, Math.Abs(expected)) : Tolerance;

        /// <summary>|expected − actual|; 0 when both are NaN, +∞ when exactly one is.</summary>
        /// <param name="expected">The expected value.</param>
        /// <param name="actual">The actual value.</param>
        /// <returns>The difference.</returns>
        public static double Difference(double expected, double actual) =>
            double.IsNaN(expected) || double.IsNaN(actual)
                ? (double.IsNaN(expected) && double.IsNaN(actual) ? 0.0 : double.PositiveInfinity)
                : Math.Abs(expected - actual);

        private InvalidDataException Missing() => new InvalidDataException($"{Name}: the integration has no resolution.");

        private static List<string> Strings(Dictionary<string, object> root, string name)
        {
            var result = new List<string>();
            if (root.TryGetValue(name, out var array) && array is List<object> items)
            {
                foreach (var item in items)
                {
                    result.Add((string)item);
                }
            }

            return result;
        }

        private static double[] Numbers(object array)
        {
            var items = (List<object>)array;
            var result = new double[items.Count];
            for (var i = 0; i < result.Length; i++)
            {
                result[i] = items[i] is double value ? value : double.NaN;
            }

            return result;
        }
    }

    /// <summary>One case of a golden file.</summary>
    public sealed class GoldenCase
    {
        /// <summary>Creates a case.</summary>
        /// <param name="index">The 0-based position in the file.</param>
        /// <param name="input">The inputs.</param>
        /// <param name="output">The expected outputs (NaN for <c>null</c>).</param>
        /// <param name="outDerivedX">The x derived from Octave's bisector index, or <c>null</c>.</param>
        /// <param name="tag">The case tag.</param>
        public GoldenCase(int index, double[] input, double[] output, double[] outDerivedX, string tag)
        {
            Index = index;
            In = input;
            Out = output;
            OutDerivedX = outDerivedX;
            Tag = tag;
        }

        /// <summary>The 0-based position in the file.</summary>
        public int Index { get; }

        /// <summary>The inputs, in suite order.</summary>
        public double[] In { get; }

        /// <summary>The expected outputs, in suite order (NaN for <c>null</c>).</summary>
        public double[] Out { get; }

        /// <summary>The x derived from Octave's bisector index, or <c>null</c>.</summary>
        public double[] OutDerivedX { get; }

        /// <summary>The case tag (<c>grid</c>, <c>random</c>, <c>edge</c>, <c>breakpoint</c>, <c>oor</c>, <c>nofire</c>, <c>error</c>).</summary>
        public string Tag { get; }
    }
}
