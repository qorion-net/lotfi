// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi
//
// piecewise_linear.hpp - exact algebra on piecewise-linear fuzzy sets: implication (clip, scale, Lukasiewicz),
// aggregation (envelope, sum, bounded sum) and analytic defuzzification (centroid, bisector, maxima). A faithful port of
// the C# Lotfi.Internal.Pwl / PwlBuffer and Lotfi.PiecewiseLinear.
#ifndef LOTFI_PIECEWISE_LINEAR_HPP
#define LOTFI_PIECEWISE_LINEAR_HPP

#include <cmath>
#include <cstddef>
#include <string>
#include <utility>
#include <vector>

#include "core.hpp"

namespace lotfi
{
namespace detail
{
/// A read-only view of breakpoints <c>(x[k], y[k])</c> with non-decreasing x. Consecutive points with the same x form a
/// jump; the value there is the largest y. Unless stated otherwise the function is zero outside <c>[x[0], x[n-1]]</c>.
struct pwl_view
{
    /// The x-coordinates.
    const double* x = nullptr;

    /// The y-coordinates.
    const double* y = nullptr;

    /// The number of breakpoints.
    std::size_t count = 0;
};

/// A growable list of breakpoints reused across evaluations. Appending normalises on the fly: exact duplicates are
/// dropped and interior points of a flat run collapse, so results stay small. Allocates only when it must grow.
class pwl_buffer
{
public:
    /// Creates an empty buffer with room for <paramref name="capacity"/> breakpoints.
    explicit pwl_buffer(std::size_t capacity = 0)
    {
        reserve(capacity);
    }

    /// Ensures room for <paramref name="capacity"/> breakpoints.
    void reserve(std::size_t capacity)
    {
        xs_.reserve(capacity);
        ys_.reserve(capacity);
    }

    /// Removes every breakpoint (keeps the capacity).
    void clear() noexcept
    {
        xs_.clear();
        ys_.clear();
    }

    /// Appends a breakpoint (normalising, see the class description).
    void append(double x, double y)
    {
        const std::size_t n = xs_.size();
        if (n > 0 && xs_[n - 1] == x && ys_[n - 1] == y)
        {
            return;
        }

        if (n >= 2 && y == ys_[n - 1] && y == ys_[n - 2] && xs_[n - 2] < xs_[n - 1])
        {
            xs_[n - 1] = x;
            return;
        }

        xs_.push_back(x);
        ys_.push_back(y);
    }

    /// The number of breakpoints.
    [[nodiscard]] std::size_t size() const noexcept
    {
        return xs_.size();
    }

    /// The breakpoints as a view.
    [[nodiscard]] pwl_view view() const noexcept
    {
        return {xs_.data(), ys_.data(), xs_.size()};
    }

    /// The x-coordinates.
    [[nodiscard]] const std::vector<double>& xs() const noexcept
    {
        return xs_;
    }

