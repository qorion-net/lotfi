using Lotfi.Internal;
using Lotfi.Tests.Support;

namespace Lotfi.Tests;

public class PiecewiseLinearTests
{
    private static PiecewiseLinear Pwl(params (double X, double Y)[] points) => PiecewiseLinear.FromPoints(points);

    /// <summary>Centroid of a simple polygon by the shoelace formula — an independent closed form.</summary>
    private static double ShoelaceCentroidX(IReadOnlyList<(double X, double Y)> polygon)
    {
        double area = 0, cx = 0;
        for (var i = 0; i < polygon.Count; i++)
        {
            var (x0, y0) = polygon[i];
            var (x1, y1) = polygon[(i + 1) % polygon.Count];
            var cross = (x0 * y1) - (x1 * y0);
            area += cross;
            cx += (x0 + x1) * cross;
        }

        return cx / (3 * area);
    }

    [Theory]
    [InlineData(0.0, 2.0, 10.0, 0.5)]
    [InlineData(0.0, 2.0, 10.0, 0.123)]
    [InlineData(-3.0, 7.0, 8.0, 0.9)]
    [InlineData(1.0, 1.5, 9.0, 1e-9)]
    public void ClippedTriangle_CentroidMatchesClosedForm(double a, double b, double c, double alpha)
    {
        var triangle = MembershipFunction.Triangle(a, b, c).ToPiecewiseLinear(a, c, 1);
        var clipped = triangle.ClipAt(alpha);

        // The clipped triangle is the trapezoid (a,0) (b1,α) (b2,α) (c,0).
        var b1 = a + (alpha * (b - a));
        var b2 = c - (alpha * (c - b));
        var expectedCentroid = ShoelaceCentroidX([(a, 0), (c, 0), (b2, alpha), (b1, alpha)]);
        var expectedArea = alpha * ((c - a) + (b2 - b1)) / 2;

        Assert.Equal(expectedArea, clipped.Area(), 1e-14);
        Assert.Equal(expectedCentroid, clipped.Centroid(), 1e-12);
        Assert.Equal((b1 + b2) / 2, clipped.MaximaMean(), 1e-12);
        Assert.Equal(b1, clipped.MaximaSmallest(), 1e-12);
        Assert.Equal(b2, clipped.MaximaLargest(), 1e-12);
    }

    [Fact]
    public void RightTriangle_ClosedForms()
    {
        // Triangle(0, 0, 1): a jump to 1 at x = 0, then linear down to 0 at x = 1.
        var f = MembershipFunction.Triangle(0, 0, 1).ToPiecewiseLinear(0, 1, 1);
        Assert.Equal(0.5, f.Area(), 1e-15);
        Assert.Equal(1.0 / 3, f.Centroid(), 1e-15);
        Assert.Equal(1 - Math.Sqrt(0.5), f.Bisector(), 1e-15);
        Assert.Equal(0, f.MaximaMean());
        Assert.Equal(0, f.MaximaSmallest());
        Assert.Equal(0, f.MaximaLargest());
    }

    [Fact]
    public void JumpAtDomainStart_TriangleWithCoincidentVertices()
    {
        var f = MembershipFunction.Triangle(0, 0, 5).ToPiecewiseLinear(0, 10, 1);
        Assert.Equal(2.5, f.Area(), 1e-15);
        Assert.Equal(5.0 / 3, f.Centroid(), 1e-14);
        Assert.Equal(1, f.Evaluate(0));
        Assert.Equal(0, f.Evaluate(-1e-12));
    }

    [Fact]
    public void Rectangle_JumpsOnBothSides()
    {
        var f = MembershipFunction.Rectangle(2, 4, 0.7).ToPiecewiseLinear(0, 10, 1);
        Assert.Equal(1.4, f.Area(), 1e-14);
        Assert.Equal(3, f.Centroid(), 1e-14);
        Assert.Equal(3, f.Bisector(), 1e-14);
        Assert.Equal(3, f.MaximaMean(), 1e-14);
        Assert.Equal(2, f.MaximaSmallest());
        Assert.Equal(4, f.MaximaLargest());
        Assert.Equal(0.7, f.Evaluate(2));
        Assert.Equal(0.7, f.Evaluate(4));
        Assert.Equal(0, f.Evaluate(4.000001));
    }

