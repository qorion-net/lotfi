// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi
//
// The exact piecewise-linear algebra: the closed-form cases of the C# PiecewiseLinearTests plus randomized
// cross-checks against brute-force evaluation and sampling.

#include <algorithm>
#include <cmath>
#include <random>
#include <utility>
#include <vector>

#include <lotfi/lotfi.hpp>

#include "framework.hpp"

namespace
{
using lotfi::membership_function;
using lotfi::piecewise_linear;

constexpr double inf = lotfi::detail::infinity();

piecewise_linear set_of(std::vector<std::pair<double, double>> points)
{
    std::vector<double> xs;
    std::vector<double> ys;
    for (const auto& point : points)
    {
        xs.push_back(point.first);
        ys.push_back(point.second);
    }

    return lotfi::piecewise_linear::create(std::move(xs), std::move(ys)).value();
}

piecewise_linear pwl_of(const lotfi::result<membership_function>& function, double minimum, double maximum, int resolution = 1)
{
    return function.value().to_piecewise_linear(minimum, maximum, resolution).value();
}

/// Centroid of a simple polygon by the shoelace formula - an independent closed form.
double shoelace_centroid_x(const std::vector<std::pair<double, double>>& polygon)
{
    double area = 0.0;
    double cx = 0.0;
    for (std::size_t i = 0; i < polygon.size(); ++i)
    {
        const auto& p0 = polygon[i];
        const auto& p1 = polygon[(i + 1) % polygon.size()];
        const double cross = (p0.first * p1.second) - (p1.first * p0.second);
        area += cross;
        cx += (p0.first + p1.first) * cross;
    }

    return cx / (3 * area);
}

/// Midpoint-rule area, centroid and bisector with many samples (independent of the library's algebra).
double reference_area(const piecewise_linear& f, double minimum, double maximum, int n = 1000000)
{
    const double h = (maximum - minimum) / n;
    double sum = 0.0;
    for (int i = 0; i < n; ++i)
    {
        sum += f.evaluate(minimum + ((i + 0.5) * h));
    }

    return sum * h;
}

double reference_centroid(const piecewise_linear& f, double minimum, double maximum, int n = 1000000)
{
    const double h = (maximum - minimum) / n;
    double moment = 0.0;
    double mass = 0.0;
    for (int i = 0; i < n; ++i)
    {
        const double x = minimum + ((i + 0.5) * h);
        const double y = f.evaluate(x);
        moment += x * y;
        mass += y;
    }

    return moment / mass;
}

double reference_bisector(const piecewise_linear& f, double minimum, double maximum, int n = 1000000)
{
    const double h = (maximum - minimum) / n;
    std::vector<double> values(static_cast<std::size_t>(n));
    double total = 0.0;
    for (int i = 0; i < n; ++i)
    {
        values[static_cast<std::size_t>(i)] = f.evaluate(minimum + ((i + 0.5) * h));
        total += values[static_cast<std::size_t>(i)];
    }

    double cumulative = 0.0;
    for (int i = 0; i < n; ++i)
    {
        const double value = values[static_cast<std::size_t>(i)];
        if (cumulative + value >= total / 2)
        {
            const double fraction = value > 0 ? ((total / 2) - cumulative) / value : 0.5;
            return minimum + ((i + fraction) * h);
        }

        cumulative += value;
    }

    return maximum;
}

/// A random set on [0, 10] (or a random sub-interval) with jumps and repeated breakpoints.
piecewise_linear random_set(std::mt19937_64& random, bool full_domain)
{
    std::uniform_real_distribution<double> unit(0.0, 1.0);
    const double start = full_domain ? 0.0 : 10 * unit(random) * 0.4;
    const double end = full_domain ? 10.0 : 10 - (10 * unit(random) * 0.4);
    const int count = 2 + static_cast<int>(random() % 10);
    std::vector<double> xs{start, end};
    for (int i = 0; i < count; ++i)
    {
        xs.push_back(start + ((end - start) * unit(random)));
    }

    std::sort(xs.begin(), xs.end());
    std::vector<std::pair<double, double>> points;
    for (const double x : xs)
    {
        points.emplace_back(x, unit(random));
        if (unit(random) < 0.2)
        {
            points.emplace_back(x, unit(random));
        }
    }

    return set_of(points);
}
} // namespace

