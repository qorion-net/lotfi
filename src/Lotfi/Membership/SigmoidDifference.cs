using System;
using System.Collections.Generic;
using Lotfi.Internal;

namespace Lotfi.Membership;

/// <summary>
/// Absolute difference of two sigmoids (FuzzyLite <c>SigmoidDifference</c>, MATLAB <c>dsigmf</c>):
/// <c>h·|sig(x; left, rising) − sig(x; right, falling)|</c>.
/// </summary>
public sealed class SigmoidDifference : MembershipFunction
{
    /// <summary>Creates the sigmoid difference.</summary>
    /// <param name="left">The inflection of the rising sigmoid (finite).</param>
    /// <param name="rising">The slope of the rising sigmoid (finite).</param>
    /// <param name="falling">The slope of the falling sigmoid (finite).</param>
    /// <param name="right">The inflection of the falling sigmoid (finite).</param>
    /// <param name="height">The height (finite, non-negative; default 1).</param>
    public SigmoidDifference(double left, double rising, double falling, double right, double height = 1.0)
    {
        Left = Guard.Finite(left);
        Rising = Guard.Finite(rising);
        Falling = Guard.Finite(falling);
        Right = Guard.Finite(right);
        Height = Guard.Height(height);
        Parameters = WithHeight(Height, Left, Rising, Falling, Right);
    }

    /// <summary>The inflection of the rising sigmoid.</summary>
    public double Left { get; }

    /// <summary>The slope of the rising sigmoid.</summary>
    public double Rising { get; }

    /// <summary>The slope of the falling sigmoid.</summary>
    public double Falling { get; }

    /// <summary>The inflection of the falling sigmoid.</summary>
    public double Right { get; }

    /// <summary>The height.</summary>
    public double Height { get; }

    /// <inheritdoc />
    public override string TypeName => "SigmoidDifference";

    /// <inheritdoc />
    public override IReadOnlyList<double> Parameters { get; }

    /// <inheritdoc />
    public override double Evaluate(double x) =>
        double.IsNaN(x) ? double.NaN : Height * Math.Abs(Shape.Logistic(x, Left, Rising) - Shape.Logistic(x, Right, Falling));

    /// <summary>Both inflections and their shoulders <c>inflection ± 2/|slope|</c>.</summary>
    internal override void AddCharacteristicPoints(List<double> points)
    {
        Shape.AddLogisticPoints(points, Left, Rising);
        Shape.AddLogisticPoints(points, Right, Falling);
    }
}
