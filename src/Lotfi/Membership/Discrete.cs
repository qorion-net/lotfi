using System;
using System.Collections.Generic;
using System.Linq;
using Lotfi.Internal;

namespace Lotfi.Membership;

/// <summary>
/// Discrete points joined by straight lines (FuzzyLite <c>Discrete</c>), constant beyond the first and last point and
/// scaled by the height. Repeating an x creates a jump; the value at a jump is the largest y there.
/// </summary>
public sealed class Discrete : MembershipFunction
{
    private readonly double[] _x;
    private readonly double[] _y;

    /// <summary>Creates the function from points with height 1.</summary>
    /// <param name="points">At least one point, in order of non-decreasing x, with finite coordinates and y ≥ 0.</param>
    public Discrete(params (double X, double Y)[] points)
        : this(points, 1.0)
    {
    }

    /// <summary>Creates the function from points.</summary>
    /// <param name="points">At least one point, in order of non-decreasing x, with finite coordinates and y ≥ 0.</param>
    /// <param name="height">The height that scales every y (finite, non-negative).</param>
    public Discrete(IEnumerable<(double X, double Y)> points, double height)
    {
        var list = Guard.NotNull(points).ToArray();
        if (list.Length == 0)
        {
            throw new ArgumentException("Discrete requires at least one point.", nameof(points));
        }

        _x = new double[list.Length];
        _y = new double[list.Length];
        for (var i = 0; i < list.Length; i++)
        {
            var (x, y) = list[i];
            if (!double.IsFinite(x) || !double.IsFinite(y) || y < 0)
            {
                throw new ArgumentException($"Discrete point {i} ({Format.Number(x)}, {Format.Number(y)}) is invalid: coordinates must be finite and y non-negative.", nameof(points));
            }

            if (i > 0 && x < _x[i - 1])
            {
                throw new ArgumentException($"Discrete points must be sorted by x, but point {i} (x = {Format.Number(x)}) comes after x = {Format.Number(_x[i - 1])}.", nameof(points));
            }

            _x[i] = x;
            _y[i] = y;
        }

        Height = Guard.Height(height);
        Points = Array.AsReadOnly(_x.Zip(_y, (x, y) => (x, y)).ToArray());
        var values = new double[(2 * _x.Length) + (Height != 1.0 ? 1 : 0)];
        for (var i = 0; i < _x.Length; i++)
        {
            values[2 * i] = _x[i];
            values[(2 * i) + 1] = _y[i];
        }

        if (Height != 1.0)
        {
            values[^1] = Height;
        }

        Parameters = Array.AsReadOnly(values);
    }

    /// <summary>The points (before scaling by the height).</summary>
    public IReadOnlyList<(double X, double Y)> Points { get; }

    /// <summary>The height.</summary>
    public double Height { get; }

    /// <inheritdoc />
    public override string TypeName => "Discrete";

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

        int lo = 0, hi = _x.Length;
        while (lo < hi)
        {
            var mid = lo + ((hi - lo) / 2);
            if (_x[mid] < x)
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid;
            }
        }

        Pwl.LimitsAt(_x, _y, x, ref lo, zeroOutside: false, out _, out var value, out _);
        return Height * value;
    }

    /// <inheritdoc />
    public override PiecewiseLinear ToPiecewiseLinear(double min, double max, int resolution)
    {
        var scaled = new double[_y.Length];
        for (var i = 0; i < scaled.Length; i++)
        {
            scaled[i] = Height * _y[i];
        }

        return Restrict(min, max, _x, scaled);
    }
}