LOTFI_TEST(pwl_clipped_triangle_matches_closed_form)
{
    const double cases[][4] = {{0.0, 2.0, 10.0, 0.5}, {0.0, 2.0, 10.0, 0.123}, {-3.0, 7.0, 8.0, 0.9}, {1.0, 1.5, 9.0, 1e-9}};
    for (const auto& c : cases)
    {
        const double a = c[0];
        const double b = c[1];
        const double top = c[2];
        const double alpha = c[3];
        const piecewise_linear clipped = pwl_of(membership_function::triangle(a, b, top), a, top).clip_at(alpha);

        // The clipped triangle is the trapezoid (a,0) (b1,alpha) (b2,alpha) (c,0).
        const double b1 = a + (alpha * (b - a));
        const double b2 = top - (alpha * (top - b));
        const double expected_centroid = shoelace_centroid_x({{a, 0}, {top, 0}, {b2, alpha}, {b1, alpha}});
        const double expected_area = alpha * ((top - a) + (b2 - b1)) / 2;
        LOTFI_EXPECT_NEAR(expected_area, clipped.area(), 1e-14);
        LOTFI_EXPECT_NEAR(expected_centroid, clipped.centroid(), 1e-12);
        LOTFI_EXPECT_NEAR((b1 + b2) / 2, clipped.maxima_mean(), 1e-12);
        LOTFI_EXPECT_NEAR(b1, clipped.maxima_smallest(), 1e-12);
        LOTFI_EXPECT_NEAR(b2, clipped.maxima_largest(), 1e-12);
    }
}

LOTFI_TEST(pwl_right_triangle_closed_forms)
{
    // Triangle(0, 0, 1): a jump to 1 at x = 0, then linear down to 0 at x = 1.
    const piecewise_linear f = pwl_of(membership_function::triangle(0, 0, 1), 0, 1);
    LOTFI_EXPECT_NEAR(0.5, f.area(), 1e-15);
    LOTFI_EXPECT_NEAR(1.0 / 3, f.centroid(), 1e-15);
    LOTFI_EXPECT_NEAR(1 - std::sqrt(0.5), f.bisector(), 1e-15);
    LOTFI_EXPECT_EQ(0.0, f.maxima_mean());
    LOTFI_EXPECT_EQ(0.0, f.maxima_smallest());
    LOTFI_EXPECT_EQ(0.0, f.maxima_largest());
}

LOTFI_TEST(pwl_jump_at_domain_start)
{
    const piecewise_linear f = pwl_of(membership_function::triangle(0, 0, 5), 0, 10);
    LOTFI_EXPECT_NEAR(2.5, f.area(), 1e-15);
    LOTFI_EXPECT_NEAR(5.0 / 3, f.centroid(), 1e-14);
    LOTFI_EXPECT_EQ(1.0, f.evaluate(0));
    LOTFI_EXPECT_EQ(0.0, f.evaluate(-1e-12));
}

LOTFI_TEST(pwl_rectangle_jumps_on_both_sides)
{
    const piecewise_linear f = pwl_of(membership_function::rectangle(2, 4, 0.7), 0, 10);
    LOTFI_EXPECT_NEAR(1.4, f.area(), 1e-14);
    LOTFI_EXPECT_NEAR(3, f.centroid(), 1e-14);
    LOTFI_EXPECT_NEAR(3, f.bisector(), 1e-14);
    LOTFI_EXPECT_NEAR(3, f.maxima_mean(), 1e-14);
    LOTFI_EXPECT_EQ(2.0, f.maxima_smallest());
    LOTFI_EXPECT_EQ(4.0, f.maxima_largest());
    LOTFI_EXPECT_EQ(0.7, f.evaluate(2));
    LOTFI_EXPECT_EQ(0.7, f.evaluate(4));
    LOTFI_EXPECT_EQ(0.0, f.evaluate(4.000001));
}

