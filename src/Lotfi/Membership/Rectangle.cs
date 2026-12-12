using System;
using System.Collections.Generic;
using Lotfi.Internal;

namespace Lotfi.Membership;

/// <summary>Rectangle (FuzzyLite <c>Rectangle</c>): the height on the closed interval between the two ends, 0 elsewhere.</summary>
public sealed class Rectangle : MembershipFunction
{
    /// <summary>Creates the rectangle; the ends may be given in either order.</summary>
    /// <param name="start">One end of the interval (finite).</param>
    /// <param name="end">The other end of the interval (finite).</param>
    /// <param name="height">The height (finite, non-negative; default 1).</param>
    public Rectangle(double start, double end, double height = 1.0)
    {
        Start = Guard.Finite(start);
        End = Guard.Finite(end);
        Height = Guard.Height(height);
        Parameters = WithHeight(Height, Start, End);
    }

    /// <summary>The first end.</summary>
    public double Start { get; }

    /// <summary>The second end.</summary>
    public double End { get; }

    /// <summary>The height.</summary>
    public double Height { get; }

    /// <inheritdoc />
    public override string TypeName => "Rectangle";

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

        return Math.Min(Start, End) <= x && x <= Math.Max(Start, End) ? Height : 0.0;
    }

    /// <inheritdoc />
    public override PiecewiseLinear ToPiecewiseLinear(double min, double max, int resolution)
    {
        double low = Math.Min(Start, End), high = Math.Max(Start, End);
        return Restrict(min, max, [low, low, high, high], [0.0, Height, Height, 0.0]);
    }
}
