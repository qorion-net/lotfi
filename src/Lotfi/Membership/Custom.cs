using System;
using System.Collections.Generic;
using Lotfi.Internal;

namespace Lotfi.Membership;

/// <summary>
/// A membership function defined by a delegate. The exact pipeline approximates it with a piecewise-linear
/// interpolant; file formats cannot store it.
/// </summary>
public sealed class Custom : MembershipFunction
{
    private readonly Func<double, double> _function;

    /// <summary>Wraps a delegate.</summary>
    /// <param name="function">The function; it must be pure, thread-safe and return finite values ≥ 0.</param>
    public Custom(Func<double, double> function) => _function = Guard.NotNull(function);

    /// <inheritdoc />
    public override string TypeName => "Custom";

    /// <summary>Always empty: the shape is defined by code.</summary>
    public override IReadOnlyList<double> Parameters { get; } = Array.AsReadOnly(Array.Empty<double>());

    /// <inheritdoc />
    public override double Evaluate(double x) => double.IsNaN(x) ? double.NaN : _function(x);
}
