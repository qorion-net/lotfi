using System.Globalization;

namespace Lotfi.Conformance.Tests;

/// <summary>
/// Exact-mode evidence, part 1: for every Mamdani suite whose model is exactly integrable, the model is evaluated with
/// <see cref="Integration.Exact"/> and the reference tool's numbers are compared with the exact result, which measures
/// the tool's discretisation error (<see cref="ExactModeBruteForceTests"/> shows that the exact result is the truth).
/// </summary>
public class ExactModeTests(ITestOutputHelper output)
{
    public static TheoryData<string> MamdaniSuites() => Evidence.MamdaniSuites();

    /// <summary>
    /// Measures how far the reference tool is from the exact result. Centroids depend continuously on the aggregated
    /// set, so a sampled tool must be within about one sample spacing of the exact centroid (asserted; a larger distance
    /// would point at a defect on either side). Bisector and maxima are only reported: they jump when the set changes
    /// slightly near a zero-membership gap or between near-equal maxima, so a coarse tool can be off by more than a
    /// sample spacing there (e.g. pyfuzzylite's 100-sample bisector on a set whose half area ends just before a gap).
    /// </summary>
    [Theory]
    [MemberData(nameof(MamdaniSuites))]
    public void MeasuresHowFarTheReferenceToolIsFromTheExactResult(string suite)
    {
        var evidence = Evidence.Of(suite);
        if (evidence.NotApplicable is not null)
        {
            output.WriteLine($"{suite}: no exact comparison ({evidence.NotApplicable}).");
            return;
        }

        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{suite}: {evidence.Values.Count} values, {evidence.Skipped} skipped; |{evidence.Suite.Tool} − exact| max {Numbers.Short(evidence.MaxDelta)}, mean {Numbers.Short(evidence.MeanDelta)}."));
        Assert.NotEmpty(evidence.Values);
        foreach (var value in evidence.Values)
        {
            var variable = evidence.System!.Outputs[evidence.Suite.Outputs[value.Output]];
            if (variable.Defuzzifier.Kind != DefuzzifierKind.Centroid)
            {
                continue;
            }

            var bound = evidence.Suite.CompareExact ? evidence.Suite.Tolerance : 2 * evidence.Spacing(value.Output);
            Assert.True(value.Delta <= bound, $"{suite} case #{value.Case.Index} ({string.Join(", ", value.Case.In.Select(Numbers.Full))}): reference {Numbers.Full(value.Reference)}, exact {Numbers.Full(value.Exact)}, |Δ| {Numbers.Short(value.Delta)} > {Numbers.Short(bound)}.");
        }
    }
}

/// <summary>
/// Exact-mode evidence, part 2: Lotfi's exact results are validated against an independent brute-force integration
/// with <see cref="BruteForce.Samples"/> midpoint samples, on an even spread of every exactly integrable suite's cases.
/// </summary>
public class ExactModeBruteForceTests(ITestOutputHelper output)
{
    /// <summary>The number of cases per suite validated by brute force (evenly spread over the suite).</summary>
    private const int Cases = 16;

    public static TheoryData<string> ExactSuites() => Evidence.MamdaniSuites(includeLotfiExact: true);

    [Theory]
    [MemberData(nameof(ExactSuites))]
    public void ExactModeAgreesWithBruteForceIntegration(string suite)
    {
        var evidence = Evidence.Of(suite);
        if (evidence.System is not { } system)
        {
            output.WriteLine($"{suite}: no exact comparison ({evidence.NotApplicable}).");
            return;
        }

        var validation = BruteForceValidation.Run(system, evidence.Suite, Cases);
        output.WriteLine(validation.Summary());
        Assert.True(validation.Failures.Count == 0, validation.FailureReport());
    }
}

/// <summary>Shared helpers for the exact-mode tests.</summary>
internal static class Evidence
{
    /// <summary>The reference tools' Mamdani suites, and optionally Lotfi's own exact suites.</summary>
    public static TheoryData<string> MamdaniSuites(bool includeLotfiExact = false)
    {
        var data = new TheoryData<string>();
        foreach (var name in Conformance.Data.SuiteNames())
        {
            var suite = Conformance.Data.Suite(name);
            if (suite.IsLotfi ? includeLotfiExact && suite.IntegrationKind == "exact" : suite.IsSampledMamdani || suite.CompareExact)
            {
                data.Add(name);
            }
        }

        return data;
    }

    public static ExactEvidence Of(string suite)
    {
        var golden = Conformance.Data.Suite(suite);
        var replay = SuiteRunner.Run(Conformance.Data, golden, Conformance.Deviations.For(suite));
        return ExactEvidence.Of(Conformance.Data, replay);
    }
}
