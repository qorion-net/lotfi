using System;
using System.Collections.Generic;
using System.Linq;
using Lotfi.IO;

namespace Lotfi.Conformance;

/// <summary>
/// Exact-mode evidence for one Mamdani suite: the suite's model is loaded with <see cref="Integration.Exact"/>, and the
/// reference tool's numbers are compared with Lotfi's exact results (how far the tool is from the exact answer).
/// </summary>
internal sealed class ExactEvidence
{
    private readonly List<ExactValue> _values = [];

    private ExactEvidence(GoldenSuite suite, FuzzySystem? system, string? notApplicable)
    {
        Suite = suite;
        System = system;
        NotApplicable = notApplicable;
    }

    /// <summary>The suite.</summary>
    public GoldenSuite Suite { get; }

    /// <summary>The suite's model loaded with <see cref="Integration.Exact"/>, or <c>null</c> when not applicable.</summary>
    public FuzzySystem? System { get; }

    /// <summary>Why the suite has no exact comparison (not Mamdani, or not exactly integrable), else <c>null</c>.</summary>
    public string? NotApplicable { get; }

    /// <summary>The compared values.</summary>
    public IReadOnlyList<ExactValue> Values => _values;

    /// <summary>Values left out: the output default applies, the reference has no value, or the bisector is not unique.</summary>
    public int Skipped { get; private set; }

    /// <summary>The largest |reference − exact|.</summary>
    public double MaxDelta => _values.Select(v => v.Delta).DefaultIfEmpty(0).Max();

    /// <summary>The mean |reference − exact|.</summary>
    public double MeanDelta => _values.Count == 0 ? 0 : _values.Average(v => v.Delta);

    /// <summary>
    /// The sample spacing of the suite's sampling scheme for an output (<c>(max − min)/n</c> for midpoint,
    /// <c>/(n − 1)</c> otherwise), or NaN for suites compared with exact mode.
    /// </summary>
    /// <param name="output">The suite output index.</param>
    /// <returns>The spacing.</returns>
    public double Spacing(int output)
    {
        var variable = System!.Outputs[Suite.Outputs[output]];
        var n = Suite.Resolution ?? (Suite.PerOutputResolution.TryGetValue(variable.Name, out var r) ? r : 0);
        return Suite.CompareExact || n == 0 ? double.NaN
            : (variable.Max - variable.Min) / (Suite.IntegrationKind == "midpoint" ? n : n - 1);
    }

    /// <summary>Computes the evidence from a replay of the suite (values excluded by the deviation list are left out).</summary>
    /// <param name="data">The conformance data.</param>
    /// <param name="replay">The replay of the suite.</param>
    /// <returns>The evidence.</returns>
    public static ExactEvidence Of(ConformanceData data, SuiteResult replay)
    {
        var suite = replay.Suite;
        if (suite.IsLotfi && suite.IntegrationKind == "exact")
        {
            // Lotfi's own exact results: nothing to compare with a tool, but the model can be validated by brute force.
            return new ExactEvidence(suite, data.LoadModel(suite), null);
        }

        if (suite.IsLotfi || !(suite.IsSampledMamdani || suite.CompareExact))
        {
            return new ExactEvidence(suite, null, "not an integral (Mamdani) suite");
        }

        FuzzySystem system;
        try
        {
            system = data.LoadModel(suite, Integration.Exact);
        }
        catch (FuzzyFormatException exception)
        {
            return new ExactEvidence(suite, null, "not exactly integrable: " + (exception.InnerException?.Message ?? exception.Message));
        }

        var evidence = new ExactEvidence(suite, system, null);
        var mapping = Mapping.Of(system, suite);
        var inputs = new double[system.Inputs.Count];
        foreach (var group in replay.Compared.GroupBy(v => v.Case.Index))
        {
            var golden = group.First().Case;
            mapping.Arrange(golden.In, inputs);
            var explanation = system.Explain(inputs);
            var facts = CaseFacts.Of(explanation);
            foreach (var value in group)
            {
                var o = mapping.Outputs[value.Output];
                var output = explanation.Outputs[o];
                var name = suite.Outputs[value.Output];
                if (double.IsNaN(value.Expected) || output.IsDefault
                    || (output.Variable.Defuzzifier.Kind == DefuzzifierKind.Bisector && facts.BisectorNotUnique(name)))
                {
                    evidence.Skipped++;
                    continue;
                }

                evidence._values.Add(new ExactValue(golden, value.Output, value.Expected, output.Value, Math.Abs(value.Expected - output.Value)));
            }
        }

        evidence.Skipped += replay.Excluded.Count();
        return evidence;
    }
}

/// <summary>A reference value next to Lotfi's exact value.</summary>
/// <param name="Case">The case.</param>
/// <param name="Output">The suite output index.</param>
/// <param name="Reference">The reference tool's value (Octave bisector: <c>outDerivedX</c>).</param>
/// <param name="Exact">Lotfi's exact value.</param>
/// <param name="Delta">|reference − exact|.</param>
internal sealed record ExactValue(GoldenCase Case, int Output, double Reference, double Exact, double Delta);
