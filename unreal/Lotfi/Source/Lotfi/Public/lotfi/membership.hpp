// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi
//
// membership.hpp - the FuzzyLite term types (parameter order, formulas and comparisons of pyfuzzylite 8 / FuzzyLite 6,
// with exact comparisons) as one immutable value type, plus their exact or sampled piecewise-linear forms and the
// inverses used by Tsukamoto systems. A faithful port of the C# Lotfi.Membership classes.
#ifndef LOTFI_MEMBERSHIP_HPP
#define LOTFI_MEMBERSHIP_HPP

#include <algorithm>
#include <cmath>
#include <cstddef>
#include <optional>
#include <string>
#include <string_view>
#include <utility>
#include <vector>

#include "core.hpp"
#include "piecewise_linear.hpp"

namespace lotfi
{
/// The term types of the FuzzyLite language.
enum class term_type : unsigned char
{
    /// <c>Triangle a b c [h]</c>.
    triangle,
    /// <c>Trapezoid a b c d [h]</c>.
    trapezoid,
    /// <c>Gaussian center sigma [h]</c>.
    gaussian,
    /// <c>GaussianProduct center1 sigma1 center2 sigma2 [h]</c> (MATLAB gauss2mf).
    gaussian_product,
    /// <c>Bell center width slope [h]</c>.
    bell,
    /// <c>Sigmoid inflection slope [h]</c>.
    sigmoid,
    /// <c>SigmoidDifference left rising falling right [h]</c>.
    sigmoid_difference,
    /// <c>SigmoidProduct left rising falling right [h]</c>.
    sigmoid_product,
    /// <c>ZShape start end [h]</c>.
    z_shape,
    /// <c>SShape start end [h]</c>.
    s_shape,
    /// <c>PiShape bottomLeft topLeft topRight bottomRight [h]</c>.
    pi_shape,
    /// <c>Ramp start end [h]</c>.
    ramp,
    /// <c>Rectangle start end [h]</c>.
    rectangle,
    /// <c>Cosine center width [h]</c>.
    cosine,
    /// <c>Concave inflection end [h]</c>.
    concave,
    /// <c>Spike center width [h]</c>.
    spike,
    /// <c>Binary start direction [h]</c>.
    binary,
    /// <c>Discrete x1 y1 x2 y2 ... [h]</c>.
    discrete,
    /// <c>Constant value</c> (Sugeno consequents only).
    constant,
    /// <c>Linear c1 ... cn [k]</c> (Sugeno consequents only).
    linear,
};

/// The FuzzyLite class name of a term type (e.g. <c>GaussianProduct</c>).
[[nodiscard]] constexpr std::string_view name_of(term_type type) noexcept
{
    switch (type)
    {
    case term_type::triangle:
        return "Triangle";
    case term_type::trapezoid:
        return "Trapezoid";
    case term_type::gaussian:
        return "Gaussian";
    case term_type::gaussian_product:
        return "GaussianProduct";
    case term_type::bell:
        return "Bell";
    case term_type::sigmoid:
        return "Sigmoid";
    case term_type::sigmoid_difference:
        return "SigmoidDifference";
    case term_type::sigmoid_product:
        return "SigmoidProduct";
    case term_type::z_shape:
        return "ZShape";
    case term_type::s_shape:
        return "SShape";
    case term_type::pi_shape:
        return "PiShape";
    case term_type::ramp:
        return "Ramp";
    case term_type::rectangle:
        return "Rectangle";
    case term_type::cosine:
        return "Cosine";
    case term_type::concave:
        return "Concave";
    case term_type::spike:
        return "Spike";
    case term_type::binary:
        return "Binary";
    case term_type::discrete:
        return "Discrete";
    case term_type::constant:
        return "Constant";
    case term_type::linear:
        return "Linear";
    }

    return {};
}

/// Finds a term type by its FuzzyLite class name (case-sensitive).
[[nodiscard]] constexpr std::optional<term_type> term_type_from_name(std::string_view text) noexcept
{
    for (int i = 0; i <= static_cast<int>(term_type::linear); ++i)
    {
        const auto candidate = static_cast<term_type>(i);
        if (name_of(candidate) == text)
        {
            return candidate;
        }
    }

    return std::nullopt;
}

namespace detail
{
/// The constant pi with the value of .NET <c>Math.PI</c>.
constexpr double pi = 3.14159265358979323846;

/// <c>exp(-(x - center)^2 / (2 sigma^2))</c>.
[[nodiscard]] inline double gauss(double x, double center, double sigma) noexcept
{
    return std::exp(-((x - center) * (x - center)) / (2.0 * sigma * sigma));
}

/// <c>1 / (1 + exp(-slope (x - inflection)))</c>.
[[nodiscard]] inline double logistic(double x, double inflection, double slope) noexcept
{
    return 1.0 / (1.0 + std::exp(-slope * (x - inflection)));
}

/// Unit S-shaped spline rising from 0 at <paramref name="start"/> to 1 at <paramref name="end"/>.
[[nodiscard]] inline double s_curve(double x, double start, double end) noexcept
{
    if (x <= start)
    {
        return 0.0;
    }

    if (x <= 0.5 * (start + end))
    {
        const double t = (x - start) / (end - start);
        return 2.0 * t * t;
    }

    if (x < end)
    {
        const double t = (x - end) / (end - start);
        return 1.0 - (2.0 * t * t);
    }

    return 1.0;
}

/// Unit Z-shaped spline falling from 1 at <paramref name="start"/> to 0 at <paramref name="end"/>.
[[nodiscard]] inline double z_curve(double x, double start, double end) noexcept
{
    if (x <= start)
    {
        return 1.0;
    }

    if (x < 0.5 * (start + end))
    {
        const double t = (x - start) / (end - start);
        return 1.0 - (2.0 * t * t);
    }

    if (x < end)
    {
        const double t = (x - end) / (end - start);
        return 2.0 * t * t;
    }

    return 0.0;
}

/// Limits a Tsukamoto inverse to the output range (NaN passes through).
[[nodiscard]] inline double clamp_to(double x, double minimum, double maximum) noexcept
{
    return min_of(max_of(x, minimum), maximum);
}

/// Collects the first validation problem of a term definition.
class term_checker
{
public:
    explicit term_checker(std::string_view shape) : shape_(shape)
    {
    }

    /// <c>'name' must be a finite number</c>.
    void finite(double value, std::string_view name)
    {
        if (problem_.empty() && !is_finite(value))
        {
            problem_ = "'" + std::string(name) + "' must be a finite number, but was " + format_number(value) + ".";
        }
    }

