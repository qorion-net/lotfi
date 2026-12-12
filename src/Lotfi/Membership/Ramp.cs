using System;
using System.Collections.Generic;
using Lotfi.Internal;

namespace Lotfi.Membership;

/// <summary>
/// Ramp (FuzzyLite <c>Ramp</c>): 0 at <see cref="Start"/>, rising linearly to the height at <see cref="End"/> and
/// constant beyond; decreasing when <c>End &lt; Start</c>. Monotonic, so usable in Tsukamoto systems.
/// </summary>
public sealed class Ramp : MembershipFunction
{
    /// <summary>Creates the ramp.</summary>
    /// <param name="start">Where the membership is 0 (finite).</param>
    /// <param name="end">Where the membership reaches the height (finite, different from <paramref name="start"/>).</param>
    /// <param name="height">The height (finite, non-negative; default 1).</param>
    public Ramp(double start, double end, double height = 1.0)
    {
        Start = Guard.Finite(start);
        End = Guard.Finite(end);
        if (start == end)
        {
            throw new ArgumentException($"Ramp requires start ≠ end (the order sets the direction), but both are {Format.Number(start)}.", nameof(end));
        }

        Height = Guard.Height(height);
        Parameters = WithHeight(Height, Start, End);
    }

    /// <summary>Where the membership is 0.</summary>
    public double Start { get; }

    /// <summary>Where the membership reaches the height.</summary>
    public double End { get; }

    /// <summary>The height.</summary>
    public double Height { get; }

    /// <inheritdoc />
    public override string TypeName => "Ramp";

    /// <inheritdoc />
    public override IReadOnlyList<double> Parameters { get; }

    /// <inheritdoc />
    public override bool IsPiecewiseLinear => true;

    /// <inheritdoc />
    public override bool IsMonotonic => Height > 0;

    /// <inheritdoc />
    public override double Evaluate(double x)
    {
        if (double.IsNaN(x))
        {
            return double.NaN;
        }

        if (Start < End)
        {
            if (x > Start && x < End)
            {
                return Height * ((x - Start) / (End - Start));
            }

            return x >= End ? Height : 0.0;
        }

        if (x > End && x < Start)
        {
            return Height * ((Start - x) / (Start - End));
        }

        return x <= End ? Height : 0.0;
    }

    /// <inheritdoc />
    public override PiecewiseLinear ToPiecewiseLinear(double min, double max, int resolution) =>
        Start < End
            ? Restrict(min, max, [Start, End], [0.0, Height])
            : Restrict(min, max, [End, Start], [Height, 0.0]);

    /// <inheritdoc />
    public override double Inverse(double degree, double min, double max)
    {
        if (!IsMonotonic)
        {
            return base.Inverse(degree, min, max);
        }

        var y = Math.Min(Math.Max(degree, 0.0), Height);
        return ClampToRange(Start + ((End - Start) * y / Height), min, max);
    }
}