    /// The y-coordinates.
    [[nodiscard]] const std::vector<double>& ys() const noexcept
    {
        return ys_;
    }

private:
    std::vector<double> xs_;
    std::vector<double> ys_;
};

/// Relative tolerance used to decide which points reach the maximum.
constexpr double maxima_tolerance = 1e-12;

/// Relative tolerance used to recognise that the half area is reached at a segment boundary.
constexpr double bisector_tolerance = 1e-12;

/// 2^-500. When the largest y of the positive-width segments is below this, centroid and bisector are computed on the
/// set scaled by the exact power of two <c>2^-ilogb(peak)</c> (they are scale-invariant), so that subnormal
/// intermediate products cannot destroy the result.
constexpr double tiny_peak = 0x1p-500;

/// Clamps by comparison: <c>x &lt; low -&gt; low</c>, <c>x &gt; high -&gt; high</c>, otherwise x unchanged.
[[nodiscard]] inline double clamp_between(double x, double low, double high) noexcept
{
    return x < low ? low : x > high ? high : x;
}

/// Linear interpolation between <c>(x0, y_start)</c> and <c>(x1, y_end)</c>.
[[nodiscard]] inline double interpolate(double x0, double y_start, double x1, double y_end, double at) noexcept
{
    return y_start + ((y_end - y_start) * ((at - x0) / (x1 - x0)));
}

/// Left limit, value and right limit at <paramref name="at"/>. <paramref name="cursor"/> must not exceed the index of
/// the first breakpoint at or after <paramref name="at"/>; queries with increasing x reuse it for a linear sweep. Outside
/// the breakpoints the function is zero, or (with <paramref name="zero_outside"/> false) continues with the first/last y.
inline void limits_at(pwl_view f, double at, std::size_t& cursor, bool zero_outside, double& left, double& value, double& right) noexcept
{
    const std::size_t n = f.count;
    std::size_t i = cursor;
    while (i < n && f.x[i] < at)
    {
        ++i;
    }

    cursor = i;
    if (i < n && f.x[i] == at)
    {
        std::size_t last = i;
        double highest = f.y[i];
        while (last + 1 < n && f.x[last + 1] == at)
        {
            ++last;
            highest = max_of(highest, f.y[last]);
        }

        left = zero_outside && i == 0 ? 0.0 : f.y[i];
        right = zero_outside && last == n - 1 ? 0.0 : f.y[last];
        value = highest;
        return;
    }

    double v = 0.0;
    if (i == 0)
    {
        v = zero_outside ? 0.0 : f.y[0];
    }
    else if (i == n)
    {
        v = zero_outside ? 0.0 : f.y[n - 1];
    }
    else
    {
        v = interpolate(f.x[i - 1], f.y[i - 1], f.x[i], f.y[i], at);
    }

    left = v;
    value = v;
    right = v;
}

/// The value at <paramref name="at"/> (zero outside the breakpoints), using binary search.
[[nodiscard]] inline double value_at(pwl_view f, double at) noexcept
{
    if (is_nan(at))
    {
        return nan();
    }

    std::size_t low = 0;
    std::size_t high = f.count;
    while (low < high)
    {
        const std::size_t middle = low + ((high - low) / 2);
        if (f.x[middle] < at)
        {
            low = middle + 1;
        }
        else
        {
            high = middle;
        }
    }

    double left = 0.0;
    double value = 0.0;
    double right = 0.0;
    limits_at(f, at, low, true, left, value, right);
    return value;
}

/// The segment parameter where <c>u0 -&gt; u1</c> crosses <paramref name="level"/> strictly, or +inf.
[[nodiscard]] inline double crossing_parameter(double u0, double u1, double level) noexcept
{
    return (u0 < level && u1 > level) || (u0 > level && u1 < level) ? (level - u0) / (u1 - u0) : infinity();
}

/// Writes the point where a segment crosses <paramref name="level"/>. A strict crossing has t in [0, 1] after rounding;
/// its x is clamped into the segment and always written, even when rounding puts it on a segment end, so clipping at a
/// tiny level stays a clip instead of turning a segment into a slope.
inline void append_crossing(double x0, double x1, double t, double level, pwl_buffer& output)
{
    if (t <= 1.0)
    {
        output.append(clamp_between(x0 + (t * (x1 - x0)), x0, x1), level);
    }
}

inline void append_bound_crossings(double x0, double u0, double x1, double u1, double lower, double upper, pwl_buffer& output)
{
    const double t_lower = crossing_parameter(u0, u1, lower);
    const double t_upper = crossing_parameter(u0, u1, upper);
    if (t_lower <= t_upper)
    {
        append_crossing(x0, x1, t_lower, lower, output);
        append_crossing(x0, x1, t_upper, upper, output);
    }
    else
    {
        append_crossing(x0, x1, t_upper, upper, output);
        append_crossing(x0, x1, t_lower, lower, output);
    }
}

/// Writes <c>clamp(scale f + offset, lower, upper)</c> on <c>[x[0], x[n-1]]</c>, inserting the points where a segment
/// crosses a bound (the result is zero outside, like every set). The caller guarantees <c>scale &gt;= 0</c>.
inline void transform(pwl_view f, double scale, double offset, double lower, double upper, pwl_buffer& output)
{
    output.clear();
    double previous = 0.0;
    for (std::size_t k = 0; k < f.count; ++k)
    {
        const double u = (scale * f.y[k]) + offset;
        if (k > 0 && f.x[k - 1] < f.x[k])
        {
            append_bound_crossings(f.x[k - 1], previous, f.x[k], u, lower, upper, output);
        }

        output.append(f.x[k], min_of(max_of(u, lower), upper));
        previous = u;
    }
}

inline void append_intersection(double x0, double x1, double f0, double f1, double g0, double g1, pwl_buffer& output)
{
    const double d0 = f0 - g0;
    const double d1 = f1 - g1;
    if ((d0 < 0 && d1 > 0) || (d0 > 0 && d1 < 0))
    {
        // Always written, with x clamped into the segment (as for the crossings of transform). Both lines agree at the
        // intersection up to rounding; the envelope takes the larger value.
        const double t = d0 / (d0 - d1);
        output.append(clamp_between(x0 + (t * (x1 - x0)), x0, x1), max_of(f0 + (t * (f1 - f0)), g0 + (t * (g1 - g0))));
    }
}

/// Sweeps the union of both breakpoint sets. Between two consecutive union breakpoints both functions are linear, so
/// their envelope has at most one interior breakpoint (where they cross) and their sum has none.
inline void merge(pwl_view f, pwl_view g, bool envelope, pwl_buffer& output)
{
    output.clear();
    const std::size_t nf = f.count;
    const std::size_t ng = g.count;
    std::size_t cursor_f = 0;
    std::size_t cursor_g = 0;
    std::size_t next_f = 0;
    std::size_t next_g = 0;
    bool first = true;
    double previous_x = 0.0;
    double previous_f = 0.0;
    double previous_g = 0.0;
    while (next_f < nf || next_g < ng)
    {
        const double x = next_f >= nf ? g.x[next_g] : next_g >= ng ? f.x[next_f] : min_of(f.x[next_f], g.x[next_g]);
        double fl = 0.0;
        double fv = 0.0;
        double fr = 0.0;
        double gl = 0.0;
        double gv = 0.0;
        double gr = 0.0;
        limits_at(f, x, cursor_f, true, fl, fv, fr);
        limits_at(g, x, cursor_g, true, gl, gv, gr);
        while (next_f < nf && f.x[next_f] <= x)
        {
            ++next_f;
        }

        while (next_g < ng && g.x[next_g] <= x)
        {
            ++next_g;
        }

        const bool last = next_f >= nf && next_g >= ng;
        double l = 0.0;
        double v = 0.0;
        double r = 0.0;
        if (envelope)
        {
            if (!first)
            {
                append_intersection(previous_x, x, previous_f, fl, previous_g, gl, output);
            }

            l = max_of(fl, gl);
            v = max_of(fv, gv);
            r = max_of(fr, gr);
        }
        else
        {
            l = fl + gl;
            v = fv + gv;
            r = fr + gr;
        }

        if (!first)
        {
            output.append(x, l);
        }

        output.append(x, v);
        if (!last)
        {
            output.append(x, r);
        }

        previous_x = x;
        previous_f = fr;
        previous_g = gr;
        first = false;
    }
}

/// Writes the upper envelope <c>max(f, g)</c>, inserting the exact intersection points.
inline void envelope(pwl_view f, pwl_view g, pwl_buffer& output)
{
    merge(f, g, true, output);
}

/// Writes the sum <c>f + g</c>.
inline void add(pwl_view f, pwl_view g, pwl_buffer& output)
{
    merge(f, g, false, output);
}

/// Restricts a function to the domain <c>[minimum, maximum]</c>: breakpoints that continue constantly beyond both ends
/// (the form produced by membership functions), or with <paramref name="zero_outside"/> a set that is zero outside its
/// breakpoints.
inline void restrict_to(pwl_view f, double minimum, double maximum, pwl_buffer& output, bool zero_outside = false)
{
    output.clear();
    std::size_t cursor = 0;
    double l = 0.0;
    double v = 0.0;
    double r = 0.0;
    limits_at(f, minimum, cursor, zero_outside, l, v, r);
    output.append(minimum, v);
    output.append(minimum, r);
    for (std::size_t k = 0; k < f.count; ++k)
    {
        const double x = f.x[k];
        if (x <= minimum || x >= maximum || (k > 0 && f.x[k - 1] == x))
        {
            continue;
        }

        limits_at(f, x, cursor, zero_outside, l, v, r);
        output.append(x, l);
        output.append(x, v);
        output.append(x, r);
    }

    limits_at(f, maximum, cursor, zero_outside, l, v, r);
    output.append(maximum, l);
    output.append(maximum, v);
}

/// The area under the function: <c>sum (x1 - x0)(y_start + y_end) / 2</c>.
[[nodiscard]] inline double area(pwl_view f) noexcept
{
    double total = 0.0;
    for (std::size_t k = 1; k < f.count; ++k)
    {
        total += (f.x[k] - f.x[k - 1]) * (f.y[k - 1] + f.y[k]) * 0.5;
    }

    return total;
}

/// <c>-ilogb(peak)</c> when the largest y of the positive-width segments is in <c>(0, 2^-500)</c>, else 0 (no rescaling).
[[nodiscard]] inline int rescale_exponent(pwl_view f) noexcept
{
    double peak = 0.0;
    for (std::size_t k = 1; k < f.count; ++k)
    {
        if (f.x[k] > f.x[k - 1])
        {
            peak = f.y[k - 1] > peak ? f.y[k - 1] : peak;
            peak = f.y[k] > peak ? f.y[k] : peak;
        }
    }

    return peak > 0 && peak < tiny_peak ? -binary_exponent(peak) : 0;
}

/// <c>y 2^exponent</c>; the identity for the common exponent 0.
[[nodiscard]] inline double scaled(double y, int exponent) noexcept
{
    return exponent == 0 ? y : scale_binary(y, exponent);
}

/// The centroid loop with every y replaced by <c>y 2^exponent</c>: area and first moment about <paramref name="origin"/>.
[[nodiscard]] inline double centroid_about(pwl_view f, double origin, int exponent, double& total) noexcept
{
    total = 0.0;
    double moment = 0.0;
    for (std::size_t k = 1; k < f.count; ++k)
    {
        const double width = f.x[k] - f.x[k - 1];
        if (width > 0)
        {
            const double y_start = scaled(f.y[k - 1], exponent);
            const double y_end = scaled(f.y[k], exponent);
            const double u0 = f.x[k - 1] - origin;
            const double u1 = f.x[k] - origin;
            total += width * (y_start + y_end) * 0.5;
            moment += width * ((u0 * ((2 * y_start) + y_end)) + (u1 * (y_start + (2 * y_end)))) / 6.0;
        }
    }

    return moment;
}

/// The x-coordinate of the centre of area, or NaN when the area is zero. First moments are taken about the middle of
/// the support, which keeps full precision for ranges far from the origin. A set whose positive-width segments all lie
/// below <c>tiny_peak</c> is evaluated scaled by a power of two (exact), so denormal heights keep full precision.
[[nodiscard]] inline double centroid(pwl_view f) noexcept
{
    const std::size_t n = f.count;
    if (n < 2)
    {
        return nan();
    }

    const double origin = 0.5 * (f.x[0] + f.x[n - 1]);
    double total = 0.0;
    double moment = centroid_about(f, origin, 0, total);

    // total <= peak (x_last - x_first), so every set with a tiny peak fails this cheap test (and so may a narrow one).
    if (!(total >= tiny_peak * (f.x[n - 1] - f.x[0])))
    {
        const int exponent = rescale_exponent(f);
        if (exponent != 0)
        {
            moment = centroid_about(f, origin, exponent, total);
        }
    }

    return total > 0 ? origin + (moment / total) : nan();
}

/// The distance t in [0, width] from the start of a segment, whose height goes linearly from <paramref name="y_start"/> to
/// <paramref name="y_end"/>, at which the accumulated area equals <paramref name="target"/>. Solves
/// <c>y_start t + s t^2 / 2 = target</c> in the cancellation-free form <c>t = 2 target / (y_start + sqrt(y_start^2 + 2 s target))</c>.
[[nodiscard]] inline double area_inverse(double y_start, double y_end, double width, double target) noexcept
{
    if (!(target > 0))
    {
        return 0;
    }

    if (target >= width * (y_start + y_end) * 0.5)
    {
        return width;
    }

    const double slope = (y_end - y_start) / width;
    const double discriminant = max_of(0.0, (y_start * y_start) + (2 * slope * target));
    const double denominator = y_start + std::sqrt(discriminant);
    if (!(denominator > 0))
    {
        return width;
    }

    return min_of(width, 2 * target / denominator);
}

/// The x that splits the area into two equal halves, or NaN when the area is zero. The left-most and right-most
/// solutions are found by sweeping from each end and solving the quadratic inside the crossing segment; their midpoint
/// is returned, so a half area that ends on a zero-density interval yields that interval's midpoint. Like the
/// centroid, a set below <c>tiny_peak</c> is evaluated scaled by an exact power of two.
[[nodiscard]] inline double bisector(pwl_view f) noexcept
{
    const std::size_t n = f.count;
    double total = area(f);
    const int exponent = n >= 2 && !(total >= tiny_peak * (f.x[n - 1] - f.x[0])) ? rescale_exponent(f) : 0;
    if (exponent != 0)
    {
        total = 0.0;
        for (std::size_t k = 1; k < n; ++k)
        {
            total += (f.x[k] - f.x[k - 1]) * (scaled(f.y[k - 1], exponent) + scaled(f.y[k], exponent)) * 0.5;
        }
    }

    if (!(total > 0))
    {
        return nan();
    }

    // A running area within the tolerance of half at the end of a segment counts as exactly half there: both sweeps
    // then stop on that boundary. Solving inside the segment instead moves the point by about sqrt(tolerance) where
    // the height is zero, and only in the sweep that happens to see the larger area, so a near tie next to a
    // zero-density interval would give neither its midpoint nor the same number on every platform (one ulp of an
    // activation decides which sweep that is).
    const double half = 0.5 * total;
    const double threshold = half - (bisector_tolerance * total);
    const double ceiling = half + (bisector_tolerance * total);

    double left = nan();
    double cumulative = 0.0;
    for (std::size_t k = 1; k < n; ++k)
    {
        const double width = f.x[k] - f.x[k - 1];
        if (!(width > 0))
        {
            continue;
        }

        const double y_start = scaled(f.y[k - 1], exponent);
        const double y_end = scaled(f.y[k], exponent);
        const double segment = width * (y_start + y_end) * 0.5;
        if (cumulative + segment >= threshold)
        {
            left = cumulative + segment <= ceiling ? f.x[k] : f.x[k - 1] + area_inverse(y_start, y_end, width, half - cumulative);
            break;
        }

        cumulative += segment;
    }

    double right = nan();
    cumulative = 0.0;
    for (std::size_t k = n - 1; k > 0; --k)
    {
        const double width = f.x[k] - f.x[k - 1];
        if (!(width > 0))
        {
            continue;
        }

        const double y_start = scaled(f.y[k - 1], exponent);
        const double y_end = scaled(f.y[k], exponent);
        const double segment = width * (y_start + y_end) * 0.5;
        if (cumulative + segment >= threshold)
        {
            right = cumulative + segment <= ceiling ? f.x[k - 1] : f.x[k] - area_inverse(y_end, y_start, width, half - cumulative);
            break;
        }

        cumulative += segment;
    }

    return 0.5 * (left + right);
}

/// The essential maximum: the largest one-sided limit of the positive-width segments, or 0 when there is none.
/// Zero-width steps and isolated point values above the adjacent limits (measure-zero features) do not count.
[[nodiscard]] inline double essential_height(pwl_view f) noexcept
{
    double highest = 0.0;
    for (std::size_t k = 1; k < f.count; ++k)
    {
        if (f.x[k] > f.x[k - 1])
        {
            highest = max_of(highest, max_of(f.y[k - 1], f.y[k]));
        }
    }

    return highest;
}

[[nodiscard]] inline double maxima_threshold(double highest) noexcept
{
    return highest - (maxima_tolerance * highest);
}

/// The smallest x of the maxima, or NaN when the set has no area. The maxima are the endpoints of positive-width
/// segments whose one-sided limit there reaches the essential maximum (within the relative tolerance).
[[nodiscard]] inline double maxima_smallest(pwl_view f) noexcept
{
    const double highest = essential_height(f);
    if (!(highest > 0))
    {
        return nan();
    }

    const double threshold = maxima_threshold(highest);
    for (std::size_t k = 1; k < f.count; ++k)
    {
        if (f.x[k] > f.x[k - 1])
        {
            if (f.y[k - 1] >= threshold)
            {
                return f.x[k - 1];
            }

            if (f.y[k] >= threshold)
            {
                return f.x[k];
            }
        }
    }

    return nan();
}

/// The largest x of the maxima (see <c>maxima_smallest</c>), or NaN when the set has no area.
[[nodiscard]] inline double maxima_largest(pwl_view f) noexcept
{
    const double highest = essential_height(f);
    if (!(highest > 0))
    {
        return nan();
    }

    const double threshold = maxima_threshold(highest);
    for (std::size_t k = f.count; k-- > 1;)
    {
        if (f.x[k] > f.x[k - 1])
        {
            if (f.y[k] >= threshold)
            {
                return f.x[k];
            }

            if (f.y[k - 1] >= threshold)
            {
                return f.x[k - 1];
            }
        }
    }

    return nan();
}

/// The mean of the maxima: the length-weighted mean of the positive-width segments lying at the essential maximum when
/// there are any, otherwise the mean of the distinct maximum points (see <c>maxima_smallest</c>). NaN when the set has
/// no area.
[[nodiscard]] inline double maxima_mean(pwl_view f) noexcept
{
    const double highest = essential_height(f);
    if (!(highest > 0))
    {
        return nan();
    }

    const double threshold = maxima_threshold(highest);
    const std::size_t n = f.count;

    // Offsets from the first maximum keep full precision (a single maximum point is returned exactly).
    const double origin = maxima_smallest(f);
    double length = 0.0;
    double weighted = 0.0;
    for (std::size_t k = 1; k < n; ++k)
    {
        const double width = f.x[k] - f.x[k - 1];
        if (width > 0 && f.y[k - 1] >= threshold && f.y[k] >= threshold)
        {
            length += width;
            weighted += width * ((0.5 * (f.x[k - 1] + f.x[k])) - origin);
        }
    }

    if (length > 0)
    {
        return origin + (weighted / length);
    }

    double sum = 0.0;
    double last_x = nan();
    int count = 0;
    for (std::size_t k = 1; k < n; ++k)
    {
        if (!(f.x[k] > f.x[k - 1]))
        {
            continue;
        }

        if (f.y[k - 1] >= threshold && f.x[k - 1] != last_x)
        {
            sum += f.x[k - 1] - origin;
            last_x = f.x[k - 1];
            ++count;
        }

        if (f.y[k] >= threshold && f.x[k] != last_x)
        {
            sum += f.x[k] - origin;
            last_x = f.x[k];
            ++count;
        }
    }

    return origin + (sum / count);
}
} // namespace detail

/// An immutable piecewise-linear fuzzy set: line segments between breakpoints <c>(x, y)</c> with non-decreasing x and
/// finite, non-negative y. Two consecutive breakpoints with the same x form a jump (as in <c>Rectangle</c> or
/// <c>Triangle 0 0 5</c>); the value at a jump is the largest y there. The function is zero outside
/// <c>[x[0], x[size - 1]]</c>. Every operation is exact up to floating-point rounding: no sampling, no resolution.
class piecewise_linear
{
public:
    /// Creates a set from breakpoint coordinates; fails when they are empty, of different lengths, unsorted, negative
    /// or not finite.
    [[nodiscard]] static result<piecewise_linear> create(std::vector<double> x_values, std::vector<double> y_values)
    {
        if (x_values.size() != y_values.size())
        {
            return error_info{"The coordinate arrays must have the same length, but have " + std::to_string(x_values.size()) + " and "
                                  + std::to_string(y_values.size()) + " elements.",
                              0, 0};
        }

        if (x_values.empty())
        {
            return error_info{"A piecewise-linear set needs at least one breakpoint.", 0, 0};
        }

        for (std::size_t i = 0; i < x_values.size(); ++i)
        {
            if (!detail::is_finite(x_values[i]) || !detail::is_finite(y_values[i]) || y_values[i] < 0)
            {
                return error_info{"Breakpoint " + std::to_string(i) + " (" + detail::format_number(x_values[i]) + ", "
                                      + detail::format_number(y_values[i]) + ") is invalid: coordinates must be finite and y non-negative.",
                                  0, 0};
            }

            if (i > 0 && x_values[i] < x_values[i - 1])
            {
                return error_info{"The x-coordinates must be non-decreasing, but x[" + std::to_string(i) + "] = " + detail::format_number(x_values[i])
                                      + " < x[" + std::to_string(i - 1) + "] = " + detail::format_number(x_values[i - 1]) + ".",
                                  0, 0};
            }
        }

        return piecewise_linear(std::move(x_values), std::move(y_values));
    }

