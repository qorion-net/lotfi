using System;
using Lotfi.Internal;

namespace Lotfi.Engine.Sampling;

/// <summary>
/// scikit-fuzzy-compatible sampling, matching <c>skfuzzy.defuzz</c> of scikit-fuzzy 0.5.0 on
/// <c>numpy.linspace(min, max, n)</c> (verified by the <c>sk-*</c> golden suites). The samples are read as the polygon
/// through them:
/// <list type="bullet">
/// <item>Grid (numpy 2 <c>linspace</c>): <c>x_i = i·((max − min)/(n − 1)) + min</c>, last point <c>max</c>.</item>
/// <item>Centroid: centre of area of the polygon (exact per segment; skfuzzy divides by <c>max(area, eps)</c> and
/// raises <c>EmptyMembershipError</c> when every sample is 0, where Lotfi applies the output default).</item>
/// <item>Bisector: segment areas are accumulated left to right with skfuzzy's per-case formulas (rectangle, rising or
/// falling triangle, trapezoid; segments with both ends 0 are skipped); the first segment whose accumulated area reaches
/// half the total (<c>≥</c>) holds the result, solved inside it with skfuzzy's formulas. So a half area that ends exactly
/// at the start of a zero-membership gap returns the left end of the gap. skfuzzy itself reads the area before that
/// segment from a table that holds 0 for skipped segments, which is wrong when the segment follows a gap; Lotfi uses the
/// true area (cases where this matters are listed in conformance/deviations.json).</item>
/// <item>Maxima: the samples equal (exactly) to the largest sample; mean, smallest or largest x (base class).</item>
/// </list>
/// </summary>
internal sealed class TrapezoidScheme : SamplingScheme
{
    public static readonly TrapezoidScheme Instance = new();

    private TrapezoidScheme()
    {
    }

    public override double[] Grid(double min, double max, int count)
    {
        var grid = new double[count];
        var step = (max - min) / (count - 1);
        for (var i = 0; i < count - 1; i++)
        {
            grid[i] = (i * step) + min;
        }

        grid[count - 1] = max;
        return grid;
    }

    protected override double Centroid(ReadOnlySpan<double> x, ReadOnlySpan<double> mu) => Pwl.Centroid(x, mu);

    /// <summary>The bisector of the polygon, located in the first segment whose accumulated area reaches half the total.</summary>
    protected override double Bisector(ReadOnlySpan<double> x, ReadOnlySpan<double> mu)
    {
        var total = 0.0;
        for (var i = 1; i < x.Length; i++)
        {
            total += SegmentArea(x[i - 1], x[i], mu[i - 1], mu[i]);
        }

        var half = total / 2;
        var before = 0.0;
        for (var i = 1; i < x.Length; i++)
        {
            var area = SegmentArea(x[i - 1], x[i], mu[i - 1], mu[i]);
            if (area != 0 && before + area >= half)
            {
                return Solve(x[i - 1], x[i], mu[i - 1], mu[i], half - before);
            }

            before += area;
        }

        return x[x.Length - 1];
    }

    /// <summary>skfuzzy's segment area: 0 for a skipped segment, else by case.</summary>
    private static double SegmentArea(double x1, double x2, double y1, double y2)
    {
        if ((y1 == 0 && y2 == 0) || x1 == x2)
        {
            return 0;
        }

        if (y1 == y2)
        {
            return (x2 - x1) * y1;
        }

        if (y1 == 0)
        {
            return 0.5 * (x2 - x1) * y2;
        }

        return y2 == 0 ? 0.5 * (x2 - x1) * y1 : 0.5 * (x2 - x1) * (y1 + y2);
    }

    /// <summary>The x inside segment <c>[x1, x2]</c> where the area from <c>x1</c> equals <paramref name="target"/> (skfuzzy's formulas).</summary>
    private static double Solve(double x1, double x2, double y1, double y2, double target)
    {
        var width = x2 - x1;
        if (y1 == y2)
        {
            return (target / y1) + x1;
        }

        if (y1 == 0)
        {
            return x1 + Math.Sqrt(2 * target * width / y2);
        }

        if (y2 == 0)
        {
            return x2 - Math.Sqrt(Math.Max(0.0, (width * width) - (2 * target * width / y1)));
        }

        var slope = (y2 - y1) / width;
        var root = Math.Sqrt(Math.Max(0.0, (y1 * y1) + (2 * slope * target)));
        return x1 - ((y1 - root) / slope);
    }
}
