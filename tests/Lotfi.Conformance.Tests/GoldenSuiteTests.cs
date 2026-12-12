namespace Lotfi.Conformance.Tests;

/// <summary>
/// Replays every golden suite (conformance/golden/*.json): the model is loaded through the public IO API with the
/// suite's integration, every case is evaluated, and every value not excluded by conformance/deviations.json must
/// agree with the reference within the suite's tolerance.
/// </summary>
public class GoldenSuiteTests(ITestOutputHelper output)
{
    public static TheoryData<string> Suites() => Conformance.AllSuites();

    [Theory]
    [MemberData(nameof(Suites))]
    public void MatchesTheReference(string suite)
    {
        var golden = Conformance.Data.Suite(suite);
        var result = SuiteRunner.Run(Conformance.Data, golden, Conformance.Deviations.For(suite));
        output.WriteLine(result.Summary());
        Assert.True(result.Passed, result.FailureReport());
    }
}
