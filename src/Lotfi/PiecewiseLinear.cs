using System;
using System.Text;
using Lotfi.Internal;

namespace Lotfi;

/// <summary>
/// An immutable piecewise-linear fuzzy set: line segments between breakpoints <c>(x, y)</c> with non-decreasing x and
/// non-negative y. Two consecutive breakpoints with the same x form a jump discontinuity (as in <c>Rectangle</c> or
/// <c>Triangle(0, 0, 5)</c>); the value at a jump is the largest y there. The function is zero outside
/// <c>[X[0], X[Count − 1]]</c>.
/// </summary>
/// <remarks>
/// For piecewise-linear terms, implication and aggregation keep the set piecewise-linear, so every operation and
/// defuzzification below is exact up to floating-point rounding: no sampling, no resolution.
/// </remarks>
public sealed class PiecewiseLinear
{
    private readonly double[] _x;
    private readonly double[] _y;

    /// <summary>Creates a set from breakpoint coordinates.</summary>
    /// <param name="x">The x-coordinates: finite and non-decreasing (repeat an x to create a jump).</param>
    /// <param name="y">The y-coordinates: finite and non-negative.</param>
    /// <exception cref="ArgumentException">The coordinates are empty, of different lengths, unsorted, negative or not finite.</exception>
    public PiecewiseLinear(ReadOnlySpan<double> x, ReadOnlySpan<double> y)
        : this(x.ToArray(), y.ToArray(), trusted: false)
    {
    }

    internal PiecewiseLinear(double[] x, double[] y, bool trusted)
    {
        if (!trusted)
        {
            Validate(x, y);
        }

        _x = x;
        _y = y;
    }

    /// <summary>The number of breakpoints.</summary>
    public int Count => _x.Length;

    /// <summary>The x-coordinates of the breakpoints.</summary>
    public ReadOnlySpan<double> X => _x;

    /// <summary>The y-coordinates of the breakpoints.</summary>
    public ReadOnlySpan<double> Y => _y;

