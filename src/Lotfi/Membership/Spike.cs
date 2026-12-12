using System;
using System.Collections.Generic;
using Lotfi.Internal;

namespace Lotfi.Membership;

/// <summary>Spike (FuzzyLite <c>Spike</c>): <c>h·exp(−|10 (x − center) / width|)</c>.</summary>
public sealed class Spike : MembershipFunction
{
    /// <summary>Creates the spike.</summary>
    /// <param name="center">The centre (finite).</param>
    /// <param name="width">The width (finite, non-zero).</param>
    /// <param name="height">The height (finite, non-negative; default 1).</param>
    public Spike(double center, double width, double height = 1.0)
    {
        Center = Guard.Finite(center);
        Width = Shape.NonZero(width, "Spike");
        Height = Guard.Height(height);
        Parameters = WithHeight(Height, Center, Width);
    }

    /// <summary>The centre.</summary>
    public double Center { get; }

    /// <summary>The width.</summary>
    public double Width { get; }

    /// <summary>The height.</summary>
    public double Height { get; }

    /// <inheritdoc />
    public override string TypeName => "Spike";

    /// <inheritdoc />
    public override IReadOnlyList<double> Parameters { get; }

    /// <inheritdoc />
    public override double Evaluate(double x) =>
        double.IsNaN(x) ? double.NaN : Height * Math.Exp(-Math.Abs(10.0 / Width * (x - Center)));

    /// <summary>The peak (a kink) and the points <c>center ± |width|/10</c> where the value is h/e.</summary>
    internal override void AddCharacteristicPoints(List<double> points)
    {
        points.Add(Center - (Math.Abs(Width) / 10.0));
        points.Add(Center);
        points.Add(Center + (Math.Abs(Width) / 10.0));
    }
}