    /// The number of breakpoints.
    [[nodiscard]] std::size_t size() const noexcept
    {
        return xs_.size();
    }

    /// The x-coordinates of the breakpoints.
    [[nodiscard]] const std::vector<double>& xs() const noexcept
    {
        return xs_;
    }

    /// The y-coordinates of the breakpoints.
    [[nodiscard]] const std::vector<double>& ys() const noexcept
    {
        return ys_;
    }

    /// The membership degree at <paramref name="at"/> (0 outside the breakpoints; NaN for NaN).
    [[nodiscard]] double evaluate(double at) const noexcept
    {
        return detail::value_at(view(), at);
    }

    /// Clipping (Minimum implication): <c>min(alpha, f)</c>; <paramref name="alpha"/> must be finite and non-negative.
    [[nodiscard]] piecewise_linear clip_at(double alpha) const
    {
        return transformed(1.0, 0.0, -detail::infinity(), alpha);
    }

    /// Scaling (AlgebraicProduct implication): <c>alpha f</c>; <paramref name="alpha"/> must be finite and non-negative.
    [[nodiscard]] piecewise_linear scale(double alpha) const
    {
        return transformed(alpha, 0.0, -detail::infinity(), detail::infinity());
    }

    /// Lukasiewicz (BoundedDifference) implication: <c>max(0, f + alpha - 1)</c>; <paramref name="alpha"/> must be in [0, 1].
    [[nodiscard]] piecewise_linear bounded_difference(double alpha) const
    {
        return transformed(1.0, alpha - 1.0, 0.0, detail::infinity());
    }

