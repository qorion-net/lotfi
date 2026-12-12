using System;
using System.Collections.Generic;

namespace Lotfi.Internal;

/// <summary>
/// The piecewise-linear interpolant that <see cref="Integration.Auto"/> builds at <see cref="FuzzySystemBuilder.Build"/>
/// for an output term that is not piecewise-linear. Deterministic by construction (plain IEEE double arithmetic in a
/// fixed order, no fused multiply-add, no parallelism), so that a port reproduces the same breakpoints bit for bit given
/// bit-identical membership evaluations. The procedure is specified in SPEC §2.4:
/// <list type="number">
/// <item>Seeds: <c>x_i = min + ((max − min)·i) / 64</c> for <c>i = 0..63</c>, then <c>max</c>, plus the function's
/// characteristic points strictly inside <c>(min, max)</c>; −0 becomes +0; sorted ascending, exact duplicates removed.</item>
/// <item>Every seed is evaluated; <c>tolerance = 2⁻¹⁸ · H</c> with <c>H</c> the largest seed value.</item>
/// <item>Passes: every segment <c>[a, b]</c> still open is probed at <c>a + w/4</c>, <c>a + w/2</c>, <c>a + 3w/4</c>
/// (<c>w = b − a</c>); it closes when <c>w ≤ (max − min)·2⁻⁴⁰</c>, when the probes are not strictly between
/// <c>a</c> and <c>b</c> in order, or when the largest probe error against the chord is ≤ tolerance; otherwise it is
/// split at <c>a + w/2</c>. A pass that splits nothing ends the procedure, and so does a pass that would raise the
/// number of segments above 4096 (its splits are not applied).</item>
/// </list>
/// </summary>
internal static class AdaptiveInterpolation
{
    /// <summary>Uniform seed segments.</summary>
    public const int SeedSegments = 64;

    /// <summary>The largest number of segments of an interpolant.</summary>
    public const int MaxSegments = 4096;

    /// <summary>Segments no wider than <c>(max − min)·2^MinWidthExponent</c> are not split.</summary>
    public const int MinWidthExponent = -40;

    /// <summary>The tolerance relative to the largest seed value: 2⁻¹⁸ ≈ 3.81e-6.</summary>
    public static readonly double RelativeTolerance = Binary.Pow2(-18);

    /// <summary>Builds the interpolant of <paramref name="function"/> on <c>[min, max]</c>.</summary>
    /// <exception cref="InvalidOperationException">The function returned a negative or non-finite degree.</exception>
    public static PiecewiseLinear Interpolate(MembershipFunction function, double min, double max)
    {
        var span = max - min;
        var seeds = new List<double>(SeedSegments + 16);
        for (var i = 0; i < SeedSegments; i++)
        {
            seeds.Add(Positive(min + (span * i / SeedSegments)));
        }

        seeds.Add(Positive(max));
        var characteristic = new List<double>();
        function.AddCharacteristicPoints(characteristic);
        foreach (var c in characteristic)
        {
            if (c > min && c < max)
            {
                seeds.Add(Positive(c));
            }
        }

        seeds.Sort();
        var xs = new List<double>(seeds.Count);
        foreach (var x in seeds)
        {
            if (xs.Count == 0 || x != xs[xs.Count - 1])
            {
                xs.Add(x);
            }
        }

        var ys = new List<double>(xs.Count);
        var height = 0.0;
        foreach (var x in xs)
        {
            var y = Evaluate(function, x);
            ys.Add(y);
            height = Math.Max(height, y);
        }

        var tolerance = RelativeTolerance * height;
        var minWidth = span * Binary.Pow2(MinWidthExponent);
        var open = new List<bool>(xs.Count);
        for (var j = 0; j < xs.Count - 1; j++)
        {
            open.Add(true);
        }

        var midX = new List<double>();
        var midY = new List<double>();
        var split = new List<bool>();
        while (true)
        {
            midX.Clear();
            midY.Clear();
            split.Clear();
            var splits = 0;
            for (var j = 0; j < xs.Count - 1; j++)
            {
                double mx = 0, my = 0;
                var divide = open[j] && NeedsSplit(function, xs[j], ys[j], xs[j + 1], ys[j + 1], tolerance, minWidth, out mx, out my);
                if (open[j] && !divide)
                {
                    open[j] = false;
                }

                midX.Add(mx);
                midY.Add(my);
                split.Add(divide);
                splits += divide ? 1 : 0;
            }

            if (splits == 0 || xs.Count - 1 + splits > MaxSegments)
            {
                break;
            }

            var nextX = new List<double>(xs.Count + splits);
            var nextY = new List<double>(xs.Count + splits);
            var nextOpen = new List<bool>(xs.Count + splits);
            for (var j = 0; j < xs.Count - 1; j++)
            {
                nextX.Add(xs[j]);
                nextY.Add(ys[j]);
                if (split[j])
                {
                    nextX.Add(midX[j]);
                    nextY.Add(midY[j]);
                    nextOpen.Add(true);
                    nextOpen.Add(true);
                }
                else
                {
                    nextOpen.Add(open[j]);
                }
            }

            nextX.Add(xs[xs.Count - 1]);
            nextY.Add(ys[ys.Count - 1]);
            (xs, ys, open) = (nextX, nextY, nextOpen);
        }

        return new PiecewiseLinear(xs.ToArray(), ys.ToArray(), trusted: true);
    }

    /// <summary>
    /// Probes <c>[a, b]</c> at its quarter points; returns whether it must be split, and its midpoint and value.
    /// </summary>
    private static bool NeedsSplit(MembershipFunction function, double a, double fa, double b, double fb, double tolerance, double minWidth, out double mx, out double my)
    {
        mx = 0;
        my = 0;
        var width = b - a;
        if (!(width > minWidth))
        {
            return false;
        }

        var q1 = a + (0.25 * width);
        var m = a + (0.5 * width);
        var q3 = a + (0.75 * width);
        if (!(a < q1 && q1 < m && m < q3 && q3 < b))
        {
            return false;
        }

        var f1 = Evaluate(function, q1);
        var fm = Evaluate(function, m);
        var f3 = Evaluate(function, q3);
        var rise = fb - fa;
        var error = Math.Max(
            Math.Abs(f1 - (fa + (0.25 * rise))),
            Math.Max(Math.Abs(fm - (fa + (0.5 * rise))), Math.Abs(f3 - (fa + (0.75 * rise)))));
        if (error <= tolerance)
        {
            return false;
        }

        mx = m;
        my = fm;
        return true;
    }

    private static double Evaluate(MembershipFunction function, double x)
    {
        var y = function.Evaluate(x);
        if (!double.IsFinite(y) || y < 0)
        {
            throw new InvalidOperationException($"{function} returned {Format.Number(y)} at x = {Format.Number(x)}; membership degrees must be finite and non-negative.");
        }

        return y;
    }

    /// <summary>Turns −0 into +0, so the order of equal seeds cannot matter.</summary>
    private static double Positive(double x) => x == 0 ? 0.0 : x;
}
