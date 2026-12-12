using System;
using Lotfi.Internal;

namespace Lotfi;

public sealed partial class FuzzySystem
{
    /// <summary>Evaluates the system for named inputs and records every intermediate step.</summary>
    /// <param name="inputs">For example <c>("service", 3.0), ("food", 8.0)</c>.</param>
    /// <returns>The explanation; its <see cref="Explanation.ToString"/> renders a readable report.</returns>
    /// <exception cref="ArgumentException">An input is unknown, repeated or missing.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An input with <see cref="OutOfRangePolicy.Throw"/> is out of range (and no input is NaN).</exception>
    public Explanation Explain(params (string Name, double Value)[] inputs)
    {
        Guard.NotNull(inputs);
        var values = new double[_inputs.Length];
        MapNamedInputs(inputs, values);
        return Explain(values);
    }

    /// <summary>
    /// Evaluates the system for positional inputs and records every intermediate step. As in <c>Evaluate</c>, a NaN
    /// input is checked first: then nothing is evaluated and no input policy applies; every input reports its value
    /// as given, and every degree, activation and output is NaN.
    /// </summary>
    /// <param name="inputs">One value per input variable, in declared order.</param>
    /// <returns>The explanation; its <see cref="Explanation.ToString"/> renders a readable report.</returns>
    /// <exception cref="ArgumentException">The number of values does not match the number of inputs.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An input with <see cref="OutOfRangePolicy.Throw"/> is out of range (and no input is NaN).</exception>
    public Explanation Explain(ReadOnlySpan<double> inputs)
    {
        var outputs = new double[_outputs.Length];
        CheckLengths(inputs, outputs);
        foreach (var value in inputs)
        {
            if (double.IsNaN(value))
            {
                return ExplainNaN(inputs, outputs);
            }
        }

        var workspace = CreateWorkspace();
        var admitted = workspace.Inputs;
        var inputExplanations = new InputExplanation[_inputs.Length];
        for (var i = 0; i < _inputs.Length; i++)
        {
            var variable = _inputs[i];
            admitted[i] = variable.Admit(inputs[i], nameof(inputs));
            var degrees = new TermDegree[variable.Terms.Count];
            for (var t = 0; t < degrees.Length; t++)
            {
                degrees[t] = new TermDegree(variable.Terms[t], variable.Terms[t].Function.Evaluate(admitted[i]));
            }

            inputExplanations[i] = new InputExplanation(variable, inputs[i], admitted[i], degrees);
        }

        Fire(admitted, workspace);
        var ruleExplanations = new RuleExplanation[_rules.Length];
        for (var r = 0; r < _rules.Length; r++)
        {
            ruleExplanations[r] = new RuleExplanation(_rules[r], r + 1, _antecedents[r].Evaluate(workspace.Memberships));
        }

        var outputExplanations = new OutputExplanation[_outputs.Length];
        for (var o = 0; o < _outputs.Length; o++)
        {
            var output = _outputs[o];
            var pipeline = _pipelines[o];
            var fired = pipeline.TryEvaluate(workspace.Activations, admitted, workspace, out var value);
            outputs[o] = Finish(output, fired ? value : output.DefaultValue);
            var activations = new TermDegree[output.Terms.Count];
            for (var t = 0; t < activations.Length; t++)
            {
                var combined = 0.0;
                for (var k = 0; k < pipeline.ConsequentRules.Length; k++)
                {
                    if (pipeline.ConsequentTerms[k] == t)
                    {
                        combined = output.Aggregation.Compute(combined, workspace.Activations[pipeline.ConsequentRules[k]]);
                    }
                }

                activations[t] = new TermDegree(output.Terms[t], combined);
            }

            var set = fired ? pipeline.AggregatedSet(workspace) : null;
            outputExplanations[o] = new OutputExplanation(output, outputs[o], !fired, activations, set);
        }

        return new Explanation(inputExplanations, ruleExplanations, outputExplanations, new FuzzyResult(this, outputs));
    }

    /// <summary>The explanation of an evaluation with a NaN input: nothing is evaluated, everything is NaN.</summary>
    private Explanation ExplainNaN(ReadOnlySpan<double> inputs, double[] outputs)
    {
        static TermDegree[] NaNDegrees(TermCollection terms)
        {
            var degrees = new TermDegree[terms.Count];
            for (var t = 0; t < degrees.Length; t++)
            {
                degrees[t] = new TermDegree(terms[t], double.NaN);
            }

            return degrees;
        }

        var inputExplanations = new InputExplanation[_inputs.Length];
        for (var i = 0; i < _inputs.Length; i++)
        {
            inputExplanations[i] = new InputExplanation(_inputs[i], inputs[i], inputs[i], NaNDegrees(_inputs[i].Terms));
        }

        var ruleExplanations = new RuleExplanation[_rules.Length];
        for (var r = 0; r < _rules.Length; r++)
        {
            ruleExplanations[r] = new RuleExplanation(_rules[r], r + 1, double.NaN);
        }

        var outputExplanations = new OutputExplanation[_outputs.Length];
        for (var o = 0; o < _outputs.Length; o++)
        {
            outputs[o] = double.NaN;
            outputExplanations[o] = new OutputExplanation(_outputs[o], double.NaN, isDefault: false, NaNDegrees(_outputs[o].Terms), aggregatedSet: null);
        }

        return new Explanation(inputExplanations, ruleExplanations, outputExplanations, new FuzzyResult(this, outputs));
    }
}
