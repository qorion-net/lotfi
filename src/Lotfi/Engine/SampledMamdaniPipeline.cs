using System;
using Lotfi.Engine.Sampling;

namespace Lotfi.Engine;

/// <summary>
/// A sampled Mamdani pipeline: term memberships are tabulated on the scheme's grid at build time; evaluation applies
/// implication and aggregation sample by sample and defuzzifies with the scheme's quadrature.
/// </summary>
internal sealed class SampledMamdaniPipeline : OutputPipeline
{
    private readonly SamplingScheme _scheme;
    private readonly double[] _grid;
    private readonly double[][] _membership;
    private readonly TNorm _implication;
    private readonly SNorm _aggregation;
    private readonly DefuzzifierKind _defuzzifier;
    private readonly bool _merge;

    public SampledMamdaniPipeline(
        OutputVariable variable,
        int[] consequentRules,
        int[] consequentTerms,
        bool[] usedTerms,
        IntegrationKind integration,
        int resolution,
        TNorm implication,
        SNorm aggregation,
        DefuzzifierKind defuzzifier)
        : base(variable, consequentRules, consequentTerms)
    {
        _scheme = SamplingScheme.For(integration);
        _grid = _scheme.Grid(variable.Min, variable.Max, resolution);
        _membership = new double[variable.Terms.Count][];
        for (var t = 0; t < _membership.Length; t++)
        {
            _membership[t] = usedTerms[t] ? Array.ConvertAll(_grid, variable.Terms[t].Function.Evaluate) : [];
        }

        _implication = implication;
        _aggregation = aggregation;
        _defuzzifier = defuzzifier;

        // With Maximum aggregation, implying the largest activation of a term once equals the maximum of the
        // separate implications for the monotonic built-in implications, so rules on one term are merged first.
        _merge = ReferenceEquals(aggregation, SNorm.Maximum)
            && (ReferenceEquals(implication, TNorm.Minimum) || ReferenceEquals(implication, TNorm.AlgebraicProduct) || ReferenceEquals(implication, TNorm.BoundedDifference));
    }

    public override int SampleCount => _grid.Length;

    public override bool TryEvaluate(ReadOnlySpan<double> activations, ReadOnlySpan<double> inputs, FuzzyWorkspace workspace, out double value)
    {
        var samples = workspace.Samples.AsSpan(0, _grid.Length);
        samples.Clear();
        var any = false;
        if (_merge)
        {
            if (MergeActivations(activations, workspace.TermActivations))
            {
                var termActivations = workspace.TermActivations;
                for (var t = 0; t < _membership.Length; t++)
                {
                    if (termActivations[t] > 0)
                    {
                        Accumulate(_membership[t], termActivations[t], samples);
                        any = true;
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
                    Accumulate(_membership[ConsequentTerms[k]], activation, samples);
                    any = true;
                }
            }
        }

        value = any ? _scheme.Defuzzify(_defuzzifier, _grid, samples) : double.NaN;
        return !double.IsNaN(value);
    }

    public override PiecewiseLinear AggregatedSet(FuzzyWorkspace workspace) =>
        new((double[])_grid.Clone(), workspace.Samples.AsSpan(0, _grid.Length).ToArray(), trusted: true);

    private void Accumulate(double[] membership, double activation, Span<double> samples)
    {
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] = _aggregation.Compute(samples[i], _implication.Compute(activation, membership[i]));
        }
    }
}
