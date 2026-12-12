namespace Lotfi.Tests;

public class DefuzzifierTests
{
    [Fact]
    public void Integration_HasValueSemantics()
    {
        Assert.Equal(IntegrationKind.Auto, Integration.Auto.Kind);
        Assert.Equal(1024, Integration.Auto.Resolution);
        Assert.Equal(0, Integration.Exact.Resolution);
        Assert.Equal(Integration.Midpoint(100), Integration.Midpoint(100));
        Assert.NotEqual(Integration.Midpoint(100), Integration.Riemann(100));
        Assert.Equal("Midpoint(100)", Integration.Midpoint(100).ToString());
        Assert.Equal("Exact", Integration.Exact.ToString());
        Assert.Throws<ArgumentOutOfRangeException>(() => Integration.Midpoint(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => Integration.Riemann(1));
        Assert.Throws<ArgumentOutOfRangeException>(() => Integration.Trapezoid(1));
    }

    [Fact]
    public void Defuzzifier_NamesFollowFuzzyLite()
    {
        Assert.Equal("Centroid", Defuzzifier.Centroid().Name);
        Assert.Equal("Bisector", Defuzzifier.Bisector().Name);
        Assert.Equal("MeanOfMaximum", Defuzzifier.MeanOfMaxima().Name);
        Assert.Equal("SmallestOfMaximum", Defuzzifier.SmallestOfMaxima().Name);
        Assert.Equal("LargestOfMaximum", Defuzzifier.LargestOfMaxima().Name);
        Assert.Equal("WeightedAverage", Defuzzifier.WeightedAverage.Name);
        Assert.Equal("WeightedSum", Defuzzifier.WeightedSum.Name);
        Assert.Same(Integration.Auto, Defuzzifier.Centroid().Integration);
        Assert.Null(Defuzzifier.WeightedSum.Integration);
        Assert.True(Defuzzifier.WeightedSum.IsWeighted);
        Assert.Equal(Defuzzifier.Bisector(Integration.Riemann(101)), Defuzzifier.Bisector(Integration.Riemann(101)));
        Assert.NotEqual(Defuzzifier.Bisector(), Defuzzifier.Centroid());
        Assert.Equal("Centroid (Trapezoid(301))", Defuzzifier.Centroid(Integration.Trapezoid(301)).ToString());
    }

    private static FuzzySystem Plateau(Defuzzifier defuzzifier) => FuzzySystem.Mamdani()
        .Defuzzifier(defuzzifier)
        .Input("x", 0, 1, v => v.Ramp("low", 1, 0).Ramp("high", 0, 1))
        .Output("y", 0, 10, v => v.Trapezoid("a", 0, 2, 3, 5).Triangle("b", 4, 7, 10))
        .Rules("""
            if x is low then y is a
            if x is high then y is b
            """)
        .Build();

    [Theory]
    [InlineData(IntegrationKind.Midpoint, 1000)]
    [InlineData(IntegrationKind.Riemann, 1001)]
    [InlineData(IntegrationKind.Trapezoid, 1001)]
    public void SampledSchemes_ApproachTheExactMaximaAndBisector(IntegrationKind kind, int resolution)
    {
        var integration = kind switch
        {
            IntegrationKind.Midpoint => Integration.Midpoint(resolution),
            IntegrationKind.Riemann => Integration.Riemann(resolution),
            _ => Integration.Trapezoid(resolution),
        };
        double[] input = [0.25];
        Assert.Equal(2.5, Plateau(Defuzzifier.MeanOfMaxima(integration)).Evaluate(input).Value, 0.01);
        Assert.Equal(1.5, Plateau(Defuzzifier.SmallestOfMaxima(integration)).Evaluate(input).Value, 0.01);
        Assert.Equal(3.5, Plateau(Defuzzifier.LargestOfMaxima(integration)).Evaluate(input).Value, 0.01);
        var exactBisector = Plateau(Defuzzifier.Bisector(Integration.Exact)).Evaluate(input).Value;
        Assert.Equal(exactBisector, Plateau(Defuzzifier.Bisector(integration)).Evaluate(input).Value, 0.01);
    }
}