LOTFI_TEST(pwl_bisector_on_zero_density_gap_returns_gap_midpoint)
{
    const piecewise_linear f = piecewise_linear::maximum(pwl_of(membership_function::triangle(0, 1, 2), 0, 10),
                                                         pwl_of(membership_function::triangle(8, 9, 10), 0, 10));
    LOTFI_EXPECT_NEAR(5, f.bisector(), 1e-12);
    LOTFI_EXPECT_NEAR(5, f.centroid(), 1e-12);
    LOTFI_EXPECT_NEAR(5, f.maxima_mean(), 1e-12);
    LOTFI_EXPECT_NEAR(1, f.maxima_smallest(), 1e-12);
    LOTFI_EXPECT_NEAR(9, f.maxima_largest(), 1e-12);
}

// Two lobes whose areas differ by a few ulps (as when one activation is 1 and the other 1 - 2^-53 from exp) are a tie:
// the bisector is the gap's midpoint, whichever lobe is the larger. Solving inside the larger lobe instead gave
// 5 - 1e-7, and a different number on a platform whose exp rounds the other way.
LOTFI_TEST(pwl_bisector_near_tie_next_to_a_gap_is_the_gap_midpoint)
{
    for (const double height : {1 - 4e-14, 1 + 4e-14, 1 - 2.220446049250313e-16})
    {
        const piecewise_linear gap = set_of({{0, 0}, {1, 1}, {2, 0}, {8, 0}, {9, height}, {10, 0}});
        LOTFI_EXPECT(gap.bisector() == 5.0);
    }

    for (const double height : {1 - 4e-14, 1 + 4e-14})
    {
        const piecewise_linear touching = set_of({{0, 0}, {1, 1}, {2, 0}, {3, height}, {4, 0}});
        LOTFI_EXPECT(touching.bisector() == 2.0);
    }

    // Clearly unequal lobes (1 and 0.9): half the area is reached on the falling edge, where 1 - (2 - x)^2 / 2 = 0.95.
    const piecewise_linear unequal = set_of({{0, 0}, {1, 1}, {2, 0}, {8, 0}, {9, 0.9}, {10, 0}});
    LOTFI_EXPECT_NEAR(2 - std::sqrt(0.1), unequal.bisector(), 1e-12);
}

LOTFI_TEST(pwl_maxima_plateaus_are_length_weighted)
{
    const piecewise_linear plateaus = set_of({{0, 0}, {1, 1}, {2, 1}, {4, 0}, {6, 1}, {9, 1}, {10, 0}});
    LOTFI_EXPECT_NEAR(((1.5 * 1) + (7.5 * 3)) / 4, plateaus.maxima_mean(), 1e-14);

    const piecewise_linear mixed = set_of({{0, 0}, {4, 1}, {6, 1}, {7, 0}, {9, 1}, {10, 0}});
    LOTFI_EXPECT_NEAR(5, mixed.maxima_mean(), 1e-14);
    LOTFI_EXPECT_EQ(4.0, mixed.maxima_smallest());
    LOTFI_EXPECT_EQ(9.0, mixed.maxima_largest());

    const piecewise_linear isolated = set_of({{0, 0}, {2, 1}, {5, 0}, {8, 1}, {10, 0}});
    LOTFI_EXPECT_NEAR(5, isolated.maxima_mean(), 1e-14);
}

