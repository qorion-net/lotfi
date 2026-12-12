using Lotfi.Tests.Support;

namespace Lotfi.Tests;

public class MamdaniTests
{
    public static TheoryData<string, string> ExactOperators => new()
    {
        { "Minimum", "Maximum" },
        { "Minimum", "BoundedSum" },
        { "Minimum", "UnboundedSum" },
        { "AlgebraicProduct", "Maximum" },
        { "AlgebraicProduct", "BoundedSum" },
        { "AlgebraicProduct", "UnboundedSum" },
        { "BoundedDifference", "Maximum" },
        { "BoundedDifference", "BoundedSum" },
        { "BoundedDifference", "UnboundedSum" },
    };

    [Theory]
    [MemberData(nameof(ExactOperators))]
    public void ExactPipeline_MatchesBruteForce(string implicationName, string aggregationName)
    {
        TNorm.TryFromName(implicationName, out var implication);
        SNorm.TryFromName(aggregationName, out var aggregation);
        var random = new Random(implicationName.Length * 31 + aggregationName.Length);
        foreach (var kind in new[] { DefuzzifierKind.Centroid, DefuzzifierKind.Bisector })
        {
            var defuzzifier = kind == DefuzzifierKind.Centroid ? Defuzzifier.Centroid(Integration.Exact) : Defuzzifier.Bisector(Integration.Exact);
            var system = Systems.Rich(implication, aggregation, defuzzifier);
            for (var trial = 0; trial < 3; trial++)
            {
                double[] inputs = [100 * random.NextDouble(), (20 * random.NextDouble()) - 10];
                var result = system.Evaluate(inputs);
                var activations = Reference.Activations(system, inputs);
                foreach (var output in system.Outputs)
                {
                    var set = Reference.AggregatedSet(system, output.Name, activations);
                    if (Reference.Area(set, output.Min, output.Max, 1000) == 0)
                    {
                        Assert.Equal(output.DefaultValue, result[output.Name]);
                        continue;
                    }

                    var expected = kind == DefuzzifierKind.Centroid
                        ? Reference.Centroid(set, output.Min, output.Max, 200_000)
                        : Reference.Bisector(set, output.Min, output.Max, 200_000);
                    Assert.Equal(expected, result[output.Name], 1e-4 * (output.Max - output.Min));
                }
            }
        }
    }

    [Fact]
    public void Tipper_ExactCentroid_MatchesMillionPointReference_OnAGrid()
    {
        var system = Systems.Tipper(Integration.Auto);
        foreach (var service in new[] { 0.0, 2.5, 5, 7.5, 10 })
        {
            foreach (var food in new[] { 0.0, 3, 8, 10 })
            {
                var activations = Reference.Activations(system, [service, food]);
                var expected = Reference.Centroid(Reference.AggregatedSet(system, "tip", activations), 0, 30);
                Assert.Equal(expected, system.Evaluate([service, food]).Value, 1e-7);
            }
        }
    }

    [Fact]
    public void SmoothOutputTerms_AreInterpolatedAccurately()
    {
        var system = FuzzySystem.Mamdani()
            .Input("x", 0, 1, v => v.Ramp("low", 1, 0).Ramp("high", 0, 1))
            .Output("y", 0, 10, v => v.Gaussian("a", 3, 1).Bell("b", 7, 1.5, 2))
            .Rules("""
                if x is low then y is a
                if x is high then y is b
                """)
            .Build();
        foreach (var x in new[] { 0.1, 0.35, 0.8 })
        {
            var set = Reference.AggregatedSet(system, "y", Reference.Activations(system, [x]));
            Assert.Equal(Reference.Centroid(set, 0, 10), system.Evaluate([x]).Value, 1e-5);
        }
    }

    [Fact]
    public void MaximaDefuzzifiers_OnPlateaus()
    {
        FuzzySystem Build(Defuzzifier defuzzifier) => FuzzySystem.Mamdani()
            .Defuzzifier(defuzzifier)
            .Input("x", 0, 1, v => v.Ramp("low", 1, 0).Ramp("high", 0, 1))
            .Output("y", 0, 10, v => v.Trapezoid("a", 0, 2, 3, 5).Triangle("b", 4, 7, 10))
            .Rules("""
                if x is low then y is a
                if x is high then y is b
                """)
            .Build();

        // x = 0.25: a is clipped at 0.75 → plateau [1.5, 3.5]; b is clipped at 0.25 (lower).
        Assert.Equal(2.5, Build(Defuzzifier.MeanOfMaxima()).Evaluate([0.25]).Value, 1e-12);
        Assert.Equal(1.5, Build(Defuzzifier.SmallestOfMaxima()).Evaluate([0.25]).Value, 1e-12);
        Assert.Equal(3.5, Build(Defuzzifier.LargestOfMaxima()).Evaluate([0.25]).Value, 1e-12);

        // x = 1: only b fires, unclipped: a single peak at 7.
        Assert.Equal(7, Build(Defuzzifier.MeanOfMaxima()).Evaluate([1.0]).Value, 1e-12);
    }

