using System.Reflection;

namespace Lotfi.Conformance.Tests;

/// <summary>The conformance data linked into the test output, and the deviation list.</summary>
internal static class Conformance
{
    private static readonly Lazy<ConformanceData> LazyData = new(() => new ConformanceData(Path.Combine(AppContext.BaseDirectory, "conformance")));
    private static readonly Lazy<DeviationList> LazyDeviations = new(() => LazyData.Value.Deviations());

    /// <summary>The conformance folder in the test output.</summary>
    public static ConformanceData Data => LazyData.Value;

    /// <summary>The deviation list.</summary>
    public static DeviationList Deviations => LazyDeviations.Value;

    /// <summary>The conformance folder of the source tree (recorded at build time).</summary>
    public static string SourceFolder =>
        typeof(Conformance).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == "ConformanceSource").Value!;

    /// <summary>Every suite name, as theory data.</summary>
    public static TheoryData<string> AllSuites()
    {
        var data = new TheoryData<string>();
        foreach (var name in Data.SuiteNames())
        {
            data.Add(name);
        }

        return data;
    }
}