    [Fact]
    public void Bisector_OnZeroDensityGap_ReturnsGapMidpoint()
    {
        var f = PiecewiseLinear.Max(
            MembershipFunction.Triangle(0, 1, 2).ToPiecewiseLinear(0, 10, 1),
            MembershipFunction.Triangle(8, 9, 10).ToPiecewiseLinear(0, 10, 1));
        Assert.Equal(5, f.Bisector(), 1e-12);
        Assert.Equal(5, f.Centroid(), 1e-12);
        Assert.Equal(5, f.MaximaMean(), 1e-12);
        Assert.Equal(1, f.MaximaSmallest(), 1e-12);
        Assert.Equal(9, f.MaximaLargest(), 1e-12);
    }

    /// <summary>
    /// Two lobes whose areas differ by a few ulps (as when one activation is 1 and the other 1 − 2⁻⁵³ from
    /// <c>exp</c>) are a tie: the bisector is the gap's midpoint, whichever lobe is the larger. Solving inside the
    /// larger lobe instead gave 5 − 1e-7, and a different number on a platform whose <c>exp</c> rounds the other way.
    /// </summary>
    [Theory]
    [InlineData(1 - 4e-14)]
    [InlineData(1 + 4e-14)]
    [InlineData(1 - 2.220446049250313e-16)]
    public void Bisector_NearTieNextToAGap_IsTheGapMidpoint(double height)
    {
        var f = PiecewiseLinear.FromPoints((0, 0), (1, 1), (2, 0), (8, 0), (9, height), (10, 0));
        Assert.Equal(5.0, f.Bisector());
    }

    [Theory]
    [InlineData(1 - 4e-14)]
    [InlineData(1 + 4e-14)]
    public void Bisector_NearTieWhereTwoLobesTouchAtZero_IsTheTouchingPoint(double height)
    {
        var f = PiecewiseLinear.FromPoints((0, 0), (1, 1), (2, 0), (3, height), (4, 0));
        Assert.Equal(2.0, f.Bisector());
    }

    [Fact]
    public void Bisector_ClearlyUnequalLobes_IsSolvedInsideTheLargerLobe()
    {
        // Left lobe 1, right lobe 0.9: half the area (0.95) is reached on the falling edge, where 1 − (2 − x)²/2 = 0.95.
        var f = PiecewiseLinear.FromPoints((0, 0), (1, 1), (2, 0), (8, 0), (9, 0.9), (10, 0));
        Assert.Equal(2 - Math.Sqrt(0.1), f.Bisector(), 1e-12);
    }

    [Fact]
    public void Maxima_PlateausAreLengthWeighted_IsolatedPointsIgnoredWhenPlateausExist()
    {
        var plateaus = Pwl((0, 0), (1, 1), (2, 1), (4, 0), (6, 1), (9, 1), (10, 0));
        Assert.Equal(((1.5 * 1) + (7.5 * 3)) / 4, plateaus.MaximaMean(), 1e-14);

        var mixed = Pwl((0, 0), (4, 1), (6, 1), (7, 0), (9, 1), (10, 0));
        Assert.Equal(5, mixed.MaximaMean(), 1e-14);
        Assert.Equal(4, mixed.MaximaSmallest());
        Assert.Equal(9, mixed.MaximaLargest());

        var isolated = Pwl((0, 0), (2, 1), (5, 0), (8, 1), (10, 0));
        Assert.Equal(5, isolated.MaximaMean(), 1e-14);
    }

    [Fact]
    public void Maxima_UseRelativeTolerance()
    {
        var almostFlat = Pwl((0, 0), (1, 1), (3, 1 - 1e-14), (4, 0));
        Assert.Equal(2, almostFlat.MaximaMean(), 1e-14);
        var clearlyLower = Pwl((0, 0), (1, 1), (3, 1 - 1e-9), (4, 0));
        Assert.Equal(1, clearlyLower.MaximaMean(), 1e-14);
    }

    [Fact]
    public void DegenerateSets_HaveNoCentroid()
    {
        // A zero-width spike has no area: no defuzzifier is defined (the maxima use the essential maximum).
        var spike = Pwl((5, 0), (5, 1), (5, 0));
        Assert.Equal(0, spike.Area());
        Assert.True(double.IsNaN(spike.Centroid()));
        Assert.True(double.IsNaN(spike.Bisector()));
        Assert.True(double.IsNaN(spike.MaximaMean()));
        Assert.Equal(1, spike.Evaluate(5));

        var zero = MembershipFunction.Triangle(0, 5, 10).ToPiecewiseLinear(0, 10, 1).ClipAt(0);
        Assert.Equal(0, zero.Area());
        Assert.True(double.IsNaN(zero.Centroid()));
        Assert.True(double.IsNaN(zero.MaximaMean()));
        Assert.Equal(2, zero.Count);
    }

