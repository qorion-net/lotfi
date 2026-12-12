using System;
using System.Collections.Generic;
using Lotfi.Internal;

namespace Lotfi.Membership;

/// <summary>
/// Sigmoid (FuzzyLite <c>Sigmoid</c>, MATLAB <c>sigmf</c>): <c>h / (1 + exp(−slope·(x − inflection)))</c>. Monotonic
/// for a non-zero slope, so usable in Tsukamoto systems.
/// </summary>
public sealed class Sigmoid : MembershipFunction
{
    /// <summary>Creates the sigmoid.</summary>
    /// <param name="inflection">The point of half height (finite).</param>
    /// <param name="slope">The slope (finite; negative for a decreasing sigmoid).</param>
    /// <param name="height">The height (finite, non-negative; default 1).</param>
    public Sigmoid(double inflection, double slope, double height = 1.0)
    {
        Inflection = Guard.Finite(inflection);
        Slope = Guard.Finite(slope);
        Height = Guard.Height(height);
        Parameters = WithHeight(Height, Inflection, Slope);
    }

    /// <summary>The point of half height.</summary>
    public double Inflection { get; }

    /// <summary>The slope.</summary>
    public double Slope { get; }

    /// <summary>The height.</summary>
    public double Height { get; }

    /// <inheritdoc />
    public override string TypeName => "Sigmoid";

    /// <inheritdoc />
    public override IReadOnlyList<double> Parameters { get; }

    /// <inheritdoc />
    public override bool IsMonotonic => Slope != 0 && Height > 0;

    /// <inheritdoc />
    public override double Evaluate(double x) =>
        double.IsNaN(x) ? double.NaN : Height / (1.0 + Math.Exp(-Slope * (x - Inflection)));

    /// <inheritdoc />
    public override double Inverse(double degree, double min, double max)
    {
        if (!IsMonotonic)
        {
            return base.Inverse(degree, min, max);
        }

        var y = Math.Min(Math.Max(degree, 0.0), Height);
        return ClampToRange(Inflection + (Math.Log((Height / y) - 1.0) / -Slope), min, max);
    }

    /// <summary>The inflection and the shoulders <c>inflection ± 2/|slope|</c> (a zero slope has no shoulders).</summary>
    internal override void AddCharacteristicPoints(List<double> points) => Shape.AddLogisticPoints(points, Inflection, Slope);
}
