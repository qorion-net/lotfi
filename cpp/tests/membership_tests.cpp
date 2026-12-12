// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi
//
// Membership functions: values (the C# MembershipFunctionTests table), piecewise-linear exactness, smooth
// approximations, Tsukamoto inverses and parameter validation.

#include <cmath>
#include <random>
#include <string>
#include <vector>

#include <lotfi/lotfi.hpp>

#include "framework.hpp"

namespace
{
using lotfi::membership_function;
using mf = lotfi::result<membership_function>;

constexpr double inf = lotfi::detail::infinity();

double value_of(const mf& function, double x)
{
    return function.value().evaluate(x);
}

mf discrete(std::vector<double> xs, std::vector<double> ys, double height = 1.0)
{
    return membership_function::discrete(std::move(xs), std::move(ys), height);
}
} // namespace

LOTFI_TEST(membership_values_match_fuzzylite_definitions)
{
    struct sample
    {
        const char* name;
        mf function;
        double x;
        double expected;
    };

    const sample samples[] = {
        {"triangle rise", membership_function::triangle(0, 5, 10), 2.5, 0.5},
        {"triangle top", membership_function::triangle(0, 5, 10), 5, 1},
        {"triangle fall", membership_function::triangle(0, 5, 10), 7.5, 0.5},
        {"triangle left of support", membership_function::triangle(0, 5, 10), -1, 0},
        {"triangle right end", membership_function::triangle(0, 5, 10), 10, 0},
        {"triangle height", membership_function::triangle(0, 5, 10, 0.5), 5, 0.5},
        {"triangle jump at coincident vertices", membership_function::triangle(0, 0, 5), 0, 1},
        {"triangle jump, left side", membership_function::triangle(0, 0, 5), -1e-9, 0},
        {"triangle open left shoulder", membership_function::triangle(-inf, 0, 5), -100, 1},
        {"triangle open right shoulder", membership_function::triangle(0, 5, inf), 1e6, 1},
        {"triangle degenerate spike", membership_function::triangle(3, 3, 3), 3, 1},
        {"triangle degenerate spike, off", membership_function::triangle(3, 3, 3), 3.0000001, 0},
        {"trapezoid rise", membership_function::trapezoid(0, 2, 8, 10), 1, 0.5},
        {"trapezoid plateau", membership_function::trapezoid(0, 2, 8, 10), 5, 1},
        {"trapezoid fall", membership_function::trapezoid(0, 2, 8, 10), 9, 0.5},
        {"trapezoid outside", membership_function::trapezoid(0, 2, 8, 10), 10.5, 0},
        {"trapezoid infinite shoulder", membership_function::trapezoid(-inf, -inf, 1, 3), -50, 1},
        {"trapezoid infinite shoulder slope", membership_function::trapezoid(-inf, -inf, 1, 3), 2, 0.5},
        {"trapezoid only a infinite", membership_function::trapezoid(-inf, 1, 2, 3), -7, 1},
        {"trapezoid vertical edges", membership_function::trapezoid(1, 1, 2, 2), 1, 1},
        {"rectangle closed left", membership_function::rectangle(2, 4), 2, 1},
        {"rectangle closed right", membership_function::rectangle(2, 4), 4, 1},
        {"rectangle outside", membership_function::rectangle(2, 4), 4.0001, 0},
        {"rectangle reversed ends", membership_function::rectangle(4, 2, 0.3), 3, 0.3},
        {"ramp up", membership_function::ramp(0, 10), 5, 0.5},
        {"ramp up below", membership_function::ramp(0, 10), -1, 0},
        {"ramp up above", membership_function::ramp(0, 10), 11, 1},
        {"ramp down", membership_function::ramp(10, 0), 2.5, 0.75},
        {"ramp down below", membership_function::ramp(10, 0), -1, 1},
        {"binary right", membership_function::binary(5, inf), 5, 1},
        {"binary right, before", membership_function::binary(5, inf), 4.99, 0},
        {"binary left", membership_function::binary(5, -inf), 5, 1},
        {"binary left, after", membership_function::binary(5, -inf), 5.01, 0},
        {"gaussian one sigma", membership_function::gaussian(0, 1.5), 1.5, std::exp(-0.5)},
        {"gaussian height", membership_function::gaussian(2, 1, 0.5), 2, 0.5},
        {"gaussian product plateau", membership_function::gaussian_product(2, 1, 5, 2), 3.5, 1},
        {"gaussian product left", membership_function::gaussian_product(2, 1, 5, 2), 0, std::exp(-2.0)},
        {"gaussian product right", membership_function::gaussian_product(2, 1, 5, 2), 9, std::exp(-2.0)},
        {"bell half", membership_function::bell(0, 2, 3), 2, 0.5},
        {"bell tail", membership_function::bell(0, 2, 3), 4, 1.0 / 65},
        {"sigmoid inflection", membership_function::sigmoid(5, 2), 5, 0.5},
        {"sigmoid value", membership_function::sigmoid(5, 2), 6, 1 / (1 + std::exp(-2.0))},
        {"sigmoid difference", membership_function::sigmoid_difference(2, 3, 3, 8), 5,
         std::fabs((1 / (1 + std::exp(-9.0))) - (1 / (1 + std::exp(9.0))))},
        {"sigmoid product", membership_function::sigmoid_product(2, 3, -3, 8), 5, 1 / (1 + std::exp(-9.0)) / (1 + std::exp(-9.0))},
        {"zshape start", membership_function::z_shape(0, 10), 0, 1},
        {"zshape quarter", membership_function::z_shape(0, 10), 2.5, 0.875},
        {"zshape mid", membership_function::z_shape(0, 10), 5, 0.5},
        {"zshape three quarters", membership_function::z_shape(0, 10), 7.5, 0.125},
        {"zshape end", membership_function::z_shape(0, 10), 10, 0},
        {"sshape quarter", membership_function::s_shape(0, 10), 2.5, 0.125},
        {"sshape mid", membership_function::s_shape(0, 10), 5, 0.5},
        {"sshape three quarters", membership_function::s_shape(0, 10), 7.5, 0.875},
        {"sshape step", membership_function::s_shape(3, 3), 3.1, 1},
        {"pishape top", membership_function::pi_shape(0, 2, 6, 10), 4, 1},
        {"pishape rise", membership_function::pi_shape(0, 2, 6, 10), 1, 0.5},
        {"pishape fall", membership_function::pi_shape(0, 2, 6, 10), 8, 0.5},
        {"cosine top", membership_function::cosine(5, 4), 5, 1},
        {"cosine half", membership_function::cosine(5, 4), 4, 0.5},
        {"cosine edge", membership_function::cosine(5, 4), 7, 0},
        {"cosine outside", membership_function::cosine(5, 4), 8, 0},
        {"concave increasing inflection", membership_function::concave(5, 10), 5, 0.5},
        {"concave increasing", membership_function::concave(5, 10), 0, 1.0 / 3},
        {"concave increasing end", membership_function::concave(5, 10), 12, 1},
        {"concave decreasing inflection", membership_function::concave(10, 5), 10, 0.5},
        {"concave decreasing end", membership_function::concave(10, 5), 2, 1},
        {"spike top", membership_function::spike(5, 10), 5, 1},
        {"spike tail", membership_function::spike(5, 10), 6, std::exp(-1.0)},
        {"discrete interpolation", discrete({0, 2, 4}, {0, 1, 0}), 1, 0.5},
        {"discrete left constant", discrete({0, 2}, {0.2, 1}), -5, 0.2},
        {"discrete right constant", discrete({0, 2}, {0.2, 1}), 5, 1},
        {"discrete jump takes the larger value", discrete({0, 1, 1, 2}, {0, 0, 1, 1}), 1, 1},
        {"discrete height", discrete({0, 2, 4}, {0, 1, 0}, 0.5), 2, 0.5},
        {"constant", membership_function::constant(3), 123, 3},
    };

    for (const sample& s : samples)
    {
        if (!s.function)
        {
            ::lotfi_test::report_failure(__FILE__, __LINE__, std::string(s.name) + ": " + s.function.error().message);
            continue;
        }

        const double actual = value_of(s.function, s.x);
        if (!::lotfi_test::near(s.expected, actual, 1e-15))
        {
            ::lotfi_test::report_failure(__FILE__, __LINE__, std::string(s.name) + ": got " + ::lotfi_test::show(actual) + ", expected " + ::lotfi_test::show(s.expected));
        }

        LOTFI_EXPECT(std::isnan(s.function.value().evaluate(lotfi::detail::nan())));
    }
}

