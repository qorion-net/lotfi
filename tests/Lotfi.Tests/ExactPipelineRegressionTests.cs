using Lotfi.Tests.Support;

namespace Lotfi.Tests;

/// <summary>
/// Regression tests for the exact pipeline: crossings at tiny activations, degrees above 1, maxima over the essential
/// supremum, denormal activations and user-defined piecewise-linear terms with breakpoints outside the range.
/// </summary>
public class ExactPipelineRegressionTests
{
    private static PiecewiseLinear Pwl(params (double X, double Y)[] points) => PiecewiseLinear.FromPoints(points);

    // ---------------------------------------------------------------------------------------------------------------
    // Clipping at a tiny level must stay a clip (the crossings are kept even when they round onto a segment end).
    // ---------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(1e-17)]
    [InlineData(1e-30)]
    [InlineData(1e-300)]
    public void ClipAtTinyLevel_IsAPlateau_NotAScaledTriangle(double alpha)
    {
        var clipped = Pwl((0, 0), (1, 1), (10, 0)).ClipAt(alpha);
        Assert.Equal(5, clipped.Centroid(), 1e-12);
        Assert.Equal(5, clipped.Bisector(), 1e-12);
        Assert.Equal(alpha, clipped.Evaluate(9.999999));
    }

    [Theory]
    [InlineData(1e6, 1e-12)]
    [InlineData(1e6, 1e-9)]
    [InlineData(-3e9, 1e-7)]
    public void ClipAtSmallLevel_FarFromTheOrigin_IsAPlateau(double offset, double alpha)
    {
        var triangle = MembershipFunction.Triangle(offset, offset + 1, offset + 10).ToPiecewiseLinear(offset, offset + 10, 1);
        var clipped = triangle.ClipAt(alpha);
        Assert.Equal(5, clipped.Centroid() - offset, 1e-5);
        Assert.Equal(alpha * 10, clipped.Area(), alpha * 10 * 1e-5);
    }

    [Fact]
    public void BoundedDifference_CrossingsRoundingOntoSegmentEnds_AreKept()
    {
        var alpha = 1 - Math.Pow(2, -52);
        var implied = MembershipFunction.Triangle(1e6, 1e6 + 1, 1e6 + 10).ToPiecewiseLinear(1e6, 1e6 + 10, 1).BoundedDifference(alpha);
        Assert.Equal(1e6 + (11.0 / 3), implied.Centroid(), 1e-6);
        Assert.Equal(0, implied.Evaluate(1e6));
    }

    [Fact]
    public void Max_IntersectionsRoundingOntoSegmentEnds_AreKept()
    {
        // The lines cross a fraction 1e-12 into the segment, which rounds onto its start at this offset.
        var x0 = 1e6;
        var f = Pwl((x0, 1e-12), (x0 + 1, 0));
        var g = Pwl((x0, 0), (x0 + 1, 1 - 1e-12));
        var max = PiecewiseLinear.Max(f, g);
        for (var i = 0; i <= 100; i++)
        {
            var x = x0 + (i / 100.0);
            Assert.Equal(Math.Max(f.Evaluate(x), g.Evaluate(x)), max.Evaluate(x), 1e-12);
        }
    }

    /// <summary>Two Gaussian inputs whose far tails give tiny activations: the exact result must follow the reference.</summary>
    [Fact]
    public void FarTailActivations_FollowTheReference()
    {
        var system = FuzzySystem.Mamdani()
            .Input("x", 0, 100, v => v.Gaussian("lo", 0, 5).Gaussian("hi", 100, 5))
            .Output("y", 0, 100, v => v.Triangle("small", 0, 20, 40).Triangle("large", 60, 80, 100))
            .Rules("""
                if x is lo then y is small
                if x is hi then y is large
                """)
            .Build();
        foreach (var x in new[] { 30.0, 40, 45, 49, 50.5, 55, 62, 70 })
        {
            var activations = Reference.Activations(system, [x]);
            var expected = Reference.Centroid(Reference.AggregatedSet(system, "y", activations), 0, 100);
            Assert.Equal(expected, system.Evaluate([x]).Value, 1e-5);
        }
    }

