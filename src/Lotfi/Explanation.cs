using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Lotfi.Internal;

namespace Lotfi;

/// <summary>
/// A complete trace of one evaluation, for tooling, inspectors and debugging: every input's term degrees, every
/// rule's antecedent degree and activation, and every output's value, per-term activation and aggregated set.
/// Produced by <see cref="FuzzySystem.Explain(System.ReadOnlySpan{double})"/>; <see cref="ToString"/> renders a report.
/// </summary>
public sealed class Explanation
{
    private readonly InputExplanation[] _inputs;
    private readonly RuleExplanation[] _rules;
    private readonly OutputExplanation[] _outputs;

    internal Explanation(InputExplanation[] inputs, RuleExplanation[] rules, OutputExplanation[] outputs, FuzzyResult result)
    {
        _inputs = inputs;
        _rules = rules;
        _outputs = outputs;
        Inputs = Array.AsReadOnly(inputs);
        Rules = Array.AsReadOnly(rules);
        Outputs = Array.AsReadOnly(outputs);
        Result = result;
    }

    /// <summary>One entry per input variable, in declared order.</summary>
    public IReadOnlyList<InputExplanation> Inputs { get; }

    /// <summary>One entry per rule, in rule order.</summary>
    public IReadOnlyList<RuleExplanation> Rules { get; }

    /// <summary>One entry per output variable, in declared order.</summary>
    public IReadOnlyList<OutputExplanation> Outputs { get; }

    /// <summary>The crisp outputs (identical to <see cref="FuzzySystem.Evaluate(System.ReadOnlySpan{double})"/>).</summary>
    public FuzzyResult Result { get; }

    /// <summary>A readable multi-line report of the evaluation.</summary>
    /// <returns>The report.</returns>
    public override string ToString()
    {
        var text = new StringBuilder();
        text.AppendLine("Inputs");
        foreach (var input in _inputs)
        {
            text.Append("  ").Append(input.Variable.Name).Append(" = ").Append(Format.Short(input.Value));
            if (!input.Value.Equals(input.RawValue))
            {
                text.Append(" (given ").Append(Format.Short(input.RawValue)).Append(')');
            }

            text.AppendLine();
            AppendDegrees(text, input.Degrees);
        }

        text.AppendLine("Rules");
        var numberWidth = _rules.Length.ToString(System.Globalization.CultureInfo.InvariantCulture).Length;
        foreach (var rule in _rules)
        {
            text.Append("  ").Append((rule.Number + ".").PadRight(numberWidth + 1))
                .Append(" activation ").Append(Format.Short(rule.Activation).PadRight(8));
            if (rule.Weight != 1.0)
            {
                text.Append(" (degree ").Append(Format.Short(rule.AntecedentDegree)).Append(" × weight ").Append(Format.Short(rule.Weight)).Append(')');
            }

            text.Append("  ").AppendLine(rule.Rule.Text);
        }

        text.AppendLine("Outputs");
        foreach (var output in _outputs)
        {
            text.Append("  ").Append(output.Variable.Name).Append(" = ").Append(Format.Short(output.Value));
            if (output.IsDefault)
            {
                text.Append(" (default: no rule fired or the aggregated set is empty)");
            }

            text.AppendLine();
            AppendDegrees(text, output.Activations);
            if (output.AggregatedSet is { } set)
            {
                text.Append("    aggregated set: ").Append(set.Count).Append(" breakpoints, area ").AppendLine(Format.Short(set.Area()));
            }
        }

        return text.ToString().TrimEnd();
    }

    private static void AppendDegrees(StringBuilder text, IReadOnlyList<TermDegree> degrees)
    {
        var width = degrees.Count == 0 ? 0 : degrees.Max(d => d.Term.Name.Length);
        foreach (var degree in degrees)
        {
            text.Append("    ").Append(degree.Term.Name.PadRight(width)).Append("  ").AppendLine(Format.Short(degree.Degree));
        }
    }
}

/// <summary>A term and a degree: a membership degree for inputs, an aggregated activation for outputs.</summary>
/// <param name="Term">The term.</param>
/// <param name="Degree">The degree.</param>
public readonly record struct TermDegree(Term Term, double Degree);

/// <summary>How an input was fuzzified.</summary>
public sealed class InputExplanation
{
    private readonly TermDegree[] _degrees;

    internal InputExplanation(InputVariable variable, double rawValue, double value, TermDegree[] degrees)
    {
        Variable = variable;
        RawValue = rawValue;
        Value = value;
        _degrees = degrees;
        Degrees = Array.AsReadOnly(degrees);
    }

    /// <summary>The input variable.</summary>
    public InputVariable Variable { get; }

    /// <summary>The value that was passed in.</summary>
    public double RawValue { get; }

    /// <summary>The value after applying the <see cref="OutOfRangePolicy"/>.</summary>
    public double Value { get; }

    /// <summary>The membership degree of <see cref="Value"/> in every term, in term order.</summary>
    public IReadOnlyList<TermDegree> Degrees { get; }
}

/// <summary>How a rule fired.</summary>
public sealed class RuleExplanation
{
    internal RuleExplanation(Rule rule, int number, double antecedentDegree)
    {
        Rule = rule;
        Number = number;
        AntecedentDegree = antecedentDegree;
    }

    /// <summary>The rule.</summary>
    public Rule Rule { get; }

    /// <summary>The 1-based position of the rule in the system.</summary>
    public int Number { get; }

    /// <summary>The degree of the antecedent.</summary>
    public double AntecedentDegree { get; }

    /// <summary>The rule weight.</summary>
    public double Weight => Rule.Weight;

    /// <summary>The activation: antecedent degree × weight.</summary>
    public double Activation => AntecedentDegree * Rule.Weight;
}

/// <summary>How an output was computed.</summary>
public sealed class OutputExplanation
{
    private readonly TermDegree[] _activations;

    internal OutputExplanation(OutputVariable variable, double value, bool isDefault, TermDegree[] activations, PiecewiseLinear? aggregatedSet)
    {
        Variable = variable;
        Value = value;
        IsDefault = isDefault;
        _activations = activations;
        Activations = Array.AsReadOnly(activations);
        AggregatedSet = aggregatedSet;
    }

    /// <summary>The output variable.</summary>
    public OutputVariable Variable { get; }

    /// <summary>The crisp value.</summary>
    public double Value { get; }

    /// <summary>Whether <see cref="OutputVariable.DefaultValue"/> was used because no rule fired or the set had no area.</summary>
    public bool IsDefault { get; }

    /// <summary>
    /// For every term, the activations of the rules that conclude it combined with the output's aggregation operator
    /// (0 when no such rule fired).
    /// </summary>
    public IReadOnlyList<TermDegree> Activations { get; }

    /// <summary>The aggregated fuzzy set that was defuzzified (Mamdani only; sampled schemes give the polygon through the samples).</summary>
    public PiecewiseLinear? AggregatedSet { get; }
}