    /// <c>Shape requires a finite, positive name</c>.
    void positive(double value, std::string_view name)
    {
        if (problem_.empty() && (!is_finite(value) || value <= 0))
        {
            problem_ = std::string(shape_) + " requires a finite, positive " + std::string(name) + ", but got " + format_number(value) + ".";
        }
    }

    /// <c>Shape requires a finite, non-zero name</c>.
    void non_zero(double value, std::string_view name)
    {
        if (problem_.empty() && (!is_finite(value) || value == 0))
        {
            problem_ = std::string(shape_) + " requires a finite, non-zero " + std::string(name) + ", but got " + format_number(value) + ".";
        }
    }

    /// <c>Shape requires start &lt;= end</c>.
    void ordered(double start, double end, std::string_view start_name, std::string_view end_name)
    {
        if (problem_.empty() && !(start <= end))
        {
            problem_ = std::string(shape_) + " requires " + std::string(start_name) + " <= " + std::string(end_name) + ", but got "
                + std::string(start_name) + " = " + format_number(start) + ", " + std::string(end_name) + " = " + format_number(end) + ".";
        }
    }

    /// The height must be finite and non-negative.
    void height(double value)
    {
        if (problem_.empty() && (!is_finite(value) || value < 0))
        {
            problem_ = "The height must be a finite, non-negative number, but was " + format_number(value) + ".";
        }
    }

    /// Records a custom problem (if none was recorded yet).
    void fail(std::string message)
    {
        if (problem_.empty())
        {
            problem_ = std::move(message);
        }
    }

    /// Whether a problem was recorded.
    [[nodiscard]] bool failed() const noexcept
    {
        return !problem_.empty();
    }

    /// The recorded problem.
    [[nodiscard]] error_info error() const
    {
        return {problem_, 0, 0};
    }

private:
    std::string_view shape_;
    std::string problem_;
};
} // namespace detail

/// A membership function: one of the FuzzyLite term types with validated parameters. Immutable and thread-safe.
/// Create it with the static factories, which validate exactly like the C# constructors.
class membership_function
{
public:
    /// <c>Triangle</c> with vertices <c>a &lt;= b &lt;= c</c>; <c>a</c> may be -inf and <c>c</c> +inf (open shoulders).
    [[nodiscard]] static result<membership_function> triangle(double a, double b, double c, double h = 1.0)
    {
        detail::term_checker check_terms("Triangle");
        if (detail::is_nan(a) || detail::is_nan(c) || !detail::is_finite(b) || !(a <= b && b <= c))
        {
            check_terms.fail("Triangle requires a <= b <= c with a finite top vertex b, but got a = " + detail::format_number(a)
                             + ", b = " + detail::format_number(b) + ", c = " + detail::format_number(c) + ".");
        }

        check_terms.height(h);
        return make(check_terms, term_type::triangle, a, b, c, 0.0, h);
    }

    /// <c>Trapezoid</c> with vertices <c>a &lt;= b &lt;= c &lt;= d</c>; open shoulders use <c>a = b = -inf</c> or
    /// <c>c = d = +inf</c> (or just an infinite outer vertex).
    [[nodiscard]] static result<membership_function> trapezoid(double a, double b, double c, double d, double h = 1.0)
    {
        detail::term_checker check_terms("Trapezoid");
        const bool ordered = a <= b && b <= c && c <= d;
        if (!ordered || b == detail::infinity() || c == -detail::infinity() || (std::isinf(b) && std::isinf(c)))
        {
            check_terms.fail("Trapezoid requires a <= b <= c <= d with b or c finite (and b < +inf, c > -inf), but got a = "
                             + detail::format_number(a) + ", b = " + detail::format_number(b) + ", c = " + detail::format_number(c)
                             + ", d = " + detail::format_number(d) + ".");
        }

        check_terms.height(h);
        return make(check_terms, term_type::trapezoid, a, b, c, d, h);
    }

    /// <c>Gaussian</c>: <c>h exp(-(x - center)^2 / (2 sigma^2))</c>.
    [[nodiscard]] static result<membership_function> gaussian(double center, double sigma, double h = 1.0)
    {
        detail::term_checker check_terms("Gaussian");
        check_terms.finite(center, "center");
        check_terms.positive(sigma, "sigma");
        check_terms.height(h);
        return make(check_terms, term_type::gaussian, center, sigma, 0.0, 0.0, h);
    }

    /// <c>GaussianProduct</c> (MATLAB gauss2mf): the left Gaussian below <c>center1</c>, the right one above
    /// <c>center2</c>, their product scaled by the height.
    [[nodiscard]] static result<membership_function> gaussian_product(double center1, double sigma1, double center2, double sigma2, double h = 1.0)
    {
        detail::term_checker check_terms("GaussianProduct");
        check_terms.finite(center1, "center1");
        check_terms.positive(sigma1, "sigma1");
        check_terms.finite(center2, "center2");
        check_terms.positive(sigma2, "sigma2");
        check_terms.height(h);
        return make(check_terms, term_type::gaussian_product, center1, sigma1, center2, sigma2, h);
    }

    /// <c>Bell</c>: <c>h / (1 + |(x - center) / width|^(2 slope))</c>.
    [[nodiscard]] static result<membership_function> bell(double center, double width, double slope, double h = 1.0)
    {
        detail::term_checker check_terms("Bell");
        check_terms.finite(center, "center");
        check_terms.non_zero(width, "width");
        check_terms.finite(slope, "slope");
        check_terms.height(h);
        return make(check_terms, term_type::bell, center, width, slope, 0.0, h);
    }

    /// <c>Sigmoid</c>: <c>h / (1 + exp(-slope (x - inflection)))</c>.
    [[nodiscard]] static result<membership_function> sigmoid(double inflection, double slope, double h = 1.0)
    {
        detail::term_checker check_terms("Sigmoid");
        check_terms.finite(inflection, "inflection");
        check_terms.finite(slope, "slope");
        check_terms.height(h);
        return make(check_terms, term_type::sigmoid, inflection, slope, 0.0, 0.0, h);
    }

    /// <c>SigmoidDifference</c>: <c>h |sig(x; left, rising) - sig(x; right, falling)|</c>.
    [[nodiscard]] static result<membership_function> sigmoid_difference(double left, double rising, double falling, double right, double h = 1.0)
    {
        detail::term_checker check_terms("SigmoidDifference");
        check_terms.finite(left, "left");
        check_terms.finite(rising, "rising");
        check_terms.finite(falling, "falling");
        check_terms.finite(right, "right");
        check_terms.height(h);
        return make(check_terms, term_type::sigmoid_difference, left, rising, falling, right, h);
    }

