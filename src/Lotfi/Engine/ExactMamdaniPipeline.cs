using System;
using Lotfi.Internal;

namespace Lotfi.Engine;

/// <summary>
/// The exact Mamdani pipeline: each term is a piecewise-linear set; implication (clip, scale or Łukasiewicz) and
/// aggregation (envelope, bounded sum or sum) are carried out exactly on breakpoints, and the result is
/// defuzzified analytically.
/// </summary>
internal sealed class ExactMamdaniPipeline : OutputPipeline
{
    private readonly double[][] _termX;
    private readonly double[][] _termY;

    /// <summary>
    /// The untrimmed sets on the whole range, for BoundedDifference with an activation above 1: then
    /// <c>max(0, μ + α − 1)</c> is positive where μ = 0, so the zero tails matter.
    /// </summary>
    private readonly double[][] _fullX;
    private readonly double[][] _fullY;
    private readonly ExactImplication _implication;
    private readonly ExactAggregation _aggregation;
    private readonly DefuzzifierKind _defuzzifier;
    private readonly bool _merge;

    public ExactMamdaniPipeline(
        OutputVariable variable,
        int[] consequentRules,
        int[] consequentTerms,
        PiecewiseLinear?[] termSets,
        ExactImplication implication,
        ExactAggregation aggregation,
        DefuzzifierKind defuzzifier)
        : base(variable, consequentRules, consequentTerms)
    {
        _termX = new double[termSets.Length][];
        _termY = new double[termSets.Length][];
        _fullX = new double[termSets.Length][];
        _fullY = new double[termSets.Length][];
        for (var t = 0; t < termSets.Length; t++)
        {
            (_termX[t], _termY[t]) = TrimZeroTails(termSets[t]);
            (_fullX[t], _fullY[t]) = termSets[t] is { } set ? (set.X.ToArray(), set.Y.ToArray()) : ([], []);
        }

        _implication = implication;
        _aggregation = aggregation;
        _defuzzifier = defuzzifier;

        // Rules that conclude the same term can be merged first: implying the largest activation once gives the
        // same envelope as implying each activation separately, because every supported implication is monotonic.
        _merge = aggregation == ExactAggregation.Maximum;

        var breakpoints = 0;
        foreach (var x in _fullX)
        {
            breakpoints += 2 * x.Length;
        }

        SetCapacity = (4 * breakpoints) + 16;
    }

    public override int SetCapacity { get; }

    public override bool TryEvaluate(ReadOnlySpan<double> activations, ReadOnlySpan<double> inputs, FuzzyWorkspace workspace, out double value)
    {
        PwlBuffer set = workspace.SetA, implied = workspace.SetB, scratch = workspace.SetC;
        var any = false;
        if (_merge)
        {
            if (MergeActivations(activations, workspace.TermActivations))
            {
                var termActivations = workspace.TermActivations;
                for (var t = 0; t < _termX.Length; t++)
                {
                    if (termActivations[t] > 0)
                    {
                        Accumulate(t, termActivations[t], ref set, ref implied, ref scratch, ref any);
                    }
                }
            }
        }
        else
        {
            for (var k = 0; k < ConsequentRules.Length; k++)
            {
                var activation = activations[ConsequentRules[k]];
                if (activation > 0)
                {
                    Accumulate(ConsequentTerms[k], activation, ref set, ref implied, ref scratch, ref any);
                }
            }
        }

        workspace.LastSet = any ? set : null;
        value = any ? Defuzzify(set.X, set.Y) : double.NaN;
        return !double.IsNaN(value);
    }

    public override PiecewiseLinear? AggregatedSet(FuzzyWorkspace workspace) => workspace.LastSet?.ToPiecewiseLinear();

