using System;

namespace Lotfi.Internal;

/// <summary>
/// Exact algebra on piecewise-linear functions stored as breakpoint arrays <c>(xs, ys)</c> with non-decreasing x.
/// Consecutive points with equal x form a vertical step (a jump discontinuity); the value of the function at such an
/// x is the largest y of the points there, which makes closed shapes such as <c>Rectangle</c> exact. Unless stated
/// otherwise a function is zero outside <c>[xs[0], xs[^1]]</c>.
/// </summary>
/// <remarks>Every routine writes into a caller-provided <see cref="PwlBuffer"/> and allocates nothing at steady state.</remarks>
internal static class Pwl
{
    /// <summary>Relative tolerance used to decide which points reach the maximum.</summary>
    private const double MaximaTolerance = 1e-12;

    /// <summary>Relative tolerance used to recognise that the half area is reached at a segment boundary.</summary>
    private const double BisectorTolerance = 1e-12;

    /// <summary>
    /// 2⁻⁵⁰⁰. When the largest y of the positive-width segments is below this, centroid and bisector are computed on
    /// the set scaled by the exact power of two <c>2^(−ilogb(peak))</c> (they are scale-invariant), so that subnormal
    /// intermediate products cannot destroy the result.
    /// </summary>
    private static readonly double TinyPeak = Binary.Pow2(-500);

    public static double Interpolate(double x0, double y0, double x1, double y1, double x) =>
        y0 + ((y1 - y0) * ((x - x0) / (x1 - x0)));

    /// <summary>
    /// Left limit, value and right limit at <paramref name="x"/>. <paramref name="cursor"/> must not exceed the index of
    /// the first breakpoint at or after <paramref name="x"/>; queries with increasing x reuse it for a linear sweep.
    /// Outside the breakpoints the function is zero, or (with <paramref name="zeroOutside"/> false) continues with the
    /// first/last y.
    /// </summary>
    public static void LimitsAt(
        ReadOnlySpan<double> xs,
        ReadOnlySpan<double> ys,
        double x,
        ref int cursor,
        bool zeroOutside,
        out double left,
        out double value,
        out double right)
    {
        var n = xs.Length;
        var i = cursor;
        while (i < n && xs[i] < x)
        {
            i++;
        }

        cursor = i;
        if (i < n && xs[i] == x)
        {
            var last = i;
            var max = ys[i];
            while (last + 1 < n && xs[last + 1] == x)
            {
                last++;
                max = Math.Max(max, ys[last]);
            }

            left = zeroOutside && i == 0 ? 0.0 : ys[i];
            right = zeroOutside && last == n - 1 ? 0.0 : ys[last];
            value = max;
            return;
        }

        double v;
        if (i == 0)
        {
            v = zeroOutside ? 0.0 : ys[0];
        }
        else if (i == n)
        {
            v = zeroOutside ? 0.0 : ys[n - 1];
        }
        else
        {
            v = Interpolate(xs[i - 1], ys[i - 1], xs[i], ys[i], x);
        }

        left = v;
        value = v;
        right = v;
    }

    /// <summary>The value at <paramref name="x"/> (zero outside the breakpoints), using binary search.</summary>
    public static double ValueAt(ReadOnlySpan<double> xs, ReadOnlySpan<double> ys, double x)
    {
        if (double.IsNaN(x))
        {
            return double.NaN;
        }

        int lo = 0, hi = xs.Length;
        while (lo < hi)
        {
            var mid = lo + ((hi - lo) / 2);
            if (xs[mid] < x)
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid;
            }
        }