LOTFI_TEST(pwl_maxima_use_relative_tolerance)
{
    const piecewise_linear almost_flat = set_of({{0, 0}, {1, 1}, {3, 1 - 1e-14}, {4, 0}});
    LOTFI_EXPECT_NEAR(2, almost_flat.maxima_mean(), 1e-14);
    const piecewise_linear clearly_lower = set_of({{0, 0}, {1, 1}, {3, 1 - 1e-9}, {4, 0}});
    LOTFI_EXPECT_NEAR(1, clearly_lower.maxima_mean(), 1e-14);
}

LOTFI_TEST(pwl_degenerate_sets_have_no_centroid)
{
    const piecewise_linear spike = set_of({{5, 0}, {5, 1}, {5, 0}});
    LOTFI_EXPECT_EQ(0.0, spike.area());
    LOTFI_EXPECT(std::isnan(spike.centroid()));
    LOTFI_EXPECT(std::isnan(spike.bisector()));

    // A zero-width spike has no area: no defuzzifier is defined (the maxima use the essential maximum).
    LOTFI_EXPECT(std::isnan(spike.maxima_mean()));
    LOTFI_EXPECT(std::isnan(spike.maxima_smallest()));
    LOTFI_EXPECT(std::isnan(spike.maxima_largest()));
    LOTFI_EXPECT_EQ(1.0, spike.evaluate(5));

    const piecewise_linear zero = pwl_of(membership_function::triangle(0, 5, 10), 0, 10).clip_at(0);
    LOTFI_EXPECT_EQ(0.0, zero.area());
    LOTFI_EXPECT(std::isnan(zero.centroid()));
    LOTFI_EXPECT(std::isnan(zero.maxima_mean()));
    LOTFI_EXPECT_EQ(std::size_t{2}, zero.size());
}

LOTFI_TEST(pwl_activation_one_is_identity_and_zero_is_zero)
{
    const piecewise_linear f = pwl_of(membership_function::trapezoid(1, 3, 6, 9), 0, 10);
    for (const piecewise_linear& g : {f.clip_at(1), f.scale(1), f.bounded_difference(1)})
    {
        LOTFI_EXPECT(f.xs() == g.xs());
        LOTFI_EXPECT(f.ys() == g.ys());
    }

    for (const piecewise_linear& g : {f.clip_at(0), f.scale(0), f.bounded_difference(0)})
    {
        LOTFI_EXPECT_EQ(0.0, g.area());
    }
}

LOTFI_TEST(pwl_nearly_parallel_segments_envelope_stays_accurate)
{
    const piecewise_linear f = set_of({{0, 0.5}, {1, 0.5 + 1e-15}});
    const piecewise_linear g = set_of({{0, 0.5 + 1e-16}, {1, 0.5}});
    const piecewise_linear envelope = piecewise_linear::maximum(f, g);
    for (double x = 0.0; x <= 1; x += 1.0 / 1024)
    {
        LOTFI_EXPECT_NEAR(lotfi::detail::max_of(f.evaluate(x), g.evaluate(x)), envelope.evaluate(x), 1e-15);
    }

    LOTFI_EXPECT_NEAR(0.5, envelope.area(), 1e-15);
    LOTFI_EXPECT_NEAR(0.5, envelope.centroid(), 1e-12);
}

LOTFI_TEST(pwl_coincident_breakpoints_do_not_grow_the_set)
{
    const piecewise_linear f = pwl_of(membership_function::triangle(0, 5, 10), 0, 10);
    const piecewise_linear envelope = piecewise_linear::maximum(f, f);
    LOTFI_EXPECT(f.xs() == envelope.xs());
    LOTFI_EXPECT(f.ys() == envelope.ys());
    const piecewise_linear sum = piecewise_linear::add(f, f);
    LOTFI_EXPECT_EQ(f.size(), sum.size());
    LOTFI_EXPECT_NEAR(2 * f.area(), sum.area(), 1e-14);
}