    // ---------------------------------------------------------------------------------------------------------------
    // Degrees above 1 (heights > 1, UnboundedSum disjunction, custom norms): exact = sampled = FuzzyLite.
    // ---------------------------------------------------------------------------------------------------------------

    [Fact]
    public void BoundedSum_ClipsTheFirstImpliedSetAtOne()
    {
        FuzzySystem Build(Integration integration) => FuzzySystem.Mamdani()
            .Implication(TNorm.AlgebraicProduct)
            .Aggregation(SNorm.BoundedSum)
            .Defuzzifier(Defuzzifier.Centroid(integration))
            .Input("x", 0, 1, v => v.Ramp("up", 0, 1))
            .Output("y", 0, 10, v => v.Triangle("t", 0, 2, 10, height: 2))
            .Rule("if x is up then y is t")
            .Build();

        var expected = Pwl((0, 0), (1, 1), (6, 1), (10, 0)).Centroid();
        Assert.Equal(13.0 / 3, expected, 1e-12);
        Assert.Equal(expected, Build(Integration.Exact).Evaluate([1.0]).Value, 1e-12);
        Assert.Equal(expected, Build(Integration.Midpoint(20_000)).Evaluate([1.0]).Value, 1e-6);
    }

    [Fact]
    public void BoundedDifference_ActivationAboveOne_LiftsTheWholeRange()
    {
        FuzzySystem Build(Integration integration) => FuzzySystem.Mamdani()
            .Implication(TNorm.BoundedDifference)
            .Defuzzifier(Defuzzifier.Centroid(integration))
            .Input("x", 0, 1, v => v.Ramp("up", 0, 1, height: 2))
            .Output("y", 0, 10, v => v.Triangle("t", 1, 2, 3))
            .Rule("if x is up then y is t")
            .Build();

        // max(0, μ + 2 − 1) = μ + 1 on [0, 10]: area 11, first moment 50 + 2.
        Assert.Equal(52.0 / 11, Build(Integration.Exact).Evaluate([1.0]).Value, 1e-12);
        Assert.Equal(52.0 / 11, Build(Integration.Midpoint(20_000)).Evaluate([1.0]).Value, 1e-6);
    }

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

    /// <summary>Random systems with heights up to 2 and activations above 1, exact vs brute force (the FuzzyLite semantics).</summary>
    [Theory]
    [MemberData(nameof(ExactOperators))]
    public void DegreesAboveOne_ExactMatchesBruteForce(string implicationName, string aggregationName)
    {
        TNorm.TryFromName(implicationName, out var implication);
        SNorm.TryFromName(aggregationName, out var aggregation);
        var random = new Random((implicationName.Length * 31) + (aggregationName.Length * 7) + implicationName[0] + aggregationName[1]);
        var aboveOne = 0;
        for (var trial = 0; trial < 5; trial++)
        {
            var system = RandomSystem(random, implication!, aggregation!);
            for (var point = 0; point < 3; point++)
            {
                double[] inputs = [random.NextDouble(), random.NextDouble()];
                var activations = Reference.Activations(system, inputs);
                aboveOne += activations.Count(a => a > 1);
                var set = Reference.AggregatedSet(system, "y", activations);
                var result = system.Evaluate(inputs);
                if (activations.All(a => !(a > 0)))
                {
                    Assert.Equal(5, result["y"]);
                    continue;
                }

                if (Reference.Area(set, 0, 10, 200_000) == 0)
                {
                    // The sampled reference cannot see a sliver of positive membership; nothing to compare.
                    continue;
                }

                Assert.Equal(Reference.Centroid(set, 0, 10, 200_000), result["y"], 1e-4);
                var bisector = Reference.Bisector(set, 0, 10, 200_000);
                if (set(bisector) > 0)
                {
                    Assert.Equal(bisector, result["z"], 2e-3);
                }
            }
        }

        Assert.True(aboveOne > 10, $"only {aboveOne} activations above 1");
    }

