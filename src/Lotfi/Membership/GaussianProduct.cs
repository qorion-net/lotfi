using System.Collections.Generic;
using Lotfi.Internal;

namespace Lotfi.Membership;

/// <summary>
/// Two-sided Gaussian (FuzzyLite <c>GaussianProduct</c>, MATLAB <c>gauss2mf</c>): the left Gaussian below
/// <see cref="Center1"/>, the right Gaussian above <see cref="Center2"/>, and their product scaled by the height.
/// </summary>
public sealed class GaussianProduct : MembershipFunction
{
    /// <summary>Creates the two-sided Gaussian.</summary>
    /// <param name="center1">The mean of the left Gaussian (finite).</param>
    /// <param name="sigma1">The standard deviation of the left Gaussian (finite, positive).</param>
    /// <param name="center2">The mean of the right Gaussian (finite).</param>
    /// <param name="sigma2">The standard deviation of the right Gaussian (finite, positive).</param>
    /// <param name="height">The height (finite, non-negative; default 1).</param>
    public GaussianProduct(double center1, double sigma1, double center2, double sigma2, double height = 1.0)
    {
        Center1 = Guard.Finite(center1);
        Sigma1 = Shape.Positive(sigma1, "GaussianProduct");
        Center2 = Guard.Finite(center2);
        Sigma2 = Shape.Positive(sigma2, "GaussianProduct");
        Height = Guard.Height(height);
        Parameters = WithHeight(Height, Center1, Sigma1, Center2, Sigma2);
    }

    /// <summary>The mean of the left Gaussian.</summary>
    public double Center1 { get; }

    /// <summary>The standard deviation of the left Gaussian.</summary>
    public double Sigma1 { get; }

    /// <summary>The mean of the right Gaussian.</summary>
    public double Center2 { get; }

    /// <summary>The standard deviation of the right Gaussian.</summary>
    public double Sigma2 { get; }

    /// <summary>The height.</summary>
    public double Height { get; }

    /// <inheritdoc />
    public override string TypeName => "GaussianProduct";

    /// <inheritdoc />
    public override IReadOnlyList<double> Parameters { get; }

    /// <inheritdoc />
    public override double Evaluate(double x)
    {
        if (double.IsNaN(x))
        {
            return double.NaN;
        }

        var a = x < Center1 ? Shape.Gauss(x, Center1, Sigma1) : 1.0;
        var b = x > Center2 ? Shape.Gauss(x, Center2, Sigma2) : 1.0;
        return Height * a * b;
    }

    /// <summary>Both centres and the outer inflection points <c>center1 − σ1</c>, <c>center2 + σ2</c>.</summary>
    internal override void AddCharacteristicPoints(List<double> points)
    {
        points.Add(Center1 - Sigma1);
        points.Add(Center1);
        points.Add(Center2);
        points.Add(Center2 + Sigma2);
    }
}
