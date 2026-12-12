namespace Lotfi.Tests;

public class OperatorTests
{
    private static readonly TNorm[] TNorms =
    [
        TNorm.Minimum, TNorm.AlgebraicProduct, TNorm.BoundedDifference, TNorm.DrasticProduct,
        TNorm.EinsteinProduct, TNorm.HamacherProduct, TNorm.NilpotentMinimum,
    ];

    private static readonly SNorm[] SNorms =
    [
        SNorm.Maximum, SNorm.AlgebraicSum, SNorm.BoundedSum, SNorm.DrasticSum, SNorm.EinsteinSum,
        SNorm.HamacherSum, SNorm.NilpotentMaximum, SNorm.NormalizedSum, SNorm.UnboundedSum,
    ];

    private static IEnumerable<double> Samples()
    {
        var random = new Random(1234);
        yield return 0;
        yield return 1;
        yield return 0.5;
        for (var i = 0; i < 300; i++)
        {
            yield return random.NextDouble();
        }
    }

    [Fact]
    public void TNorms_SatisfyAxioms()
    {
        var samples = Samples().ToArray();
        foreach (var norm in TNorms)
        {
            foreach (var a in samples)
            {
                Assert.Equal(a, norm.Compute(a, 1), 1e-15);
                Assert.Equal(0, norm.Compute(a, 0), 1e-15);
                foreach (var b in samples.Take(40))
                {
                    Assert.Equal(norm.Compute(a, b), norm.Compute(b, a), 1e-15);
                    var c = Math.Min(1, a + 0.1);
                    Assert.True(norm.Compute(a, b) <= norm.Compute(c, b) + 1e-14, $"{norm} is not monotonic at ({a}, {b})");
                    foreach (var d in samples.Take(10))
                    {
                        Assert.Equal(norm.Compute(norm.Compute(a, b), d), norm.Compute(a, norm.Compute(b, d)), 1e-12);
                    }
                }
            }
        }
    }

    [Fact]
    public void SNorms_SatisfyAxioms()
    {
        // HamacherSum's FuzzyLite form (a + b − 2ab) / (1 − ab) cancels as ab → 1, so results near 1 carry
        // relative rounding errors of order 1e-14; the axioms hold up to that rounding.
        const double rounding = 1e-12;
        var samples = Samples().ToArray();
        foreach (var norm in SNorms)
        {
            foreach (var a in samples)
            {
                Assert.Equal(a, norm.Compute(a, 0), 1e-15);
                if (norm != SNorm.UnboundedSum)
                {
                    Assert.Equal(1, norm.Compute(a, 1), rounding);
                }

                foreach (var b in samples.Take(40))
                {
                    Assert.Equal(norm.Compute(a, b), norm.Compute(b, a), 1e-15);
                    var c = Math.Min(1, a + 0.1);
                    Assert.True(norm.Compute(a, b) <= norm.Compute(c, b) + rounding, $"{norm} is not monotonic at ({a}, {b})");
                }
            }
        }
    }

    public static TheoryData<string, double, double, double> TNormValues => new()
    {
        { "Minimum", 0.3, 0.6, 0.3 },
        { "AlgebraicProduct", 0.3, 0.6, 0.18 },
        { "BoundedDifference", 0.3, 0.6, 0 },
        { "BoundedDifference", 0.7, 0.6, 0.3 },
        { "DrasticProduct", 0.3, 0.6, 0 },
        { "DrasticProduct", 1, 0.4, 0.4 },
        { "EinsteinProduct", 0.3, 0.6, 0.18 / 1.28 },
        { "HamacherProduct", 0.3, 0.6, 0.25 },
        { "HamacherProduct", 0, 0, 0 },
        { "NilpotentMinimum", 0.3, 0.6, 0 },
        { "NilpotentMinimum", 0.7, 0.6, 0.6 },
    };

    [Theory]
    [MemberData(nameof(TNormValues))]
    public void TNorm_MatchesFuzzyLiteDefinition(string name, double a, double b, double expected)
    {
        Assert.True(TNorm.TryFromName(name, out var norm));
        Assert.Equal(name, norm.Name);
        Assert.Equal(expected, norm.Compute(a, b), 1e-15);
    }

