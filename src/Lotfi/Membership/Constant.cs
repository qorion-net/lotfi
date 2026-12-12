using System;
using System.Collections.Generic;
using Lotfi.Internal;

namespace Lotfi.Membership;

/// <summary>A Sugeno consequent with a constant output value (FuzzyLite <c>Constant</c>, MATLAB <c>constant</c>).</summary>
public sealed class Constant : MembershipFunction
{
    /// <summary>Creates the constant.</summary>
    /// <param name="value">The output value (finite).</param>
    public Constant(double value)
    {
        Value = Guard.Finite(value);
        Parameters = Array.AsReadOnly([Value]);
    }

    /// <summary>The output value.</summary>
    public double Value { get; }

    /// <inheritdoc />
    public override string TypeName => "Constant";

    /// <inheritdoc />
    public override IReadOnlyList<double> Parameters { get; }

    /// <summary>Returns <see cref="Value"/> for every x (NaN for NaN).</summary>
    /// <param name="x">Ignored unless NaN.</param>
    /// <returns>The constant value.</returns>
    public override double Evaluate(double x) => double.IsNaN(x) ? double.NaN : Value;
}
