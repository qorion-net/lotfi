using System;
using System.Collections.Generic;
using Lotfi.Internal;

namespace Lotfi.Membership;

/// <summary>
/// Raised cosine (FuzzyLite <c>Cosine</c>): <c>h/2·(1 + cos(2π(x − center) / width))</c> on
/// <c>[center − width/2, center + width/2]</c>, 0 elsewhere.
/// </summary>
public sealed class Cosine : MembershipFunction
{
    /// <summary>Creates the cosine.</summary>
    /// <param name="center">The centre (finite).</param>
    /// <param name="width">The full width of the support (finite, positive).</param>
    /// <param name="height">The height (finite, non-negative; default 1).</param>
    public Cosine(double center, double width, double height = 1.0)
    {
        Center = Guard.Finite(center);
        Width = Shape.Positive(width, "Cosine");
        Height = Guard.Height(height);
        Parameters = WithHeight(Height, Center, Width);
    }

    /// <summary>The centre.</summary>
    public double Center { get; }

    /// <summary>The full width of the support.</summary>
    public double Width { get; }

    /// <summary>The height.</summary>
    public double Height { get; }

    /// <inheritdoc />
    public override string TypeName => "Cosine";

    /// <inheritdoc />
    public override IReadOnlyList<double> Parameters { get; }

    /// <inheritdoc />
    public override double Evaluate(double x)
    {
        if (double.IsNaN(x))
        {
            return double.NaN;
        }

        if (x < Center - (0.5 * Width) || x > Center + (0.5 * Width))
        {
            return 0.0;
        }

        return Height * (0.5 * (1.0 + Math.Cos(2.0 / Width * Math.PI * (x - Center))));
    }

    /// <summary>The support ends <c>center ± width/2</c>, the inflections <c>center ± width/4</c> and the centre.</summary>
    internal override void AddCharacteristicPoints(List<double> points)
    {
        points.Add(Center - (0.5 * Width));
        points.Add(Center - (0.25 * Width));
        points.Add(Center);
        points.Add(Center + (0.25 * Width));
        points.Add(Center + (0.5 * Width));
    }
}