    public static TheoryData<string, double, double, double> SNormValues => new()
    {
        { "Maximum", 0.3, 0.6, 0.6 },
        { "AlgebraicSum", 0.3, 0.6, 0.72 },
        { "BoundedSum", 0.3, 0.6, 0.9 },
        { "BoundedSum", 0.7, 0.6, 1 },
        { "DrasticSum", 0.3, 0.6, 1 },
        { "DrasticSum", 0, 0.4, 0.4 },
        { "EinsteinSum", 0.3, 0.6, 0.9 / 1.18 },
        { "HamacherSum", 0.3, 0.6, 0.54 / 0.82 },
        { "HamacherSum", 1, 1, 1 },
        { "NilpotentMaximum", 0.3, 0.6, 0.6 },
        { "NilpotentMaximum", 0.7, 0.6, 1 },
        { "NormalizedSum", 0.3, 0.6, 0.9 },
        { "NormalizedSum", 0.7, 0.6, 1 },
        { "UnboundedSum", 0.7, 0.6, 1.3 },
    };

    [Theory]
    [MemberData(nameof(SNormValues))]
    public void SNorm_MatchesFuzzyLiteDefinition(string name, double a, double b, double expected)
    {
        Assert.True(SNorm.TryFromName(name, out var norm));
        Assert.Equal(name, norm.Name);
        Assert.Equal(expected, norm.Compute(a, b), 1e-15);
    }

    [Fact]
    public void TryFromName_RejectsUnknownNames()
    {
        Assert.False(TNorm.TryFromName("minimum", out _));
        Assert.False(SNorm.TryFromName("Sum", out _));
        Assert.False(Hedge.TryFromName("Very", out _));
    }

    public static TheoryData<string, double, double> HedgeValues => new()
    {
        { "not", 0.25, 0.75 },
        { "not", 0.75, 0.25 },
        { "very", 0.25, 0.0625 },
        { "very", 0.75, 0.5625 },
        { "somewhat", 0.25, 0.5 },
        { "somewhat", 0.75, Math.Sqrt(0.75) },
        { "extremely", 0.25, 0.125 },
        { "extremely", 0.75, 0.875 },
        { "seldom", 0.25, Math.Sqrt(0.125) },
        { "seldom", 0.75, 1 - Math.Sqrt(0.125) },
    };

    [Theory]
    [MemberData(nameof(HedgeValues))]
    public void Hedge_MatchesFuzzyLiteDefinition(string name, double degree, double expected)
    {
        Assert.True(Hedge.TryFromName(name, out var hedge));
        Assert.Equal(expected, hedge.Apply(degree), 1e-15);
    }

    [Fact]
    public void Hedges_AreMonotonicWithFixedEnds()
    {
        foreach (var hedge in new[] { Hedge.Very, Hedge.Somewhat, Hedge.Extremely, Hedge.Seldom })
        {
            Assert.Equal(0, hedge.Apply(0), 1e-15);
            Assert.Equal(1, hedge.Apply(1), 1e-15);
            for (var i = 0; i < 100; i++)
            {
                Assert.True(hedge.Apply(i / 100.0) <= hedge.Apply((i + 1) / 100.0), $"{hedge} decreases at {i / 100.0}");
            }
        }

        Assert.Equal(1, Hedge.Not.Apply(0));
        Assert.Equal(0, Hedge.Not.Apply(1));
    }

    [Fact]
    public void CustomHedge_ValidatesItsName()
    {
        var slightly = Hedge.Create("slightly", x => Math.Pow(x, 1.7));
        Assert.Equal("slightly", slightly.Name);
        Assert.Equal(Math.Pow(0.5, 1.7), slightly.Apply(0.5));
        Assert.Throws<ArgumentException>(() => Hedge.Create("if", x => x));
        Assert.Throws<ArgumentException>(() => Hedge.Create("two words", x => x));
        Assert.Throws<ArgumentNullException>(() => Hedge.Create("ok", null!));
    }
}