    [Fact]
    public void ActivationOne_IsIdentity_AndActivationZero_IsZero()
    {
        var f = MembershipFunction.Trapezoid(1, 3, 6, 9).ToPiecewiseLinear(0, 10, 1);
        foreach (var g in new[] { f.ClipAt(1), f.Scale(1), f.BoundedDifference(1) })
        {
            Assert.Equal(f.X.ToArray(), g.X.ToArray());
            Assert.Equal(f.Y.ToArray(), g.Y.ToArray());
        }

        foreach (var g in new[] { f.ClipAt(0), f.Scale(0), f.BoundedDifference(0) })
        {
            Assert.Equal(0, g.Area());
        }
    }

    [Fact]
    public void NearlyParallelSegments_EnvelopeStaysAccurate()
    {
        var f = Pwl((0, 0.5), (1, 0.5 + 1e-15));
        var g = Pwl((0, 0.5 + 1e-16), (1, 0.5));
        var max = PiecewiseLinear.Max(f, g);
        for (var x = 0.0; x <= 1; x += 1.0 / 1024)
        {
            Assert.Equal(Math.Max(f.Evaluate(x), g.Evaluate(x)), max.Evaluate(x), 1e-15);
        }

        Assert.Equal(0.5, max.Area(), 1e-15);
        Assert.Equal(0.5, max.Centroid(), 1e-12);
    }

    [Fact]
    public void CoincidentBreakpoints_DoNotGrowTheSet()
    {
        var f = MembershipFunction.Triangle(0, 5, 10).ToPiecewiseLinear(0, 10, 1);
        var max = PiecewiseLinear.Max(f, f);
        Assert.Equal(f.X.ToArray(), max.X.ToArray());
        Assert.Equal(f.Y.ToArray(), max.Y.ToArray());
        var sum = PiecewiseLinear.Add(f, f);
        Assert.Equal(f.Count, sum.Count);
        Assert.Equal(2 * f.Area(), sum.Area(), 1e-14);
    }

    [Fact]
    public void BoundedSum_ClipsAtOne()
    {
        var f = MembershipFunction.Triangle(0, 4, 8).ToPiecewiseLinear(0, 10, 1);
        var g = MembershipFunction.Triangle(2, 6, 10).ToPiecewiseLinear(0, 10, 1);
        var sum = PiecewiseLinear.BoundedSum(f, g);
        for (var x = 0.0; x <= 10; x += 0.01)
        {
            Assert.Equal(Math.Min(1, f.Evaluate(x) + g.Evaluate(x)), sum.Evaluate(x), 1e-14);
        }
    }

    [Fact]
    public void FarFromOrigin_CentroidKeepsPrecision()
    {
        var f = Pwl((1e9, 0), (1e9 + 1, 1), (1e9 + 3, 0));
        Assert.Equal(1e9 + (4.0 / 3), f.Centroid(), 1e-6);
        Assert.Equal(1e9 + 3 - Math.Sqrt(3), f.Bisector(), 1e-6);
    }