    /// <c>SigmoidProduct</c>: <c>h sig(x; left, rising) sig(x; right, falling)</c>.
    [[nodiscard]] static result<membership_function> sigmoid_product(double left, double rising, double falling, double right, double h = 1.0)
    {
        detail::term_checker check_terms("SigmoidProduct");
        check_terms.finite(left, "left");
        check_terms.finite(rising, "rising");
        check_terms.finite(falling, "falling");
        check_terms.finite(right, "right");
        check_terms.height(h);
        return make(check_terms, term_type::sigmoid_product, left, rising, falling, right, h);
    }

    /// <c>ZShape</c>: the height up to <c>start</c>, a quadratic descent to 0 at <c>end</c> (<c>start &lt;= end</c>).
    [[nodiscard]] static result<membership_function> z_shape(double start, double end, double h = 1.0)
    {
        detail::term_checker check_terms("ZShape");
        check_terms.finite(start, "start");
        check_terms.finite(end, "end");
        check_terms.ordered(start, end, "start", "end");
        check_terms.height(h);
        return make(check_terms, term_type::z_shape, start, end, 0.0, 0.0, h);
    }

    /// <c>SShape</c>: 0 up to <c>start</c>, a quadratic ascent to the height at <c>end</c> (<c>start &lt;= end</c>).
    [[nodiscard]] static result<membership_function> s_shape(double start, double end, double h = 1.0)
    {
        detail::term_checker check_terms("SShape");
        check_terms.finite(start, "start");
        check_terms.finite(end, "end");
        check_terms.ordered(start, end, "start", "end");
        check_terms.height(h);
        return make(check_terms, term_type::s_shape, start, end, 0.0, 0.0, h);
    }

    /// <c>PiShape</c>: an S-shape from <c>bottom_left</c> to <c>top_left</c> times a Z-shape from <c>top_right</c> to
    /// <c>bottom_right</c>, scaled by the height.
    [[nodiscard]] static result<membership_function> pi_shape(double bottom_left, double top_left, double top_right, double bottom_right, double h = 1.0)
    {
        detail::term_checker check_terms("PiShape");
        check_terms.finite(bottom_left, "bottomLeft");
        check_terms.finite(top_left, "topLeft");
        check_terms.finite(top_right, "topRight");
        check_terms.finite(bottom_right, "bottomRight");
        check_terms.ordered(bottom_left, top_left, "bottomLeft", "topLeft");
        check_terms.ordered(top_right, bottom_right, "topRight", "bottomRight");
        check_terms.height(h);
        return make(check_terms, term_type::pi_shape, bottom_left, top_left, top_right, bottom_right, h);
    }

    /// <c>Ramp</c>: 0 at <c>start</c>, linear to the height at <c>end</c>, constant beyond (decreasing when
    /// <c>end &lt; start</c>; <c>start != end</c>).
    [[nodiscard]] static result<membership_function> ramp(double start, double end, double h = 1.0)
    {
        detail::term_checker check_terms("Ramp");
        check_terms.finite(start, "start");
        check_terms.finite(end, "end");
        if (start == end)
        {
            check_terms.fail("Ramp requires start != end (the order sets the direction), but both are " + detail::format_number(start) + ".");
        }

        check_terms.height(h);
        return make(check_terms, term_type::ramp, start, end, 0.0, 0.0, h);
    }

    /// <c>Rectangle</c>: the height on the closed interval between the two ends (either order), 0 elsewhere.
    [[nodiscard]] static result<membership_function> rectangle(double start, double end, double h = 1.0)
    {
        detail::term_checker check_terms("Rectangle");
        check_terms.finite(start, "start");
        check_terms.finite(end, "end");
        check_terms.height(h);
        return make(check_terms, term_type::rectangle, start, end, 0.0, 0.0, h);
    }

    /// <c>Cosine</c>: <c>h/2 (1 + cos(2 pi (x - center) / width))</c> on <c>[center - width/2, center + width/2]</c>.
    [[nodiscard]] static result<membership_function> cosine(double center, double width, double h = 1.0)
    {
        detail::term_checker check_terms("Cosine");
        check_terms.finite(center, "center");
        check_terms.positive(width, "width");
        check_terms.height(h);
        return make(check_terms, term_type::cosine, center, width, 0.0, 0.0, h);
    }

    /// <c>Concave</c>: rises as <c>h (e - i) / (2e - i - x)</c> below <c>end</c> when <c>inflection &lt;= end</c>
    /// (mirrored otherwise); half the height at the inflection.
    [[nodiscard]] static result<membership_function> concave(double inflection, double end, double h = 1.0)
    {
        detail::term_checker check_terms("Concave");
        check_terms.finite(inflection, "inflection");
        check_terms.finite(end, "end");
        check_terms.height(h);
        return make(check_terms, term_type::concave, inflection, end, 0.0, 0.0, h);
    }

    /// <c>Spike</c>: <c>h exp(-|10 (x - center) / width|)</c>.
    [[nodiscard]] static result<membership_function> spike(double center, double width, double h = 1.0)
    {
        detail::term_checker check_terms("Spike");
        check_terms.finite(center, "center");
        check_terms.non_zero(width, "width");
        check_terms.height(h);
        return make(check_terms, term_type::spike, center, width, 0.0, 0.0, h);
    }

    /// <c>Binary</c>: the height for <c>x &gt;= start</c> when <c>direction &gt; start</c> (typically +inf), or for
    /// <c>x &lt;= start</c> when <c>direction &lt; start</c>; 0 elsewhere.
    [[nodiscard]] static result<membership_function> binary(double start, double direction, double h = 1.0)
    {
        detail::term_checker check_terms("Binary");
        check_terms.finite(start, "start");
        if (detail::is_nan(direction) || direction == start)
        {
            check_terms.fail("Binary requires a direction different from start (" + detail::format_number(start)
                             + "), e.g. +inf or -inf, but got " + detail::format_number(direction) + ".");
        }

        check_terms.height(h);
        return make(check_terms, term_type::binary, start, direction, 0.0, 0.0, h);
    }

