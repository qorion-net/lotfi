using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Lotfi.Conformance;

/// <summary>Replays the cases of a golden suite against Lotfi and records every comparison.</summary>
internal static class SuiteRunner
{
    /// <summary>Loads the suite's model with the suite's integration and replays every case.</summary>
    /// <param name="data">The conformance data.</param>
    /// <param name="suite">The suite.</param>
    /// <param name="deviations">The deviation entries for this suite.</param>
    /// <returns>The result.</returns>
    public static SuiteResult Run(ConformanceData data, GoldenSuite suite, IReadOnlyList<Deviation> deviations)
    {
        foreach (var deviation in deviations)
        {
            deviation.Validate(suite);
        }

        var system = data.LoadModel(suite);
        var mapping = Mapping.Of(system, suite);
        var result = new SuiteResult(suite, deviations);
        var inputs = new double[system.Inputs.Count];
        var needsFacts = deviations.Any(d => d.Condition is not null);
        foreach (var golden in suite.Cases)
        {
            mapping.Arrange(golden.In, inputs);
            var actual = system.Evaluate(inputs);
            var facts = needsFacts ? CaseFacts.Of(system, inputs) : null;
            for (var o = 0; o < suite.Outputs.Count; o++)
            {
                var expected = GoldenSuite.Expected(golden, o);
                var value = actual[mapping.Outputs[o]];
                var deviation = deviations.FirstOrDefault(d => d.Excludes(suite, golden, o, facts!));
                result.Add(new ValueResult(golden, o, expected, value, GoldenSuite.Difference(expected, value), suite.Bound(expected), deviation?.Id));
            }
        }

        return result;
    }
}

/// <summary>Maps the suite's variable order to the system's declared order.</summary>
internal sealed class Mapping
{
    private Mapping(int[] inputs, int[] outputs)
    {
        Inputs = inputs;
        Outputs = outputs;
    }

    /// <summary>For every suite input, the index of the system input.</summary>
    public int[] Inputs { get; }

    /// <summary>For every suite output, the index of the system output.</summary>
    public int[] Outputs { get; }

    /// <summary>Builds the mapping by variable name.</summary>
    /// <param name="system">The system.</param>
    /// <param name="suite">The suite.</param>
    /// <returns>The mapping.</returns>
    public static Mapping Of(FuzzySystem system, GoldenSuite suite)
    {
        if (suite.Inputs.Count != system.Inputs.Count)
        {
            throw new InvalidOperationException($"{suite.Name}: the suite has {suite.Inputs.Count} inputs, the model {system.Inputs.Count}.");
        }

        return new Mapping(
            suite.Inputs.Select(n => Find(system.Inputs.IndexOf(n), n, suite)).ToArray(),
            suite.Outputs.Select(n => Find(system.Outputs.IndexOf(n), n, suite)).ToArray());
    }

    /// <summary>Writes the case inputs in the system's declared order.</summary>
    /// <param name="values">The suite-ordered inputs.</param>
    /// <param name="inputs">The system-ordered destination.</param>
    public void Arrange(double[] values, double[] inputs)
    {
        for (var i = 0; i < values.Length; i++)
        {
            inputs[Inputs[i]] = values[i];
        }
    }

    private static int Find(int index, string name, GoldenSuite suite) =>
        index >= 0 ? index : throw new InvalidOperationException($"{suite.Name}: the model has no variable named '{name}'.");
}

/// <summary>One compared value: case × output.</summary>
/// <param name="Case">The case.</param>
/// <param name="Output">The output index in the suite.</param>
/// <param name="Expected">The reference value (NaN = no value).</param>
/// <param name="Actual">Lotfi's value.</param>
/// <param name="Delta">|expected − actual| (0 for two NaNs, +∞ when exactly one is NaN).</param>
/// <param name="Bound">The allowed |Δ|.</param>
/// <param name="DeviationId">The deviation entry that excludes the value, or <c>null</c> when it is asserted.</param>
internal sealed record ValueResult(GoldenCase Case, int Output, double Expected, double Actual, double Delta, double Bound, string? DeviationId)
{
    /// <summary>Whether the value is within the tolerance.</summary>
    public bool Passes => Delta <= Bound;
}

/// <summary>The outcome of replaying one suite.</summary>
internal sealed class SuiteResult
{
    private readonly List<ValueResult> _values = [];

    /// <summary>Creates an empty result.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="deviations">The deviation entries that apply.</param>
    public SuiteResult(GoldenSuite suite, IReadOnlyList<Deviation> deviations)
    {
        Suite = suite;
        Deviations = deviations;
    }

    /// <summary>The suite.</summary>
    public GoldenSuite Suite { get; }

    /// <summary>The deviation entries that apply to the suite.</summary>
    public IReadOnlyList<Deviation> Deviations { get; }

