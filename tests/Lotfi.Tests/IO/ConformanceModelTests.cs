using System.Reflection;
using Lotfi.IO;

namespace Lotfi.Tests.IO;

/// <summary>Every model of the conformance suite loads, evaluates, and survives writing and reading back.</summary>
public class ConformanceModelTests
{
    /// <summary>
    /// Conformance models that use something SPEC §3 deliberately does not support, with a fragment of the expected
    /// <see cref="FuzzyFormatException"/> message. Empty: every model in conformance/models is supported.
    /// </summary>
    private static readonly Dictionary<string, string> Unsupported = new(StringComparer.Ordinal);

    public static TheoryData<string> Models()
    {
        var data = new TheoryData<string>();
        foreach (var file in ModelFiles(ModelAssert.ConformanceModels))
        {
            data.Add(file);
        }

        return data;
    }

    [Fact]
    public void TheTestOutputHoldsEveryConformanceModel()
    {
        var source = typeof(ConformanceModelTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .Single(a => a.Key == "ConformanceModelsSource").Value!;
        var expected = ModelFiles(source);
        Assert.NotEmpty(expected);
        Assert.Contains(expected, f => f.EndsWith(".fis", StringComparison.Ordinal));
        Assert.Contains(expected, f => f.EndsWith(".fll", StringComparison.Ordinal));
        Assert.Equal(expected, ModelFiles(ModelAssert.ConformanceModels));
    }

    [Theory]
    [MemberData(nameof(Models))]
    public void LoadsAndEvaluates(string file)
    {
        var path = Path.Combine(ModelAssert.ConformanceModels, file);
        if (Unsupported.TryGetValue(file, out var fragment))
        {
            var error = Assert.Throws<FuzzyFormatException>(() => FuzzySystem.Load(path));
            Assert.Contains(fragment, error.Message, StringComparison.Ordinal);
            return;
        }

        var system = FuzzySystem.Load(path);
        Assert.NotEmpty(system.Rules);
        foreach (var fraction in new[] { 0.0, 0.25, 0.5, 0.8, 1.0 })
        {
            var inputs = system.Inputs.Select(v => v.Min + (fraction * (v.Max - v.Min))).ToArray();
            var outputs = new double[system.Outputs.Count];
            system.Evaluate(inputs, outputs);
            Assert.Equal(outputs, system.Evaluate(inputs).Values.ToArray());
        }
    }

    [Theory]
    [MemberData(nameof(Models))]
    public void WritingAndReadingBackEvaluatesIdentically(string file)
    {
        if (Unsupported.ContainsKey(file))
        {
            return;
        }

        var system = FuzzySystem.Load(Path.Combine(ModelAssert.ConformanceModels, file));
        // .fll has no display names: a .fis name such as 'room temperature' comes back as the identifier only.
        var fll = FllFormat.Read(FllFormat.Write(system));
        ModelAssert.SameDefinition(system, fll, displayNames: false);
        ModelAssert.SameEvaluation(system, fll);
        Assert.Equal(FllFormat.Write(system), FllFormat.Write(fll));

        string fisText;
        try
        {
            fisText = FisFormat.Write(system);
        }
        catch (FuzzyFormatException) when (file.EndsWith(".fll", StringComparison.Ordinal))
        {
            return; // Not every FuzzyLite model has a MATLAB form; FisWriteTests cover the reasons.
        }

        var fis = FisFormat.Read(fisText);
        ModelAssert.SameDefinition(system, fis, ruleText: false);
        ModelAssert.SameEvaluation(system, fis);
        Assert.Equal(fisText, FisFormat.Write(fis));
    }

    private static List<string> ModelFiles(string root) =>
        Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".fll", StringComparison.Ordinal) || f.EndsWith(".fis", StringComparison.Ordinal))
            .Select(f => Path.GetRelativePath(root, f).Replace('\\', '/'))
            .Order(StringComparer.Ordinal)
            .ToList();
}