    private static FuzzySystem RandomSystem(Random random, TNorm implication, SNorm aggregation)
    {
        double Height() => 0.2 + (1.8 * random.NextDouble());
        string[] terms = ["up", "down", "mid"];
        var builder = FuzzySystem.Mamdani()
            .Or(SNorm.UnboundedSum)
            .Implication(implication)
            .Aggregation(aggregation)
            .Defuzzifier(Defuzzifier.Centroid(Integration.Exact))
            .Input("a", 0, 1, v => v.Ramp("up", 0, 1, 1 + random.NextDouble()).Ramp("down", 1, 0, Height()).Triangle("mid", 0, 0.5, 1, 1 + random.NextDouble()))
            .Input("b", 0, 1, v => v.Ramp("up", 0, 1, Height()).Ramp("down", 1, 0, 1 + random.NextDouble()).Triangle("mid", 0, 0.5, 1, Height()));
        var outputTerms = new List<(string Name, MembershipFunction Function)>();
        for (var t = 0; t < 4; t++)
        {
            var a = (14 * random.NextDouble()) - 2;
            var width = 1 + (5 * random.NextDouble());
            MembershipFunction function = (t % 3) switch
            {
                0 => MembershipFunction.Triangle(a, a + (width * random.NextDouble()), a + width, Height()),
                1 => MembershipFunction.Trapezoid(a, a + (0.3 * width), a + (0.6 * width), a + width, Height()),
                _ => MembershipFunction.Rectangle(a, a + width, Height()),
            };
            outputTerms.Add(($"t{t}", function));
        }

        builder.Output("y", 0, 10, v => outputTerms.ForEach(t => v.Term(t.Name, t.Function)));
        builder.Output("z", 0, 10, v =>
        {
            outputTerms.ForEach(t => v.Term(t.Name, t.Function));
            v.Defuzzifier(Defuzzifier.Bisector(Integration.Exact));
        });
        for (var r = 0; r < 6; r++)
        {
            string P(string variable) => $"{variable} is {(random.Next(4) == 0 ? "very " : string.Empty)}{terms[random.Next(3)]}";
            var antecedent = random.Next(3) switch
            {
                0 => P("a"),
                1 => $"{P("a")} or {P("b")}",
                _ => $"{P("a")} and {P("b")} or {P("b")}",
            };
            var term = $"t{random.Next(4)}";
            builder.Rule($"if {antecedent} then y is {term} and z is {term} with {Math.Round(0.4 + (0.6 * random.NextDouble()), 3).ToString(System.Globalization.CultureInfo.InvariantCulture)}");
        }

        return builder.Build();
    }

    // ---------------------------------------------------------------------------------------------------------------
    // Maxima over the essential supremum.
    // ---------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Maxima_IgnoreAPointValueAtAJump()
    {
        var sum = PiecewiseLinear.Add(
            MembershipFunction.Rectangle(0, 2).ToPiecewiseLinear(0, 10, 1),
            MembershipFunction.Rectangle(2, 10).ToPiecewiseLinear(0, 10, 1));
        Assert.Equal(2, sum.Evaluate(2));
        Assert.Equal(5, sum.MaximaMean(), 1e-12);
        Assert.Equal(0, sum.MaximaSmallest());
        Assert.Equal(10, sum.MaximaLargest());
    }