LOTFI_TEST(membership_piecewise_linear_forms_are_exact)
{
    struct sample
    {
        mf function;
        double minimum;
        double maximum;
    };

    const sample samples[] = {
        {membership_function::triangle(0, 5, 10), -2, 12},
        {membership_function::triangle(0, 0, 5), 0, 10},
        {membership_function::triangle(0, 0, 5), -3, 10},
        {membership_function::triangle(2, 7, 7, 0.6), 0, 10},
        {membership_function::triangle(4, 4, 4), 0, 10},
        {membership_function::triangle(-inf, 3, 6), 0, 10},
        {membership_function::triangle(1, 3, inf), 0, 10},
        {membership_function::triangle(-5, 3, 15), 0, 10},
        {membership_function::trapezoid(0, 2, 8, 10), 0, 10},
        {membership_function::trapezoid(-inf, -inf, 1, 3), 0, 10},
        {membership_function::trapezoid(7, 9, inf, inf, 0.7), 0, 10},
        {membership_function::trapezoid(3, 3, 3, 3), 0, 10},
        {membership_function::trapezoid(1, 1, 4, 4), 0, 10},
        {membership_function::rectangle(2, 4), 0, 10},
        {membership_function::rectangle(0, 10), 0, 10},
        {membership_function::rectangle(-3, 3), 0, 10},
        {membership_function::ramp(2, 8), 0, 10},
        {membership_function::ramp(8, 2), 0, 10},
        {membership_function::ramp(20, 30), 0, 10},
        {membership_function::binary(5, inf), 0, 10},
        {membership_function::binary(5, -inf, 0.4), 0, 10},
        {membership_function::binary(0, -inf), 0, 10},
        {discrete({1, 3, 3, 6, 8}, {0.1, 0.9, 0.2, 0.5, 0}), 0, 10},
        {discrete({5}, {0.5}), 0, 10},
    };

    std::mt19937_64 random(42);
    std::uniform_real_distribution<double> unit(0.0, 1.0);
    for (const sample& s : samples)
    {
        const membership_function& function = s.function.value();
        LOTFI_EXPECT(function.is_piecewise_linear());
        const lotfi::piecewise_linear pwl = function.to_piecewise_linear(s.minimum, s.maximum, 1).value();
        LOTFI_EXPECT_EQ(s.minimum, pwl.xs().front());
        LOTFI_EXPECT_EQ(s.maximum, pwl.xs().back());
        for (int i = 0; i < 20000; ++i)
        {
            const double x = s.minimum + ((s.maximum - s.minimum) * unit(random));
            LOTFI_EXPECT_NEAR(function.evaluate(x), pwl.evaluate(x), 1e-12);
        }

        // Every breakpoint and both domain ends, including the value at jumps.
        std::vector<double> points = function.parameters();
        points.push_back(s.minimum);
        points.push_back(s.maximum);
        for (const double x : points)
        {
            if (std::isfinite(x) && x >= s.minimum && x <= s.maximum)
            {
                LOTFI_EXPECT_NEAR(function.evaluate(x), pwl.evaluate(x), 1e-12);
            }
        }
    }
}

