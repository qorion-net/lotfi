using System;
using System.Collections.Generic;
using Lotfi.Internal;

namespace Lotfi.Membership;

/// <summary>Generalised bell (FuzzyLite <c>Bell</c>, MATLAB <c>gbellmf</c>): <c>h / (1 + |(x − center) / width|^(2·slope))</c>.</summary>
public sealed class Bell : MembershipFunction
{
    /// <summary>Creates the bell.</summary>
    /// <param name="center">The centre (finite).</param>
    /// <param name="width">The half width at half height (finite, non-zero).</param>
    /// <param name="slope">The slope (finite).</param>
    /// <param name="height">The height (finite, non-negative; default 1).</param>
    public Bell(double center, double width, double slope, double height = 1.0)
    {
        Center = Guard.Finite(center);
        Width = Shape.NonZero(width, "Bell");
        Slope = Guard.Finite(slope);
        Height = Guard.Height(height);
        Parameters = WithHeight(Height, Center, Width, Slope);
    }

    /// <summary>The centre.</summary>
    public double Center { get; }

    /// <summary>The half width at half height.</summary>
    public double Width { get; }

    /// <summary>The slope.</summary>
    public double Slope { get; }

    /// <summary>The height.</summary>
    public double Height { get; }

    /// <inheritdoc />
    public override string TypeName => "Bell";

    /// <inheritdoc />
    public override IReadOnlyList<double> Parameters { get; }

    /// <inheritdoc />
    public override double Evaluate(double x) =>
        double.IsNaN(x) ? double.NaN : Height * (1.0 / (1.0 + Math.Pow(Math.Abs((x - Center) / Width), 2.0 * Slope)));

    /// <summary>The centre and the half-height points <c>center ± |width|</c>.</summary>
    internal override void AddCharacteristicPoints(List<double> points)
    {
        points.Add(Center - Math.Abs(Width));
        points.Add(Center);
        points.Add(Center + Math.Abs(Width));
    }
}
