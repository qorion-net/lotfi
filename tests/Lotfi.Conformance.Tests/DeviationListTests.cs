namespace Lotfi.Conformance.Tests;

/// <summary>Keeps conformance/deviations.json honest: every entry is specific, justified and still needed.</summary>
public class DeviationListTests(ITestOutputHelper output)
{
    [Fact]
    public void EveryEntryNamesAReferenceSuiteAndHasAOneLineReason()
    {
        var names = Conformance.Data.SuiteNames().ToHashSet(StringComparer.Ordinal);
        Assert.NotEmpty(Conformance.Deviations.Entries);
        foreach (var entry in Conformance.Deviations.Entries)
        {
            Assert.True(names.Contains(entry.Suite), $"Deviation '{entry.Id}' names the unknown suite '{entry.Suite}'.");
            Assert.False(Conformance.Data.Suite(entry.Suite).IsLotfi, $"Deviation '{entry.Id}': Lotfi's own golden files cannot deviate.");
            Assert.True(entry.Reason.Length >= 40 && !entry.Reason.Contains('\n', StringComparison.Ordinal), $"Deviation '{entry.Id}' needs a one-line justification.");
        }
    }

    [Fact]
    public void EveryEntrySelectsValuesThatActuallyDiffer()
    {
        foreach (var suite in Conformance.Deviations.Entries.Select(e => e.Suite).Distinct())
        {
            var result = SuiteRunner.Run(Conformance.Data, Conformance.Data.Suite(suite), Conformance.Deviations.For(suite));
            foreach (var (deviation, excluded, differing) in result.ExclusionSummary())
            {
                output.WriteLine($"{deviation.Id} ({deviation.Kind}): {excluded} values excluded, {differing} of them differ from Lotfi.");
                Assert.True(differing > 0, $"Deviation '{deviation.Id}' excludes {excluded} values, none of which differs from Lotfi; remove or narrow it.");
            }
        }
    }

    [Fact]
    public void TheTestOutputHoldsEveryGoldenFileAndTheDeviationList()
    {
        static List<string> Files(string folder) =>
            Directory.EnumerateFiles(Path.Combine(folder, "golden"), "*.json").Select(Path.GetFileName).Select(f => f!).Order(StringComparer.Ordinal).ToList();

        var expected = Files(Conformance.SourceFolder);
        Assert.NotEmpty(expected);
        Assert.Equal(expected, Files(Conformance.Data.Root));
        Assert.Equal(File.ReadAllText(Path.Combine(Conformance.SourceFolder, "deviations.json")), File.ReadAllText(Path.Combine(Conformance.Data.Root, "deviations.json")));
    }
}