    [Fact]
    public void Maxima_OfAnUnboundedSumOfAdjacentRectangles_AgreeWithSampling()
    {
        FuzzySystem Build(Defuzzifier defuzzifier) => FuzzySystem.Mamdani()
            .Aggregation(SNorm.UnboundedSum)
            .Defuzzifier(defuzzifier)
            .Input("x", 0, 1, v => v.Ramp("up", 0, 1))
            .Output("y", 0, 10, v => v.Rectangle("a", 0, 2).Rectangle("b", 2, 10))
            .Rules("""
                if x is up then y is a
                if x is up then y is b
                """)
            .Build();

        Assert.Equal(5, Build(Defuzzifier.MeanOfMaxima(Integration.Exact)).Evaluate([1.0]).Value, 1e-12);
        Assert.Equal(5, Build(Defuzzifier.MeanOfMaxima(Integration.Midpoint(1000))).Evaluate([1.0]).Value, 1e-9);
        Assert.Equal(0, Build(Defuzzifier.SmallestOfMaxima(Integration.Exact)).Evaluate([1.0]).Value);
        Assert.Equal(10, Build(Defuzzifier.LargestOfMaxima(Integration.Exact)).Evaluate([1.0]).Value);
    }

    [Fact]
    public void Maxima_IgnoreAZeroWidthSpike()
    {
        FuzzySystem Build(Defuzzifier defuzzifier) => FuzzySystem.Mamdani()
            .Defuzzifier(defuzzifier)
            .Input("x", 0, 1, v => v.Ramp("up", 0, 1).Ramp("down", 1, 0))
            .Output("y", 0, 10, v => v.Triangle("spike", 2, 2, 2).Triangle("wide", 4, 6, 8))
            .Rules("""
                if x is up then y is spike
                if x is down then y is wide
                """)
            .Build();

        // x = 0.6: the spike reaches 0.6 at a single point; the wide term is clipped at 0.4 on [4.8, 7.2].
        Assert.Equal(7.2, Build(Defuzzifier.LargestOfMaxima(Integration.Exact)).Evaluate([0.6]).Value, 1e-12);
        Assert.Equal(4.8, Build(Defuzzifier.SmallestOfMaxima(Integration.Exact)).Evaluate([0.6]).Value, 1e-12);
        Assert.Equal(6, Build(Defuzzifier.MeanOfMaxima(Integration.Exact)).Evaluate([0.6]).Value, 1e-12);

        // Only the spike fired: no area, so the default.
        Assert.Equal(5, Build(Defuzzifier.LargestOfMaxima(Integration.Exact)).Evaluate([1.0]).Value);
    }

    [Fact]
    public void Maxima_ApexAndRampTopStillCount()
    {
        Assert.Equal(5, Pwl((0, 0), (5, 1), (10, 0)).MaximaMean());
        Assert.Equal(0, Pwl((0, 1), (1, 0)).MaximaMean());
        Assert.Equal(2, Pwl((0, 0), (2, 1), (2, 0.5), (4, 0.5)).MaximaLargest());
        Assert.True(double.IsNaN(Pwl((5, 0), (5, 1), (5, 0)).MaximaMean()));
        Assert.True(double.IsNaN(Pwl((1, 1)).MaximaSmallest()));
    }

    /// <summary>The maxima defuzzifiers are discontinuous in the activations by nature; this pins the documented behaviour.</summary>
    [Fact]
    public void Maxima_AreDiscontinuousInTheActivations_ByDesign()
    {
        FuzzySystem Build() => FuzzySystem.Mamdani()
            .Defuzzifier(Defuzzifier.MeanOfMaxima(Integration.Exact))
            .Input("a", 0, 1, v => v.Ramp("up", 0, 1))
            .Input("b", 0, 1, v => v.Ramp("up", 0, 1))
            .Output("y", 0, 10, v => v.Rectangle("left", 0, 2).Rectangle("right", 8, 10))
            .Rules("""
                if a is up then y is left
                if b is up then y is right
                """)
            .Build();

        // Plateaus within the relative tolerance 1e-12 of the maximum count as maxima; just below it, one plateau wins.
        var system = Build();
        Assert.Equal(5, system.Evaluate([1.0, 1.0]).Value, 1e-12);
        Assert.Equal(5, system.Evaluate([1 - 1e-16, 1.0]).Value, 1e-12);
        Assert.Equal(9, system.Evaluate([1 - 1e-9, 1.0]).Value, 1e-12);
    }