LOTFI_TEST(membership_smooth_functions_are_approximated_closely)
{
    const mf samples[] = {
        membership_function::gaussian(3, 1.2),         membership_function::gaussian_product(2, 1, 5, 2), membership_function::bell(5, 2, 2),
        membership_function::sigmoid(5, 2),            membership_function::sigmoid_difference(2, 3, 3, 8), membership_function::sigmoid_product(2, 3, -3, 8),
        membership_function::z_shape(1, 9),            membership_function::s_shape(1, 9),                membership_function::pi_shape(0, 2, 6, 10),
        membership_function::cosine(5, 4),             membership_function::concave(5, 10),               membership_function::spike(4.321, 10),
    };

    std::mt19937_64 random(7);
    std::uniform_real_distribution<double> unit(0.0, 1.0);
    for (const mf& sample : samples)
    {
        const membership_function& function = sample.value();
        LOTFI_EXPECT(!function.is_piecewise_linear());
        const lotfi::piecewise_linear pwl = function.to_piecewise_linear(0, 10, 1024).value();
        for (int i = 0; i < 20000; ++i)
        {
            const double x = 10 * unit(random);
            LOTFI_EXPECT_NEAR(function.evaluate(x), pwl.evaluate(x), 2e-4);
        }

        // Kinks and peaks are breakpoints, so the height of the set is reproduced.
        double highest = 0.0;
        for (int i = 0; i <= 100000; ++i)
        {
            highest = lotfi::detail::max_of(highest, function.evaluate(i * 1e-4));
        }

        double set_height = 0.0;
        for (const double y : pwl.ys())
        {
            set_height = lotfi::detail::max_of(set_height, y);
        }

        LOTFI_EXPECT_NEAR(highest, set_height, 2e-4);
    }
}