        LimitsAt(xs, ys, x, ref lo, zeroOutside: true, out _, out var value, out _);
        return value;
    }

    /// <summary>
    /// Writes <c>clamp(scale·f + offset, lower, upper)</c> on <c>[xs[0], xs[^1]]</c>, inserting the points where a
    /// segment crosses a bound (the result is zero outside, like every set). The caller guarantees <c>scale ≥ 0</c>.
    /// </summary>
    /// <remarks>
    /// On a strict sign change of <c>u − level</c> over a segment the crossing is always written: its x is
    /// <c>x0 + t·(x1 − x0)</c> clamped to <c>[x0, x1]</c>, even when rounding puts it on a segment end, so clipping at a
    /// tiny level stays a clip instead of turning a segment into a slope.
    /// </remarks>
    public static void Transform(
        ReadOnlySpan<double> xs,
        ReadOnlySpan<double> ys,
        double scale,
        double offset,
        double lower,
        double upper,
        PwlBuffer output)
    {
        output.Clear();
        var previous = 0.0;
        for (var k = 0; k < xs.Length; k++)
        {
            var u = (scale * ys[k]) + offset;
            if (k > 0 && xs[k - 1] < xs[k])
            {
                AppendBoundCrossings(xs[k - 1], previous, xs[k], u, lower, upper, output);
            }

            output.Append(xs[k], Math.Min(Math.Max(u, lower), upper));
            previous = u;
        }
    }

    private static void AppendBoundCrossings(double x0, double u0, double x1, double u1, double lower, double upper, PwlBuffer output)
    {
        var tLower = CrossingParameter(u0, u1, lower);
        var tUpper = CrossingParameter(u0, u1, upper);
        if (tLower <= tUpper)
        {
            AppendCrossing(x0, x1, tLower, lower, output);
            AppendCrossing(x0, x1, tUpper, upper, output);
        }
        else
        {
            AppendCrossing(x0, x1, tUpper, upper, output);
            AppendCrossing(x0, x1, tLower, lower, output);
        }
    }

    /// <summary>The fraction of the segment where <c>u</c> crosses <paramref name="level"/> strictly, or +∞ when it does not.</summary>
    private static double CrossingParameter(double u0, double u1, double level) =>
        (u0 < level && u1 > level) || (u0 > level && u1 < level) ? (level - u0) / (u1 - u0) : double.PositiveInfinity;

    private static void AppendCrossing(double x0, double x1, double t, double level, PwlBuffer output)
    {
        // A strict crossing has t in [0, 1] after rounding; its x is clamped into the segment and always written.
        if (t <= 1.0)
        {
            output.Append(Clamp(x0 + (t * (x1 - x0)), x0, x1), level);
        }
    }

    /// <summary>Clamps by comparison: <c>x &lt; lo → lo</c>, <c>x &gt; hi → hi</c>, otherwise x unchanged.</summary>
    private static double Clamp(double x, double lo, double hi) => x < lo ? lo : x > hi ? hi : x;

    /// <summary>Writes the upper envelope <c>max(f, g)</c>, inserting the exact intersection points.</summary>
    public static void Max(ReadOnlySpan<double> xf, ReadOnlySpan<double> yf, ReadOnlySpan<double> xg, ReadOnlySpan<double> yg, PwlBuffer output) =>
        Merge(xf, yf, xg, yg, envelope: true, output);

    /// <summary>Writes the sum <c>f + g</c>.</summary>
    public static void Add(ReadOnlySpan<double> xf, ReadOnlySpan<double> yf, ReadOnlySpan<double> xg, ReadOnlySpan<double> yg, PwlBuffer output) =>
        Merge(xf, yf, xg, yg, envelope: false, output);

    /// <summary>
    /// Sweeps the union of both breakpoint sets. Between two consecutive union breakpoints both functions are linear,
    /// so their envelope has at most one interior breakpoint (where they cross) and their sum has none.
    /// </summary>
    private static void Merge(
        ReadOnlySpan<double> xf,
        ReadOnlySpan<double> yf,
        ReadOnlySpan<double> xg,
        ReadOnlySpan<double> yg,
        bool envelope,
        PwlBuffer output)
    {
        output.Clear();
        int nf = xf.Length, ng = xg.Length;
        int cursorF = 0, cursorG = 0, nextF = 0, nextG = 0;
        var first = true;
        double previousX = 0, previousF = 0, previousG = 0;
        while (nextF < nf || nextG < ng)
        {
            var x = nextF >= nf ? xg[nextG] : nextG >= ng ? xf[nextF] : Math.Min(xf[nextF], xg[nextG]);
            LimitsAt(xf, yf, x, ref cursorF, zeroOutside: true, out var fl, out var fv, out var fr);
            LimitsAt(xg, yg, x, ref cursorG, zeroOutside: true, out var gl, out var gv, out var gr);
            while (nextF < nf && xf[nextF] <= x)
            {
                nextF++;
            }

            while (nextG < ng && xg[nextG] <= x)
            {
                nextG++;
            }

            var last = nextF >= nf && nextG >= ng;
            double l, v, r;
            if (envelope)
            {
                if (!first)
                {
                    AppendIntersection(previousX, x, previousF, fl, previousG, gl, output);
                }

                l = Math.Max(fl, gl);
                v = Math.Max(fv, gv);
                r = Math.Max(fr, gr);
            }
            else
            {
                l = fl + gl;
                v = fv + gv;
                r = fr + gr;
            }

            if (!first)
            {
                output.Append(x, l);
            }

            output.Append(x, v);
            if (!last)
            {
                output.Append(x, r);
            }

            previousX = x;
            previousF = fr;
            previousG = gr;
            first = false;
        }
    }

    private static void AppendIntersection(double x0, double x1, double f0, double f1, double g0, double g1, PwlBuffer output)
    {
        var d0 = f0 - g0;
        var d1 = f1 - g1;
        if ((d0 < 0 && d1 > 0) || (d0 > 0 && d1 < 0))
        {
            // Always written, with x clamped into the segment (as for the crossings of Transform). Both lines agree
            // at the intersection up to rounding; the envelope takes the larger value.
            var t = d0 / (d0 - d1);
            output.Append(Clamp(x0 + (t * (x1 - x0)), x0, x1), Math.Max(f0 + (t * (f1 - f0)), g0 + (t * (g1 - g0))));
        }
    }

    /// <summary>
    /// Restricts a function to the domain <c>[min, max]</c>: breakpoints that continue constantly beyond both ends (the
    /// form produced by membership functions), or with <paramref name="zeroOutside"/> a set that is zero outside its
    /// breakpoints (a user-supplied <see cref="PiecewiseLinear"/>).
    /// </summary>
    public static void Restrict(ReadOnlySpan<double> xs, ReadOnlySpan<double> ys, double min, double max, PwlBuffer output, bool zeroOutside = false)
    {
        output.Clear();
        var cursor = 0;
        LimitsAt(xs, ys, min, ref cursor, zeroOutside, out _, out var v, out var r);
        output.Append(min, v);
        output.Append(min, r);
        for (var k = 0; k < xs.Length; k++)
        {
            var x = xs[k];
            if (x <= min || x >= max || (k > 0 && xs[k - 1] == x))
            {
                continue;
            }

            LimitsAt(xs, ys, x, ref cursor, zeroOutside, out var l, out v, out r);
            output.Append(x, l);
            output.Append(x, v);
            output.Append(x, r);
        }

        LimitsAt(xs, ys, max, ref cursor, zeroOutside, out var lm, out var vm, out _);
        output.Append(max, lm);
        output.Append(max, vm);
    }

    /// <summary>The area under the function: <c>Σ (x1 − x0)(y0 + y1) / 2</c>.</summary>
    public static double Area(ReadOnlySpan<double> xs, ReadOnlySpan<double> ys)
    {
        var area = 0.0;
        for (var k = 1; k < xs.Length; k++)
        {
            area += (xs[k] - xs[k - 1]) * (ys[k - 1] + ys[k]) * 0.5;
        }

        return area;
    }

    /// <summary>
    /// The x-coordinate of the centre of area, or NaN when the area is zero. First moments are taken about the middle
    /// of the support, which keeps full precision for ranges far from the origin. A set whose positive-width segments
    /// all lie below <see cref="TinyPeak"/> is evaluated scaled by a power of two (exact), so denormal heights keep
    /// full precision.
    /// </summary>
    public static double Centroid(ReadOnlySpan<double> xs, ReadOnlySpan<double> ys)
    {
        var n = xs.Length;
        if (n < 2)
        {
            return double.NaN;
        }

        var origin = 0.5 * (xs[0] + xs[n - 1]);
        double area = 0, moment = 0;
        for (var k = 1; k < n; k++)
        {
            var width = xs[k] - xs[k - 1];
            if (width > 0)
            {
                double y0 = ys[k - 1], y1 = ys[k];
                double u0 = xs[k - 1] - origin, u1 = xs[k] - origin;
                area += width * (y0 + y1) * 0.5;
                moment += width * ((u0 * ((2 * y0) + y1)) + (u1 * (y0 + (2 * y1)))) / 6.0;
            }
        }

        // area ≤ peak·(x_last − x_first), so every set with a tiny peak fails this cheap test (and so may a narrow one).
        if (!(area >= TinyPeak * (xs[n - 1] - xs[0])))
        {
            var exponent = RescaleExponent(xs, ys);
            if (exponent != 0)
            {
                return ScaledCentroid(xs, ys, origin, exponent);
            }
        }

        return area > 0 ? origin + (moment / area) : double.NaN;
    }

    /// <summary>
    /// <c>−ilogb(peak)</c> when the largest y of the positive-width segments is in <c>(0, 2⁻⁵⁰⁰)</c>, else 0 (no rescaling).
    /// </summary>
    private static int RescaleExponent(ReadOnlySpan<double> xs, ReadOnlySpan<double> ys)
    {
        var peak = 0.0;
        for (var k = 1; k < xs.Length; k++)
        {
            if (xs[k] > xs[k - 1])
            {
                peak = ys[k - 1] > peak ? ys[k - 1] : peak;
                peak = ys[k] > peak ? ys[k] : peak;
            }
        }

        return peak > 0 && peak < TinyPeak ? -Binary.ILogB(peak) : 0;
    }

    /// <summary>The centroid loop with every y replaced by <c>y·2^exponent</c> (exact for these magnitudes).</summary>
    private static double ScaledCentroid(ReadOnlySpan<double> xs, ReadOnlySpan<double> ys, double origin, int exponent)
    {
        double area = 0, moment = 0;
        for (var k = 1; k < xs.Length; k++)
        {
            var width = xs[k] - xs[k - 1];
            if (width > 0)
            {
                double y0 = Binary.ScaleB(ys[k - 1], exponent), y1 = Binary.ScaleB(ys[k], exponent);
                double u0 = xs[k - 1] - origin, u1 = xs[k] - origin;
                area += width * (y0 + y1) * 0.5;
                moment += width * ((u0 * ((2 * y0) + y1)) + (u1 * (y0 + (2 * y1)))) / 6.0;
            }
        }

        return area > 0 ? origin + (moment / area) : double.NaN;
    }

    /// <summary>
    /// The x that splits the area into two equal halves, or NaN when the area is zero. The left-most and right-most
    /// solutions are found by sweeping from each end and solving the quadratic inside the crossing segment; their
    /// midpoint is returned, so a half area that ends on a zero-density interval yields that interval's midpoint. Like
    /// the centroid, a set below <see cref="TinyPeak"/> is evaluated scaled by an exact power of two.
    /// </summary>
    public static double Bisector(ReadOnlySpan<double> xs, ReadOnlySpan<double> ys)
    {
        var n = xs.Length;
        var total = Area(xs, ys);
        var exponent = n >= 2 && !(total >= TinyPeak * (xs[n - 1] - xs[0])) ? RescaleExponent(xs, ys) : 0;
        if (exponent != 0)
        {
            total = 0;
            for (var k = 1; k < n; k++)
            {
                total += (xs[k] - xs[k - 1]) * (Scaled(ys[k - 1], exponent) + Scaled(ys[k], exponent)) * 0.5;
            }
        }

        if (!(total > 0))
        {
            return double.NaN;
        }

        // A running area within the tolerance of half at the end of a segment counts as exactly half there: both
        // sweeps then stop on that boundary. Solving inside the segment instead moves the point by about √tolerance
        // where the height is zero, and only in the sweep that happens to see the larger area, so a near tie next to
        // a zero-density interval would give neither its midpoint nor the same number on every platform (one ulp of
        // an activation decides which sweep that is).
        var half = 0.5 * total;
        var threshold = half - (BisectorTolerance * total);
        var ceiling = half + (BisectorTolerance * total);

        double left = double.NaN, cumulative = 0;
        for (var k = 1; k < n; k++)
        {
            var width = xs[k] - xs[k - 1];
            if (!(width > 0))
            {
                continue;
            }

            double y0 = Scaled(ys[k - 1], exponent), y1 = Scaled(ys[k], exponent);
            var area = width * (y0 + y1) * 0.5;
            if (cumulative + area >= threshold)
            {
                left = cumulative + area <= ceiling ? xs[k] : xs[k - 1] + AreaInverse(y0, y1, width, half - cumulative);
                break;
            }

            cumulative += area;
        }

        double right = double.NaN;
        cumulative = 0;
        for (var k = n - 1; k > 0; k--)
        {
            var width = xs[k] - xs[k - 1];
            if (!(width > 0))
            {
                continue;
            }

            double y0 = Scaled(ys[k - 1], exponent), y1 = Scaled(ys[k], exponent);
            var area = width * (y0 + y1) * 0.5;
            if (cumulative + area >= threshold)
            {
                right = cumulative + area <= ceiling ? xs[k - 1] : xs[k] - AreaInverse(y1, y0, width, half - cumulative);
                break;
            }

            cumulative += area;
        }

        return 0.5 * (left + right);
    }

    /// <summary><c>y·2^exponent</c>; the identity (no call) for the common exponent 0.</summary>
    private static double Scaled(double y, int exponent) => exponent == 0 ? y : Binary.ScaleB(y, exponent);

    /// <summary>
    /// The distance t ∈ [0, width] from the start of a segment, whose height goes linearly from <paramref name="y0"/>
    /// to <paramref name="y1"/>, at which the accumulated area equals <paramref name="target"/>. Solves
    /// <c>y0·t + s·t²/2 = target</c> in the cancellation-free form <c>t = 2·target / (y0 + √(y0² + 2·s·target))</c>.
    /// </summary>
    private static double AreaInverse(double y0, double y1, double width, double target)
    {
        if (!(target > 0))
        {
            return 0;
        }

        if (target >= width * (y0 + y1) * 0.5)
        {
            return width;
        }

        var slope = (y1 - y0) / width;
        var discriminant = Math.Max(0.0, (y0 * y0) + (2 * slope * target));
        var denominator = y0 + Math.Sqrt(discriminant);
        if (!(denominator > 0))
        {
            return width;
        }

        return Math.Min(width, 2 * target / denominator);
    }

    /// <summary>
    /// The essential maximum: the largest one-sided limit of the positive-width segments, or 0 when there is none.
    /// Zero-width steps and isolated point values above the adjacent limits (measure-zero features) do not count.
    /// </summary>
    private static double EssentialHeight(ReadOnlySpan<double> xs, ReadOnlySpan<double> ys)
    {
        var max = 0.0;
        for (var k = 1; k < xs.Length; k++)
        {
            if (xs[k] > xs[k - 1])
            {
                max = Math.Max(max, Math.Max(ys[k - 1], ys[k]));
            }
        }

        return max;
    }

    private static double MaximaThreshold(double height) => height - (MaximaTolerance * height);

    /// <summary>
    /// The smallest x of the maxima, or NaN when the set has no area. The maxima are the endpoints of positive-width
    /// segments whose one-sided limit there reaches the essential maximum (within the relative tolerance).
    /// </summary>
    public static double MaximaSmallest(ReadOnlySpan<double> xs, ReadOnlySpan<double> ys)
    {
        var height = EssentialHeight(xs, ys);
        if (!(height > 0))
        {
            return double.NaN;
        }

        var threshold = MaximaThreshold(height);
        for (var k = 1; k < xs.Length; k++)
        {
            if (xs[k] > xs[k - 1])
            {
                if (ys[k - 1] >= threshold)
                {
                    return xs[k - 1];
                }

                if (ys[k] >= threshold)
                {
                    return xs[k];
                }
            }
        }

        return double.NaN;
    }

    /// <summary>The largest x of the maxima (see <see cref="MaximaSmallest"/>), or NaN when the set has no area.</summary>
    public static double MaximaLargest(ReadOnlySpan<double> xs, ReadOnlySpan<double> ys)
    {
        var height = EssentialHeight(xs, ys);
        if (!(height > 0))
        {
            return double.NaN;
        }

        var threshold = MaximaThreshold(height);
        for (var k = xs.Length - 1; k > 0; k--)
        {
            if (xs[k] > xs[k - 1])
            {
                if (ys[k] >= threshold)
                {
                    return xs[k];
                }

                if (ys[k - 1] >= threshold)
                {
                    return xs[k - 1];
                }
            }
        }

        return double.NaN;
    }

    /// <summary>
    /// The mean of the maxima: the length-weighted mean of the positive-width segments lying at the essential maximum
    /// when there are any, otherwise the mean of the distinct maximum points (see <see cref="MaximaSmallest"/>). NaN
    /// when the set has no area.
    /// </summary>
    public static double MaximaMean(ReadOnlySpan<double> xs, ReadOnlySpan<double> ys)
    {
        var height = EssentialHeight(xs, ys);
        if (!(height > 0))
        {
            return double.NaN;
        }

        var threshold = MaximaThreshold(height);
        var n = xs.Length;

        // Offsets from the first maximum keep full precision (a single maximum point is returned exactly).
        var origin = MaximaSmallest(xs, ys);
        double length = 0, weighted = 0;
        for (var k = 1; k < n; k++)
        {
            var width = xs[k] - xs[k - 1];
            if (width > 0 && ys[k - 1] >= threshold && ys[k] >= threshold)
            {
                length += width;
                weighted += width * ((0.5 * (xs[k - 1] + xs[k])) - origin);
            }
        }

        if (length > 0)
        {
            return origin + (weighted / length);
        }

        double sum = 0, lastX = double.NaN;
        var count = 0;
        for (var k = 1; k < n; k++)
        {
            if (!(xs[k] > xs[k - 1]))
            {
                continue;
            }

            if (ys[k - 1] >= threshold && xs[k - 1] != lastX)
            {
                sum += xs[k - 1] - origin;
                lastX = xs[k - 1];
                count++;
            }

            if (ys[k] >= threshold && xs[k] != lastX)
            {
                sum += xs[k] - origin;
                lastX = xs[k];
                count++;
            }
        }

        return origin + (sum / count);
    }
}