    // ---------------------------------------------------------------------------------------------------------------
    // Denormal activations: centroid and bisector are scale-invariant.
    // ---------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(5e-324)]
    [InlineData(1e-320)]
    [InlineData(3e-310)]
    [InlineData(1e-200)]
    public void TinyScale_KeepsCentroidAndBisector(double alpha)
    {
        var triangle = Pwl((0, 0), (1, 1), (10, 0));
        var scaled = triangle.Scale(alpha);
        Assert.Equal(triangle.Centroid(), scaled.Centroid(), 1e-12);
        Assert.Equal(triangle.Bisector(), scaled.Bisector(), 1e-12);
    }

    [Theory]
    [InlineData("AlgebraicProduct", 11.0 / 3)]
    [InlineData("Minimum", 5.0)]
    public void DenormalActivation_StillFires(string implicationName, double expected)
    {
        TNorm.TryFromName(implicationName, out var implication);
        var system = FuzzySystem.Mamdani()
            .Implication(implication!)
            .Defuzzifier(Defuzzifier.Centroid(Integration.Exact))
            .Input("x", 0, 1, v => v.Ramp("up", 0, 1))
            .Output("y", 0, 10, v => v.Triangle("t", 0, 1, 10))
            .Rule("if x is up then y is t")
            .Build();
        foreach (var x in new[] { 5e-324, 2e-322, 1e-315 })
        {
            var explanation = system.Explain([x]);
            Assert.False(explanation.Outputs[0].IsDefault);
            Assert.Equal(expected, explanation.Result.Value, 1e-9);
        }
    }

    // ---------------------------------------------------------------------------------------------------------------
    // A user piecewise-linear term with breakpoints outside the variable range.
    // ---------------------------------------------------------------------------------------------------------------

    private sealed class Wide(params (double X, double Y)[] points) : MembershipFunction
    {
        private readonly PiecewiseLinear _set = PiecewiseLinear.FromPoints(points);

        public override bool IsPiecewiseLinear => true;

        public override string TypeName => "Wide";

        public override IReadOnlyList<double> Parameters => [];

        public override double Evaluate(double x) => _set.Evaluate(x);

        public override PiecewiseLinear ToPiecewiseLinear(double min, double max, int resolution) => _set;
    }

    [Fact]
    public void UserPiecewiseLinearTerm_IsRestrictedToTheRange()
    {
        FuzzySystem Build(Defuzzifier defuzzifier) => FuzzySystem.Mamdani()
            .Defuzzifier(defuzzifier)
            .Input("x", 0, 1, v => v.Ramp("up", 0, 1))
            .Output("y", 0, 10, v => v.Term("left", new Wide((-10, 0), (-5, 1), (5, 0))).Term("right", new Wide((8, 0), (12, 1), (20, 1))))
            .Rules("""
                if x is up then y is left
                if x is up then y is right
                """)
            .Build();

        var exact = Build(Defuzzifier.Centroid(Integration.Exact)).Evaluate([1.0]).Value;
        var sampled = Build(Defuzzifier.Centroid(Integration.Midpoint(100_000))).Evaluate([1.0]).Value;
        Assert.InRange(exact, 0, 10);
        Assert.Equal(sampled, exact, 1e-6);
        Assert.Equal(10, Build(Defuzzifier.LargestOfMaxima(Integration.Exact)).Evaluate([1.0]).Value);
        Assert.Equal(Build(Defuzzifier.Bisector(Integration.Midpoint(100_000))).Evaluate([1.0]).Value, Build(Defuzzifier.Bisector(Integration.Exact)).Evaluate([1.0]).Value, 1e-3);
    }
}