    [Fact]
    public void RulesOnTheSameTerm_AreCombinedByTheAggregation()
    {
        FuzzySystem Build(SNorm aggregation) => FuzzySystem.Mamdani()
            .Aggregation(aggregation)
            .Input("x", 0, 1, v => v.Ramp("low", 1, 0).Ramp("high", 0, 1))
            .Output("y", 0, 10, v => v.Triangle("t", 0, 2, 4).Triangle("u", 3, 8, 10))
            .Rules("""
                if x is low then y is t
                if x is high then y is t
                if x is high then y is u with 0.5
                """)
            .Build();

        foreach (var aggregation in new[] { SNorm.Maximum, SNorm.BoundedSum, SNorm.UnboundedSum })
        {
            var system = Build(aggregation);
            var set = Reference.AggregatedSet(system, "y", Reference.Activations(system, [0.4]));
            Assert.Equal(Reference.Centroid(set, 0, 10), system.Evaluate([0.4]).Value, 1e-6);
        }
    }

    [Fact]
    public void Hedges_ApplyRightToLeft()
    {
        var system = FuzzySystem.Sugeno()
            .Input("x", 0, 1, v => v.Ramp("hot", 0, 1))
            .Output("y", 0, 1, v => v.Constant("one", 1))
            .Defuzzifier(Defuzzifier.WeightedSum)
            .Rules("""
                if x is not very hot then y is one
                """)
            .Build();
        var explanation = system.Explain([0.6]);
        Assert.Equal(1 - (0.6 * 0.6), explanation.Rules[0].AntecedentDegree, 1e-15);
    }

    [Fact]
    public void SampledSchemes_ApplyTheirQuadrature()
    {
        foreach (var (integration, grid) in new (Integration, Func<double[]>)[]
        {
            (Integration.Midpoint(100), () => Enumerable.Range(0, 100).Select(i => 0 + ((i + 0.5) * (30.0 / 100))).ToArray()),
            (Integration.Riemann(101), () => Enumerable.Range(0, 101).Select(i => i * 30.0 / 100).ToArray()),
        })
        {
            var system = Systems.Tipper(integration);
            var set = Reference.AggregatedSet(system, "tip", Reference.Activations(system, [3.0, 8.0]));
            var x = grid();
            var mu = x.Select(set).ToArray();
            var expected = x.Zip(mu, (a, b) => a * b).Sum() / mu.Sum();
            Assert.Equal(expected, system.Evaluate([3.0, 8.0]).Value, 1e-12);
        }

        var trapezoid = Systems.Tipper(Integration.Trapezoid(301));
        var polygonSet = Reference.AggregatedSet(trapezoid, "tip", Reference.Activations(trapezoid, [3.0, 8.0]));
        var xs = Enumerable.Range(0, 301).Select(i => i * 0.1).ToArray();
        var polygon = new PiecewiseLinear(xs, xs.Select(polygonSet).ToArray());
        Assert.Equal(polygon.Centroid(), trapezoid.Evaluate([3.0, 8.0]).Value, 1e-12);

        // The sampled schemes converge to the exact value.
        var exact = Systems.Tipper(Integration.Exact).Evaluate([3.0, 8.0]).Value;
        Assert.Equal(exact, Systems.Tipper(Integration.Midpoint(100_000)).Evaluate([3.0, 8.0]).Value, 1e-6);
        Assert.Equal(exact, Systems.Tipper(Integration.Trapezoid(100_001)).Evaluate([3.0, 8.0]).Value, 1e-6);
    }

    [Fact]
    public void Auto_FallsBackToMidpointSampling_ForOperatorsWithoutExactForm()
    {
        var auto = Systems.Rich(TNorm.EinsteinProduct, SNorm.AlgebraicSum, Defuzzifier.Centroid());
        var midpoint = Systems.Rich(TNorm.EinsteinProduct, SNorm.AlgebraicSum, Defuzzifier.Centroid(Integration.Midpoint(1024)));
        var random = new Random(9);
        for (var i = 0; i < 50; i++)
        {
            double[] inputs = [100 * random.NextDouble(), (20 * random.NextDouble()) - 10];
            Assert.Equal(midpoint.Evaluate(inputs).Values.ToArray(), auto.Evaluate(inputs).Values.ToArray());
        }
    }

