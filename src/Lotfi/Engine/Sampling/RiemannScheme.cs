using System;

namespace Lotfi.Engine.Sampling;

/// <summary>
/// MATLAB-compatible sampling, as MATLAB R2026b (Fuzzy Logic Toolbox 26.2) <c>evalfis</c> samples a Mamdani output
/// (verified by the <c>matlab-*</c> golden suites):
/// <list type="bullet">
/// <item>Grid: <c>x_i = min + (i·(max − min))/(n − 1)</c> for <c>i = 0 … n − 1</c>, multiplied before dividing. The last
/// point is not forced to <c>max</c> (for [−10, 7.3] it is 7.3000000000000007), and symmetric ranges get no special
/// treatment (MATLAB's own <c>linspace</c> has both; <c>evalfis</c> does not use it).</item>
/// <item>Centroid: <c>Σ x·μ / Σ μ</c>.</item>
/// <item>Bisector: the first sample at which the running sum of <c>μ</c> reaches half of <c>Σ μ</c> (<c>≥</c>).
/// When half the area ends exactly before a zero-membership gap, this is the last sample before the gap.</item>
/// <item>Maxima: the samples equal (exactly) to the largest sample. Mean of maxima: their mean x. Smallest and largest
/// of maxima: the one with the smallest or largest <b>absolute</b> x (MATLAB's definition, "smallest/largest (absolute)
/// of maximum"); among equal |x| the first in x order. On a range that includes negative values this differs from the
/// smallest or largest x (maxima at −20 and 0: smallest of maxima 0).</item>
/// <item>No positive sample: NaN, so the output default applies (MATLAB returns the middle of the range, which is the
/// default of an output read from <c>.fis</c>).</item>
/// </list>
/// GNU Octave's fuzzy-logic-toolkit 0.6.2 differs in the last bits of the grid (Octave 11's <c>linspace</c> is built
/// symmetrically from both ends) and in its bisector (a strict comparison on <c>trapz</c> areas, returning the sample
/// index); on the <c>octave-*</c> suites both rules give the same values within tolerance.
/// </summary>
internal sealed class RiemannScheme : SamplingScheme
{
    public static readonly RiemannScheme Instance = new();

    private RiemannScheme()
    {
    }

    public override double[] Grid(double min, double max, int count)
    {
        var grid = new double[count];
        var span = max - min;
        double last = count - 1;
        for (var i = 0; i < count; i++)
        {
            grid[i] = min + ((i * span) / last);
        }

        return grid;
    }

    protected override double Centroid(ReadOnlySpan<double> x, ReadOnlySpan<double> mu) => WeightedMean(x, mu);

    /// <summary>Of the samples equal to the largest sample, the first with the smallest |x|.</summary>
    protected override double SmallestOfMaxima(ReadOnlySpan<double> x, ReadOnlySpan<double> mu) => AbsoluteExtreme(x, mu, largest: false);

    /// <summary>Of the samples equal to the largest sample, the first with the largest |x|.</summary>
    protected override double LargestOfMaxima(ReadOnlySpan<double> x, ReadOnlySpan<double> mu) => AbsoluteExtreme(x, mu, largest: true);

    /// <summary>The x of the first sample at which the running sum of the samples reaches half of their total.</summary>
    protected override double Bisector(ReadOnlySpan<double> x, ReadOnlySpan<double> mu)
    {
        var half = Total(mu) / 2;
        var running = 0.0;
        for (var i = 0; i < x.Length; i++)
        {
            running += mu[i];
            if (running >= half)
            {
                return x[i];
            }
        }

        return x[x.Length - 1];
    }

    private static double AbsoluteExtreme(ReadOnlySpan<double> x, ReadOnlySpan<double> mu, bool largest)
    {
        var peak = Peak(mu);
        var best = -1;
        for (var i = 0; i < x.Length; i++)
        {
            if (mu[i] == peak && (best < 0 || (largest ? Math.Abs(x[i]) > Math.Abs(x[best]) : Math.Abs(x[i]) < Math.Abs(x[best]))))
            {
                best = i;
            }
        }

        return x[best];
    }
}