    [Fact]
    public void Constructor_ValidatesBreakpoints()
    {
        Assert.Throws<ArgumentException>(() => Pwl());
        Assert.Throws<ArgumentException>(() => Pwl((1, 0), (0, 1)));
        Assert.Throws<ArgumentException>(() => Pwl((0, -0.1)));
        Assert.Throws<ArgumentException>(() => Pwl((0, double.NaN)));
        Assert.Throws<ArgumentException>(() => Pwl((double.PositiveInfinity, 0)));
        Assert.Throws<ArgumentException>(() => new PiecewiseLinear([0.0, 1], [0.0]));
        Assert.Throws<ArgumentOutOfRangeException>(() => Pwl((0, 1)).ClipAt(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => Pwl((0, 1)).BoundedDifference(1.5));
        Assert.Throws<ArgumentOutOfRangeException>(() => Pwl((0, 1))[1]);
        Assert.Equal("[(0, 0), (5, 1), (10, 0)]", Pwl((0, 0), (5, 1), (10, 0)).ToString());
    }

    [Fact]
    public void Buffer_GrowsAndNormalises()
    {
        var buffer = new PwlBuffer(4);
        for (var i = 0; i < 1000; i++)
        {
            buffer.Append(i, i % 2);
        }

        Assert.Equal(1000, buffer.Count);
        buffer.Clear();
        buffer.Append(0, 0);
        buffer.Append(0, 0);
        buffer.Append(1, 0);
        buffer.Append(2, 0);
        buffer.Append(3, 0);
        Assert.Equal([0.0, 3], buffer.X.ToArray());
    }

    /// <summary>A random set on [0, 10] (or a random sub-interval) with jumps and repeated breakpoints.</summary>
    private static PiecewiseLinear RandomSet(Random random, bool fullDomain)
    {
        var (start, end) = fullDomain ? (0.0, 10.0) : (10 * random.NextDouble() * 0.4, 10 - (10 * random.NextDouble() * 0.4));
        var count = random.Next(2, 12);
        var xs = new List<double> { start, end };
        for (var i = 0; i < count; i++)
        {
            xs.Add(start + ((end - start) * random.NextDouble()));
        }

        xs.Sort();
        var points = new List<(double, double)>();
        foreach (var x in xs)
        {
            points.Add((x, random.NextDouble()));
            if (random.NextDouble() < 0.2)
            {
                points.Add((x, random.NextDouble()));
            }
        }

        return PiecewiseLinear.FromPoints([.. points]);
    }

    [Fact]
    public void RandomSets_OperationsArePointwiseExact()
    {
        var random = new Random(2024);
        for (var trial = 0; trial < 300; trial++)
        {
            var f = RandomSet(random, fullDomain: trial % 3 != 0);
            var g = RandomSet(random, fullDomain: trial % 5 != 0);
            var alpha = random.NextDouble();
            var max = PiecewiseLinear.Max(f, g);
            var sum = PiecewiseLinear.Add(f, g);
            var bounded = PiecewiseLinear.BoundedSum(f, g);
            var clipped = f.ClipAt(alpha);
            var scaled = f.Scale(alpha);
            var lukasiewicz = f.BoundedDifference(alpha);
            for (var i = 0; i < 2000; i++)
            {
                var x = (12 * random.NextDouble()) - 1;
                double fx = f.Evaluate(x), gx = g.Evaluate(x);
                Assert.Equal(Math.Max(fx, gx), max.Evaluate(x), 1e-12);
                Assert.Equal(fx + gx, sum.Evaluate(x), 1e-12);
                Assert.Equal(Math.Min(1, fx + gx), bounded.Evaluate(x), 1e-12);
                Assert.Equal(Math.Min(alpha, fx), clipped.Evaluate(x), 1e-12);
                Assert.Equal(alpha * fx, scaled.Evaluate(x), 1e-12);
                Assert.Equal(Math.Max(0, fx + alpha - 1), lukasiewicz.Evaluate(x), 1e-12);
            }
        }
    }

    [Fact]
    public void RandomSets_IntegralsMatchBruteForceSampling()
    {
        var random = new Random(77);
        for (var trial = 0; trial < 12; trial++)
        {
            var f = PiecewiseLinear.Max(RandomSet(random, true), RandomSet(random, trial % 2 == 0).ClipAt(random.NextDouble()));
            var area = f.Area();
            Assert.Equal(Reference.Area(f.Evaluate, 0, 10), area, 1e-4 * area);
            Assert.Equal(Reference.Centroid(f.Evaluate, 0, 10), f.Centroid(), 1e-4);
            Assert.Equal(Reference.Bisector(f.Evaluate, 0, 10), f.Bisector(), 1e-4);
        }
    }

    [Fact]
    public void RandomSets_MaximaAreWhereTheMaximumIsReached()
    {
        var random = new Random(5);
        for (var trial = 0; trial < 100; trial++)
        {
            // The essential maximum: one-sided limits of positive-width segments (point values at jumps do not count).
            var f = PiecewiseLinear.Max(RandomSet(random, true), RandomSet(random, false));
            var height = Enumerable.Range(1, f.Count - 1).Where(i => f.X[i] > f.X[i - 1]).Max(i => Math.Max(f.Y[i - 1], f.Y[i]));
            var threshold = height * (1 - 1e-12);
            double smallest = f.MaximaSmallest(), largest = f.MaximaLargest(), mean = f.MaximaMean();
            Assert.True(f.Evaluate(smallest) >= threshold);
            Assert.True(f.Evaluate(largest) >= threshold);
            Assert.InRange(mean, smallest, largest);
            for (var i = 0; i < 2000; i++)
            {
                var x = 10 * random.NextDouble();
                if (x < smallest || x > largest)
                {
                    Assert.True(f.Evaluate(x) < threshold, $"x = {x} reaches the maximum outside [{smallest}, {largest}]");
                }
            }
        }
    }
}
