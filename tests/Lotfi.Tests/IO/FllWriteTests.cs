using Lotfi.IO;
using Lotfi.Tests.Support;

namespace Lotfi.Tests.IO;

public class FllWriteTests
{
    [Fact]
    public void Writes_the_FuzzyLite_6_layout()
    {
        var system = FuzzySystem.Mamdani()
            .Named("tipper")
            .Defuzzifier(Defuzzifier.Centroid(Integration.Midpoint(200)))
            .Input("service", 0, 10, v => v.Gaussian("poor", 0, 1.5).Gaussian("good", 5, 1.5))
            .Input("food", 0, 10, v => v.OutOfRange(OutOfRangePolicy.Allow).Trapezoid("rancid", 0, 0, 1, 3))
            .Output("tip", 0, 30, v => v.Default(double.NaN).Triangle("cheap", 0, 5, 10).Triangle("average", 10, 15, 20, height: 0.5))
            .Rules("""
                if service is poor or food is rancid then tip is cheap
                if service is good then tip is average with 0.25
                """)
            .Build();

        Assert.Equal(
            """
            Engine: tipper
            InputVariable: service
              enabled: true
              range: 0 10
              lock-range: true
              term: poor Gaussian 0 1.5
              term: good Gaussian 5 1.5
            InputVariable: food
              enabled: true
              range: 0 10
              lock-range: false
              term: rancid Trapezoid 0 0 1 3
            OutputVariable: tip
              enabled: true
              range: 0 30
              lock-range: false
              aggregation: Maximum
              defuzzifier: Centroid 200
              default: nan
              lock-previous: false
              term: cheap Triangle 0 5 10
              term: average Triangle 10 15 20 0.5
            RuleBlock: mamdani
              enabled: true
              conjunction: Minimum
              disjunction: Maximum
              implication: Minimum
              activation: General
              rule: if service is poor or food is rancid then tip is cheap
              rule: if service is good then tip is average with 0.25

            """.Replace("\r\n", "\n", StringComparison.Ordinal),
            FllFormat.Write(system));
    }

