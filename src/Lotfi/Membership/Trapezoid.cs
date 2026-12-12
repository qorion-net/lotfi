using System;
using System.Collections.Generic;
using Lotfi.Internal;

namespace Lotfi.Membership;

/// <summary>
/// Trapezoid with vertices <c>a ≤ b ≤ c ≤ d</c> (FuzzyLite <c>Trapezoid</c>): 0 outside <c>[a, d]</c>, the height on
/// <c>[b, c]</c>, linear in between. Open shoulders use <c>a = b = −∞</c> or <c>c = d = +∞</c> (or just an infinite
/// outer vertex); coincident vertices give jumps.
/// </summary>
public sealed class Trapezoid : MembershipFunction
{
    /// <summary>Creates the trapezoid.</summary>
    /// <param name="a">The bottom-left vertex (may be −∞).</param>
    /// <param name="b">The top-left vertex (may be −∞ only when <paramref name="a"/> is).</param>
    /// <param name="c">The top-right vertex (may be +∞ only when <paramref name="d"/> is).</param>
    /// <param name="d">The bottom-right vertex (may be +∞).</param>
    /// <param name="height">The height (finite, non-negative; default 1).</param>
    /// <exception cref="ArgumentException">A vertex is NaN, the vertices are not ordered, or both b and c are infinite.</exception>
    public Trapezoid(double a, double b, double c, double d, double height = 1.0)
    {
        var ordered = a <= b && b <= c && c <= d;
        if (!ordered || double.IsPositiveInfinity(b) || double.IsNegativeInfinity(c) || (double.IsInfinity(b) && double.IsInfinity(c)))
        {
            throw new ArgumentException(
                $"Trapezoid requires a ≤ b ≤ c ≤ d with b or c finite (and b < +∞, c > −∞), but got a = {Format.Number(a)}, b = {Format.Number(b)}, c = {Format.Number(c)}, d = {Format.Number(d)}.",
                nameof(b));
        }

        BottomLeft = a;
        TopLeft = b;
        TopRight = c;
        BottomRight = d;
        Height = Guard.Height(height);
        Parameters = WithHeight(Height, BottomLeft, TopLeft, TopRight, BottomRight);
    }

    /// <summary>The bottom-left vertex <c>a</c>.</summary>
    public double BottomLeft { get; }

    /// <summary>The top-left vertex <c>b</c>.</summary>
    public double TopLeft { get; }

    /// <summary>The top-right vertex <c>c</c>.</summary>
    public double TopRight { get; }

    /// <summary>The bottom-right vertex <c>d</c>.</summary>
    public double BottomRight { get; }

    /// <summary>The height.</summary>
    public double Height { get; }

    /// <inheritdoc />
    public override string TypeName => "Trapezoid";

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

        if (x < BottomLeft || x > BottomRight)
        {
            return 0.0;
        }

        if ((TopLeft <= x && x <= TopRight)
            || (double.IsNegativeInfinity(BottomLeft) && x < TopLeft)
            || (double.IsPositiveInfinity(BottomRight) && x > TopRight))
        {
            return Height;
        }

        return x < TopLeft
            ? Height * ((x - BottomLeft) / (TopLeft - BottomLeft))
            : Height * ((BottomRight - x) / (BottomRight - TopRight));
    }

    /// <inheritdoc />
    public override PiecewiseLinear ToPiecewiseLinear(double min, double max, int resolution)
    {
        Span<double> xs = stackalloc double[4];
        Span<double> ys = stackalloc double[4];
        var n = 0;
        Add(BottomLeft, 0.0, xs, ys, ref n);
        Add(TopLeft, Height, xs, ys, ref n);
        Add(TopRight, Height, xs, ys, ref n);
        Add(BottomRight, 0.0, xs, ys, ref n);
        return Restrict(min, max, xs.Slice(0, n), ys.Slice(0, n));

        static void Add(double x, double y, Span<double> xs, Span<double> ys, ref int n)
        {
            if (double.IsFinite(x))
            {
                xs[n] = x;
                ys[n++] = y;
            }
        }
    }
}