    /// <c>Discrete</c>: points joined by straight lines, constant beyond the first and last point, scaled by the height.
    /// Needs at least one point, finite coordinates, y &gt;= 0 and non-decreasing x (a repeated x is a jump).
    [[nodiscard]] static result<membership_function> discrete(std::vector<double> x_values, std::vector<double> y_values, double h = 1.0)
    {
        detail::term_checker check_terms("Discrete");
        if (x_values.empty() || x_values.size() != y_values.size())
        {
            check_terms.fail("Discrete requires at least one point.");
        }

        for (std::size_t i = 0; !check_terms.failed() && i < x_values.size(); ++i)
        {
            const double x = x_values[i];
            const double y = y_values[i];
            if (!detail::is_finite(x) || !detail::is_finite(y) || y < 0)
            {
                check_terms.fail("Discrete point " + std::to_string(i) + " (" + detail::format_number(x) + ", " + detail::format_number(y)
                                 + ") is invalid: coordinates must be finite and y non-negative.");
            }
            else if (i > 0 && x < x_values[i - 1])
            {
                check_terms.fail("Discrete points must be sorted by x, but point " + std::to_string(i) + " (x = " + detail::format_number(x)
                                 + ") comes after x = " + detail::format_number(x_values[i - 1]) + ".");
            }
        }

        check_terms.height(h);
        if (check_terms.failed())
        {
            return check_terms.error();
        }

        membership_function function(term_type::discrete, 0.0, 0.0, 0.0, 0.0, h);
        function.xs_ = std::move(x_values);
        function.ys_ = std::move(y_values);
        return function;
    }

    /// <c>Constant</c>: a Sugeno consequent with a fixed output value.
    [[nodiscard]] static result<membership_function> constant(double value)
    {
        detail::term_checker check_terms("Constant");
        check_terms.finite(value, "value");
        return make(check_terms, term_type::constant, value, 0.0, 0.0, 0.0, 1.0);
    }

    /// <c>Linear</c>: a Sugeno consequent <c>sum c_i input_i + intercept</c> over the inputs in declared order.
    [[nodiscard]] static result<membership_function> linear(std::vector<double> coefficient_values, double intercept)
    {
        detail::term_checker check_terms("Linear");
        for (const double c : coefficient_values)
        {
            if (!detail::is_finite(c))
            {
                check_terms.fail("Linear coefficients must be finite, but got " + detail::format_number(c) + ".");
            }
        }

        check_terms.finite(intercept, "constant");
        if (check_terms.failed())
        {
            return check_terms.error();
        }

        membership_function function(term_type::linear, intercept, 0.0, 0.0, 0.0, 1.0);
        function.xs_ = std::move(coefficient_values);
        return function;
    }

    /// Creates a term from its FuzzyLite parameter list (the numbers after the type name in a <c>.fll</c> term line):
    /// the required parameters followed by an optional height; <c>Discrete</c> takes <c>x y</c> pairs (an odd count ends
    /// with the height); <c>Linear</c> takes one coefficient per input and an optional constant.
    [[nodiscard]] static result<membership_function> from_parameters(term_type kind, const std::vector<double>& values, std::size_t input_count)
    {
        const std::size_t n = values.size();
        if (kind == term_type::discrete)
        {
            if (n < 2)
            {
                return error_info{"Discrete expects pairs of x y values (and an optional height), but got " + std::to_string(n) + " value(s).", 0, 0};
            }

            const std::size_t pairs = n / 2;
            std::vector<double> x_values(pairs);
            std::vector<double> y_values(pairs);
            for (std::size_t i = 0; i < pairs; ++i)
            {
                x_values[i] = values[2 * i];
                y_values[i] = values[(2 * i) + 1];
            }

            return discrete(std::move(x_values), std::move(y_values), n % 2 == 1 ? values[n - 1] : 1.0);
        }

        if (kind == term_type::constant)
        {
            if (n != 1)
            {
                return error_info{"Constant expects 1 value, but got " + std::to_string(n) + ".", 0, 0};
            }

            return constant(values[0]);
        }

        if (kind == term_type::linear)
        {
            if (n != input_count && n != input_count + 1)
            {
                return error_info{"Linear expects " + std::to_string(input_count) + " coefficient(s) (one per input variable) and an optional constant, but got "
                                      + std::to_string(n) + " value(s).",
                                  0, 0};
            }

            std::vector<double> coefficient_values(values.begin(), values.begin() + static_cast<std::ptrdiff_t>(input_count));
            return linear(std::move(coefficient_values), n > input_count ? values[n - 1] : 0.0);
        }

        const std::size_t required = required_parameters(kind);
        if (n != required && n != required + 1)
        {
            return error_info{std::string(name_of(kind)) + " expects " + std::to_string(required) + " parameters (or " + std::to_string(required + 1)
                                  + " with a height), but got " + std::to_string(n) + ".",
                              0, 0};
        }

        const auto at = [&values](std::size_t i) { return i < values.size() ? values[i] : 0.0; };
        const double h = n > required ? values[n - 1] : 1.0;
        switch (kind)
        {
        case term_type::triangle:
            return triangle(at(0), at(1), at(2), h);
        case term_type::trapezoid:
            return trapezoid(at(0), at(1), at(2), at(3), h);
        case term_type::gaussian:
            return gaussian(at(0), at(1), h);
        case term_type::gaussian_product:
            return gaussian_product(at(0), at(1), at(2), at(3), h);
        case term_type::bell:
            return bell(at(0), at(1), at(2), h);
        case term_type::sigmoid:
            return sigmoid(at(0), at(1), h);
        case term_type::sigmoid_difference:
            return sigmoid_difference(at(0), at(1), at(2), at(3), h);
        case term_type::sigmoid_product:
            return sigmoid_product(at(0), at(1), at(2), at(3), h);
        case term_type::z_shape:
            return z_shape(at(0), at(1), h);
        case term_type::s_shape:
            return s_shape(at(0), at(1), h);
        case term_type::pi_shape:
            return pi_shape(at(0), at(1), at(2), at(3), h);
        case term_type::ramp:
            return ramp(at(0), at(1), h);
        case term_type::rectangle:
            return rectangle(at(0), at(1), h);
        case term_type::cosine:
            return cosine(at(0), at(1), h);
        case term_type::concave:
            return concave(at(0), at(1), h);
        case term_type::spike:
            return spike(at(0), at(1), h);
        case term_type::binary:
            return binary(at(0), at(1), h);
        case term_type::discrete:
        case term_type::constant:
        case term_type::linear:
            break;
        }

        return error_info{"Unsupported term type.", 0, 0};
    }

    /// The term type.
    [[nodiscard]] term_type type() const noexcept
    {
        return type_;
    }

    /// The FuzzyLite class name (e.g. <c>Triangle</c>).
    [[nodiscard]] std::string_view type_name() const noexcept
    {
        return name_of(type_);
    }

    /// The height (1 for <c>Constant</c> and <c>Linear</c>).
    [[nodiscard]] double height() const noexcept
    {
        return height_;
    }

