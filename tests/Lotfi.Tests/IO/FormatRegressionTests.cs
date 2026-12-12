using System.Xml.Linq;
using Lotfi.IO;
using static Lotfi.RuleBuilder;

namespace Lotfi.Tests.IO;

/// <summary>
/// Regression tests for the file formats: declared counts and resolutions never size allocations, system names that
/// <c>.fll</c> cannot hold are rejected, <c>.fis</c> reorders antecedent operands, and the documented IO exceptions.
/// </summary>
public class FormatRegressionTests
{
    private static string Fll(string defuzzifier, string extra = "") => $"""
        Engine: e
        InputVariable: x
          range: 0 1
          term: up Ramp 0 1
        OutputVariable: y
          range: 0 1
          aggregation: Maximum
          defuzzifier: {defuzzifier}
          term: t Triangle 0 0.5 1{extra}
        RuleBlock: rules
          implication: Minimum
          rule: if x is up then y is t
        """;

    // ---------------------------------------------------------------------------------------------------------------
    // Tiny files must not force huge allocations.
    // ---------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Fis_DeclaredCounts_DoNotSizeAllocations()
    {
        ModelAssert.Error(() => FisFormat.Read("[System]\nName='x'\nNumInputs=2000000000\nNumOutputs=1\n"), 1, "the [Input1] section is missing (the system declares 2000000000 inputs)");
        ModelAssert.Error(() => FisFormat.Read("[System]\nName='x'\nNumInputs=1\nNumOutputs=2147483647\n[Input1]\nName='a'\nRange=[0 1]\nNumMFs=0\n"), 1, "the [Output1] section is missing");
        ModelAssert.Error(() => FisFormat.Read("[System]\nName='x'\nNumInputs=1\n[Input1]\nName='a'\nRange=[0 1]\nNumMFs=2147483647\n"), 4, "declares NumMFs=2147483647 but has no MF1");
    }

    [Theory]
    [InlineData("Centroid 2147483647", 8)]
    [InlineData("Bisector 1000001", 8)]
    [InlineData("Centroid 1", 8)]
    public void Fll_ResolutionsOutsideTheLimits_AreFormatErrorsOnTheirLine(string defuzzifier, int line) =>
        ModelAssert.Error(() => FllFormat.Read(Fll(defuzzifier)), line, $"must be an integer from 2 to 1000000, but is '{defuzzifier.Split(' ')[1]}'");

    [Fact]
    public void ResolutionsInDirectives_AreLimitedToo()
    {
        ModelAssert.Error(() => FllFormat.Read(Fll("Centroid 100", "\n  # lotfi: integration Midpoint 2000000000")), 10, "invalid integration in Lotfi directive");
        var fis = FuzzySystem.Mamdani()
            .Input("x", 0, 1, v => v.Ramp("up", 0, 1))
            .Output("y", 0, 1, v => v.Triangle("t", 0, 0.5, 1))
            .Defuzzifier(Defuzzifier.Centroid(Integration.Riemann(51)))
            .Rule("if x is up then y is t")
            .Build()
            .ToFis()
            .Replace("integration Riemann 51", "integration Riemann 5000000", StringComparison.Ordinal);
        var line = Array.FindIndex(fis.Split('\n'), l => l.Contains("5000000", StringComparison.Ordinal)) + 1;
        ModelAssert.Error(() => FisFormat.Read(fis), line, "invalid integration in Lotfi directive");
    }

    [Fact]
    public void IntegrationFactories_AcceptTwoToOneMillion()
    {
        Assert.Equal(2, Integration.MinResolution);
        Assert.Equal(1_000_000, Integration.MaxResolution);
        foreach (var create in new Func<int, Integration>[] { Integration.Midpoint, Integration.Riemann, Integration.Trapezoid })
        {
            Assert.Equal(2, create(2).Resolution);
            Assert.Equal(1_000_000, create(1_000_000).Resolution);
            Assert.Throws<ArgumentOutOfRangeException>(() => create(1));
            Assert.Throws<ArgumentOutOfRangeException>(() => create(1_000_001));
            Assert.Throws<ArgumentOutOfRangeException>(() => create(int.MaxValue));
        }

        Assert.Throws<ArgumentOutOfRangeException>(() => new FllReadOptions { DefaultResolution = 1 });
        Assert.Throws<ArgumentOutOfRangeException>(() => new FllReadOptions { DefaultResolution = 1_000_001 });
    }

    // ---------------------------------------------------------------------------------------------------------------
    // A system name that .fll cannot represent faithfully is rejected by the writer.
    // ---------------------------------------------------------------------------------------------------------------

    private static FuzzySystem Named(string name) =>
        FuzzySystem.Mamdani()
            .Named(name)
            .Input("x", 0, 1, v => v.Ramp("up", 0, 1))
            .Output("y", 0, 1, v => v.Triangle("t", 0, 0.5, 1))
            .Rule("if x is up then y is t")
            .Build();

