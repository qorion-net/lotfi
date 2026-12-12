using System;
using Lotfi.Internal;

namespace Lotfi;

/// <summary>A linguistic variable: a name, a range and the terms that describe it.</summary>
public abstract class Variable
{
    private protected Variable(string name, string displayName, double min, double max, TermCollection terms, int index)
    {
        Name = name;
        DisplayName = displayName;
        Min = min;
        Max = max;
        Terms = terms;
        Index = index;
    }

    /// <summary>The variable name.</summary>
    public string Name { get; }

    /// <summary>
    /// A human-readable name, e.g. the original name of an imported variable that is not a valid identifier; the same
    /// as <see cref="Name"/> unless set with <see cref="VariableBuilder{TSelf}.DisplayName"/>. Rules use <see cref="Name"/>.
    /// </summary>
    public string DisplayName { get; }

    /// <summary>The lower end of the range.</summary>
    public double Min { get; }

    /// <summary>The upper end of the range.</summary>
    public double Max { get; }

    /// <summary>The terms, in declaration order.</summary>
    public TermCollection Terms { get; }

    /// <summary>The position of the variable among the system's inputs (or outputs).</summary>
    public int Index { get; }

    /// <summary>For example <c>service [0, 10]</c>.</summary>
    /// <returns>A readable description.</returns>
    public override string ToString() => $"{Name} [{Format.Number(Min)}, {Format.Number(Max)}]";
}

/// <summary>An input variable of a <see cref="FuzzySystem"/>.</summary>
public sealed class InputVariable : Variable
{
    internal InputVariable(string name, string displayName, double min, double max, TermCollection terms, int index, OutOfRangePolicy outOfRange)
        : base(name, displayName, min, max, terms, index)
    {
        OutOfRange = outOfRange;
    }

    /// <summary>What happens to values outside <c>[Min, Max]</c>.</summary>
    public OutOfRangePolicy OutOfRange { get; }

    /// <summary>The membership degree of <paramref name="x"/> in every term, after applying <see cref="OutOfRange"/>.</summary>
    /// <param name="x">The crisp input value.</param>
    /// <returns>One degree per term, in term order.</returns>
    public double[] Fuzzify(double x)
    {
        var degrees = new double[Terms.Count];
        Fuzzify(x, degrees);
        return degrees;
    }

    /// <summary>Writes the membership degree of <paramref name="x"/> in every term, after applying <see cref="OutOfRange"/>.</summary>
    /// <param name="x">The crisp input value.</param>
    /// <param name="degrees">Receives one degree per term, in term order.</param>
    public void Fuzzify(double x, Span<double> degrees)
    {
        if (degrees.Length < Terms.Count)
        {
            throw new ArgumentException($"The span needs room for {Terms.Count} degrees, but has {degrees.Length}.", nameof(degrees));
        }

        var value = Admit(x, nameof(x));
        for (var i = 0; i < Terms.Count; i++)
        {
            degrees[i] = Terms[i].Function.Evaluate(value);
        }
    }

    /// <summary>Applies <see cref="OutOfRange"/> to a value (NaN passes through).</summary>
    /// <param name="x">The value.</param>
    /// <param name="parameterName">The caller's parameter to blame when <see cref="OutOfRangePolicy.Throw"/> rejects the value.</param>
    internal double Admit(double x, string parameterName)
    {
        if (x >= Min && x <= Max)
        {
            return x;
        }

        return OutOfRange switch
        {
            OutOfRangePolicy.Clamp when !double.IsNaN(x) => Math.Min(Math.Max(x, Min), Max),
            OutOfRangePolicy.Throw when !double.IsNaN(x) => throw new ArgumentOutOfRangeException(
                parameterName,
                x,
                $"Input '{Name}' is {Format.Number(x)}, outside its range [{Format.Number(Min)}, {Format.Number(Max)}] (OutOfRangePolicy.Throw)."),
            _ => x,
        };
    }
}

/// <summary>An output variable of a <see cref="FuzzySystem"/>.</summary>
public sealed class OutputVariable : Variable
{
    internal OutputVariable(
        string name,
        string displayName,
        double min,
        double max,
        TermCollection terms,
        int index,
        double defaultValue,
        bool clampToRange,
        SNorm aggregation,
        Defuzzifier defuzzifier)
        : base(name, displayName, min, max, terms, index)
    {
        DefaultValue = defaultValue;
        ClampToRange = clampToRange;
        Aggregation = aggregation;
        Defuzzifier = defuzzifier;
    }

    /// <summary>The value returned when no rule fires (or the aggregated set has zero area); NaN is allowed.</summary>
    public double DefaultValue { get; }

    /// <summary>Whether the crisp output is clamped to <c>[Min, Max]</c>.</summary>
    public bool ClampToRange { get; }

    /// <summary>The aggregation operator of this output (Mamdani; informational for Sugeno and Tsukamoto).</summary>
    public SNorm Aggregation { get; }

    /// <summary>The defuzzifier of this output.</summary>
    public Defuzzifier Defuzzifier { get; }
}
