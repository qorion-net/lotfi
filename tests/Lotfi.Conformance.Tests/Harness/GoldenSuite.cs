using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Lotfi.Conformance;

/// <summary>One golden file (<c>conformance/golden/&lt;suite&gt;.json</c>, format in SPEC §4 and conformance/README.md).</summary>
internal sealed class GoldenSuite
{
    private GoldenSuite(string name, string file)
    {
        Name = name;
        File = file;
    }

    /// <summary>The suite name (also the file name without extension).</summary>
    public string Name { get; }

    /// <summary>The golden file path.</summary>
    public string File { get; }

    /// <summary>The tool that produced the numbers: <c>pyfuzzylite</c>, <c>scikit-fuzzy</c>, <c>matlab-fuzzy-logic-toolbox</c>, <c>octave-fuzzy-logic-toolkit</c> or <c>lotfi</c>.</summary>
    public string Tool { get; private set; } = string.Empty;

    /// <summary>The version of the tool.</summary>
    public string ToolVersion { get; private set; } = string.Empty;

    /// <summary>The environment the generator ran in, if recorded.</summary>
    public string? Environment { get; private set; }

    /// <summary>The model path relative to the conformance folder, e.g. <c>models/tipper.fll</c>.</summary>
    public string ModelPath { get; private set; } = string.Empty;

    /// <summary><c>fll</c> or <c>fis</c>.</summary>
    public string ModelFormat { get; private set; } = string.Empty;

    /// <summary><c>midpoint</c>, <c>riemann</c>, <c>trapezoid</c>, <c>none</c>, or (Lotfi suites) <c>exact</c> / <c>auto</c>.</summary>
    public string IntegrationKind { get; private set; } = "none";

    /// <summary>The resolution of the integration, or <c>null</c> when the model's own resolutions apply.</summary>
    public int? Resolution { get; private set; }

    /// <summary>Per-output resolutions written by the generator (<c>fl-npc-brain</c>), else empty.</summary>
    public IReadOnlyDictionary<string, int> PerOutputResolution { get; private set; } = new Dictionary<string, int>();

    /// <summary>Whether the suite is to be compared with Lotfi's exact mode (<c>"compare": "exact"</c>).</summary>
    public bool CompareExact { get; private set; }

    /// <summary>The tolerance.</summary>
    public double Tolerance { get; private set; }

    /// <summary>Whether <see cref="Tolerance"/> is relative: <c>|Δ| ≤ tolerance · max(1, |expected|)</c> (Lotfi suites).</summary>
    public bool RelativeTolerance { get; private set; }

    /// <summary>The free-text description.</summary>
    public string Description { get; private set; } = string.Empty;

    /// <summary>The feature tags.</summary>
    public IReadOnlyList<string> Features { get; private set; } = [];

    /// <summary>The generator's notes (tool quirks relevant to the suite).</summary>
    public IReadOnlyList<string> Notes { get; private set; } = [];

    /// <summary>Input variable names, in the order of <see cref="GoldenCase.In"/>.</summary>
    public IReadOnlyList<string> Inputs { get; private set; } = [];

    /// <summary>Output variable names, in the order of <see cref="GoldenCase.Out"/>.</summary>
    public IReadOnlyList<string> Outputs { get; private set; } = [];

    /// <summary>The cases.</summary>
    public IReadOnlyList<GoldenCase> Cases { get; private set; } = [];

    /// <summary>Whether the suite documents a behaviour Lotfi deliberately does not share (<c>informational</c> feature or note).</summary>
    public bool Informational =>
        Features.Contains("informational") || Notes.Any(n => n.StartsWith("Informational", StringComparison.OrdinalIgnoreCase));

    /// <summary>Whether this suite is produced by Lotfi itself (<c>lotfi-*</c>).</summary>
    public bool IsLotfi => Tool == "lotfi";

    /// <summary>Whether the suite exercises integral (Mamdani) defuzzification.</summary>
    public bool IsSampledMamdani => IntegrationKind is "midpoint" or "riemann" or "trapezoid";

    /// <summary>Reads and validates a golden file.</summary>
    /// <param name="file">The path.</param>
    /// <returns>The suite.</returns>
    public static GoldenSuite Load(string file)
    {
        using var document = JsonDocument.Parse(System.IO.File.ReadAllText(file));
        var root = document.RootElement;
        var suite = new GoldenSuite(root.GetProperty("suite").GetString()!, file);
        if (suite.Name != Path.GetFileNameWithoutExtension(file))
        {
            throw new InvalidDataException($"{file}: the suite is named '{suite.Name}', but the file name differs.");
        }

        var reference = root.GetProperty("reference");
        suite.Tool = reference.GetProperty("tool").GetString()!;
        suite.ToolVersion = reference.GetProperty("version").GetString()!;
        suite.Environment = reference.TryGetProperty("environment", out var environment) ? environment.GetString() : null;

        var model = root.GetProperty("model");
        suite.ModelPath = model.GetProperty("path").GetString()!;
        suite.ModelFormat = model.GetProperty("format").GetString()!;

        var integration = root.GetProperty("integration");
        suite.IntegrationKind = integration.GetProperty("kind").GetString()!;
        if (integration.TryGetProperty("resolution", out var resolution) && resolution.ValueKind == JsonValueKind.Number)
        {
            suite.Resolution = resolution.GetInt32();
        }

        if (integration.TryGetProperty("perOutput", out var perOutput))
        {
            suite.PerOutputResolution = perOutput.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetInt32(), StringComparer.Ordinal);
        }

