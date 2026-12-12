using System;

namespace Lotfi.Internal;

/// <summary>
/// A growable list of piecewise-linear breakpoints, reused across evaluations. Appending normalises on the fly:
/// exact duplicates are dropped and interior points of a flat run collapse, so results stay small.
/// </summary>
internal sealed class PwlBuffer
{
    private double[] _x;
    private double[] _y;
    private int _count;

    public PwlBuffer(int capacity)
    {
        capacity = Math.Max(capacity, 4);
        _x = new double[capacity];
        _y = new double[capacity];
    }

    public int Count => _count;

    public ReadOnlySpan<double> X => new(_x, 0, _count);

    public ReadOnlySpan<double> Y => new(_y, 0, _count);

    public void Clear() => _count = 0;

    public void Append(double x, double y)
    {
        var n = _count;
        if (n > 0 && _x[n - 1] == x && _y[n - 1] == y)
        {
            return;
        }

        if (n >= 2 && y == _y[n - 1] && y == _y[n - 2] && _x[n - 2] < _x[n - 1])
        {
            _x[n - 1] = x;
            return;
        }

        if (n == _x.Length)
        {
            Array.Resize(ref _x, n * 2);
            Array.Resize(ref _y, n * 2);
        }

        _x[n] = x;
        _y[n] = y;
        _count = n + 1;
    }

    public PiecewiseLinear ToPiecewiseLinear() => new(X.ToArray(), Y.ToArray(), trusted: true);
}
