using System;
using Lotfi.Internal;

namespace Lotfi;

/// <summary>
/// Configures an output variable: its terms, default value, clamping, and optional per-output aggregation and
/// defuzzifier that override the system defaults.
/// </summary>
public sealed class OutputVariableBuilder : VariableBuilder<OutputVariableBuilder>
{
    internal OutputVariableBuilder(string name, double min, double max)
        : base("Output", name, min, max)
    {
    }

    internal double? DefaultOverride { get; private set; }

    internal bool ClampOutput { get; private set; }

    internal SNorm? AggregationOverride { get; private set; }

    internal Defuzzifier? DefuzzifierOverride { get; private set; }

    /// <summary>Sets the value returned when no rule fires; by default the midpoint of the range (as in MATLAB).</summary>
    /// <param name="value">The default value; NaN is allowed (FuzzyLite <c>default: nan</c>).</param>
    /// <returns>This builder.</returns>
    public OutputVariableBuilder Default(double value)
    {
        DefaultOverride = value;
        return this;
    }

    /// <summary>Sets whether the crisp output is clamped to the range (default false).</summary>
    /// <param name="clamp">Whether to clamp.</param>
    /// <returns>This builder.</returns>
    public OutputVariableBuilder ClampToRange(bool clamp = true)
    {
        ClampOutput = clamp;
        return this;
    }

    /// <summary>Overrides the system's aggregation operator for this output.</summary>
    /// <param name="aggregation">The S-norm that combines the implied sets.</param>
    /// <returns>This builder.</returns>
    public OutputVariableBuilder Aggregation(SNorm aggregation)
    {
        AggregationOverride = Guard.NotNull(aggregation);
        return this;
    }

    /// <summary>Overrides the system's defuzzifier for this output.</summary>
    /// <param name="defuzzifier">The defuzzifier.</param>
    /// <returns>This builder.</returns>
    public OutputVariableBuilder Defuzzifier(Defuzzifier defuzzifier)
    {
        DefuzzifierOverride = Guard.NotNull(defuzzifier);
        return this;
    }

    /// <summary>Adds a Sugeno <see cref="Membership.Constant"/> consequent.</summary>
    /// <param name="name">The term name.</param>
    /// <param name="value">The constant output value.</param>
    /// <returns>This builder.</returns>
    public OutputVariableBuilder Constant(string name, double value) =>
        Add(name, () => MembershipFunction.Constant(value));

    /// <summary>Adds a Sugeno <see cref="Membership.Linear"/> consequent <c>Σ cᵢ·inputᵢ + constant</c>.</summary>
    /// <param name="name">The term name.</param>
    /// <param name="coefficients">One coefficient per input variable, in declared input order.</param>
    /// <param name="constant">The constant term.</param>
    /// <returns>This builder.</returns>
    public OutputVariableBuilder Linear(string name, ReadOnlySpan<double> coefficients, double constant)
    {
        var copy = coefficients.ToArray();
        return Add(name, () => MembershipFunction.Linear(copy, constant));
    }

    internal OutputVariableBuilder Clone()
    {
        var copy = new OutputVariableBuilder(Name, Min, Max)
        {
            DefaultOverride = DefaultOverride,
            ClampOutput = ClampOutput,
            AggregationOverride = AggregationOverride,
            DefuzzifierOverride = DefuzzifierOverride,
        };
        copy.CopyContentsFrom(this);
        return copy;
    }
}