    /// Whether <c>to_piecewise_linear</c> is exact: Triangle, Trapezoid, Rectangle, Ramp, Binary and Discrete.
    [[nodiscard]] bool is_piecewise_linear() const noexcept
    {
        switch (type_)
        {
        case term_type::triangle:
        case term_type::trapezoid:
        case term_type::rectangle:
        case term_type::ramp:
        case term_type::binary:
        case term_type::discrete:
            return true;
        default:
            return false;
        }
    }

    /// Whether the function is strictly monotonic with a positive height and therefore supports <c>inverse</c>
    /// (Tsukamoto): Ramp, Sigmoid (slope != 0), SShape/ZShape (start &lt; end), Concave (inflection != end).
    [[nodiscard]] bool is_monotonic() const noexcept
    {
        switch (type_)
        {
        case term_type::ramp:
            return height_ > 0;
        case term_type::sigmoid:
            return b_ != 0 && height_ > 0;
        case term_type::s_shape:
        case term_type::z_shape:
            return a_ < b_ && height_ > 0;
        case term_type::concave:
            return a_ != b_ && height_ > 0;
        default:
            return false;
        }
    }

    /// Whether this is a Sugeno consequent (<c>Constant</c> or <c>Linear</c>).
    [[nodiscard]] bool is_sugeno_consequent() const noexcept
    {
        return type_ == term_type::constant || type_ == term_type::linear;
    }

    /// The membership degree at <paramref name="x"/>; NaN for NaN. <c>Constant</c> returns its value and <c>Linear</c>
    /// returns NaN (use <c>evaluate_linear</c>).
    [[nodiscard]] double evaluate(double x) const noexcept
    {
        if (detail::is_nan(x))
        {
            return detail::nan();
        }

        switch (type_)
        {
        case term_type::triangle:
            if (x < a_ || x > c_)
            {
                return 0.0;
            }

            if (x == b_ || (a_ == -detail::infinity() && x < b_) || (c_ == detail::infinity() && x > b_))
            {
                return height_;
            }

            return x < b_ ? height_ * ((x - a_) / (b_ - a_)) : height_ * ((c_ - x) / (c_ - b_));
        case term_type::trapezoid:
            if (x < a_ || x > d_)
            {
                return 0.0;
            }

            if ((b_ <= x && x <= c_) || (a_ == -detail::infinity() && x < b_) || (d_ == detail::infinity() && x > c_))
            {
                return height_;
            }

            return x < b_ ? height_ * ((x - a_) / (b_ - a_)) : height_ * ((d_ - x) / (d_ - c_));
        case term_type::gaussian:
            return height_ * detail::gauss(x, a_, b_);
        case term_type::gaussian_product:
        {
            const double left = x < a_ ? detail::gauss(x, a_, b_) : 1.0;
            const double right = x > c_ ? detail::gauss(x, c_, d_) : 1.0;
            return height_ * left * right;
        }
        case term_type::bell:
            return height_ * (1.0 / (1.0 + std::pow(std::fabs((x - a_) / b_), 2.0 * c_)));
        case term_type::sigmoid:
            return height_ / (1.0 + std::exp(-b_ * (x - a_)));
        case term_type::sigmoid_difference:
            return height_ * std::fabs(detail::logistic(x, a_, b_) - detail::logistic(x, d_, c_));
        case term_type::sigmoid_product:
            return height_ * (detail::logistic(x, a_, b_) * detail::logistic(x, d_, c_));
        case term_type::z_shape:
            return height_ * detail::z_curve(x, a_, b_);
        case term_type::s_shape:
            return height_ * detail::s_curve(x, a_, b_);
        case term_type::pi_shape:
            return height_ * detail::s_curve(x, a_, b_) * detail::z_curve(x, c_, d_);
        case term_type::ramp:
            if (a_ < b_)
            {
                if (x > a_ && x < b_)
                {
                    return height_ * ((x - a_) / (b_ - a_));
                }

                return x >= b_ ? height_ : 0.0;
            }

            if (x > b_ && x < a_)
            {
                return height_ * ((a_ - x) / (a_ - b_));
            }

            return x <= b_ ? height_ : 0.0;
        case term_type::rectangle:
            return detail::min_of(a_, b_) <= x && x <= detail::max_of(a_, b_) ? height_ : 0.0;
        case term_type::cosine:
            if (x < a_ - (0.5 * b_) || x > a_ + (0.5 * b_))
            {
                return 0.0;
            }

            return height_ * (0.5 * (1.0 + std::cos(2.0 / b_ * detail::pi * (x - a_))));
        case term_type::concave:
            if (a_ <= b_ && x < b_)
            {
                return height_ * ((b_ - a_) / ((2.0 * b_) - a_ - x));
            }

            if (a_ >= b_ && x > b_)
            {
                return height_ * ((a_ - b_) / (a_ - (2.0 * b_) + x));
            }

            return height_;
        case term_type::spike:
            return height_ * std::exp(-std::fabs(10.0 / b_ * (x - a_)));
        case term_type::binary:
            return (b_ > a_ && x >= a_) || (b_ < a_ && x <= a_) ? height_ : 0.0;
        case term_type::discrete:
            return height_ * discrete_value(x);
        case term_type::constant:
            return a_;
        case term_type::linear:
            return detail::nan();
        }

        return detail::nan();
    }

    /// The value of a <c>Linear</c> consequent, <c>sum c_i inputs[i] + intercept</c>; <paramref name="inputs"/> must
    /// hold one value per coefficient. NaN for other term types.
    [[nodiscard]] double evaluate_linear(const double* inputs) const noexcept
    {
        if (type_ != term_type::linear)
        {
            return detail::nan();
        }

        double sum = a_;
        for (std::size_t i = 0; i < xs_.size(); ++i)
        {
            sum += xs_[i] * inputs[i];
        }

        return sum;
    }

    /// The value of a <c>Constant</c> consequent (NaN for other term types).
    [[nodiscard]] double constant_value() const noexcept
    {
        return type_ == term_type::constant ? a_ : detail::nan();
    }

    /// The coefficients of a <c>Linear</c> consequent (empty for other term types).
    [[nodiscard]] const std::vector<double>& coefficients() const noexcept
    {
        return type_ == term_type::linear ? xs_ : empty_values();
    }