LOTFI_TEST(pwl_bounded_sum_clips_at_one)
{
    const piecewise_linear f = pwl_of(membership_function::triangle(0, 4, 8), 0, 10);
    const piecewise_linear g = pwl_of(membership_function::triangle(2, 6, 10), 0, 10);
    const piecewise_linear sum = piecewise_linear::bounded_sum(f, g);
    for (double x = 0.0; x <= 10; x += 0.01)
    {
        LOTFI_EXPECT_NEAR(lotfi::detail::min_of(1.0, f.evaluate(x) + g.evaluate(x)), sum.evaluate(x), 1e-14);
    }
}

LOTFI_TEST(pwl_far_from_origin_centroid_keeps_precision)
{
    const piecewise_linear f = set_of({{1e9, 0}, {1e9 + 1, 1}, {1e9 + 3, 0}});
    LOTFI_EXPECT_NEAR(1e9 + (4.0 / 3), f.centroid(), 1e-6);
    LOTFI_EXPECT_NEAR(1e9 + 3 - std::sqrt(3.0), f.bisector(), 1e-6);
}

LOTFI_TEST(pwl_create_validates_breakpoints)
{
    // Single values are built with the (count, value) constructor: GCC 12-14 report a false -Wstringop-overflow for
    // one-element initializer lists at -O3.
    const auto one = [](double value) { return std::vector<double>(1, value); };
    LOTFI_EXPECT(!piecewise_linear::create({}, {}));
    LOTFI_EXPECT(!piecewise_linear::create({1, 0}, {0, 1}));
    LOTFI_EXPECT(!piecewise_linear::create(one(0), one(-0.1)));
    LOTFI_EXPECT(!piecewise_linear::create(one(0), one(lotfi::detail::nan())));
    LOTFI_EXPECT(!piecewise_linear::create(one(inf), one(0)));
    LOTFI_EXPECT(!piecewise_linear::create({0, 1}, one(0)));
    LOTFI_EXPECT_TEXT("The x-coordinates must be non-decreasing, but x[1] = 0 < x[0] = 1.", piecewise_linear::create({1, 0}, {0, 1}).error().message);
}

LOTFI_TEST(pwl_buffer_grows_and_normalises)
{
    lotfi::detail::pwl_buffer buffer(4);
    for (int i = 0; i < 1000; ++i)
    {
        buffer.append(i, i % 2);
    }

    LOTFI_EXPECT_EQ(std::size_t{1000}, buffer.size());
    buffer.clear();
    buffer.append(0, 0);
    buffer.append(0, 0);
    buffer.append(1, 0);
    buffer.append(2, 0);
    buffer.append(3, 0);
    LOTFI_EXPECT((buffer.xs() == std::vector<double>{0.0, 3.0}));
}

LOTFI_TEST(pwl_random_sets_operations_are_pointwise_exact)
{
    std::mt19937_64 random(2024);
    std::uniform_real_distribution<double> unit(0.0, 1.0);
    for (int trial = 0; trial < 300; ++trial)
    {
        const piecewise_linear f = random_set(random, trial % 3 != 0);
        const piecewise_linear g = random_set(random, trial % 5 != 0);
        const double alpha = unit(random);
        const piecewise_linear envelope = piecewise_linear::maximum(f, g);
        const piecewise_linear sum = piecewise_linear::add(f, g);
        const piecewise_linear bounded = piecewise_linear::bounded_sum(f, g);
        const piecewise_linear clipped = f.clip_at(alpha);
        const piecewise_linear scaled = f.scale(alpha);
        const piecewise_linear lukasiewicz = f.bounded_difference(alpha);
        for (int i = 0; i < 2000; ++i)
        {
            const double x = (12 * unit(random)) - 1;
            const double fx = f.evaluate(x);
            const double gx = g.evaluate(x);
            LOTFI_EXPECT_NEAR(lotfi::detail::max_of(fx, gx), envelope.evaluate(x), 1e-12);
            LOTFI_EXPECT_NEAR(fx + gx, sum.evaluate(x), 1e-12);
            LOTFI_EXPECT_NEAR(lotfi::detail::min_of(1.0, fx + gx), bounded.evaluate(x), 1e-12);
            LOTFI_EXPECT_NEAR(lotfi::detail::min_of(alpha, fx), clipped.evaluate(x), 1e-12);
            LOTFI_EXPECT_NEAR(alpha * fx, scaled.evaluate(x), 1e-12);
            LOTFI_EXPECT_NEAR(lotfi::detail::max_of(0.0, fx + alpha - 1), lukasiewicz.evaluate(x), 1e-12);
        }
    }
}