    [Theory]
    [InlineData("fan # 2", "'#'")]
    [InlineData("#", "'#'")]
    [InlineData(" padded", "whitespace")]
    [InlineData("padded\t", "whitespace")]
    [InlineData("two\nlines", "line break")]
    [InlineData("two\rlines", "line break")]
    public void Fll_SystemNamesThatCannotBeReadBack_AreRejected(string name, string reason)
    {
        var error = Assert.Throws<FuzzyFormatException>(() => Named(name).ToFll());
        Assert.Contains("system name", error.Message, StringComparison.Ordinal);
        Assert.Contains(reason, error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("fan controller")]
    [InlineData("a: b; c = 'd' \"e\" % // f")]
    [InlineData("obsługa\twyśmienita")]
    public void Fll_OtherSystemNames_RoundTrip(string name) => Assert.Equal(name, FllFormat.Read(Named(name).ToFll()).Name);

    // ---------------------------------------------------------------------------------------------------------------
    // .fis cannot store the order of antecedent operands: it writes them in input order.
    // ---------------------------------------------------------------------------------------------------------------

    private static FuzzySystem ThreeInputs(string rule) =>
        FuzzySystem.Mamdani()
            .And(TNorm.AlgebraicProduct)
            .Or(SNorm.AlgebraicSum)
            .Implication(TNorm.AlgebraicProduct)
            .Defuzzifier(Defuzzifier.Centroid(Integration.Riemann(101)))
            .Input("a", 0, 1, v => v.Gaussian("g", 0.3, 0.2))
            .Input("b", 0, 1, v => v.Gaussian("g", 0.6, 0.25))
            .Input("c", 0, 1, v => v.Gaussian("g", 0.45, 0.3))
            .Output("y", 0, 1, v => v.Triangle("t", 0, 0.3, 1).Triangle("u", 0.2, 0.9, 1))
            .Rule(rule)
            .Rule("if a is not g then y is u")
            .Build();

    [Theory]
    [InlineData("if c is g and a is g and b is g then y is t", "if a is g and b is g and c is g then y is t")]
    [InlineData("if b is g or c is g or a is g then y is t", "if a is g or b is g or c is g then y is t")]
    public void Fis_RoundTrip_ReordersOperands_AndAgreesWithinAFewUlp(string rule, string written)
    {
        var system = ThreeInputs(rule);
        var read = FisFormat.Read(system.ToFis());
        Assert.Equal(written, read.Rules[0].Text);

        // The operands are combined in another order, so non-associative rounding can differ in the last few ulp.
        var differences = 0;
        foreach (var point in ModelAssert.Grid(system, outside: false))
        {
            var (expected, actual) = (system.Evaluate(point).Value, read.Evaluate(point).Value);
            differences += expected.Equals(actual) ? 0 : 1;
            Assert.True(Math.Abs(expected - actual) <= 8 * Ulp(expected), $"at ({string.Join(", ", point)}): {expected:R} vs {actual:R}");
        }

        Assert.True(differences > 0, "the reordering is expected to change some results in the last bits");

        // Once written in input order, the rules evaluate identically after reading.
        ModelAssert.SameEvaluation(read, FisFormat.Read(read.ToFis()));
    }

    private static double Ulp(double x) => Math.BitIncrement(Math.Abs(x)) - Math.Abs(x);

    [Fact]
    public void Fis_RoundTrip_InInputOrder_IsBitIdentical()
    {
        var system = ThreeInputs("if a is g and b is g and c is g then y is t");
        ModelAssert.SameEvaluation(system, FisFormat.Read(system.ToFis()));
    }

    // ---------------------------------------------------------------------------------------------------------------
    // The IO exceptions of Load and Save are documented as they are thrown.
    // ---------------------------------------------------------------------------------------------------------------

    private static XElement Documentation(string member)
    {
        var path = Path.ChangeExtension(typeof(FuzzySystem).Assembly.Location, ".xml");
        return XDocument.Load(path).Descendants("member").Single(m => (string?)m.Attribute("name") == member);
    }

    private static IEnumerable<string> DocumentedExceptions(string member) =>
        Documentation(member).Elements("exception").Select(e => ((string)e.Attribute("cref")!).Substring(2));

    [Fact]
    public void Load_OfADirectory_ThrowsADocumentedException()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"lotfi-{Guid.NewGuid():N}.fll");
        Directory.CreateDirectory(directory);
        try
        {
            var error = Assert.ThrowsAny<Exception>(() => FuzzySystem.Load(directory));
            Assert.True(error is UnauthorizedAccessException or IOException, error.GetType().FullName);
            var documented = DocumentedExceptions("M:Lotfi.FuzzySystem.Load(System.String)").ToList();
            Assert.Contains(documented, d => d == error.GetType().FullName || (error is IOException && d == "System.IO.IOException"));
            Assert.Contains("System.UnauthorizedAccessException", documented);
            Assert.Contains("System.IO.FileNotFoundException", documented);
            Assert.Contains("System.ArgumentNullException", documented);
            Assert.Throws<FileNotFoundException>(() => FuzzySystem.Load(Path.Combine(directory, "missing.fll")));

            var save = DocumentedExceptions("M:Lotfi.FuzzySystem.Save(System.String)").ToList();
            var saveError = Assert.ThrowsAny<Exception>(() => Named("x").Save(directory));
            Assert.True(saveError is UnauthorizedAccessException or IOException, saveError.GetType().FullName);
            Assert.Contains("System.UnauthorizedAccessException", save);
            Assert.Contains("System.IO.DirectoryNotFoundException", save);
        }
        finally
        {
            Directory.Delete(directory);
        }
    }
}