    /// The point where the function reaches <paramref name="degree"/> (Tsukamoto). The degree is limited to
    /// <c>[0, height]</c> and the result to <c>[minimum, maximum]</c>, so asymptotic shapes yield the range ends. NaN
    /// when the function is not monotonic.
    [[nodiscard]] double inverse(double degree, double minimum, double maximum) const noexcept
    {
        if (!is_monotonic())
        {
            return detail::nan();
        }

        const double y = detail::min_of(detail::max_of(degree, 0.0), height_);
        switch (type_)
        {
        case term_type::ramp:
            return detail::clamp_to(a_ + ((b_ - a_) * y / height_), minimum, maximum);
        case term_type::sigmoid:
            return detail::clamp_to(a_ + (std::log((height_ / y) - 1.0) / -b_), minimum, maximum);
        case term_type::s_shape:
        {
            const double x = y <= height_ / 2.0 ? a_ + ((b_ - a_) * std::sqrt(y / (2.0 * height_)))
                                                : b_ - ((b_ - a_) * std::sqrt((height_ - y) / (2.0 * height_)));
            return detail::clamp_to(x, minimum, maximum);
        }
        case term_type::z_shape:
        {
            const double x = y <= height_ / 2.0 ? b_ - ((b_ - a_) * std::sqrt(y / (2.0 * height_)))
                                                : a_ + ((b_ - a_) * std::sqrt((height_ - y) / (2.0 * height_)));
            return detail::clamp_to(x, minimum, maximum);
        }
        case term_type::concave:
            return detail::clamp_to((height_ * (a_ - b_) / y) + (2.0 * b_) - a_, minimum, maximum);
        default:
            return detail::nan();
        }
    }

    /// The points where an approximation places a breakpoint (SPEC section 2.4): kinks, peaks, inflection points and
    /// shoulders. Gaussian <c>c - s, c, c + s</c>; GaussianProduct <c>c1 - s1, c1, c2, c2 + s2</c>; Bell
    /// <c>c - |w|, c, c + |w|</c>; Sigmoid the inflection and, for a non-zero slope, <c>i -+ 2/|s|</c> (SigmoidDifference
    /// and SigmoidProduct: both of their sigmoids); ZShape and SShape the ends and their midpoint; PiShape the four
    /// corners and the midpoints of both flanks; Cosine <c>c</c>, <c>c -+ w/4</c>, <c>c -+ w/2</c>; Concave the
    /// inflection and the end; Spike <c>c - |w|/10, c, c + |w|/10</c>. Other types have none. Unordered; may lie
    /// outside any range of interest.
    [[nodiscard]] std::vector<double> characteristic_points() const
    {
        std::vector<double> points;
        switch (type_)
        {
        case term_type::gaussian:
            points = {a_ - b_, a_, a_ + b_};
            break;
        case term_type::gaussian_product:
            points = {a_ - b_, a_, c_, c_ + d_};
            break;
        case term_type::bell:
            points = {a_ - std::fabs(b_), a_, a_ + std::fabs(b_)};
            break;
        case term_type::sigmoid:
            add_logistic_points(points, a_, b_);
            break;
        case term_type::sigmoid_difference:
        case term_type::sigmoid_product:
            add_logistic_points(points, a_, b_);
            add_logistic_points(points, d_, c_);
            break;
        case term_type::z_shape:
        case term_type::s_shape:
            points = {a_, 0.5 * (a_ + b_), b_};
            break;
        case term_type::pi_shape:
            points = {a_, 0.5 * (a_ + b_), b_, c_, 0.5 * (c_ + d_), d_};
            break;
        case term_type::cosine:
            points = {a_ - (0.5 * b_), a_ - (0.25 * b_), a_, a_ + (0.25 * b_), a_ + (0.5 * b_)};
            break;
        case term_type::concave:
            points = {a_, b_};
            break;
        case term_type::spike:
            points = {a_ - (std::fabs(b_) / 10.0), a_, a_ + (std::fabs(b_) / 10.0)};
            break;
        default:
            break;
        }

        return points;
    }

    /// The function on <c>[minimum, maximum]</c> as a piecewise-linear set (zero outside): exact when
    /// <c>is_piecewise_linear()</c>; otherwise the interpolant through <paramref name="resolution"/> uniform segments
    /// plus the <c>characteristic_points()</c>. Automatic integration does not use this for smooth terms: it builds an
    /// adaptive interpolant (<c>detail::adaptive_interpolation</c>). Fails for an invalid domain, a resolution below 1, a
    /// <c>Linear</c> term, or a degree that is negative or not finite.
    [[nodiscard]] result<piecewise_linear> to_piecewise_linear(double minimum, double maximum, int resolution) const
    {
        if (!detail::is_finite(minimum) || !detail::is_finite(maximum) || !(minimum < maximum))
        {
            return error_info{"The domain must be finite with min < max, but is [" + detail::format_number(minimum) + ", "
                                  + detail::format_number(maximum) + "].",
                              0, 0};
        }

        if (resolution < 1)
        {
            return error_info{"The resolution must be at least 1, but was " + std::to_string(resolution) + ".", 0, 0};
        }

        if (type_ == term_type::linear)
        {
            return error_info{"A Linear term is a Sugeno consequent, not a fuzzy set, and has no piecewise-linear form.", 0, 0};
        }

        if (is_piecewise_linear())
        {
            std::vector<double> x_values;
            std::vector<double> y_values;
            breakpoints(x_values, y_values);
            detail::pwl_buffer buffer((3 * x_values.size()) + 4);
            detail::restrict_to({x_values.data(), y_values.data(), x_values.size()}, minimum, maximum, buffer);
            return piecewise_linear::from_buffer(buffer);
        }

        const auto segments = static_cast<std::size_t>(resolution);
        std::vector<double> points;
        points.reserve(segments + 8);
        for (std::size_t i = 0; i < segments; ++i)
        {
            points.push_back(minimum + ((maximum - minimum) * static_cast<double>(i) / static_cast<double>(resolution)));
        }

        points.push_back(maximum);
        for (const double critical : characteristic_points())
        {
            if (critical > minimum && critical < maximum)
            {
                points.push_back(critical);
            }
        }

        std::sort(points.begin(), points.end());
        points.erase(std::unique(points.begin(), points.end()), points.end());
        std::vector<double> degrees(points.size());
        for (std::size_t i = 0; i < points.size(); ++i)
        {
            const double y = evaluate(points[i]);
            if (!detail::is_finite(y) || y < 0)
            {
                return error_info{to_string() + " returned " + detail::format_number(y) + " at x = " + detail::format_number(points[i])
                                      + "; membership degrees must be finite and non-negative.",
                                  0, 0};
            }

            degrees[i] = y;
        }

        auto created = piecewise_linear::create(std::move(points), std::move(degrees));
        return created;
    }

