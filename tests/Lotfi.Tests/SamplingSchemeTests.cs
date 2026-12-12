using Lotfi.Engine.Sampling;

namespace Lotfi.Tests;

/// <summary>
/// The tool-specific rules of the sampling schemes (verified against the tools by tests/Lotfi.Conformance.Tests; these
/// pin the rules themselves on small hand-checked cases).
/// </summary>
public class SamplingSchemeTests
{
    /// <summary>
    /// Regression: the grid was Octave 11's symmetric linspace. MATLAB R2026b's evalfis samples at
    /// <c>min + (i·(max − min))/(n − 1)</c>, without forcing the last point to max and without the symmetric form that
    /// MATLAB's own linspace uses for [−a, a] (values read back from evalfis).
    /// </summary>
    [Fact]
    public void Riemann_Grid_IsTheEvalfisGrid()
    {
        var grid = RiemannScheme.Instance.Grid(0, 100, 1001);
        Assert.Equal(1001, grid.Length);
        for (var i = 0; i < grid.Length; i++)
        {
            Assert.Equal((i * 100.0) / 1000, grid[i]);
        }

        Assert.Equal(7.3000000000000007, RiemannScheme.Instance.Grid(-10, 7.3, 101)[100]);
        Assert.Equal(-57.600000000000001, RiemannScheme.Instance.Grid(-60, 60, 101)[2]);
        Assert.Equal(-49.200000000000003, RiemannScheme.Instance.Grid(-60, 60, 101)[9]);
        Assert.Equal(new[] { -2.0, 0.0, 2.0 }, RiemannScheme.Instance.Grid(-2, 2, 3));
        Assert.Equal(new[] { 1.0, 4.0 }, RiemannScheme.Instance.Grid(1, 4, 2));
    }

    [Fact]
    public void Trapezoid_Grid_IsNumpyLinspace()
    {
        var grid = TrapezoidScheme.Instance.Grid(0, 25, 301);
        var step = 25.0 / 300;
        for (var i = 0; i < 300; i++)
        {
            Assert.Equal((i * step) + 0, grid[i]);
        }

        Assert.Equal(25, grid[300]);
    }

    /// <summary>
    /// Regression: the bisector followed the Octave toolkit (smallest index whose masked trapz area exceeds half).
    /// MATLAB's evalfis and defuzz take the first sample at which the running sum reaches half the total: defuzz(1:4,
    /// [1 2 3 4], 'bisector') is 3 and defuzz(1:4, [1 0 0 1], 'bisector') is 1, where the toolkit gives the last sample.
    /// </summary>
    [Fact]
    public void Riemann_Bisector_IsTheFirstSampleWhereTheRunningSumReachesHalf()
    {
        var ramp = FuzzySystem.Mamdani()
            .Defuzzifier(Defuzzifier.Bisector(Integration.Riemann(4)))
            .Input("x", 0, 1, v => v.Ramp("on", 0, 1))
            .Output("y", 1, 4, v => v.Ramp("up", 0, 4))
            .Rules("if x is on then y is up")
            .Build();
        Assert.Equal(3, ramp.Evaluate([1.0]).Value);

        var ends = FuzzySystem.Mamdani()
            .Defuzzifier(Defuzzifier.Bisector(Integration.Riemann(4)))
            .Input("x", 0, 1, v => v.Ramp("on", 0, 1))
            .Output("y", 1, 4, v => v.Triangle("left", 1, 1, 2).Triangle("right", 3, 4, 4))
            .Rules("""
                if x is on then y is left
                if x is on then y is right
                """)
            .Build();
        Assert.Equal(1, ends.Evaluate([1.0]).Value);

        // Two equal triangles around a gap on 11 points (MATLAB: 1; the exact bisector is anywhere in the gap).
        var gap = FuzzySystem.Mamdani()
            .Defuzzifier(Defuzzifier.Bisector(Integration.Riemann(11)))
            .Input("x", 0, 1, v => v.Ramp("on", 0, 1))
            .Output("y", 0, 10, v => v.Triangle("left", 0, 1, 2).Triangle("right", 8, 9, 10))
            .Rules("""
                if x is on then y is left
                if x is on then y is right
                """)
            .Build();
        Assert.Equal(1, gap.Evaluate([1.0]).Value);
    }