    /// The upper envelope <c>max(f, g)</c> (Maximum aggregation), with exact intersection points.
    [[nodiscard]] static piecewise_linear maximum(const piecewise_linear& f, const piecewise_linear& g)
    {
        detail::pwl_buffer buffer(2 * (f.size() + g.size()));
        detail::envelope(f.view(), g.view(), buffer);
        return from_buffer(buffer);
    }

    /// The sum <c>f + g</c> (UnboundedSum aggregation).
    [[nodiscard]] static piecewise_linear add(const piecewise_linear& f, const piecewise_linear& g)
    {
        detail::pwl_buffer buffer(2 * (f.size() + g.size()));
        detail::add(f.view(), g.view(), buffer);
        return from_buffer(buffer);
    }

    /// The bounded sum <c>min(1, f + g)</c> (BoundedSum aggregation).
    [[nodiscard]] static piecewise_linear bounded_sum(const piecewise_linear& f, const piecewise_linear& g)
    {
        return add(f, g).clip_at(1.0);
    }

    /// The area under the set.
    [[nodiscard]] double area() const noexcept
    {
        return detail::area(view());
    }

    /// The x-coordinate of the centre of area (scale-invariant, so sets with denormal heights keep full precision), or
    /// NaN when the area is zero.
    [[nodiscard]] double centroid() const noexcept
    {
        return detail::centroid(view());
    }

