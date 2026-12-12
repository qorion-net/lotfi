using System;

namespace Lotfi.Engine.Sampling;

/// <summary>
/// FuzzyLite-compatible midpoint sampling, matching pyfuzzylite 8.0.6 (<c>fuzzylite.defuzzifier</c>, verified by the
/// <c>fl-*</c> golden suites):
/// <list type="bullet">
/// <item>Grid (<c>Op.midpoints</c>): <c>x_i = min + (i + 0.5)·((max − min) / n)</c>, <c>i = 0..n−1</c>; the range ends
/// are never sampled.</item>
/// <item>Centroid: <c>Σ x·μ / Σ μ</c> over the samples (pyfuzzylite sums pairwise with numpy, Lotfi sequentially; the
/// result is continuous in the sums, so this only moves the last bits).</item>
/// <item>Bisector: the running sum of μ (sequential, as <c>numpy.nancumsum</c>) is divided by the total, and the result
/// is the mean of the x of <em>every</em> sample whose <c>|cumulative / total − 0.5|</c> equals the minimum exactly. So
/// it is a sample position, and when the half area ends on a zero-membership gap the sample that reaches half and all
/// samples of the gap tie; their mean is half a sample left of the gap centre.</item>
/// <item>Maxima: the samples with <c>μ &gt; 0</c> and <c>μ</c> equal (exactly) to the largest sample; mean, smallest or
/// largest x (base class).</item>
/// <item>No positive sample: NaN, so the output default applies (pyfuzzylite returns NaN, then applies <c>default:</c>).</item>
/// </list>
/// </summary>
internal sealed class MidpointScheme : SamplingScheme
{
    public static readonly MidpointScheme Instance = new();

    private MidpointScheme()
    {
    }

    public override double[] Grid(double min, double max, int count)
    {
        var grid = new double[count];
        var dx = (max - min) / count;
        for (var i = 0; i < count; i++)
        {
            grid[i] = min + ((i + 0.5) * dx);
        }

        return grid;
    }

    protected override double Centroid(ReadOnlySpan<double> x, ReadOnlySpan<double> mu) => WeightedMean(x, mu);

    /// <summary>The mean x of the samples whose normalised cumulative sum is closest to one half (ties averaged).</summary>
    protected override double Bisector(ReadOnlySpan<double> x, ReadOnlySpan<double> mu)
    {
        // The total is the last element of the same running sum, so the final normalised value is exactly 1.
        var total = Total(mu);
        var best = double.PositiveInfinity;
        double cumulative = 0, sum = 0;
        var count = 0;
        for (var i = 0; i < x.Length; i++)
        {
            cumulative += mu[i];
            var distance = Math.Abs((cumulative / total) - 0.5);
            if (distance < best)
            {
                best = distance;
                sum = x[i];
                count = 1;
            }
            else if (distance == best)
            {
                sum += x[i];
                count++;
            }
        }

        return sum / count;
    }
}