LOTFI_TEST(pwl_random_sets_integrals_match_brute_force_sampling)
{
    std::mt19937_64 random(77);
    std::uniform_real_distribution<double> unit(0.0, 1.0);
    for (int trial = 0; trial < 12; ++trial)
    {
        const piecewise_linear f = piecewise_linear::maximum(random_set(random, true), random_set(random, trial % 2 == 0).clip_at(unit(random)));
        const double area = f.area();
        LOTFI_EXPECT_NEAR(reference_area(f, 0, 10), area, 1e-4 * area);
        LOTFI_EXPECT_NEAR(reference_centroid(f, 0, 10), f.centroid(), 1e-4);
        LOTFI_EXPECT_NEAR(reference_bisector(f, 0, 10), f.bisector(), 1e-4);
    }
}

LOTFI_TEST(pwl_random_sets_maxima_are_where_the_maximum_is_reached)
{
    std::mt19937_64 random(5);
    std::uniform_real_distribution<double> unit(0.0, 1.0);
    for (int trial = 0; trial < 100; ++trial)
    {
        // The essential maximum: one-sided limits of positive-width segments (point values at jumps do not count).
        const piecewise_linear f = piecewise_linear::maximum(random_set(random, true), random_set(random, false));
        double highest = 0.0;
        for (std::size_t k = 1; k < f.size(); ++k)
        {
            if (f.xs()[k] > f.xs()[k - 1])
            {
                highest = (std::max)(highest, (std::max)(f.ys()[k - 1], f.ys()[k]));
            }
        }

        const double threshold = highest * (1 - 1e-12);
        const double smallest = f.maxima_smallest();
        const double largest = f.maxima_largest();
        const double mean = f.maxima_mean();
        LOTFI_EXPECT(f.evaluate(smallest) >= threshold);
        LOTFI_EXPECT(f.evaluate(largest) >= threshold);
        LOTFI_EXPECT(mean >= smallest && mean <= largest);
        for (int i = 0; i < 2000; ++i)
        {
            const double x = 10 * unit(random);
            if (x < smallest || x > largest)
            {
                LOTFI_EXPECT(f.evaluate(x) < threshold);
            }
        }
    }
}

// ---------------------------------------------------------------------------------------------------------------------
// Regressions of the C# ExactPipelineRegressionTests at the set level: crossings and intersections that round onto a
// segment end, maxima over the essential supremum, denormal heights, restriction of sets that are zero outside.
// ---------------------------------------------------------------------------------------------------------------------

LOTFI_TEST(pwl_clip_at_a_tiny_level_is_a_plateau_not_a_scaled_triangle)
{
    for (const double alpha : {1e-17, 1e-30, 1e-300})
    {
        const piecewise_linear clipped = set_of({{0, 0}, {1, 1}, {10, 0}}).clip_at(alpha);
        LOTFI_EXPECT_NEAR(5, clipped.centroid(), 1e-12);
        LOTFI_EXPECT_NEAR(5, clipped.bisector(), 1e-12);
        LOTFI_EXPECT_EQ(alpha, clipped.evaluate(9.999999));
    }
}