    /// The x that divides the area into two equal halves (the midpoint of a zero-density gap at the half area), or NaN
    /// when the area is zero.
    [[nodiscard]] double bisector() const noexcept
    {
        return detail::bisector(view());
    }

    /// The mean of maxima over the essential supremum: length-weighted over plateaus at the maximum, otherwise the mean
    /// of the isolated maximum points (relative tolerance 1e-12). Only segments of positive width count: a zero-width
    /// spike or a point value at a jump above both one-sided limits is ignored, while the apex of a triangle or the top
    /// of a ramp (an end of a positive-width segment) is a maximum. NaN when the set has no area. The maxima are
    /// discontinuous in the set: lowering one of two equal plateaus by more than 1e-12 relative moves the result to the
    /// other.
    [[nodiscard]] double maxima_mean() const noexcept
    {
        return detail::maxima_mean(view());
    }

    /// The smallest x of maximum membership over the essential supremum (see <c>maxima_mean</c>), or NaN when the set
    /// has no area.
    [[nodiscard]] double maxima_smallest() const noexcept
    {
        return detail::maxima_smallest(view());
    }

    /// The largest x of maximum membership over the essential supremum (see <c>maxima_mean</c>), or NaN when the set
    /// has no area.
    [[nodiscard]] double maxima_largest() const noexcept
    {
        return detail::maxima_largest(view());
    }

    /// The breakpoints as a view (valid while this set is alive).
    [[nodiscard]] detail::pwl_view view() const noexcept
    {
        return {xs_.data(), ys_.data(), xs_.size()};
    }

    /// Copies a normalised buffer (internal use: the buffer is trusted to be valid).
    [[nodiscard]] static piecewise_linear from_buffer(const detail::pwl_buffer& buffer)
    {
        return piecewise_linear(buffer.xs(), buffer.ys());
    }

private:
    piecewise_linear(std::vector<double> x_values, std::vector<double> y_values) : xs_(std::move(x_values)), ys_(std::move(y_values))
    {
    }

    [[nodiscard]] piecewise_linear transformed(double factor, double offset, double lower, double upper) const
    {
        detail::pwl_buffer buffer(2 * size());
        detail::transform(view(), factor, offset, lower, upper, buffer);
        return from_buffer(buffer);
    }

    std::vector<double> xs_;
    std::vector<double> ys_;
};
} // namespace lotfi

#endif // LOTFI_PIECEWISE_LINEAR_HPP
