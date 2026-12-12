namespace Lotfi.Tests;

public class WeightedSystemTests
{
    private static FuzzySystemBuilder Sugeno() => FuzzySystem.Sugeno()
        .Input("x", 0, 10, v => v.Triangle("low", 0, 0, 10).Triangle("high", 0, 10, 10))
        .Input("u", 0, 1, v => v.Ramp("any", -1, 0))
        .Output("z", 0, 100, v => v.Constant("a", 10).Linear("b", [5, 0], 2));

    [Fact]
    public void Sugeno_WeightedAverageAndSum()
    {
        var average = Sugeno().Rules("""
            if x is low then z is a
            if x is high then z is b
            """).Build();
        Assert.Equal((0.6 * 10) + (0.4 * 22), average.Evaluate([4.0, 0.5]).Value, 1e-12);

        var weighted = Sugeno().Rules("""
            if x is low then z is a
            if x is high then z is b with 0.5
            """);
        Assert.Equal(((0.6 * 10) + (0.2 * 22)) / 0.8, weighted.Build().Evaluate([4.0, 0.5]).Value, 1e-12);
        Assert.Equal((0.6 * 10) + (0.2 * 22), weighted.Output("z", v => v.Defuzzifier(Defuzzifier.WeightedSum)).Build().Evaluate([4.0, 0.5]).Value, 1e-12);
    }

    [Fact]
    public void Sugeno_DefaultsAndClamping()
    {
        var system = Sugeno().Rule("if x is high then z is b").Build();
        Assert.Equal(50, system.Evaluate([0.0, 0.5]).Value);
        Assert.Equal(52, system.Evaluate([10.0, 0.5]).Value, 1e-12);

        var clamped = Sugeno().Output("z", v => v.Linear("steep", [20, 0], 0).ClampToRange()).Rule("if x is high then z is steep").Build();
        Assert.Equal(100, clamped.Evaluate([9.0, 0.5]).Value);
    }

    [Fact]
    public void Sugeno_UsesItsDefaultOperators()
    {
        var system = Sugeno().Rule("if x is high and u is any then z is a").Build();
        Assert.Same(TNorm.AlgebraicProduct, system.Conjunction);
        Assert.Same(SNorm.AlgebraicSum, system.Disjunction);
        Assert.Equal(Defuzzifier.WeightedAverage, system.Outputs["z"].Defuzzifier);
        Assert.Equal(0.4 * 1, system.Explain([4.0, 0.5]).Rules[0].AntecedentDegree, 1e-15);
    }

    [Fact]
    public void Tsukamoto_WeightedAverageOfInverses()
    {
        var system = FuzzySystem.Tsukamoto()
            .Input("x", 0, 10, v => v.Ramp("small", 10, 0).Ramp("big", 0, 10))
            .Output("y", 0, 100, v => v.Ramp("low", 100, 0).Sigmoid("high", 50, 0.1))
            .Rules("""
                if x is small then y is low
                if x is big then y is high
                """)
            .Build();
        var expected = ((0.8 * 20) + (0.2 * (50 + (Math.Log((1 / 0.2) - 1) / -0.1)))) / 1.0;
        Assert.Equal(expected, system.Evaluate([2.0]).Value, 1e-12);
        Assert.Same(TNorm.Minimum, system.Conjunction);
    }

    [Fact]
    public void WeightedSystems_ValidateTheirTerms()
    {
        var triangle = Assert.Throws<FuzzyDefinitionException>(() => Sugeno().Output("z", v => v.Triangle("t", 0, 50, 100)).Rule("if x is low then z is a").Build());
        Assert.Equal("Output 'z', term 't': Sugeno outputs need Constant or Linear terms, but this is a Triangle.", triangle.Message);

        var coefficients = Assert.Throws<FuzzyDefinitionException>(() => Sugeno().Output("z", v => v.Linear("c", [1], 0)).Rule("if x is low then z is a").Build());
        Assert.Contains("Linear has 1 coefficient(s), but the system has 2 input(s)", coefficients.Message, StringComparison.Ordinal);

        var centroid = Assert.Throws<FuzzyDefinitionException>(() => Sugeno().Defuzzifier(Defuzzifier.Centroid()).Rule("if x is low then z is a").Build());
        Assert.Equal("Output 'z': Sugeno outputs need Defuzzifier.WeightedAverage or Defuzzifier.WeightedSum, not Centroid.", centroid.Message);

        var tsukamoto = Assert.Throws<FuzzyDefinitionException>(() => FuzzySystem.Tsukamoto()
            .Input("x", 0, 1, v => v.Ramp("r", 0, 1))
            .Output("y", 0, 1, v => v.Triangle("t", 0, 0.5, 1))
            .Rule("if x is r then y is t")
            .Build());
        Assert.Contains("Tsukamoto outputs need strictly monotonic terms", tsukamoto.Message, StringComparison.Ordinal);

        var mamdani = Assert.Throws<FuzzyDefinitionException>(() => FuzzySystem.Mamdani()
            .Defuzzifier(Defuzzifier.WeightedAverage)
            .Input("x", 0, 1, v => v.Ramp("r", 0, 1))
            .Output("y", 0, 1, v => v.Triangle("t", 0, 0.5, 1))
            .Rule("if x is r then y is t")
            .Build());
        Assert.StartsWith("Output 'y': WeightedAverage needs a Sugeno or Tsukamoto system", mamdani.Message, StringComparison.Ordinal);

        var constant = Assert.Throws<FuzzyDefinitionException>(() => FuzzySystem.Mamdani()
            .Input("x", 0, 1, v => v.Ramp("r", 0, 1))
            .Output("y", 0, 1, v => v.Constant("c", 1))
            .Rule("if x is r then y is c")
            .Build());
        Assert.Contains("Constant terms are Sugeno consequents", constant.Message, StringComparison.Ordinal);
    }
}