LOTFI_TEST(pwl_clip_at_a_small_level_far_from_the_origin_is_a_plateau)
{
    const double cases[][2] = {{1e6, 1e-12}, {1e6, 1e-9}, {-3e9, 1e-7}};
    for (const auto& c : cases)
    {
        const double offset = c[0];
        const double alpha = c[1];
        const piecewise_linear clipped = pwl_of(membership_function::triangle(offset, offset + 1, offset + 10), offset, offset + 10).clip_at(alpha);
        LOTFI_EXPECT_NEAR(5, clipped.centroid() - offset, 1e-5);
        LOTFI_EXPECT_NEAR(alpha * 10, clipped.area(), alpha * 10 * 1e-5);
    }
}

LOTFI_TEST(pwl_bounded_difference_crossings_rounding_onto_segment_ends_are_kept)
{
    const double alpha = 1 - std::pow(2.0, -52);
    const piecewise_linear implied = pwl_of(membership_function::triangle(1e6, 1e6 + 1, 1e6 + 10), 1e6, 1e6 + 10).bounded_difference(alpha);
    LOTFI_EXPECT_NEAR(1e6 + (11.0 / 3), implied.centroid(), 1e-6);
    LOTFI_EXPECT_EQ(0.0, implied.evaluate(1e6));
}

LOTFI_TEST(pwl_max_intersections_rounding_onto_segment_ends_are_kept)
{
    // The lines cross a fraction 1e-12 into the segment, which rounds onto its start at this offset.
    const double x0 = 1e6;
    const piecewise_linear f = set_of({{x0, 1e-12}, {x0 + 1, 0}});
    const piecewise_linear g = set_of({{x0, 0}, {x0 + 1, 1 - 1e-12}});
    const piecewise_linear envelope = piecewise_linear::maximum(f, g);
    for (int i = 0; i <= 100; ++i)
    {
        const double x = x0 + (i / 100.0);
        LOTFI_EXPECT_NEAR(lotfi::detail::max_of(f.evaluate(x), g.evaluate(x)), envelope.evaluate(x), 1e-12);
    }
}

LOTFI_TEST(pwl_maxima_ignore_a_point_value_at_a_jump)
{
    const piecewise_linear sum = piecewise_linear::add(pwl_of(membership_function::rectangle(0, 2), 0, 10), pwl_of(membership_function::rectangle(2, 10), 0, 10));
    LOTFI_EXPECT_EQ(2.0, sum.evaluate(2));
    LOTFI_EXPECT_NEAR(5, sum.maxima_mean(), 1e-12);
    LOTFI_EXPECT_EQ(0.0, sum.maxima_smallest());
    LOTFI_EXPECT_EQ(10.0, sum.maxima_largest());
}

LOTFI_TEST(pwl_maxima_apex_and_ramp_top_still_count)
{
    LOTFI_EXPECT_EQ(5.0, set_of({{0, 0}, {5, 1}, {10, 0}}).maxima_mean());
    LOTFI_EXPECT_EQ(0.0, set_of({{0, 1}, {1, 0}}).maxima_mean());
    LOTFI_EXPECT_EQ(2.0, set_of({{0, 0}, {2, 1}, {2, 0.5}, {4, 0.5}}).maxima_largest());
    LOTFI_EXPECT(std::isnan(set_of({{5, 0}, {5, 1}, {5, 0}}).maxima_mean()));
    const std::vector<double> one(1, 1.0);
    LOTFI_EXPECT(std::isnan(piecewise_linear::create(one, one).value().maxima_smallest()));
}

LOTFI_TEST(pwl_tiny_scale_keeps_centroid_and_bisector)
{
    const piecewise_linear triangle = set_of({{0, 0}, {1, 1}, {10, 0}});
    for (const double alpha : {5e-324, 1e-320, 3e-310, 1e-200})
    {
        const piecewise_linear scaled = triangle.scale(alpha);
        LOTFI_EXPECT_NEAR(triangle.centroid(), scaled.centroid(), 1e-12);
        LOTFI_EXPECT_NEAR(triangle.bisector(), scaled.bisector(), 1e-12);
    }
}

