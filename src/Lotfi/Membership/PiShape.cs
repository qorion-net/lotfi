using System.Collections.Generic;
using Lotfi.Internal;

namespace Lotfi.Membership;

/// <summary>
/// Pi-shaped spline (FuzzyLite <c>PiShape</c>, MATLAB <c>pimf</c>): an S-shape from <see cref="BottomLeft"/> to
/// <see cref="TopLeft"/> times a Z-shape from <see cref="TopRight"/> to <see cref="BottomRight"/>, scaled by the height.
/// </summary>
public sealed class PiShape : MembershipFunction
{
    /// <summary>Creates the Pi-shape.</summary>
    /// <param name="bottomLeft">Where the ascent starts (finite).</param>
    /// <param name="topLeft">Where the ascent ends (finite, ≥ <paramref name="bottomLeft"/>).</param>
    /// <param name="topRight">Where the descent starts (finite).</param>
    /// <param name="bottomRight">Where the descent ends (finite, ≥ <paramref name="topRight"/>).</param>
    /// <param name="height">The height (finite, non-negative; default 1).</param>
    public PiShape(double bottomLeft, double topLeft, double topRight, double bottomRight, double height = 1.0)
    {
        BottomLeft = Guard.Finite(bottomLeft);
        TopLeft = Guard.Finite(topLeft);
        TopRight = Guard.Finite(topRight);
        BottomRight = Guard.Finite(bottomRight);
        Shape.Ordered(bottomLeft, topLeft, "PiShape", nameof(bottomLeft), nameof(topLeft));
        Shape.Ordered(topRight, bottomRight, "PiShape", nameof(topRight), nameof(bottomRight));
        Height = Guard.Height(height);
        Parameters = WithHeight(Height, BottomLeft, TopLeft, TopRight, BottomRight);
    }

    /// <summary>Where the ascent starts.</summary>
    public double BottomLeft { get; }

    /// <summary>Where the ascent ends.</summary>
    public double TopLeft { get; }

    /// <summary>Where the descent starts.</summary>
    public double TopRight { get; }

    /// <summary>Where the descent ends.</summary>
    public double BottomRight { get; }

    /// <summary>The height.</summary>
    public double Height { get; }

    /// <inheritdoc />
    public override string TypeName => "PiShape";

    /// <inheritdoc />
    public override IReadOnlyList<double> Parameters { get; }

    /// <inheritdoc />
    public override double Evaluate(double x) =>
        double.IsNaN(x) ? double.NaN : Height * Shape.S(x, BottomLeft, TopLeft) * Shape.Z(x, TopRight, BottomRight);

    internal override void AddCharacteristicPoints(List<double> points)
    {
        points.Add(BottomLeft);
        points.Add(0.5 * (BottomLeft + TopLeft));
        points.Add(TopLeft);
        points.Add(TopRight);
        points.Add(0.5 * (TopRight + BottomRight));
        points.Add(BottomRight);
    }
}