    /// The parameters in FuzzyLite order, followed by the height when it is not 1 (Discrete: <c>x1 y1 x2 y2 ...</c>;
    /// Linear: the coefficients, then the constant).
    [[nodiscard]] std::vector<double> parameters() const
    {
        std::vector<double> values;
        switch (type_)
        {
        case term_type::discrete:
            for (std::size_t i = 0; i < xs_.size(); ++i)
            {
                values.push_back(xs_[i]);
                values.push_back(ys_[i]);
            }

            break;
        case term_type::constant:
            return {a_};
        case term_type::linear:
            values = xs_;
            values.push_back(a_);
            return values;
        default:
        {
            const double all[] = {a_, b_, c_, d_};
            const std::size_t count = required_parameters(type_);
            values.assign(all, all + count);
            break;
        }
        }

        if (height_ != 1.0)
        {
            values.push_back(height_);
        }

        return values;
    }

    /// FuzzyLite-style description, e.g. <c>Triangle 0 5 10</c>.
    [[nodiscard]] std::string to_string() const
    {
        std::string text(type_name());
        for (const double value : parameters())
        {
            text += ' ';
            text += detail::format_number(value);
        }

        return text;
    }

private:
    membership_function(term_type kind, double a, double b, double c, double d, double h) noexcept : type_(kind), a_(a), b_(b), c_(c), d_(d), height_(h)
    {
    }

    [[nodiscard]] static result<membership_function> make(const detail::term_checker& check_terms, term_type kind, double a, double b, double c, double d, double h)
    {
        if (check_terms.failed())
        {
            return check_terms.error();
        }

        return membership_function(kind, a, b, c, d, h);
    }

    [[nodiscard]] static const std::vector<double>& empty_values() noexcept
    {
        static const std::vector<double> none;
        return none;
    }

    [[nodiscard]] static std::size_t required_parameters(term_type kind) noexcept
    {
        switch (kind)
        {
        case term_type::triangle:
        case term_type::bell:
            return 3;
        case term_type::trapezoid:
        case term_type::gaussian_product:
        case term_type::sigmoid_difference:
        case term_type::sigmoid_product:
        case term_type::pi_shape:
            return 4;
        case term_type::constant:
            return 1;
        default:
            return 2;
        }
    }

    /// The value of the discrete interpolant before scaling: constant beyond the end points.
    [[nodiscard]] double discrete_value(double x) const noexcept
    {
        std::size_t low = 0;
        std::size_t high = xs_.size();
        while (low < high)
        {
            const std::size_t middle = low + ((high - low) / 2);
            if (xs_[middle] < x)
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
        detail::limits_at({xs_.data(), ys_.data(), xs_.size()}, x, low, false, left, value, right);
        return value;
    }

    /// The breakpoints of a piecewise-linear term, continuing constantly beyond both ends.
    void breakpoints(std::vector<double>& x_values, std::vector<double>& y_values) const
    {
        const auto add_point = [&x_values, &y_values](double x, double y) {
            if (detail::is_finite(x))
            {
                x_values.push_back(x);
                y_values.push_back(y);
            }
        };

        switch (type_)
        {
        case term_type::triangle:
            add_point(a_, 0.0);
            add_point(b_, height_);
            add_point(c_, 0.0);
            break;
        case term_type::trapezoid:
            add_point(a_, 0.0);
            add_point(b_, height_);
            add_point(c_, height_);
            add_point(d_, 0.0);
            break;
        case term_type::ramp:
            if (a_ < b_)
            {
                add_point(a_, 0.0);
                add_point(b_, height_);
            }
            else
            {
                add_point(b_, height_);
                add_point(a_, 0.0);
            }

            break;
        case term_type::rectangle:
        {
            const double low = detail::min_of(a_, b_);
            const double high = detail::max_of(a_, b_);
            add_point(low, 0.0);
            add_point(low, height_);
            add_point(high, height_);
            add_point(high, 0.0);
            break;
        }
        case term_type::binary:
            add_point(a_, b_ > a_ ? 0.0 : height_);
            add_point(a_, b_ > a_ ? height_ : 0.0);
            break;
        case term_type::discrete:
            for (std::size_t i = 0; i < xs_.size(); ++i)
            {
                x_values.push_back(xs_[i]);
                y_values.push_back(height_ * ys_[i]);
            }

            break;
        default:
            break;
        }
    }

    /// The centre and shoulders of a logistic curve: the inflection and, for a non-zero slope, <c>inflection -+ 2/|slope|</c>.
    static void add_logistic_points(std::vector<double>& points, double inflection, double slope)
    {
        points.push_back(inflection);
        if (slope != 0)
        {
            const double shoulder = 2.0 / std::fabs(slope);
            points.push_back(inflection - shoulder);
            points.push_back(inflection + shoulder);
        }
    }

    term_type type_ = term_type::triangle;
    double a_ = 0.0;
    double b_ = 0.0;
    double c_ = 0.0;
    double d_ = 0.0;
    double height_ = 1.0;
    std::vector<double> xs_;
    std::vector<double> ys_;
};

namespace detail
{
/// The adaptive interpolant that automatic integration builds, when a system is compiled, for an output term that is
/// not piecewise-linear (the C# <c>AdaptiveInterpolation</c>). Deterministic by construction (plain IEEE double
/// arithmetic in a fixed order, no fused multiply-add, no parallelism), so it reproduces the breakpoints of the C#
/// library bit for bit given bit-identical membership evaluations. The procedure of SPEC section 2.4:
/// 1. Seeds: <c>x_i = min + ((max - min) i) / 64</c> for <c>i = 0..63</c>, then <c>max</c>, plus the
///    <c>characteristic_points()</c> strictly inside <c>(min, max)</c>; -0 becomes +0; sorted, exact duplicates removed.
/// 2. Every seed is evaluated; <c>tolerance = 2^-18 H</c> with <c>H</c> the largest seed value.
/// 3. Passes: every segment <c>[a, b]</c> still open is probed at <c>a + w/4</c>, <c>a + w/2</c>, <c>a + 3w/4</c>
///    (<c>w = b - a</c>); it closes when <c>w &lt;= (max - min) 2^-40</c>, when the probes are not strictly between a and
///    b in order, or when the largest probe error against the chord is at most the tolerance; otherwise it is split at
///    <c>a + w/2</c>. A pass that splits nothing ends the procedure, and so does a pass that would raise the number of
///    segments above 4096 (its splits are not applied).
class adaptive_interpolation
{
public:
    /// Uniform seed segments.
    static constexpr int seed_segments = 64;

    /// The largest number of segments of an interpolant.
    static constexpr std::size_t max_segments = 4096;

