using System;

namespace Lotfi.Engine.Sampling;

/// <summary>
/// A sampling scheme of the sampled Mamdani pipelines: where the aggregated set is sampled and how a defuzzifier
/// reads the samples. Each scheme mirrors one reference tool and lives in its own class, so its tie-breaking rules
/// can be aligned with that tool without touching the engine or the other schemes.
/// </summary>
internal abstract class SamplingScheme
{
    public static SamplingScheme For(IntegrationKind kind) => kind switch
    {
        IntegrationKind.Riemann => RiemannScheme.Instance,
        IntegrationKind.Trapezoid => TrapezoidScheme.Instance,
        _ => MidpointScheme.Instance,
    };

    /// <summary>The sample positions for <paramref name="count"/> samples over <c>[min, max]</c>.</summary>
    public abstract double[] Grid(double min, double max, int count);

    /// <summary>The crisp value, or NaN when no sample has positive membership.</summary>
    public double Defuzzify(DefuzzifierKind kind, ReadOnlySpan<double> x, ReadOnlySpan<double> mu)
    {
        if (!(Peak(mu) > 0))
        {
            return double.NaN;
        }

        return kind switch
        {
            DefuzzifierKind.Centroid => Centroid(x, mu),
            DefuzzifierKind.Bisector => Bisector(x, mu),
            DefuzzifierKind.MeanOfMaxima => MeanOfMaxima(x, mu),
            DefuzzifierKind.SmallestOfMaxima => SmallestOfMaxima(x, mu),
            DefuzzifierKind.LargestOfMaxima => LargestOfMaxima(x, mu),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Weighted defuzzifiers do not sample."),
        };
    }

    protected abstract double Centroid(ReadOnlySpan<double> x, ReadOnlySpan<double> mu);

    protected abstract double Bisector(ReadOnlySpan<double> x, ReadOnlySpan<double> mu);

    /// <summary>The mean of the samples equal to the largest sample.</summary>
    protected virtual double MeanOfMaxima(ReadOnlySpan<double> x, ReadOnlySpan<double> mu)
    {
        var peak = Peak(mu);
        double sum = 0;
        var count = 0;
        for (var i = 0; i < x.Length; i++)
        {
            if (mu[i] == peak)
            {
                sum += x[i];
                count++;
            }
        }

        return sum / count;
    }

    /// <summary>The first sample equal to the largest sample.</summary>
    protected virtual double SmallestOfMaxima(ReadOnlySpan<double> x, ReadOnlySpan<double> mu)
    {
        var peak = Peak(mu);
        var i = 0;
        while (mu[i] != peak)
        {
            i++;
        }

        return x[i];
    }

    /// <summary>The last sample equal to the largest sample.</summary>
    protected virtual double LargestOfMaxima(ReadOnlySpan<double> x, ReadOnlySpan<double> mu)
    {
        var peak = Peak(mu);
        var i = x.Length - 1;
        while (mu[i] != peak)
        {
            i--;
        }

        return x[i];
    }

    /// <summary><c>Σ x·μ / Σ μ</c> over the samples.</summary>
    protected static double WeightedMean(ReadOnlySpan<double> x, ReadOnlySpan<double> mu)
    {
        double moment = 0, mass = 0;
        for (var i = 0; i < x.Length; i++)
        {
            moment += x[i] * mu[i];
            mass += mu[i];
        }

        return moment / mass;
    }

    /// <summary>The sum of the samples.</summary>
    protected static double Total(ReadOnlySpan<double> mu)
    {
        var total = 0.0;
        foreach (var m in mu)
        {
            total += m;
        }

        return total;
    }

    /// <summary>The largest sample.</summary>
    protected static double Peak(ReadOnlySpan<double> mu)
    {
        var max = double.NegativeInfinity;
        foreach (var m in mu)
        {
            max = Math.Max(max, m);
        }

        return max;
    }
}