LOTFI_TEST(pwl_binary_helpers_match_the_bit_patterns)
{
    using lotfi::detail::binary_exponent;
    using lotfi::detail::pow2;
    using lotfi::detail::scale_binary;
    LOTFI_EXPECT_EQ(1.0, pow2(0));
    LOTFI_EXPECT_EQ(std::ldexp(1.0, -1022), pow2(-1022));
    LOTFI_EXPECT_EQ(std::ldexp(1.0, 1023), pow2(1023));
    LOTFI_EXPECT_EQ(0x1p-500, pow2(-500));
    LOTFI_EXPECT_EQ(0, binary_exponent(1.0));
    LOTFI_EXPECT_EQ(-1, binary_exponent(0.75));
    LOTFI_EXPECT_EQ(1023, binary_exponent(lotfi::detail::double_from_bits(0x7FEFFFFFFFFFFFFFULL)));
    LOTFI_EXPECT_EQ(-1074, binary_exponent(5e-324));
    LOTFI_EXPECT_EQ(-1023, binary_exponent(std::ldexp(1.0, -1023)));
    LOTFI_EXPECT_EQ(-1022, binary_exponent(std::ldexp(1.5, -1022)));
    for (const double x : {5e-324, 1e-320, 3e-310, 1e-200, 0.3})
    {
        const int exponent = -binary_exponent(x);
        LOTFI_EXPECT_EQ(std::ldexp(x, exponent), scale_binary(x, exponent));
        LOTFI_EXPECT(scale_binary(x, exponent) >= 1.0 && scale_binary(x, exponent) < 2.0);
    }
}

LOTFI_TEST(pwl_restrict_reads_sets_that_are_zero_outside)
{
    // (-10, 0) (-5, 1) (5, 0) on [0, 10]: 0.5 at 0, falling to 0 at 5, zero beyond (not the last y continued).
    const piecewise_linear left = set_of({{-10, 0}, {-5, 1}, {5, 0}});
    lotfi::detail::pwl_buffer buffer(16);
    lotfi::detail::restrict_to(left.view(), 0, 10, buffer, true);
    const piecewise_linear restricted = piecewise_linear::from_buffer(buffer);
    LOTFI_EXPECT_EQ(0.0, restricted.xs().front());
    LOTFI_EXPECT_EQ(10.0, restricted.xs().back());
    LOTFI_EXPECT_NEAR(0.5, restricted.evaluate(0), 1e-15);
    LOTFI_EXPECT_NEAR(0.25, restricted.evaluate(2.5), 1e-15);
    LOTFI_EXPECT_EQ(0.0, restricted.evaluate(7));

    // (2, 1) (4, 1): zero outside, so 0 at 1 and 9; continued constantly it would be 1 there.
    const piecewise_linear plateau = set_of({{2, 1}, {4, 1}});
    lotfi::detail::restrict_to(plateau.view(), 0, 10, buffer, true);
    const piecewise_linear zero_outside = piecewise_linear::from_buffer(buffer);
    LOTFI_EXPECT_EQ(0.0, zero_outside.evaluate(1));
    LOTFI_EXPECT_EQ(1.0, zero_outside.evaluate(3));
    LOTFI_EXPECT_EQ(0.0, zero_outside.evaluate(9));
    LOTFI_EXPECT_NEAR(2.0, zero_outside.area(), 1e-15);
    lotfi::detail::restrict_to(plateau.view(), 0, 10, buffer);
    const piecewise_linear continued = piecewise_linear::from_buffer(buffer);
    LOTFI_EXPECT_EQ(1.0, continued.evaluate(1));
    LOTFI_EXPECT_NEAR(10.0, continued.area(), 1e-15);
}
