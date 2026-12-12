using System;
using Lotfi.Membership;

namespace Lotfi.Engine;

/// <summary>
/// Sugeno and Tsukamoto outputs: every fired consequent contributes its activation <c>w</c> and a crisp value
/// <c>z</c> (the constant or linear function for Sugeno, the inverse of the monotonic term at <c>w</c> for
/// Tsukamoto); the result is <c>Σ w·z / Σ w</c> (weighted average) or <c>Σ w·z</c> (weighted sum).
/// </summary>
internal sealed class WeightedPipeline : OutputPipeline
{
    private readonly MembershipFunction[] _functions;
    private readonly double[] _constants;
    private readonly Linear?[] _linears;
    private readonly bool _tsukamoto;
    private readonly bool _average;

    public WeightedPipeline(OutputVariable variable, int[] consequentRules, int[] consequentTerms, bool tsukamoto)
        : base(variable, consequentRules, consequentTerms)
    {
        _functions = new MembershipFunction[variable.Terms.Count];
        _constants = new double[_functions.Length];
        _linears = new Linear?[_functions.Length];
        for (var t = 0; t < _functions.Length; t++)
        {
            _functions[t] = variable.Terms[t].Function;
            _constants[t] = _functions[t] is Constant constant ? constant.Value : 0.0;
            _linears[t] = _functions[t] as Linear;
        }

        _tsukamoto = tsukamoto;
        _average = variable.Defuzzifier.Kind == DefuzzifierKind.WeightedAverage;
    }

    public override bool TryEvaluate(ReadOnlySpan<double> activations, ReadOnlySpan<double> inputs, FuzzyWorkspace workspace, out double value)
    {
        double weights = 0, weighted = 0;
        for (var k = 0; k < ConsequentRules.Length; k++)
        {
            var w = activations[ConsequentRules[k]];
            if (w > 0)
            {
                var term = ConsequentTerms[k];
                var z = _tsukamoto
                    ? _functions[term].Inverse(w, Variable.Min, Variable.Max)
                    : _linears[term]?.EvaluateUnchecked(inputs) ?? _constants[term];
                weights += w;
                weighted += w * z;
            }
        }

        if (!(weights > 0))
        {
            value = double.NaN;
            return false;
        }

        value = _average ? weighted / weights : weighted;
        return true;
    }
}
