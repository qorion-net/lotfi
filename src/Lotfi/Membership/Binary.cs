using System;
using System.Collections.Generic;
using Lotfi.Internal;

namespace Lotfi.Membership;

/// <summary>
/// Binary step (FuzzyLite <c>Binary</c>): the height for <c>x ≥ start</c> when <see cref="Direction"/> lies to the right of
/// <see cref="Start"/> (typically +∞), or for <c>x ≤ start</c> when it lies to the left (typically −∞); 0 elsewhere.
/// </summary>
public sealed class Binary : MembershipFunction
{
    /// <summary>Creates the step.</summary>
    /// <param name="start">Where the step is (finite).</param>
    /// <param name="direction">Any value (often ±∞) on the side of <paramref name="start"/> that has full membership.</param>
    /// <param name="height">The height (finite, non-negative; default 1).</param>
    public Binary(double start, double direction, double height = 1.0)
    {
        Start = Guard.Finite(start);
        if (double.IsNaN(direction) || direction == start)
        {
            throw new ArgumentException($"Binary requires a direction different from start ({Format.Number(start)}), e.g. +inf or -inf, but got {Format.Number(direction)}.", nameof(direction));
        }

        Direction = direction;
        Height = Guard.Height(height);
        Parameters = WithHeight(Height, Start, Direction);
    }

    /// <summary>Where the step is.</summary>
    public double Start { get; }

    /// <summary>A value on the side of <see cref="Start"/> that has full membership.</summary>
    public double Direction { get; }

    /// <summary>The height.</summary>
    public double Height { get; }

    /// <inheritdoc />
    public override string TypeName => "Binary";

    /// <inheritdoc />
    public override IReadOnlyList<double> Parameters { get; }

    /// <inheritdoc />
    public override bool IsPiecewiseLinear => true;

    /// <inheritdoc />
    public override double Evaluate(double x)
    {
        if (double.IsNaN(x))
        {
            return double.NaN;
        }

        return (Direction > Start && x >= Start) || (Direction < Start && x <= Start) ? Height : 0.0;
    }

    /// <inheritdoc />
    public override PiecewiseLinear ToPiecewiseLinear(double min, double max, int resolution) =>
        Direction > Start
            ? Restrict(min, max, [Start, Start], [0.0, Height])
            : Restrict(min, max, [Start, Start], [Height, 0.0]);
}