        suite.CompareExact = root.TryGetProperty("compare", out var compare) && compare.GetString() == "exact";
        suite.Tolerance = root.GetProperty("tolerance").GetDouble();
        suite.RelativeTolerance = root.TryGetProperty("toleranceMode", out var mode) && mode.GetString() == "relative";
        suite.Description = root.TryGetProperty("description", out var description) ? description.GetString() ?? string.Empty : string.Empty;
        suite.Features = Strings(root, "features");
        suite.Notes = Strings(root, "notes");
        suite.Inputs = Strings(root, "inputs");
        suite.Outputs = Strings(root, "outputs");

        var cases = new List<GoldenCase>();
        foreach (var item in root.GetProperty("cases").EnumerateArray())
        {
            var inputs = Numbers(item.GetProperty("in"));
            var outputs = Numbers(item.GetProperty("out"));
            var derived = item.TryGetProperty("outDerivedX", out var x) ? Numbers(x) : null;
            if (inputs.Length != suite.Inputs.Count || outputs.Length != suite.Outputs.Count || (derived is not null && derived.Length != outputs.Length))
            {
                throw new InvalidDataException($"{file}: case {cases.Count} does not match the declared inputs/outputs.");
            }

            if (inputs.Any(double.IsNaN))
            {
                throw new InvalidDataException($"{file}: case {cases.Count} has a null input.");
            }

            cases.Add(new GoldenCase(cases.Count, inputs, outputs, derived, item.GetProperty("tag").GetString()!));
        }

        suite.Cases = cases;
        return suite;
    }

    /// <summary>The value a case is compared with: <c>outDerivedX</c> when present (Octave bisector), else <c>out</c>.</summary>
    /// <param name="golden">The case.</param>
    /// <param name="output">The output index.</param>
    /// <returns>The expected value (NaN for <c>null</c>).</returns>
    public static double Expected(GoldenCase golden, int output) => golden.OutDerivedX?[output] ?? golden.Out[output];

    /// <summary>Whether <paramref name="actual"/> agrees with <paramref name="expected"/> within the suite's tolerance.</summary>
    /// <param name="expected">The expected value (NaN means NaN / no result).</param>
    /// <param name="actual">The actual value.</param>
    /// <returns><c>true</c> when within tolerance (two NaNs agree).</returns>
    public bool Agrees(double expected, double actual) => Difference(expected, actual) <= Bound(expected);

    /// <summary>The allowed |Δ| for an expected value.</summary>
    /// <param name="expected">The expected value.</param>
    /// <returns>The bound.</returns>
    public double Bound(double expected) =>
        RelativeTolerance && !double.IsNaN(expected) ? Tolerance * Math.Max(1.0, Math.Abs(expected)) : Tolerance;

    /// <summary>|expected − actual|, 0 when both are NaN, +∞ when exactly one is.</summary>
    /// <param name="expected">The expected value.</param>
    /// <param name="actual">The actual value.</param>
    /// <returns>The difference.</returns>
    public static double Difference(double expected, double actual) =>
        double.IsNaN(expected) || double.IsNaN(actual)
            ? (double.IsNaN(expected) && double.IsNaN(actual) ? 0.0 : double.PositiveInfinity)
            : Math.Abs(expected - actual);

    private static string[] Strings(JsonElement root, string name) =>
        root.TryGetProperty(name, out var array) ? array.EnumerateArray().Select(e => e.GetString()!).ToArray() : [];

    private static double[] Numbers(JsonElement array) =>
        array.EnumerateArray().Select(e => e.ValueKind == JsonValueKind.Null ? double.NaN : e.GetDouble()).ToArray();
}

/// <summary>One case of a golden file.</summary>
/// <param name="Index">The 0-based position in the file.</param>
/// <param name="In">The inputs.</param>
/// <param name="Out">The expected outputs (NaN for <c>null</c>).</param>
/// <param name="OutDerivedX">The x derived by the generator from Octave's bisector index, or <c>null</c>.</param>
/// <param name="Tag">The case tag (<c>grid</c>, <c>random</c>, <c>edge</c>, <c>breakpoint</c>, <c>oor</c>, <c>nofire</c>, <c>error</c>).</param>
internal sealed record GoldenCase(int Index, double[] In, double[] Out, double[]? OutDerivedX, string Tag);
