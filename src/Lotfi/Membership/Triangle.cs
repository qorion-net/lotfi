using System;
using System.Collections.Generic;
using Lotfi.Internal;

namespace Lotfi.Membership;

/// <summary>
/// Triangle with vertices <c>a ≤ b ≤ c</c> (FuzzyLite <c>Triangle</c>): 0 outside <c>[a, c]</c>, the height at
/// <c>x = b</c>, linear in between. <c>a = −∞</c> or <c>c = +∞</c> give open shoulders; coincident vertices give
/// jumps, e.g. <c>Triangle(0, 0, 5)</c> is the height at 0 and decreases to 0 at 5.
/// </summary>
public sealed class Triangle : MembershipFunction
{
    /// <summary>Creates the triangle.</summary>
    /// <param name="a">The left vertex (may be −∞).</param>
    /// <param name="b">The top vertex (finite).</param>
    /// <param name="c">The right vertex (may be +∞).</param>
    /// <param name="height">The height (finite, non-negative; default 1).</param>
    /// <exception cref="ArgumentException">The vertices are NaN, <c>b</c> is not finite, or they are not ordered.</exception>
    public Triangle(double a, double b, double c, double height = 1.0)
    {
        if (double.IsNaN(a) || double.IsNaN(c) || !double.IsFinite(b) || !(a <= b && b <= c))
        {
            throw new ArgumentException(
                $"Triangle requires a ≤ b ≤ c with a finite top vertex b, but got a = {Format.Number(a)}, b = {Format.Number(b)}, c = {Format.Number(c)}.",
                nameof(b));
        }

        Left = a;
        Top = b;
        Right = c;
        Height = Guard.Height(height);
        Parameters = WithHeight(Height, Left, Top, Right);
    }

    /// <summary>The left vertex <c>a</c>.</summary>
    public double Left { get; }

    /// <summary>The top vertex <c>b</c>.</summary>
    public double Top { get; }

    /// <summary>The right vertex <c>c</c>.</summary>
    public double Right { get; }

    /// <summary>The height.</summary>
    public double Height { get; }

    /// <inheritdoc />
    public override string TypeName => "Triangle";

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

        if (x < Left || x > Right)
        {
            return 0.0;
        }

        if (x == Top || (double.IsNegativeInfinity(Left) && x < Top) || (double.IsPositiveInfinity(Right) && x > Top))
        {
            return Height;
        }

        return x < Top
            ? Height * ((x - Left) / (Top - Left))
            : Height * ((Right - x) / (Right - Top));
    }

    /// <inheritdoc />
    public override PiecewiseLinear ToPiecewiseLinear(double min, double max, int resolution)
    {
        Span<double> xs = stackalloc double[3];
        Span<double> ys = stackalloc double[3];
        var n = 0;
        if (double.IsFinite(Left))
        {
            xs[n] = Left;
            ys[n++] = 0.0;
        }

        xs[n] = Top;
        ys[n++] = Height;
        if (double.IsFinite(Right))
        {
            xs[n] = Right;
            ys[n++] = 0.0;
        }

        return Restrict(min, max, xs.Slice(0, n), ys.Slice(0, n));
    }
}
