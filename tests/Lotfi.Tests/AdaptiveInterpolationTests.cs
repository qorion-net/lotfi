using Lotfi.Internal;
using Lotfi.Tests.Support;

namespace Lotfi.Tests;

/// <summary>
/// <see cref="Integration.Auto"/> on smooth output terms: the adaptive interpolant built at <c>Build()</c> must follow
/// narrow, wide and offset shapes alike (brute force with 2·10⁶–4·10⁶ samples as the reference).
/// </summary>
public class AdaptiveInterpolationTests
{
    private static readonly double Tolerance = Math.Pow(2, -18);

    private static FuzzySystem Single(MembershipFunction term, double min, double max, Defuzzifier? defuzzifier = null) =>
        FuzzySystem.Mamdani()
            .Defuzzifier(defuzzifier ?? Defuzzifier.Centroid())
            .Input("x", 0, 1, v => v.Ramp("up", 0, 1))
            .Output("y", min, max, v => v.Term("t", term))
            .Rule("if x is up then y is t")
            .Build();

    [Fact]
    public void NarrowAndWideGaussians_AreBothResolved()
    {
        var system = FuzzySystem.Mamdani()
            .Input("x", 0, 1, v => v.Ramp("up", 0, 1))
            .Output("y", 0, 100, v => v.Gaussian("a", 20, 0.02).Gaussian("b", 80, 0.2))
            .Rules("""
                if x is up then y is a
                if x is up then y is b
                """)
            .Build();

        // Two disjoint Gaussians: the centroid is the area-weighted mean of the centres, (20·0.02 + 80·0.2) / 0.22.
        Assert.Equal(820.0 / 11, system.Evaluate([1.0]).Value, 1e-5);
    }

    public static TheoryData<string, double, double> Shapes => new()
    {
        { "Gaussian 20 0.02", 0, 100 },
        { "Gaussian 1000003 0.0001", 1e6, 1e6 + 10 },
        { "Gaussian 0 1.5", 0, 10 },
        { "Gaussian 50 30", 0, 100 },
        { "Bell 30 0.05 2", 0, 100 },
        { "Bell 5 1.2 20", 0, 10 },
        { "Bell -2999995 0.3 3", -3e6, -3e6 + 10 },
        { "Sigmoid 5 1000", 0, 10 },
        { "Sigmoid 50 -0.12", 0, 100 },
        { "Sigmoid -299998 40", -3e5, -3e5 + 10 },
        { "SigmoidDifference 2 30 -30 2.5", 0, 10 },
        { "Spike 5 0.01", 0, 10 },
        { "Cosine 5 0.1", 0, 10 },
    };

    private static MembershipFunction Parse(string text)
    {
        var words = text.Split(' ');
        var p = words.Skip(1).Select(w => double.Parse(w, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        return words[0] switch
        {
            "Gaussian" => MembershipFunction.Gaussian(p[0], p[1]),
            "Bell" => MembershipFunction.Bell(p[0], p[1], p[2]),
            "Sigmoid" => MembershipFunction.Sigmoid(p[0], p[1]),
            "SigmoidDifference" => MembershipFunction.SigmoidDifference(p[0], p[1], p[2], p[3]),
            "Spike" => MembershipFunction.Spike(p[0], p[1]),
            _ => MembershipFunction.Cosine(p[0], p[1]),
        };
    }

    [Theory]
    [MemberData(nameof(Shapes))]
    public void Auto_MatchesBruteForce_AtSeveralWidthsAndOffsets(string shape, double min, double max)
    {
        var term = Parse(shape);
        var range = max - min;
        foreach (var activation in new[] { 1.0, 0.35 })
        {
            var centroid = Single(term, min, max);
            var bisector = Single(term, min, max, Defuzzifier.Bisector());
            Func<double, double> clipped = x => Math.Min(activation, term.Evaluate(x));
            Assert.Equal(Reference.Centroid(clipped, min, max, 4_000_000), centroid.Evaluate([activation]).Value, 2e-6 * range);
            Assert.Equal(Reference.Bisector(clipped, min, max, 2_000_000), bisector.Evaluate([activation]).Value, 5e-6 * range);
        }
    }

    [Theory]
    [MemberData(nameof(Shapes))]
    public void Interpolant_StaysWithinTheToleranceOfTheTermHeight(string shape, double min, double max)
    {
        var term = Parse(shape);
        var set = AdaptiveInterpolation.Interpolate(term, min, max);
        Assert.InRange(set.Count - 1, 64, 1500);
        Assert.Equal(min, set.X[0]);
        Assert.Equal(max, set.X[set.Count - 1]);

        double worst = 0, height = 0;
        const int n = 1_000_000;
        for (var i = 0; i <= n; i++)
        {
            var x = min + ((max - min) * i / n);
            var y = term.Evaluate(x);
            height = Math.Max(height, y);
            worst = Math.Max(worst, Math.Abs(set.Evaluate(x) - y));
        }

        Assert.True(worst <= 1.1 * Tolerance * height, $"{shape}: max error {worst / height:E3}·height with {set.Count - 1} segments");
    }

    [Fact]
    public void Interpolant_IsDeterministic_AndPinned()
    {
        var gaussian = MembershipFunction.Gaussian(5, 1.5);
        var first = AdaptiveInterpolation.Interpolate(gaussian, 0, 10);
        var second = AdaptiveInterpolation.Interpolate(gaussian, 0, 10);
        Assert.Equal(first.X.ToArray(), second.X.ToArray());
        Assert.Equal(first.Y.ToArray(), second.Y.ToArray());

        // Pins the procedure of SPEC §2.4 (a port must produce the same breakpoints).
        Assert.Equal(1001, first.Count);
        Assert.Equal(0, first.X[0]);
        Assert.Contains(5.0, first.X.ToArray());
        Assert.Contains(3.5, first.X.ToArray());
        Assert.Contains(6.5, first.X.ToArray());
    }

    [Fact]
    public void CustomFunctions_UseTheUniformSeedsAndTheSameRefinement()
    {
        var custom = MembershipFunction.Custom(x => Math.Pow(Math.Sin(x), 2));
        var set = AdaptiveInterpolation.Interpolate(custom, 0, 10);
        Assert.InRange(set.Count - 1, 64, AdaptiveInterpolation.MaxSegments);
        for (var i = 0; i <= 100_000; i++)
        {
            var x = i / 10_000.0;
            Assert.True(Math.Abs(set.Evaluate(x) - custom.Evaluate(x)) <= 1.1 * Tolerance, $"x = {x}");
        }

        // A step cannot be interpolated, but refinement narrows it down to the minimum width and stays bounded.
        var step = AdaptiveInterpolation.Interpolate(MembershipFunction.Custom(x => x < 3.3 ? 0 : 1), 0, 10);
        Assert.InRange(step.Count - 1, 64, 200);
        Assert.Equal((3.3 + 10) / 2, step.Centroid(), 1e-9);
    }

    [Fact]
    public void Pathological_Functions_AreCappedAtTheSegmentLimit()
    {
        // Noise never meets the tolerance: refinement stops before exceeding the cap.
        var noise = MembershipFunction.Custom(x => (Math.Sin(x * 1e4) * Math.Sin(x * 3.7e5)) + 1);
        var set = AdaptiveInterpolation.Interpolate(noise, 0, 10);
        Assert.InRange(set.Count - 1, 1, AdaptiveInterpolation.MaxSegments);
    }
}
