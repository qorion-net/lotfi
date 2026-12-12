using System;
using System.Collections.Generic;
using Lotfi.Internal;

namespace Lotfi.Membership;

/// <summary>
/// Z-shaped spline (FuzzyLite <c>ZShape</c>, MATLAB <c>zmf</c>): the height up to <see cref="Start"/>, a quadratic
/// descent to 0 at <see cref="End"/>, 0 beyond. Monotonic, so usable in Tsukamoto systems.
/// </summary>
public sealed class ZShape : MembershipFunction
{
    /// <summary>Creates the Z-shape.</summary>
    /// <param name="start">Where the descent starts (finite).</param>
    /// <param name="end">Where the descent ends (finite, ≥ <paramref name="start"/>; equal ends give a step).</param>
    /// <param name="height">The height (finite, non-negative; default 1).</param>
    public ZShape(double start, double end, double height = 1.0)
    {
        Start = Guard.Finite(start);
        End = Guard.Finite(end);
        Shape.Ordered(start, end, "ZShape", nameof(start), nameof(end));
        Height = Guard.Height(height);
        Parameters = WithHeight(Height, Start, End);
    }

    /// <summary>Where the descent starts.</summary>
    public double Start { get; }

    /// <summary>Where the descent ends.</summary>
    public double End { get; }

    /// <summary>The height.</summary>
    public double Height { get; }

    /// <inheritdoc />
    public override string TypeName => "ZShape";

    /// <inheritdoc />
    public override IReadOnlyList<double> Parameters { get; }

    /// <inheritdoc />
    public override bool IsMonotonic => Start < End && Height > 0;

    /// <inheritdoc />
    public override double Evaluate(double x) => double.IsNaN(x) ? double.NaN : Height * Shape.Z(x, Start, End);

    /// <inheritdoc />
    public override double Inverse(double degree, double min, double max)
    {
        if (!IsMonotonic)
        {
            return base.Inverse(degree, min, max);
        }

        var y = Math.Min(Math.Max(degree, 0.0), Height);
        var x = y <= Height / 2.0
            ? End - ((End - Start) * Math.Sqrt(y / (2.0 * Height)))
            : Start + ((End - Start) * Math.Sqrt((Height - y) / (2.0 * Height)));
        return ClampToRange(x, min, max);
    }

    internal override void AddCharacteristicPoints(List<double> points)
    {
        points.Add(Start);
        points.Add(0.5 * (Start + End));
        points.Add(End);
    }
}