    /// <summary>
    /// Regression: smallest and largest of maxima took the smallest and largest x. MATLAB takes the maximum sample with
    /// the smallest or largest absolute x, the first in x order among equal |x| (values from evalfis on 21 points).
    /// </summary>
    [Theory]
    [InlineData("peaks", -5.0, -5.0, 0.0)]
    [InlineData("ends", -9.0, -10.0, 0.0)]
    [InlineData("mixed", -5.0, 10.0, 4.666666666666667)]
    public void Riemann_Maxima_UseTheAbsoluteValueLikeMatlab(string sets, double smallest, double largest, double mean)
    {
        FuzzySystem System(Defuzzifier defuzzifier) => FuzzySystem.Mamdani()
            .Defuzzifier(defuzzifier)
            .Input("x", 0, 1, v => v.Ramp("on", 0, 1))
            .Output("y", -10, 10, v => v
                .Triangle("neg", -7, -5, -3).Triangle("pos", 3, 5, 7)
                .Trapezoid("lo", -11, -10, -9, -8).Trapezoid("hi", 8, 9, 10, 11))
            .Rules(sets switch
            {
                "peaks" => "if x is on then y is neg\nif x is on then y is pos",
                "ends" => "if x is on then y is lo\nif x is on then y is hi",
                _ => "if x is on then y is hi\nif x is on then y is neg",
            })
            .Build();

        Assert.Equal(smallest, System(Defuzzifier.SmallestOfMaxima(Integration.Riemann(21))).Evaluate([1.0]).Value);
        Assert.Equal(largest, System(Defuzzifier.LargestOfMaxima(Integration.Riemann(21))).Evaluate([1.0]).Value);
        Assert.Equal(mean, System(Defuzzifier.MeanOfMaxima(Integration.Riemann(21))).Evaluate([1.0]).Value, 1e-12);
    }

    /// <summary>
    /// Two equal triangles around a gap: scikit-fuzzy's bisector stops in the first segment whose accumulated area reaches
    /// half (the gap's left end), where the exact bisector is the gap midpoint.
    /// </summary>
    [Fact]
    public void Trapezoid_Bisector_StopsAtTheFirstSegmentThatReachesHalf()
    {
        FuzzySystem System(Integration integration) => FuzzySystem.Mamdani()
            .Defuzzifier(Defuzzifier.Bisector(integration))
            .Input("x", 0, 1, v => v.Ramp("on", 0, 1))
            .Output("y", 0, 10, v => v.Triangle("left", 0, 1, 2).Triangle("right", 8, 9, 10))
            .Rules("""
                if x is on then y is left
                if x is on then y is right
                """)
            .Build();

        Assert.Equal(2, System(Integration.Trapezoid(11)).Evaluate([1.0]).Value, 1e-12);
        Assert.Equal(5, System(Integration.Exact).Evaluate([1.0]).Value, 1e-12);
    }

    /// <summary>
    /// pyfuzzylite averages every sample whose normalised cumulative sum is closest to one half: here the sample at 1.5,
    /// where the cumulative sum reaches half, and the six gap samples after it (1.5 … 7.5), so 4.5 rather than the gap
    /// centre 5.
    /// </summary>
    [Fact]
    public void Midpoint_Bisector_AveragesTheTiedSamplesOfAGap()
    {
        var system = FuzzySystem.Mamdani()
            .Defuzzifier(Defuzzifier.Bisector(Integration.Midpoint(10)))
            .Input("x", 0, 1, v => v.Ramp("on", 0, 1))
            .Output("y", 0, 10, v => v.Rectangle("left", 0, 2).Rectangle("right", 8, 10))
            .Rules("""
                if x is on then y is left
                if x is on then y is right
                """)
            .Build();
        Assert.Equal(4.5, system.Evaluate([1.0]).Value, 1e-12);
    }
}
