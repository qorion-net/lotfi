using System;

namespace Lotfi.Engine;

/// <summary>
/// Computes one output from the rule activations. <see cref="ConsequentRules"/>[k] and
/// <see cref="ConsequentTerms"/>[k] list, in rule order, every consequent that targets this output.
/// </summary>
internal abstract class OutputPipeline(OutputVariable variable, int[] consequentRules, int[] consequentTerms)
{
    public OutputVariable Variable { get; } = variable;

    public int[] ConsequentRules { get; } = consequentRules;

    public int[] ConsequentTerms { get; } = consequentTerms;

    /// <summary>The number of samples this pipeline needs in <see cref="FuzzyWorkspace.Samples"/>.</summary>
    public virtual int SampleCount => 0;

    /// <summary>A good initial capacity for the workspace's set buffers.</summary>
    public virtual int SetCapacity => 0;

    /// <summary>
    /// Computes the crisp value. Returns <c>false</c> when nothing fired or the result is undefined (zero area),
    /// in which case the caller substitutes <see cref="OutputVariable.DefaultValue"/>.
    /// </summary>
    public abstract bool TryEvaluate(ReadOnlySpan<double> activations, ReadOnlySpan<double> inputs, FuzzyWorkspace workspace, out double value);

    /// <summary>The aggregated fuzzy set of the latest <see cref="TryEvaluate"/> on <paramref name="workspace"/> (Mamdani only).</summary>
    public virtual PiecewiseLinear? AggregatedSet(FuzzyWorkspace workspace) => null;

    /// <summary>
    /// Writes, for every term of the output, the largest activation of the rules that conclude it, and returns
    /// whether any is positive. Used when rules targeting the same term may be merged before implication.
    /// </summary>
    protected bool MergeActivations(ReadOnlySpan<double> activations, Span<double> termActivations)
    {
        termActivations.Slice(0, Variable.Terms.Count).Clear();
        var any = false;
        for (var k = 0; k < ConsequentRules.Length; k++)
        {
            var activation = activations[ConsequentRules[k]];
            if (activation > 0)
            {
                ref var slot = ref termActivations[ConsequentTerms[k]];
                slot = Math.Max(slot, activation);
                any = true;
            }
        }

        return any;
    }
}