    /// The tolerance relative to the largest seed value: 2^-18 (about 3.8e-6).
    static constexpr double relative_tolerance = 0x1p-18;

    /// Segments no wider than <c>(max - min) min_width_factor</c> are not split: 2^-40.
    static constexpr double min_width_factor = 0x1p-40;

    /// Builds the interpolant of <paramref name="function"/> on <c>[minimum, maximum]</c> (finite, minimum &lt; maximum);
    /// fails when the function returns a negative or non-finite degree.
    [[nodiscard]] static result<piecewise_linear> interpolate(const membership_function& function, double minimum, double maximum)
    {
        // The seeds compute (max - min) i, i < 64, before dividing by 64: that product must stay finite.
        const double span = maximum - minimum;
        if (!is_finite(minimum) || !is_finite(maximum) || !(span > 0) || !is_finite(span * static_cast<double>(seed_segments - 1)))
        {
            return error_info{"The domain [" + format_number(minimum) + ", " + format_number(maximum)
                                  + "] cannot be interpolated: it must be finite with min < max and 63 (max - min) finite.",
                              0, 0};
        }

        std::vector<double> seeds;
        seeds.reserve(static_cast<std::size_t>(seed_segments) + 16);
        for (int i = 0; i < seed_segments; ++i)
        {
            seeds.push_back(positive(minimum + (span * static_cast<double>(i) / static_cast<double>(seed_segments))));
        }

        seeds.push_back(positive(maximum));
        for (const double c : function.characteristic_points())
        {
            if (c > minimum && c < maximum)
            {
                seeds.push_back(positive(c));
            }
        }

        std::sort(seeds.begin(), seeds.end());
        std::vector<double> xs;
        xs.reserve(seeds.size());
        for (const double x : seeds)
        {
            if (xs.empty() || x != xs.back())
            {
                xs.push_back(x);
            }
        }

        std::vector<double> ys;
        ys.reserve(xs.size());
        double height = 0.0;
        for (const double x : xs)
        {
            double y = 0.0;
            if (!evaluate(function, x, y))
            {
                return invalid_degree(function, x, y);
            }

            ys.push_back(y);
            height = max_of(height, y);
        }

        const double tolerance = relative_tolerance * height;
        const double min_width = span * min_width_factor;
        std::vector<bool> open(xs.size() - 1, true);
        std::vector<double> middle_x;
        std::vector<double> middle_y;
        std::vector<bool> split;
        std::vector<double> next_x;
        std::vector<double> next_y;
        std::vector<bool> next_open;
        while (true)
        {
            middle_x.assign(xs.size() - 1, 0.0);
            middle_y.assign(xs.size() - 1, 0.0);
            split.assign(xs.size() - 1, false);
            std::size_t splits = 0;
            for (std::size_t j = 0; j + 1 < xs.size(); ++j)
            {
                if (!open[j])
                {
                    continue;
                }

                bool divide = false;
                double failed_x = 0.0;
                double failed_y = 0.0;
                if (!needs_split(function, xs[j], ys[j], xs[j + 1], ys[j + 1], tolerance, min_width, divide, middle_x[j], middle_y[j], failed_x, failed_y))
                {
                    return invalid_degree(function, failed_x, failed_y);
                }

                open[j] = divide;
                split[j] = divide;
                splits += divide ? 1U : 0U;
            }

            if (splits == 0 || xs.size() - 1 + splits > max_segments)
            {
                break;
            }

            next_x.clear();
            next_y.clear();
            next_open.clear();
            for (std::size_t j = 0; j + 1 < xs.size(); ++j)
            {
                next_x.push_back(xs[j]);
                next_y.push_back(ys[j]);
                if (split[j])
                {
                    next_x.push_back(middle_x[j]);
                    next_y.push_back(middle_y[j]);
                    next_open.push_back(true);
                    next_open.push_back(true);
                }
                else
                {
                    next_open.push_back(open[j]);
                }
            }

            next_x.push_back(xs.back());
            next_y.push_back(ys.back());
            xs.swap(next_x);
            ys.swap(next_y);
            open.swap(next_open);
        }

        return piecewise_linear::create(std::move(xs), std::move(ys));
    }

private:
    /// Turns -0 into +0, so the order of equal seeds cannot matter.
    [[nodiscard]] static double positive(double x) noexcept
    {
        return x == 0 ? 0.0 : x;
    }

    /// Evaluates the function; false when the degree is negative or not finite.
    [[nodiscard]] static bool evaluate(const membership_function& function, double x, double& y) noexcept
    {
        y = function.evaluate(x);
        return is_finite(y) && y >= 0;
    }

    [[nodiscard]] static error_info invalid_degree(const membership_function& function, double x, double y)
    {
        return error_info{function.to_string() + " returned " + format_number(y) + " at x = " + format_number(x)
                              + "; membership degrees must be finite and non-negative.",
                          0, 0};
    }

    /// Probes <c>[a, b]</c> at its quarter points: sets <paramref name="divide"/> when it must be split, with its
    /// midpoint and value. False (with the offending point) when a probe returns an invalid degree.
    [[nodiscard]] static bool needs_split(const membership_function& function, double a, double fa, double b, double fb, double tolerance,
                                          double min_width, bool& divide, double& mx, double& my, double& failed_x, double& failed_y) noexcept
    {
        divide = false;
        const double width = b - a;
        if (!(width > min_width))
        {
            return true;
        }

        const double q1 = a + (0.25 * width);
        const double m = a + (0.5 * width);
        const double q3 = a + (0.75 * width);
        if (!(a < q1 && q1 < m && m < q3 && q3 < b))
        {
            return true;
        }

        double f1 = 0.0;
        double fm = 0.0;
        double f3 = 0.0;
        if (!evaluate(function, q1, f1))
        {
            failed_x = q1;
            failed_y = f1;
            return false;
        }

        if (!evaluate(function, m, fm))
        {
            failed_x = m;
            failed_y = fm;
            return false;
        }

        if (!evaluate(function, q3, f3))
        {
            failed_x = q3;
            failed_y = f3;
            return false;
        }

        const double rise = fb - fa;
        const double error = max_of(std::fabs(f1 - (fa + (0.25 * rise))),
                                    max_of(std::fabs(fm - (fa + (0.5 * rise))), std::fabs(f3 - (fa + (0.75 * rise)))));
        if (error <= tolerance)
        {
            return true;
        }

        divide = true;
        mx = m;
        my = fm;
        return true;
    }
};
} // namespace detail
} // namespace lotfi

#endif // LOTFI_MEMBERSHIP_HPP
