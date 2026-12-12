using System;
using System.Collections.Generic;
using Lotfi.Internal;

namespace Lotfi.Membership;

/// <summary>Gaussian (FuzzyLite <c>Gaussian</c>, MATLAB <c>gaussmf</c>): <c>h·exp(−(x − center)² / (2σ²))</c>.</summary>
public sealed class Gaussian : MembershipFunction
{
    /// <summary>Creates the Gaussian.</summary>
    /// <param name="center">The mean (finite).</param>
    /// <param name="sigma">The standard deviation (finite, positive).</param>
    /// <param name="height">The height (finite, non-negative; default 1).</param>
    public Gaussian(double center, double sigma, double height = 1.0)
    {
        Center = Guard.Finite(center);
        Sigma = Shape.Positive(sigma, "Gaussian");
        Height = Guard.Height(height);
        Parameters = WithHeight(Height, Center, Sigma);
    }

    /// <summary>The mean.</summary>
    public double Center { get; }

    /// <summary>The standard deviation.</summary>
    public double Sigma { get; }

    /// <summary>The height.</summary>
    public double Height { get; }

    /// <inheritdoc />
    public override string TypeName => "Gaussian";

    /// <inheritdoc />
    public override IReadOnlyList<double> Parameters { get; }

    /// <inheritdoc />
    public override double Evaluate(double x) =>
        double.IsNaN(x) ? double.NaN : Height * Shape.Gauss(x, Center, Sigma);

    /// <summary>The centre and the inflection points <c>center ± σ</c>.</summary>
    internal override void AddCharacteristicPoints(List<double> points)
    {
        points.Add(Center - Sigma);
        points.Add(Center);
        points.Add(Center + Sigma);
    }
}