    /// <summary>Every value, in case order.</summary>
    public IReadOnlyList<ValueResult> Values => _values;

    /// <summary>The asserted values.</summary>
    public IEnumerable<ValueResult> Compared => _values.Where(v => v.DeviationId is null);

    /// <summary>The values excluded by the deviation list.</summary>
    public IEnumerable<ValueResult> Excluded => _values.Where(v => v.DeviationId is not null);

    /// <summary>The asserted values outside the tolerance.</summary>
    public IReadOnlyList<ValueResult> Failures => Compared.Where(v => !v.Passes).ToList();

    /// <summary>The number of cases with at least one asserted value.</summary>
    public int CasesCompared => Compared.Select(v => v.Case.Index).Distinct().Count();

    /// <summary>The number of cases whose every value is excluded.</summary>
    public int CasesExcluded => Suite.Cases.Count - CasesCompared;

    /// <summary>The largest |Δ| over the asserted values (0 when there are none).</summary>
    public double MaxDelta => Compared.Select(v => v.Delta).DefaultIfEmpty(0).Max();

    /// <summary>Whether every asserted value is within tolerance.</summary>
    public bool Passed => Failures.Count == 0;

    /// <summary>Adds a value.</summary>
    /// <param name="value">The value.</param>
    public void Add(ValueResult value) => _values.Add(value);

    /// <summary>Per deviation entry: values excluded and how many of them actually differ beyond the tolerance.</summary>
    /// <returns>(id, excluded, differing) for every entry, including entries that matched nothing.</returns>
    public IReadOnlyList<(Deviation Deviation, int Excluded, int Differing)> ExclusionSummary() =>
        Deviations.Select(d =>
        {
            var hits = _values.Where(v => v.DeviationId == d.Id).ToList();
            return (d, hits.Count, hits.Count(v => !v.Passes));
        }).ToList();

    /// <summary>A one-line summary: compared / excluded counts and the largest |Δ|.</summary>
    /// <returns>The summary.</returns>
    public string Summary()
    {
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"{Suite.Name}: {Suite.Cases.Count} cases; {Compared.Count()} values compared ({CasesCompared} cases), ");
        text.Append(CultureInfo.InvariantCulture, $"{Excluded.Count()} excluded ({CasesExcluded} whole cases); max |Δ| {Numbers.Short(MaxDelta)} (tolerance {Numbers.Short(Suite.Tolerance)}{(Suite.RelativeTolerance ? " relative" : string.Empty)}).");
        foreach (var (deviation, excluded, differing) in ExclusionSummary())
        {
            text.Append(CultureInfo.InvariantCulture, $" [{deviation.Id}: {excluded} excluded, {differing} of them differ]");
        }

        return text.ToString();
    }

    /// <summary>A report of the failing values, worst first.</summary>
    /// <param name="limit">The maximum number of values listed.</param>
    /// <returns>The report.</returns>
    public string FailureReport(int limit = 12)
    {
        var failures = Failures;
        var text = new StringBuilder();
        text.AppendLine(CultureInfo.InvariantCulture, $"{Suite.Name} ({Suite.Tool} {Suite.ToolVersion}, {Suite.ModelPath}, integration {Suite.IntegrationKind} {Suite.Resolution}): {failures.Count} of {Compared.Count()} compared values outside the tolerance {Numbers.Short(Suite.Tolerance)}.");
        text.AppendLine("Worst cases (inputs -> output: expected, actual, |Δ|):");
        foreach (var value in failures.OrderByDescending(v => v.Delta).ThenBy(v => v.Case.Index).Take(limit))
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"  #{value.Case.Index} [{value.Case.Tag}] ({string.Join(", ", Suite.Inputs.Select((n, i) => $"{n}={Numbers.Full(value.Case.In[i])}"))}) -> {Suite.Outputs[value.Output]}: expected {Numbers.Full(value.Expected)}, actual {Numbers.Full(value.Actual)}, |Δ| {Numbers.Short(value.Delta)}");
        }

        text.Append(Summary());
        return text.ToString();
    }
}

/// <summary>Invariant number formatting for messages and reports.</summary>
internal static class Numbers
{
    /// <summary>Round-trip formatting (17 significant digits, shortest form), <c>NaN</c> for NaN.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The text.</returns>
    public static string Full(double value) => double.IsNaN(value) ? "NaN" : value.ToString("R", CultureInfo.InvariantCulture);

    /// <summary>Two significant digits in exponent form (<c>3.5e-06</c>), <c>0</c> for zero.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The text.</returns>
    public static string Short(double value) => value switch
    {
        0 => "0",
        double.PositiveInfinity => "inf",
        _ when double.IsNaN(value) => "NaN",
        _ => value.ToString("0.0e+00", CultureInfo.InvariantCulture),
    };
}