LOTFI_TEST(membership_inverses_round_trip_and_are_clamped)
{
    const mf samples[] = {
        membership_function::ramp(2, 8),       membership_function::ramp(8, 2, 0.8),  membership_function::sigmoid(5, 1.3),
        membership_function::sigmoid(5, -0.7, 0.9), membership_function::s_shape(1, 9), membership_function::z_shape(1, 9, 0.6),
        membership_function::concave(5, 10),   membership_function::concave(7, 4),
    };

    for (const mf& sample : samples)
    {
        const membership_function& function = sample.value();
        LOTFI_EXPECT(function.is_monotonic());
        for (int i = 1; i < 100; ++i)
        {
            const double degree = function.height() * i / 100.0;
            const double x = function.inverse(degree, -1000, 1000);
            LOTFI_EXPECT_NEAR(degree, function.evaluate(x), 1e-9);
        }
    }

    LOTFI_EXPECT_EQ(10.0, membership_function::sigmoid(5, 1).value().inverse(1, 0, 10));
    LOTFI_EXPECT_EQ(0.0, membership_function::sigmoid(5, 1).value().inverse(0, 0, 10));
    LOTFI_EXPECT_EQ(10.0, membership_function::sigmoid(5, -1).value().inverse(0, 0, 10));
    LOTFI_EXPECT_EQ(0.0, membership_function::concave(5, 10).value().inverse(0, 0, 10));
    LOTFI_EXPECT_EQ(8.0, membership_function::ramp(2, 8, 0.5).value().inverse(0.9, 0, 10));
    LOTFI_EXPECT(!membership_function::triangle(0, 5, 10).value().is_monotonic());
    LOTFI_EXPECT(std::isnan(membership_function::triangle(0, 5, 10).value().inverse(0.5, 0, 10)));
    LOTFI_EXPECT(!membership_function::sigmoid(5, 0).value().is_monotonic());
    LOTFI_EXPECT(!membership_function::s_shape(3, 3).value().is_monotonic());
    LOTFI_EXPECT(!membership_function::ramp(2, 8, 0).value().is_monotonic());
}

LOTFI_TEST(membership_parameters_follow_fuzzylite_order)
{
    LOTFI_EXPECT((membership_function::triangle(0, 5, 10).value().parameters() == std::vector<double>{0, 5, 10}));
    LOTFI_EXPECT((membership_function::triangle(0, 5, 10, 0.5).value().parameters() == std::vector<double>{0, 5, 10, 0.5}));
    LOTFI_EXPECT((membership_function::gaussian_product(1, 2, 3, 4).value().parameters() == std::vector<double>{1, 2, 3, 4}));
    LOTFI_EXPECT((membership_function::sigmoid_difference(1, 2, 3, 4).value().parameters() == std::vector<double>{1, 2, 3, 4}));
    LOTFI_EXPECT((discrete({0, 2}, {0.5, 1}, 0.8).value().parameters() == std::vector<double>{0, 0.5, 2, 1, 0.8}));
    LOTFI_EXPECT((membership_function::linear({1, -2}, 3).value().parameters() == std::vector<double>{1, -2, 3}));
    LOTFI_EXPECT(membership_function::triangle(0, 5, 10).value().type_name() == "Triangle");
    LOTFI_EXPECT_TEXT("Trapezoid -inf -inf 1 3", membership_function::trapezoid(-inf, -inf, 1, 3).value().to_string());
    LOTFI_EXPECT_TEXT("Gaussian 0.5 1.25 0.75", membership_function::gaussian(0.5, 1.25, 0.75).value().to_string());
    const double inputs[] = {3.0, 4.0};
    LOTFI_EXPECT_EQ(2 * 3 - 4 + 0.5, membership_function::linear({2, -1}, 0.5).value().evaluate_linear(inputs));
    LOTFI_EXPECT(std::isnan(membership_function::linear({2, -1}, 0.5).value().evaluate(1.0)));
}