    /// <summary>The breakpoint at <paramref name="index"/>.</summary>
    /// <param name="index">A zero-based index smaller than <see cref="Count"/>.</param>
    /// <returns>The breakpoint coordinates.</returns>
    public (double X, double Y) this[int index]
    {
        get
        {
            if ((uint)index >= (uint)_x.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(index), index, $"The index must be in [0, {_x.Length - 1}].");
            }

            return (_x[index], _y[index]);
        }
    }

    /// <summary>Creates a set from breakpoints.</summary>
    /// <param name="points">The breakpoints in order of non-decreasing x.</param>
    /// <returns>The set.</returns>
    public static PiecewiseLinear FromPoints(params (double X, double Y)[] points)
    {
        Guard.NotNull(points);
        var x = new double[points.Length];
        var y = new double[points.Length];
        for (var i = 0; i < points.Length; i++)
        {
            (x[i], y[i]) = points[i];
        }

        return new PiecewiseLinear(x, y, trusted: false);
    }

    /// <summary>The membership degree at <paramref name="x"/> (0 outside the breakpoints; NaN for NaN).</summary>
    /// <param name="x">The point to evaluate.</param>
    /// <returns>The degree.</returns>
    public double Evaluate(double x) => Pwl.ValueAt(_x, _y, x);

    /// <summary>Clipping (Minimum implication): <c>min(α, f)</c>.</summary>
    /// <param name="alpha">The activation degree, finite and non-negative.</param>
    /// <returns>The clipped set.</returns>
    public PiecewiseLinear ClipAt(double alpha) =>
        Transform(1.0, 0.0, double.NegativeInfinity, NonNegative(alpha));

    /// <summary>Scaling (AlgebraicProduct implication): <c>α · f</c>.</summary>
    /// <param name="alpha">The activation degree, finite and non-negative.</param>
    /// <returns>The scaled set.</returns>
    public PiecewiseLinear Scale(double alpha) =>
        Transform(NonNegative(alpha), 0.0, double.NegativeInfinity, double.PositiveInfinity);

    /// <summary>Łukasiewicz (BoundedDifference) implication: <c>max(0, f + α − 1)</c>.</summary>
    /// <param name="alpha">The activation degree in [0, 1].</param>
    /// <returns>The implied set.</returns>
    public PiecewiseLinear BoundedDifference(double alpha)
    {
        if (!(alpha >= 0 && alpha <= 1))
        {
            throw new ArgumentOutOfRangeException(nameof(alpha), alpha, "The activation degree must be in [0, 1].");
        }

        return Transform(1.0, alpha - 1.0, 0.0, double.PositiveInfinity);
    }

    /// <summary>The upper envelope <c>max(f, g)</c> (Maximum aggregation), with exact intersection points.</summary>
    /// <param name="f">The first set.</param>
    /// <param name="g">The second set.</param>
    /// <returns>The envelope.</returns>
    public static PiecewiseLinear Max(PiecewiseLinear f, PiecewiseLinear g)
    {
        Guard.NotNull(f);
        Guard.NotNull(g);
        var buffer = new PwlBuffer(2 * (f.Count + g.Count));
        Pwl.Max(f._x, f._y, g._x, g._y, buffer);
        return buffer.ToPiecewiseLinear();
    }

    /// <summary>The sum <c>f + g</c> (UnboundedSum aggregation).</summary>
    /// <param name="f">The first set.</param>
    /// <param name="g">The second set.</param>
    /// <returns>The sum.</returns>
    public static PiecewiseLinear Add(PiecewiseLinear f, PiecewiseLinear g)
    {
        Guard.NotNull(f);
        Guard.NotNull(g);
        var buffer = new PwlBuffer(2 * (f.Count + g.Count));
        Pwl.Add(f._x, f._y, g._x, g._y, buffer);
        return buffer.ToPiecewiseLinear();
    }

    /// <summary>The bounded sum <c>min(1, f + g)</c> (BoundedSum aggregation).</summary>
    /// <param name="f">The first set.</param>
    /// <param name="g">The second set.</param>
    /// <returns>The bounded sum.</returns>
    public static PiecewiseLinear BoundedSum(PiecewiseLinear f, PiecewiseLinear g) => Add(f, g).ClipAt(1.0);

    /// <summary>The area under the set.</summary>
    /// <returns>The area, <c>Σ (x1 − x0)(y0 + y1) / 2</c>.</returns>
    public double Area() => Pwl.Area(_x, _y);

    /// <summary>The x-coordinate of the centre of area (scale-invariant, so sets with denormal heights keep full precision).</summary>
    /// <returns>The centroid, or NaN when the area is zero.</returns>
    public double Centroid() => Pwl.Centroid(_x, _y);

    /// <summary>The x that divides the area into two equal halves (the midpoint of a zero-density gap at the half area).</summary>
    /// <returns>The bisector, or NaN when the area is zero.</returns>
    public double Bisector() => Pwl.Bisector(_x, _y);

    /// <summary>
    /// The mean of maxima over the essential supremum: length-weighted over plateaus at the maximum, otherwise the mean
    /// of the isolated maximum points (relative tolerance 1e-12). Only segments of positive width count: a zero-width
    /// spike or a point value at a jump above both one-sided limits is ignored, while the apex of a triangle or the
    /// top of a ramp (an end of a positive-width segment) is a maximum.
    /// </summary>
    /// <returns>The mean of maxima, or NaN when the set has no area.</returns>
    /// <remarks>The maxima are discontinuous in the set: lowering one of two equal plateaus by more than 1e-12 relative moves the result to the other.</remarks>
    public double MaximaMean() => Pwl.MaximaMean(_x, _y);

    /// <summary>The smallest x of maximum membership over the essential supremum (see <see cref="MaximaMean"/>; relative tolerance 1e-12).</summary>
    /// <returns>The smallest of maxima, or NaN when the set has no area.</returns>
    public double MaximaSmallest() => Pwl.MaximaSmallest(_x, _y);

    /// <summary>The largest x of maximum membership over the essential supremum (see <see cref="MaximaMean"/>; relative tolerance 1e-12).</summary>
    /// <returns>The largest of maxima, or NaN when the set has no area.</returns>
    public double MaximaLargest() => Pwl.MaximaLargest(_x, _y);

    /// <summary>Lists the breakpoints, e.g. <c>[(0, 0), (5, 1), (10, 0)]</c>.</summary>
    /// <returns>A readable description.</returns>
    public override string ToString()
    {
        var text = new StringBuilder("[");
        for (var i = 0; i < _x.Length; i++)
        {
            text.Append(i == 0 ? "(" : ", (").Append(Format.Number(_x[i])).Append(", ").Append(Format.Number(_y[i])).Append(')');
        }

        return text.Append(']').ToString();
    }

    private PiecewiseLinear Transform(double scale, double offset, double lower, double upper)
    {
        var buffer = new PwlBuffer(2 * _x.Length);
        Pwl.Transform(_x, _y, scale, offset, lower, upper, buffer);
        return buffer.ToPiecewiseLinear();
    }

    private static double NonNegative(double alpha)
    {
        if (!(alpha >= 0) || double.IsPositiveInfinity(alpha))
        {
            throw new ArgumentOutOfRangeException(nameof(alpha), alpha, "The activation degree must be finite and non-negative.");
        }

        return alpha;
    }

    private static void Validate(double[] x, double[] y)
    {
        if (x.Length != y.Length)
        {
            throw new ArgumentException($"The coordinate arrays must have the same length, but have {x.Length} and {y.Length} elements.", nameof(y));
        }

        if (x.Length == 0)
        {
            throw new ArgumentException("A piecewise-linear set needs at least one breakpoint.", nameof(x));
        }

        for (var i = 0; i < x.Length; i++)
        {
            if (!double.IsFinite(x[i]) || !double.IsFinite(y[i]) || y[i] < 0)
            {
                throw new ArgumentException($"Breakpoint {i} ({Format.Number(x[i])}, {Format.Number(y[i])}) is invalid: coordinates must be finite and y non-negative.", nameof(y));
            }

            if (i > 0 && x[i] < x[i - 1])
            {
                throw new ArgumentException($"The x-coordinates must be non-decreasing, but x[{i}] = {Format.Number(x[i])} < x[{i - 1}] = {Format.Number(x[i - 1])}.", nameof(x));
            }
        }
    }
}