    /// <summary>
    /// Drops leading and trailing zero runs: sets are zero outside their breakpoints, so the function is unchanged
    /// while every later operation touches fewer breakpoints.
    /// </summary>
    private static (double[] X, double[] Y) TrimZeroTails(PiecewiseLinear? set)
    {
        if (set is null)
        {
            return ([], []);
        }

        ReadOnlySpan<double> x = set.X, y = set.Y;
        int first = 0, last = x.Length - 1;
        while (last - first >= 1 && y[first] == 0 && y[first + 1] == 0)
        {
            first++;
        }

        while (last - first >= 1 && y[last] == 0 && y[last - 1] == 0)
        {
            last--;
        }

        return (x.Slice(first, last - first + 1).ToArray(), y.Slice(first, last - first + 1).ToArray());
    }

    /// <summary>
    /// Implies one term and aggregates it into <paramref name="set"/>, starting from the zero set:
    /// <c>aggregation(accumulated, implication(α, μ))</c> as FuzzyLite does, also when degrees exceed 1.
    /// </summary>
    private void Accumulate(int term, double activation, ref PwlBuffer set, ref PwlBuffer implied, ref PwlBuffer scratch, ref bool any)
    {
        // BoundedSum aggregates the first implied set with the zero set: min(1, 0 + implied).
        var cap = !any && _aggregation == ExactAggregation.BoundedSum ? 1.0 : double.PositiveInfinity;
        switch (_implication)
        {
            case ExactImplication.Scale:
                Pwl.Transform(_termX[term], _termY[term], activation, 0.0, double.NegativeInfinity, cap, implied);
                break;
            case ExactImplication.Lukasiewicz when activation > 1:
                Pwl.Transform(_fullX[term], _fullY[term], 1.0, activation - 1.0, 0.0, cap, implied);
                break;
            case ExactImplication.Lukasiewicz:
                Pwl.Transform(_termX[term], _termY[term], 1.0, activation - 1.0, 0.0, cap, implied);
                break;
            default:
                Pwl.Transform(_termX[term], _termY[term], 1.0, 0.0, double.NegativeInfinity, Math.Min(activation, cap), implied);
                break;
        }

        if (!any)
        {
            (set, implied) = (implied, set);
            any = true;
            return;
        }

        switch (_aggregation)
        {
            case ExactAggregation.Sum:
                Pwl.Add(set.X, set.Y, implied.X, implied.Y, scratch);
                (set, scratch) = (scratch, set);
                break;
            case ExactAggregation.BoundedSum:
                Pwl.Add(set.X, set.Y, implied.X, implied.Y, scratch);
                Pwl.Transform(scratch.X, scratch.Y, 1.0, 0.0, double.NegativeInfinity, 1.0, implied);
                (set, implied) = (implied, set);
                break;
            default:
                Pwl.Max(set.X, set.Y, implied.X, implied.Y, scratch);
                (set, scratch) = (scratch, set);
                break;
        }
    }

    /// <summary>The crisp value, or NaN (the default applies) when the set has no area, for every defuzzifier.</summary>
    private double Defuzzify(ReadOnlySpan<double> x, ReadOnlySpan<double> y) => _defuzzifier switch
    {
        DefuzzifierKind.Centroid => Pwl.Centroid(x, y),
        DefuzzifierKind.Bisector => Pwl.Bisector(x, y),
        DefuzzifierKind.SmallestOfMaxima => Pwl.MaximaSmallest(x, y),
        DefuzzifierKind.LargestOfMaxima => Pwl.MaximaLargest(x, y),
        _ => Pwl.MaximaMean(x, y),
    };
}

/// <summary>Implications with an exact piecewise-linear form.</summary>
internal enum ExactImplication
{
    /// <summary>Minimum: <c>min(α, f)</c>.</summary>
    Clip,

    /// <summary>AlgebraicProduct: <c>α·f</c>.</summary>
    Scale,

    /// <summary>BoundedDifference: <c>max(0, f + α − 1)</c>.</summary>
    Lukasiewicz,
}

/// <summary>Aggregations with an exact piecewise-linear form.</summary>
internal enum ExactAggregation
{
    /// <summary>Maximum: the upper envelope.</summary>
    Maximum,

    /// <summary>BoundedSum: <c>min(1, f + g)</c>.</summary>
    BoundedSum,

    /// <summary>UnboundedSum: <c>f + g</c>.</summary>
    Sum,
}