LOTFI_TEST(membership_from_parameters_follows_fll_counts)
{
    LOTFI_EXPECT_EQ(0.5, membership_function::from_parameters(lotfi::term_type::triangle, {0, 5, 10, 0.5}, 1).value().height());
    LOTFI_EXPECT_TEXT("Triangle expects 3 parameters (or 4 with a height), but got 2.",
                      membership_function::from_parameters(lotfi::term_type::triangle, {0, 5}, 1).error().message);
    LOTFI_EXPECT_EQ(0.8, membership_function::from_parameters(lotfi::term_type::discrete, {0, 0.2, 2, 0.3, 0.8}, 1).value().height());
    LOTFI_EXPECT((membership_function::from_parameters(lotfi::term_type::linear, {-1, 0.25}, 2).value().parameters() == std::vector<double>{-1, 0.25, 0}));
    LOTFI_EXPECT((membership_function::from_parameters(lotfi::term_type::linear, {2, -1.5, 5}, 2).value().parameters() == std::vector<double>{2, -1.5, 5}));
    LOTFI_EXPECT_TEXT("Linear expects 2 coefficient(s) (one per input variable) and an optional constant, but got 1 value(s).",
                      membership_function::from_parameters(lotfi::term_type::linear, {1}, 2).error().message);
    LOTFI_EXPECT_TEXT("Constant expects 1 value, but got 2.", membership_function::from_parameters(lotfi::term_type::constant, {1, 2}, 2).error().message);
    LOTFI_EXPECT(lotfi::term_type_from_name("SigmoidDifference") == lotfi::term_type::sigmoid_difference);
    LOTFI_EXPECT(!lotfi::term_type_from_name("triangle"));
}

LOTFI_TEST(membership_rejects_invalid_parameters)
{
    const double nan = lotfi::detail::nan();
    const mf invalid[] = {
        membership_function::triangle(5, 0, 10),
        membership_function::triangle(nan, 5, 10),
        membership_function::triangle(0, inf, inf),
        membership_function::triangle(0, 5, 10, -1),
        membership_function::triangle(0, 5, 10, inf),
        membership_function::trapezoid(0, 5, 4, 10),
        membership_function::trapezoid(-inf, -inf, inf, inf),
        membership_function::trapezoid(0, inf, inf, inf),
        membership_function::gaussian(0, 0),
        membership_function::gaussian(inf, 1),
        membership_function::gaussian_product(0, 1, 2, -1),
        membership_function::bell(0, 0, 2),
        membership_function::sigmoid(nan, 1),
        membership_function::sigmoid_difference(0, 1, inf, 2),
        membership_function::z_shape(5, 1),
        membership_function::s_shape(5, 1),
        membership_function::pi_shape(0, -1, 5, 6),
        membership_function::ramp(3, 3),
        membership_function::rectangle(0, inf),
        membership_function::cosine(0, 0),
        membership_function::concave(nan, 1),
        membership_function::spike(0, 0),
        membership_function::binary(0, 0),
        membership_function::binary(0, nan),
        discrete({}, {}),
        discrete({1, 0}, {0, 1}),
        discrete({0}, {-1}),
        membership_function::constant(inf),
        membership_function::linear({1, inf}, 0),
    };

    for (const mf& function : invalid)
    {
        LOTFI_EXPECT(!function.has_value());
        LOTFI_EXPECT(!function.error().message.empty());
    }

    LOTFI_EXPECT_TEXT("Triangle requires a <= b <= c with a finite top vertex b, but got a = 5, b = 0, c = 10.", membership_function::triangle(5, 0, 10).error().message);
    LOTFI_EXPECT_TEXT("Gaussian requires a finite, positive sigma, but got 0.", membership_function::gaussian(0, 0).error().message);
    LOTFI_EXPECT_TEXT("'center' must be a finite number, but was inf.", membership_function::gaussian(inf, 1).error().message);
    LOTFI_EXPECT_TEXT("ZShape requires start <= end, but got start = 5, end = 1.", membership_function::z_shape(5, 1).error().message);
    LOTFI_EXPECT_TEXT("The height must be a finite, non-negative number, but was -1.", membership_function::triangle(0, 5, 10, -1).error().message);
    LOTFI_EXPECT_TEXT("Discrete points must be sorted by x, but point 1 (x = 0) comes after x = 1.", discrete({1, 0}, {0, 1}).error().message);
}
