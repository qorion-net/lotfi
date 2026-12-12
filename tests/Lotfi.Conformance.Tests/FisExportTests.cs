namespace Lotfi.Conformance.Tests;

/// <summary>
/// The <c>.fis</c> files that Lotfi wrote for MATLAB (<c>conformance/models/written-by-lotfi</c>, regenerated with
/// <c>Lotfi.GoldenGen fis-export</c>) are exactly what <c>FisFormat.Write</c> produces now, so the
/// <c>matlab-reads-lotfi-*</c> suites, MATLAB's evaluation of those files, describe the current writer.
/// </summary>
public class FisExportTests
{
    public static TheoryData<string> Exports()
    {
        var data = new TheoryData<string>();
        foreach (var (name, _) in FisExports.All())
        {
            data.Add(name);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Exports))]
    public void TheCommittedFileIsWhatTheWriterWritesNow(string name)
    {
        var system = FisExports.All().Single(e => e.Name == name).System;
        var committed = File.ReadAllText(Path.Combine(Conformance.Data.Root, FisExports.PathOf(name).Replace('/', Path.DirectorySeparatorChar)));
        Assert.Equal(committed.Replace("\r\n", "\n", StringComparison.Ordinal), FisExports.Text(system));
    }

    [Fact]
    public void EveryExportIsReplayedByAMatlabSuite()
    {
        var models = Conformance.Data.SuiteNames().Select(Conformance.Data.Suite).Where(s => s.Tool == "matlab-fuzzy-logic-toolbox").Select(s => s.ModelPath).ToHashSet(StringComparer.Ordinal);
        foreach (var (name, _) in FisExports.All())
        {
            Assert.Contains(FisExports.PathOf(name), models);
        }
    }
}