    [Fact]
    public void CustomOperators_AreSupportedBySampling()
    {
        var system = FuzzySystem.Mamdani()
            .And(new GeometricMean())
            .Implication(new GeometricMean())
            .Input("a", 0, 1, v => v.Ramp("high", 0, 1))
            .Input("b", 0, 1, v => v.Ramp("high", 0, 1))
            .Output("y", 0, 1, v => v.Triangle("t", 0, 1, 1))
            .Rule("if a is high and b is high then y is t")
            .Build();
        var explanation = system.Explain([0.25, 1.0]);
        Assert.Equal(0.5, explanation.Rules[0].AntecedentDegree, 1e-15);
        Assert.True(double.IsFinite(explanation.Result.Value));
    }

    [Fact]
    public void ExactIntegration_RejectsSystemsWithoutExactForm()
    {
        FuzzySystemBuilder Builder() => FuzzySystem.Mamdani()
            .Defuzzifier(Defuzzifier.Centroid(Integration.Exact))
            .Input("x", 0, 1, v => v.Ramp("high", 0, 1))
            .Output("y", 0, 1, v => v.Triangle("t", 0, 0.5, 1).Gaussian("g", 0.5, 0.1))
            .Rule("if x is high then y is t");

        Assert.Equal(0.5, Builder().Build().Evaluate([1.0]).Value, 1e-12);
        var smooth = Assert.Throws<FuzzyDefinitionException>(() => Builder().Rule("if x is high then y is g").Build());
        Assert.Equal("Output 'y' uses Integration.Exact, but term 'g' (Gaussian) is not piecewise-linear; use Integration.Auto to approximate it, or a piecewise-linear term.", smooth.Message);
        var implication = Assert.Throws<FuzzyDefinitionException>(() => Builder().Implication(TNorm.EinsteinProduct).Build());
        Assert.Contains("implication EinsteinProduct has no exact piecewise-linear form", implication.Message, StringComparison.Ordinal);
        var aggregation = Assert.Throws<FuzzyDefinitionException>(() => Builder().Aggregation(SNorm.AlgebraicSum).Build());
        Assert.Contains("aggregation AlgebraicSum has no exact piecewise-linear form", aggregation.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void PerOutputAggregationAndDefuzzifier_OverrideTheSystemDefaults()
    {
        var system = FuzzySystem.Mamdani()
            .Input("x", 0, 1, v => v.Ramp("low", 1, 0).Ramp("high", 0, 1))
            .Output("a", 0, 10, v => v.Triangle("t", 0, 2, 4).Triangle("u", 3, 8, 10))
            .Output("b", 0, 10, v => v
                .Triangle("t", 0, 2, 4).Triangle("u", 3, 8, 10)
                .Aggregation(SNorm.UnboundedSum)
                .Defuzzifier(Defuzzifier.LargestOfMaxima(Integration.Exact)))
            .Rules("""
                if x is low then a is t and b is t
                if x is high then a is u and b is u
                """)
            .Build();
        Assert.Same(SNorm.Maximum, system.Outputs["a"].Aggregation);
        Assert.Same(SNorm.UnboundedSum, system.Outputs["b"].Aggregation);
        Assert.Equal(DefuzzifierKind.Centroid, system.Outputs["a"].Defuzzifier.Kind);
        Assert.Equal(Defuzzifier.LargestOfMaxima(Integration.Exact), system.Outputs["b"].Defuzzifier);
        var result = system.Evaluate([0.7]);
        Assert.NotEqual(result["a"], result["b"]);
    }

    [Fact]
    public void NoRuleFired_UsesTheDefault()
    {
        FuzzySystemBuilder Builder() => FuzzySystem.Mamdani()
            .Input("x", 0, 10, v => v.Triangle("mid", 4, 5, 6))
            .Output("y", 0, 30, v => v.Triangle("t", 0, 5, 10))
            .Rule("if x is mid then y is t");

        Assert.Equal(15, Builder().Build().Evaluate([1.0]).Value);
        Assert.Equal(-1, Builder().Output("y", v => v.Default(-1)).Build().Evaluate([1.0]).Value);
        Assert.True(double.IsNaN(Builder().Output("y", v => v.Default(double.NaN)).Build().Evaluate([1.0]).Value));
        Assert.Equal(0, Builder().Output("y", v => v.Default(-1).ClampToRange()).Build().Evaluate([1.0]).Value);

        // A set without area (a zero-width spike) also yields the default.
        var spike = FuzzySystem.Mamdani()
            .Input("x", 0, 10, v => v.Triangle("mid", 4, 5, 6))
            .Output("y", 0, 30, v => v.Triangle("s", 7, 7, 7))
            .Rule("if x is mid then y is s")
            .Build();
        Assert.Equal(15, spike.Evaluate([5.0]).Value);
    }

    private sealed class GeometricMean() : TNorm("GeometricMean")
    {
        public override double Compute(double a, double b) => Math.Sqrt(a * b);
    }
}