    [Fact]
    public void Writes_every_term_type_in_FuzzyLite_order()
    {
        var system = FuzzySystem.Sugeno()
            .Input("x", -10, 10, v => v
                .Triangle("a", double.NegativeInfinity, 0, 5)
                .Trapezoid("b", 1, 2, 3, double.PositiveInfinity)
                .GaussianProduct("c", 1, 2, 3, 4)
                .Bell("d", 1, 2, 3)
                .Sigmoid("e", 1, -2)
                .SigmoidDifference("f", 1, 2, 3, 4)
                .SigmoidProduct("g", 1, 2, 3, 4, height: 0.5)
                .ZShape("h", 1, 2)
                .SShape("i", 1, 2)
                .PiShape("j", 1, 2, 3, 4)
                .Ramp("k", 2, 1)
                .Rectangle("l", 2, 1)
                .Cosine("m", 1, 2)
                .Concave("n", 1, 2)
                .Spike("o", 1, 2)
                .Binary("p", 1, double.NegativeInfinity)
                .Discrete("q", [(0, 0.25), (1, 1e-5)], 0.75))
            .Input("z", 0, 1, v => v.Ramp("r", 0, 1))
            .Output("y", 0, 1, v => v.Constant("one", 1).Linear("plane", [0.1, -2], 3))
            .Rule("if x is a then y is one")
            .Build();

        var text = FllFormat.Write(system);
        string[] expected =
        [
            "term: a Triangle -inf 0 5", "term: b Trapezoid 1 2 3 inf", "term: c GaussianProduct 1 2 3 4", "term: d Bell 1 2 3",
            "term: e Sigmoid 1 -2", "term: f SigmoidDifference 1 2 3 4", "term: g SigmoidProduct 1 2 3 4 0.5", "term: h ZShape 1 2",
            "term: i SShape 1 2", "term: j PiShape 1 2 3 4", "term: k Ramp 2 1", "term: l Rectangle 2 1", "term: m Cosine 1 2",
            "term: n Concave 1 2", "term: o Spike 1 2", "term: p Binary 1 -inf", "term: q Discrete 0 0.25 1 1E-05 0.75",
            "term: one Constant 1", "term: plane Linear 0.1 -2 3", "defuzzifier: WeightedAverage", "implication: AlgebraicProduct",
            "aggregation: UnboundedSum", "conjunction: AlgebraicProduct", "disjunction: AlgebraicSum", "RuleBlock: sugeno",
        ];
        foreach (var line in expected)
        {
            Assert.Contains("\n  " + line + "\n", "\n  " + text.Replace("\nRuleBlock", "\n  RuleBlock", StringComparison.Ordinal), StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(IntegrationKind.Auto, 0, "  # lotfi: integration Auto\n  defuzzifier: Centroid 1000\n")]
    [InlineData(IntegrationKind.Exact, 0, "  # lotfi: integration Exact\n  defuzzifier: Centroid 1000\n")]
    [InlineData(IntegrationKind.Riemann, 101, "  # lotfi: integration Riemann 101\n  defuzzifier: Centroid 101\n")]
    [InlineData(IntegrationKind.Trapezoid, 301, "  # lotfi: integration Trapezoid 301\n  defuzzifier: Centroid 301\n")]
    [InlineData(IntegrationKind.Midpoint, 250, "  aggregation: Maximum\n  defuzzifier: Centroid 250\n")]
    public void Keeps_integrations_that_FuzzyLite_lacks_in_a_directive(IntegrationKind kind, int resolution, string expected)
    {
        var integration = kind switch
        {
            IntegrationKind.Auto => Integration.Auto,
            IntegrationKind.Exact => Integration.Exact,
            IntegrationKind.Riemann => Integration.Riemann(resolution),
            IntegrationKind.Trapezoid => Integration.Trapezoid(resolution),
            _ => Integration.Midpoint(resolution),
        };
        var text = FllFormat.Write(Systems.Tipper(integration));
        Assert.Contains(expected, text, StringComparison.Ordinal);
        Assert.Equal(integration, FllFormat.Read(text).Outputs[0].Defuzzifier.Integration);
    }

    [Fact]
    public void Keeps_the_Throw_policy_in_a_directive()
    {
        var system = FuzzySystem.Mamdani()
            .Input("x", 0, 1, v => v.OutOfRange(OutOfRangePolicy.Throw).Ramp("r", 0, 1))
            .Output("y", 0, 1, v => v.Triangle("t", 0, 0.5, 1))
            .Rule("if x is r then y is t")
            .Build();
        var text = FllFormat.Write(system);
        Assert.Contains("  lock-range: false\n  # lotfi: out-of-range Throw\n", text, StringComparison.Ordinal);
        Assert.Equal(OutOfRangePolicy.Throw, FllFormat.Read(text).Inputs[0].OutOfRange);
    }

    [Fact]
    public void Writes_round_trip_numbers_under_any_culture() =>
        ModelAssert.UnderPolishCulture(() =>
        {
            var system = FuzzySystem.Mamdani()
                .Input("x", -0.1, 1e-7, v => v.Triangle("t", -0.1, 1e-7, 1.0 / 3))
                .Output("y", 0, 2.5, v => v.Default(-1234567.125).Triangle("t", 0.1, 0.2, 0.30000000000000004))
                .Rule("if x is t then y is t with 0.7")
                .Build();
            var text = FllFormat.Write(system);
            Assert.Contains("range: -0.1 1E-07", text, StringComparison.Ordinal);
            Assert.Contains("term: t Triangle -0.1 1E-07 0.3333333333333333", text, StringComparison.Ordinal);
            Assert.Contains("term: t Triangle 0.1 0.2 0.30000000000000004", text, StringComparison.Ordinal);
            Assert.Contains("default: -1234567.125", text, StringComparison.Ordinal);
            Assert.Contains("with 0.7", text, StringComparison.Ordinal);
            Assert.DoesNotContain(",", text, StringComparison.Ordinal);
            ModelAssert.SameDefinition(system, FllFormat.Read(text));
        });

    [Fact]
    public void Options_set_the_indentation_and_line_ending()
    {
        var text = FllFormat.Write(Systems.Tipper(), new FllWriteOptions { Indent = "\t", NewLine = "\r\n" });
        Assert.StartsWith("Engine:\r\nInputVariable: service\r\n\tenabled: true\r\n", text, StringComparison.Ordinal);
        Assert.DoesNotContain("\r\r", text, StringComparison.Ordinal);
        ModelAssert.SameDefinition(Systems.Tipper(), FllFormat.Read(text));

        Assert.Equal(string.Empty, new FllWriteOptions { Indent = string.Empty }.Indent);
        Assert.Throws<ArgumentException>(() => new FllWriteOptions { Indent = "--" });
        Assert.Throws<ArgumentException>(() => new FllWriteOptions { NewLine = "\r" });
    }

    [Fact]
    public void Code_defined_parts_cannot_be_written()
    {
        static FuzzySystemBuilder Base() => FuzzySystem.Mamdani()
            .Input("x", 0, 1, v => v.Ramp("r", 0, 1))
            .Output("y", 0, 1, v => v.Triangle("t", 0, 0.5, 1))
            .Rule("if x is r then y is t");

        var custom = Base().Input("x", v => v.Custom("c", x => x)).Build();
        ModelAssert.Error(() => FllFormat.Write(custom), 0, "Term 'c' of variable 'x' is a Custom membership function defined by code, which cannot be written to .fll");

        var hedge = Hedge.Create("slightly", x => Math.Pow(x, 1.2));
        var withHedge = Base().Hedge(hedge).Rule("if x is slightly r then y is t").Build();
        ModelAssert.Error(() => FllFormat.Write(withHedge), 0, "Rule 2 ('if x is slightly r then y is t') uses the custom hedge 'slightly'");

        var withNorm = Base().And(new HalfNorm()).Build();
        ModelAssert.Error(() => FllFormat.Write(withNorm), 0, "The conjunction 'Half' is a custom T-norm, which cannot be written to .fll");

        var withSum = Base().Output("y", v => v.Aggregation(new CappedSum())).Build();
        ModelAssert.Error(() => FllFormat.Write(withSum), 0, "The aggregation of output 'y' 'Capped' is a custom S-norm");

        ModelAssert.Error(() => FllFormat.Write(Base().Named("two\nlines").Build()), 0, "The system name 'two\nlines' contains a line break");
    }

    [Fact]
    public void A_term_named_any_cannot_be_used_in_written_rules_because_FuzzyLite_reads_it_as_a_hedge()
    {
        var builder = FuzzySystem.Mamdani()
            .Input("x", 0, 1, v => v.Ramp("any", 0, 1).Ramp("some", 1, 0))
            .Output("y", 0, 1, v => v.Triangle("t", 0, 0.5, 1));
        Assert.Contains("term: any Ramp 0 1", FllFormat.Write(builder.Rule("if x is some then y is t").Build()), StringComparison.Ordinal);
        ModelAssert.Error(() => FllFormat.Write(builder.Rule("if x is not any then y is t").Build()), 0, "Rule 2 ('if x is not any then y is t') uses a term named 'any', which FuzzyLite reads as its hedge 'any'");
    }

    [Fact]
    public void Display_names_are_not_written_because_FuzzyLite_names_are_identifiers()
    {
        var system = FuzzySystem.Mamdani()
            .Input("x", 0, 1, v => v.DisplayName("Service quality").Ramp("r", 0, 1).TermDisplayName("r", "Rising fast"))
            .Output("y", 0, 1, v => v.Triangle("t", 0, 0.5, 1))
            .Rule("if x is r then y is t")
            .Build();
        var text = FllFormat.Write(system);
        Assert.DoesNotContain("Service quality", text, StringComparison.Ordinal);
        Assert.Equal("x", FllFormat.Read(text).Inputs[0].DisplayName);
    }

    private sealed class HalfNorm() : TNorm("Half")
    {
        public override double Compute(double a, double b) => 0.5 * a * b;
    }

    private sealed class CappedSum() : SNorm("Capped")
    {
        public override double Compute(double a, double b) => Math.Min(0.9, a + b);
    }
}
