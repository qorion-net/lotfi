// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi
//
// Ports of the C# regression tests written after the independent review of the reference implementation:
// ExactPipelineRegressionTests (degrees above 1, BoundedSum and BoundedDifference, maxima over the essential supremum,
// denormal activations), AdaptiveInterpolationTests (SPEC section 2.4), StackSafetyTests (nesting cap, chains of
// 100 000 propositions) and ApiRegressionTests (NaN inputs in explanations, -0 weights). The C# tests that rely on
// custom membership functions or custom norms have no C++ counterpart (the C++ runtime reads .fll models only); their
// substance is covered with built-in terms and norms.

#include <algorithm>
#include <cmath>
#include <cstddef>
#include <random>
#include <string>
#include <utility>
#include <vector>

#include <lotfi/lotfi.hpp>

#include "framework.hpp"
#include "support.hpp"

namespace
{
using lotfi::membership_function;
using lotfi::detail::format_number;

// ---------------------------------------------------------------------------------------------------------------------
// Brute-force references (the C# Reference helpers): midpoint sums over n samples, independent of the library's algebra.
// ---------------------------------------------------------------------------------------------------------------------

template <class Function>
double reference_area(const Function& f, double minimum, double maximum, int n)
{
    const double h = (maximum - minimum) / n;
    double sum = 0.0;
    for (int i = 0; i < n; ++i)
    {
        sum += f(minimum + ((i + 0.5) * h));
    }

    return sum * h;
}

template <class Function>
double reference_centroid(const Function& f, double minimum, double maximum, int n)
{
    const double h = (maximum - minimum) / n;
    double moment = 0.0;
    double mass = 0.0;
    for (int i = 0; i < n; ++i)
    {
        const double x = minimum + ((i + 0.5) * h);
        const double y = f(x);
        moment += x * y;
        mass += y;
    }

    return moment / mass;
}

template <class Function>
double reference_bisector(const Function& f, double minimum, double maximum, int n)
{
    const double h = (maximum - minimum) / n;
    std::vector<double> values(static_cast<std::size_t>(n));
    double total = 0.0;
    for (int i = 0; i < n; ++i)
    {
        values[static_cast<std::size_t>(i)] = f(minimum + ((i + 0.5) * h));
        total += values[static_cast<std::size_t>(i)];
    }

    double cumulative = 0.0;
    for (int i = 0; i < n; ++i)
    {
        const double value = values[static_cast<std::size_t>(i)];
        if (cumulative + value >= total / 2)
        {
            // Interpolate inside the sample cell for sub-cell accuracy.
            const double fraction = value > 0 ? ((total / 2) - cumulative) / value : 0.5;
            return minimum + ((i + fraction) * h);
        }

        cumulative += value;
    }

    return maximum;
}

/// A Mamdani model with one input <c>x</c> in [0, 1] (<c>up</c> = Ramp 0 1 [height]), one output <c>y</c> and the
/// given terms and rules (the C# FuzzySystem.Mamdani() builder defaults: Minimum, Maximum, default = middle of the range).
std::string mamdani(const std::string& output_terms, const std::string& rules, const std::string& defuzzifier = "Centroid",
                    const std::string& implication = "Minimum", const std::string& aggregation = "Maximum", const std::string& input_terms = " term: up Ramp 0 1\n",
                    double minimum = 0.0, double maximum = 10.0)
{
    return "InputVariable: x\n range: 0 1\n" + input_terms + "OutputVariable: y\n range: " + format_number(minimum) + " " + format_number(maximum)
        + "\n aggregation: " + aggregation + "\n defuzzifier: " + defuzzifier + "\n default: " + format_number(0.5 * (minimum + maximum)) + "\n"
        + output_terms + "RuleBlock: r\n conjunction: Minimum\n disjunction: Maximum\n implication: " + implication + "\n activation: General\n" + rules;
}

double evaluate_one(const std::string& model, const lotfi::integration& scheme, double x)
{
    const auto system = lotfi_test::load(model, {scheme});
    return system ? system->evaluate({x})[0] : lotfi::detail::nan();
}

/// <c>if x is a and (x is b and (... ))</c> nested <paramref name="depth"/> times: <c>if ((...(x is a)...)) then y is t</c>.
std::string nested(int depth)
{
    return "if " + std::string(static_cast<std::size_t>(depth), '(') + "x is a" + std::string(static_cast<std::size_t>(depth), ')') + " then y is t";
}

std::string chain(int count, const std::string& connective)
{
    std::string text = "if x is a";
    text.reserve(static_cast<std::size_t>(count) * (connective.size() + 8) + 32);
    for (int i = 1; i < count; ++i)
    {
        text += ' ';
        text += connective;
        text += i % 2 == 0 ? " x is a" : " x is b";
    }

    return text + " then y is t";
}

/// The StackSafetyTests builder: x in [0, 1] with a = Ramp 0 1 and b = Ramp 1 0, y with Triangle t 0 0.5 1.
std::string stack_model(const std::string& rule, const std::string& conjunction = "Minimum", const std::string& disjunction = "Maximum")
{
    return "InputVariable: x\n range: 0 1\n term: a Ramp 0 1\n term: b Ramp 1 0\n"
           "OutputVariable: y\n range: 0 1\n aggregation: Maximum\n defuzzifier: Centroid\n default: 0.5\n term: t Triangle 0 0.5 1\n"
           "RuleBlock: r\n conjunction: "
        + conjunction + "\n disjunction: " + disjunction + "\n implication: Minimum\n activation: General\n rule: " + rule + "\n";
}

// The AdaptiveInterpolationTests shapes: narrow, wide and offset terms.
struct shape
{
    membership_function function;
    double minimum;
    double maximum;
};

std::vector<shape> interpolation_shapes()
{
    return {
        {membership_function::gaussian(20, 0.02).value(), 0, 100},
        {membership_function::gaussian(1000003, 0.0001).value(), 1e6, 1e6 + 10},
        {membership_function::gaussian(0, 1.5).value(), 0, 10},
        {membership_function::gaussian(50, 30).value(), 0, 100},
        {membership_function::bell(30, 0.05, 2).value(), 0, 100},
        {membership_function::bell(5, 1.2, 20).value(), 0, 10},
        {membership_function::bell(-2999995, 0.3, 3).value(), -3e6, -3e6 + 10},
        {membership_function::sigmoid(5, 1000).value(), 0, 10},
        {membership_function::sigmoid(50, -0.12).value(), 0, 100},
        {membership_function::sigmoid(-299998, 40).value(), -3e5, -3e5 + 10},
        {membership_function::sigmoid_difference(2, 30, -30, 2.5).value(), 0, 10},
        {membership_function::spike(5, 0.01).value(), 0, 10},
        {membership_function::cosine(5, 0.1).value(), 0, 10},
    };
}
} // namespace

// ---------------------------------------------------------------------------------------------------------------------
// ExactPipelineRegressionTests
// ---------------------------------------------------------------------------------------------------------------------

LOTFI_TEST(regression_far_tail_activations_follow_the_reference)
{
    const auto system = lotfi_test::load("InputVariable: x\n range: 0 100\n term: lo Gaussian 0 5\n term: hi Gaussian 100 5\n"
                                         "OutputVariable: y\n range: 0 100\n aggregation: Maximum\n defuzzifier: Centroid\n default: 50\n"
                                         " term: small Triangle 0 20 40\n term: large Triangle 60 80 100\n"
                                         "RuleBlock: r\n conjunction: Minimum\n disjunction: Maximum\n implication: Minimum\n"
                                         " rule: if x is lo then y is small\n rule: if x is hi then y is large\n",
                                         {lotfi::integration::automatic()});
    LOTFI_EXPECT(system.has_value());
    if (!system)
    {
        return;
    }

    const auto lo = membership_function::gaussian(0, 5).value();
    const auto hi = membership_function::gaussian(100, 5).value();
    const auto small = membership_function::triangle(0, 20, 40).value();
    const auto large = membership_function::triangle(60, 80, 100).value();
    for (const double x : {30.0, 40.0, 45.0, 49.0, 50.5, 55.0, 62.0, 70.0})
    {
        const double a1 = lo.evaluate(x);
        const double a2 = hi.evaluate(x);
        const auto set = [&](double y) { return lotfi::detail::max_of(lotfi::detail::min_of(a1, small.evaluate(y)), lotfi::detail::min_of(a2, large.evaluate(y))); };
        LOTFI_EXPECT_NEAR(reference_centroid(set, 0, 100, 1000000), system->evaluate({x})[0], 1e-5);
    }
}

LOTFI_TEST(regression_bounded_sum_clips_the_first_implied_set_at_one)
{
    const std::string model = mamdani(" term: t Triangle 0 2 10 2\n", " rule: if x is up then y is t\n", "Centroid", "AlgebraicProduct", "BoundedSum");

    // min(1, 0 + 2 mu): the trapezoid (0, 0) (1, 1) (6, 1) (10, 0).
    std::vector<double> xs{0, 1, 6, 10};
    std::vector<double> ys{0, 1, 1, 0};
    const double expected = lotfi::piecewise_linear::create(xs, ys).value().centroid();
    LOTFI_EXPECT_NEAR(13.0 / 3, expected, 1e-12);
    LOTFI_EXPECT_NEAR(expected, evaluate_one(model, lotfi::integration::exact(), 1.0), 1e-12);
    LOTFI_EXPECT_NEAR(expected, evaluate_one(model, lotfi::integration::midpoint(20000), 1.0), 1e-6);
}

LOTFI_TEST(regression_bounded_difference_activation_above_one_lifts_the_whole_range)
{
    const std::string model = mamdani(" term: t Triangle 1 2 3\n", " rule: if x is up then y is t\n", "Centroid", "BoundedDifference", "Maximum",
                                      " term: up Ramp 0 1 2\n");

    // max(0, mu + 2 - 1) = mu + 1 on [0, 10]: area 11, first moment 50 + 2.
    LOTFI_EXPECT_NEAR(52.0 / 11, evaluate_one(model, lotfi::integration::exact(), 1.0), 1e-12);
    LOTFI_EXPECT_NEAR(52.0 / 11, evaluate_one(model, lotfi::integration::midpoint(20000), 1.0), 1e-6);
}

LOTFI_TEST(regression_degrees_above_one_exact_matches_brute_force)
{
    // Random systems with heights up to 2, UnboundedSum disjunction and activations above 1, exact against brute force
    // (the FuzzyLite semantics: aggregation(accumulated, implication(alpha, mu)) from the zero set, in rule order). The
    // activations come from explain(); what is under test is implication, aggregation and defuzzification.
    const char* implications[] = {"Minimum", "AlgebraicProduct", "BoundedDifference"};
    const char* aggregations[] = {"Maximum", "BoundedSum", "UnboundedSum"};
    std::mt19937_64 random(20261129);
    std::uniform_real_distribution<double> unit(0.0, 1.0);

    // Every draw is its own statement, so the systems do not depend on the evaluation order of operands.
    const auto height = [&]() { return format_number(0.2 + (1.8 * unit(random))); };
    const auto above = [&]() { return format_number(1 + unit(random)); };
    for (const char* implication_name : implications)
    {
        for (const char* aggregation_name : aggregations)
        {
            const lotfi::tnorm implication = *lotfi::tnorm_from_name(implication_name);
            const lotfi::snorm aggregation = *lotfi::snorm_from_name(aggregation_name);
            int above_one = 0;
            for (int trial = 0; trial < 5; ++trial)
            {
                std::string text = "InputVariable: a\n range: 0 1\n term: up Ramp 0 1 ";
                text += above();
                text += "\n term: down Ramp 1 0 ";
                text += height();
                text += "\n term: mid Triangle 0 0.5 1 ";
                text += above();
                text += "\nInputVariable: b\n range: 0 1\n term: up Ramp 0 1 ";
                text += height();
                text += "\n term: down Ramp 1 0 ";
                text += above();
                text += "\n term: mid Triangle 0 0.5 1 ";
                text += height();
                text += "\n";
                std::vector<membership_function> functions;
                std::string terms;
                for (int t = 0; t < 4; ++t)
                {
                    const double a = (14 * unit(random)) - 2;
                    const double width = 1 + (5 * unit(random));
                    const double h = 0.2 + (1.8 * unit(random));
                    const double peak = a + (width * unit(random));
                    membership_function function = t % 3 == 0 ? membership_function::triangle(a, peak, a + width, h).value()
                        : t % 3 == 1                           ? membership_function::trapezoid(a, a + (0.3 * width), a + (0.6 * width), a + width, h).value()
                                                               : membership_function::rectangle(a, a + width, h).value();
                    terms += " term: t" + std::to_string(t) + " " + function.to_string() + "\n";
                    functions.push_back(std::move(function));
                }

                for (const char* output : {"y", "z"})
                {
                    text += "OutputVariable: " + std::string(output) + "\n range: 0 10\n aggregation: " + aggregation_name + "\n defuzzifier: "
                        + (std::string(output) == "y" ? "Centroid" : "Bisector") + "\n default: 5\n" + terms;
                }

                text += "RuleBlock: r\n conjunction: Minimum\n disjunction: UnboundedSum\n implication: " + std::string(implication_name) + "\n activation: General\n";
                const char* names[] = {"up", "down", "mid"};
                std::vector<std::size_t> rule_terms;
                for (int r = 0; r < 6; ++r)
                {
                    const auto proposition = [&](const char* variable) {
                        std::string text_of = std::string(variable) + " is ";
                        text_of += random() % 4 == 0 ? "very " : "";
                        text_of += names[random() % 3];
                        return text_of;
                    };

                    const auto form = random() % 3;
                    std::string antecedent = proposition("a");
                    if (form == 1)
                    {
                        antecedent += " or ";
                        antecedent += proposition("b");
                    }
                    else if (form == 2)
                    {
                        antecedent += " and ";
                        antecedent += proposition("b");
                        antecedent += " or ";
                        antecedent += proposition("b");
                    }

                    const std::size_t term = static_cast<std::size_t>(random() % 4);
                    rule_terms.push_back(term);
                    const double weight = std::round((0.4 + (0.6 * unit(random))) * 1000) / 1000;
                    text += " rule: if " + antecedent + " then y is t" + std::to_string(term) + " and z is t" + std::to_string(term) + " with " + format_number(weight)
                        + "\n";
                }

                const auto system = lotfi_test::load(text, {lotfi::integration::exact()});
                if (!system)
                {
                    continue;
                }

                for (int point = 0; point < 3; ++point)
                {
                    const double first = unit(random);
                    const double second = unit(random);
                    const std::vector<double> inputs{first, second};
                    const auto explained = system->explain(inputs);
                    LOTFI_EXPECT(explained.has_value());
                    if (!explained)
                    {
                        continue;
                    }

                    bool any = false;
                    for (const auto& rule : explained->rules)
                    {
                        above_one += rule.activation > 1 ? 1 : 0;
                        any = any || rule.activation > 0;
                    }

                    const auto set = [&](double x) {
                        double accumulated = 0.0;
                        for (std::size_t r = 0; r < rule_terms.size(); ++r)
                        {
                            const double activation = explained->rules[r].activation;
                            if (activation > 0)
                            {
                                accumulated = lotfi::compute(aggregation, accumulated, lotfi::compute(implication, activation, functions[rule_terms[r]].evaluate(x)));
                            }
                        }

                        return accumulated;
                    };

                    if (!any)
                    {
                        LOTFI_EXPECT_EQ(5.0, explained->outputs[0]);
                        continue;
                    }

                    if (reference_area(set, 0, 10, 200000) == 0)
                    {
                        // The sampled reference cannot see a sliver of positive membership; nothing to compare.
                        continue;
                    }

                    LOTFI_EXPECT_NEAR(reference_centroid(set, 0, 10, 200000), explained->outputs[0], 1e-4);
                    const double bisector = reference_bisector(set, 0, 10, 200000);
                    if (set(bisector) > 0)
                    {
                        LOTFI_EXPECT_NEAR(bisector, explained->outputs[1], 2e-3);
                    }
                }
            }

            if (above_one <= 10)
            {
                ::lotfi_test::report_failure(__FILE__, __LINE__,
                                             std::string(implication_name) + "/" + aggregation_name + ": only " + std::to_string(above_one) + " activations above 1");
            }
        }
    }
}

LOTFI_TEST(regression_maxima_of_an_unbounded_sum_of_adjacent_rectangles_agree_with_sampling)
{
    const auto model = [](const char* defuzzifier) {
        return mamdani(" term: a Rectangle 0 2\n term: b Rectangle 2 10\n", " rule: if x is up then y is a\n rule: if x is up then y is b\n", defuzzifier,
                       "Minimum", "UnboundedSum");
    };

    LOTFI_EXPECT_NEAR(5, evaluate_one(model("MeanOfMaximum"), lotfi::integration::exact(), 1.0), 1e-12);
    LOTFI_EXPECT_NEAR(5, evaluate_one(model("MeanOfMaximum"), lotfi::integration::midpoint(1000), 1.0), 1e-9);
    LOTFI_EXPECT_EQ(0.0, evaluate_one(model("SmallestOfMaximum"), lotfi::integration::exact(), 1.0));
    LOTFI_EXPECT_EQ(10.0, evaluate_one(model("LargestOfMaximum"), lotfi::integration::exact(), 1.0));
}

LOTFI_TEST(regression_maxima_ignore_a_zero_width_spike)
{
    const auto model = [](const char* defuzzifier) {
        return mamdani(" term: spike Triangle 2 2 2\n term: wide Triangle 4 6 8\n", " rule: if x is up then y is spike\n rule: if x is down then y is wide\n",
                       defuzzifier, "Minimum", "Maximum", " term: up Ramp 0 1\n term: down Ramp 1 0\n");
    };

    // x = 0.6: the spike reaches 0.6 at a single point; the wide term is clipped at 0.4 on [4.8, 7.2].
    LOTFI_EXPECT_NEAR(7.2, evaluate_one(model("LargestOfMaximum"), lotfi::integration::exact(), 0.6), 1e-12);
    LOTFI_EXPECT_NEAR(4.8, evaluate_one(model("SmallestOfMaximum"), lotfi::integration::exact(), 0.6), 1e-12);
    LOTFI_EXPECT_NEAR(6, evaluate_one(model("MeanOfMaximum"), lotfi::integration::exact(), 0.6), 1e-12);

    // Only the spike fired: no area, so the default.
    LOTFI_EXPECT_EQ(5.0, evaluate_one(model("LargestOfMaximum"), lotfi::integration::exact(), 1.0));
}

LOTFI_TEST(regression_maxima_are_discontinuous_in_the_activations_by_design)
{
    const auto system = lotfi_test::load("InputVariable: a\n range: 0 1\n term: up Ramp 0 1\nInputVariable: b\n range: 0 1\n term: up Ramp 0 1\n"
                                         "OutputVariable: y\n range: 0 10\n aggregation: Maximum\n defuzzifier: MeanOfMaximum\n default: 5\n"
                                         " term: left Rectangle 0 2\n term: right Rectangle 8 10\n"
                                         "RuleBlock: r\n conjunction: Minimum\n disjunction: Maximum\n implication: Minimum\n"
                                         " rule: if a is up then y is left\n rule: if b is up then y is right\n",
                                         {lotfi::integration::exact()});
    LOTFI_EXPECT(system.has_value());
    if (system)
    {
        // Plateaus within the relative tolerance 1e-12 of the maximum count as maxima; just below it, one plateau wins.
        LOTFI_EXPECT_NEAR(5, system->evaluate({1.0, 1.0})[0], 1e-12);
        LOTFI_EXPECT_NEAR(5, system->evaluate({1 - 1e-16, 1.0})[0], 1e-12);
        LOTFI_EXPECT_NEAR(9, system->evaluate({1 - 1e-9, 1.0})[0], 1e-12);
    }
}

LOTFI_TEST(regression_denormal_activation_still_fires)
{
    const std::pair<const char*, double> cases[] = {{"AlgebraicProduct", 11.0 / 3}, {"Minimum", 5.0}};
    for (const auto& c : cases)
    {
        const auto system = lotfi_test::load(mamdani(" term: t Triangle 0 1 10\n", " rule: if x is up then y is t\n", "Centroid", c.first), {lotfi::integration::exact()});
        LOTFI_EXPECT(system.has_value());
        if (!system)
        {
            continue;
        }

        for (const double x : {5e-324, 2e-322, 1e-315})
        {
            const auto explained = system->explain({x});
            LOTFI_EXPECT(explained.has_value() && explained->rules[0].activation > 0);
            LOTFI_EXPECT_NEAR(c.second, system->evaluate({x})[0], 1e-9);
        }
    }
}

// ---------------------------------------------------------------------------------------------------------------------
// AdaptiveInterpolationTests
// ---------------------------------------------------------------------------------------------------------------------

LOTFI_TEST(regression_narrow_and_wide_gaussians_are_both_resolved)
{
    const std::string model = mamdani(" term: a Gaussian 20 0.02\n term: b Gaussian 80 0.2\n", " rule: if x is up then y is a\n rule: if x is up then y is b\n",
                                      "Centroid", "Minimum", "Maximum", " term: up Ramp 0 1\n", 0, 100);

    // Two disjoint Gaussians: the centroid is the area-weighted mean of the centres, (20 0.02 + 80 0.2) / 0.22.
    LOTFI_EXPECT_NEAR(820.0 / 11, evaluate_one(model, lotfi::integration::automatic(), 1.0), 1e-5);
}

LOTFI_TEST(regression_interpolant_stays_within_the_tolerance_of_the_term_height)
{
    const double tolerance = std::ldexp(1.0, -18);
    for (const shape& s : interpolation_shapes())
    {
        const auto interpolated = lotfi::detail::adaptive_interpolation::interpolate(s.function, s.minimum, s.maximum);
        LOTFI_EXPECT(interpolated.has_value());
        if (!interpolated)
        {
            continue;
        }

        const lotfi::piecewise_linear& set = interpolated.value();
        LOTFI_EXPECT(set.size() - 1 >= 64 && set.size() - 1 <= 1500);
        LOTFI_EXPECT_EQ(s.minimum, set.xs().front());
        LOTFI_EXPECT_EQ(s.maximum, set.xs().back());
        double worst = 0.0;
        double height = 0.0;
        constexpr int n = 1000000;
        for (int i = 0; i <= n; ++i)
        {
            const double x = s.minimum + ((s.maximum - s.minimum) * i / n);
            const double y = s.function.evaluate(x);
            height = (std::max)(height, y);
            worst = (std::max)(worst, std::fabs(set.evaluate(x) - y));
        }

        if (!(worst <= 1.1 * tolerance * height))
        {
            ::lotfi_test::report_failure(__FILE__, __LINE__,
                                         s.function.to_string() + ": max error " + ::lotfi_test::show(worst / height) + " height with "
                                             + std::to_string(set.size() - 1) + " segments");
        }
    }
}

LOTFI_TEST(regression_auto_matches_brute_force_at_several_widths_and_offsets)
{
    for (const shape& s : interpolation_shapes())
    {
        const double range = s.maximum - s.minimum;
        const std::string term = " term: t " + s.function.to_string() + "\n";
        const std::string rule = " rule: if x is up then y is t\n";
        const auto centroid = lotfi_test::load(mamdani(term, rule, "Centroid", "Minimum", "Maximum", " term: up Ramp 0 1\n", s.minimum, s.maximum),
                                               {lotfi::integration::automatic()});
        const auto bisector = lotfi_test::load(mamdani(term, rule, "Bisector", "Minimum", "Maximum", " term: up Ramp 0 1\n", s.minimum, s.maximum),
                                               {lotfi::integration::automatic()});
        LOTFI_EXPECT(centroid && bisector);
        if (!(centroid && bisector))
        {
            continue;
        }

        for (const double activation : {1.0, 0.35})
        {
            const auto clipped = [&](double x) { return lotfi::detail::min_of(activation, s.function.evaluate(x)); };
            LOTFI_EXPECT_NEAR(reference_centroid(clipped, s.minimum, s.maximum, 4000000), centroid->evaluate({activation})[0], 2e-6 * range);
            LOTFI_EXPECT_NEAR(reference_bisector(clipped, s.minimum, s.maximum, 2000000), bisector->evaluate({activation})[0], 5e-6 * range);
        }
    }
}

LOTFI_TEST(regression_interpolant_is_deterministic_and_pinned)
{
    const auto gaussian = membership_function::gaussian(5, 1.5).value();
    const auto first = lotfi::detail::adaptive_interpolation::interpolate(gaussian, 0, 10);
    const auto second = lotfi::detail::adaptive_interpolation::interpolate(gaussian, 0, 10);
    LOTFI_EXPECT(first && second);
    if (!(first && second))
    {
        return;
    }

    LOTFI_EXPECT(first.value().xs() == second.value().xs());
    LOTFI_EXPECT(first.value().ys() == second.value().ys());

    // Pins the procedure of SPEC section 2.4 (the C# test asserts the same breakpoints).
    const std::vector<double>& xs = first.value().xs();
    LOTFI_EXPECT_EQ(std::size_t{1001}, xs.size());
    LOTFI_EXPECT_EQ(0.0, xs.front());
    LOTFI_EXPECT(std::find(xs.begin(), xs.end(), 5.0) != xs.end());
    LOTFI_EXPECT(std::find(xs.begin(), xs.end(), 3.5) != xs.end());
    LOTFI_EXPECT(std::find(xs.begin(), xs.end(), 6.5) != xs.end());
}

LOTFI_TEST(regression_characteristic_points_follow_spec_2_4)
{
    const auto points = [](const lotfi::result<membership_function>& function) {
        std::vector<double> values = function.value().characteristic_points();
        std::sort(values.begin(), values.end());
        return values;
    };

    LOTFI_EXPECT((points(membership_function::gaussian(5, 1.5)) == std::vector<double>{3.5, 5, 6.5}));
    LOTFI_EXPECT((points(membership_function::gaussian_product(2, 1, 6, 2)) == std::vector<double>{1, 2, 6, 8}));
    LOTFI_EXPECT((points(membership_function::bell(5, -2, 3)) == std::vector<double>{3, 5, 7}));
    LOTFI_EXPECT((points(membership_function::sigmoid(5, -4)) == std::vector<double>{4.5, 5, 5.5}));
    LOTFI_EXPECT((points(membership_function::sigmoid(5, 0)) == std::vector<double>(1, 5.0)));
    LOTFI_EXPECT((points(membership_function::sigmoid_difference(2, 4, -2, 8)) == std::vector<double>{1.5, 2, 2.5, 7, 8, 9}));
    LOTFI_EXPECT((points(membership_function::sigmoid_product(2, 4, -2, 8)) == std::vector<double>{1.5, 2, 2.5, 7, 8, 9}));
    LOTFI_EXPECT((points(membership_function::s_shape(2, 6)) == std::vector<double>{2, 4, 6}));
    LOTFI_EXPECT((points(membership_function::z_shape(2, 6)) == std::vector<double>{2, 4, 6}));
    LOTFI_EXPECT((points(membership_function::pi_shape(0, 2, 6, 10)) == std::vector<double>{0, 1, 2, 6, 8, 10}));
    LOTFI_EXPECT((points(membership_function::cosine(5, 4)) == std::vector<double>{3, 4, 5, 6, 7}));
    LOTFI_EXPECT((points(membership_function::concave(5, 8)) == std::vector<double>{5, 8}));
    LOTFI_EXPECT((points(membership_function::spike(5, -10)) == std::vector<double>{4, 5, 6}));
    LOTFI_EXPECT(points(membership_function::triangle(0, 5, 10)).empty());
}

LOTFI_TEST(regression_interpolation_rejects_invalid_domains)
{
    // The seeds compute (max - min) i / 64 for i < 64: a width whose 63-fold overflows would give infinite or NaN seeds,
    // so the domain is rejected up front. (The C# library builds such a system, and every evaluation then returns the
    // default: reported upstream.)
    const auto gaussian = membership_function::gaussian(0, 1).value();
    LOTFI_EXPECT(!lotfi::detail::adaptive_interpolation::interpolate(gaussian, 1, 1));
    LOTFI_EXPECT(!lotfi::detail::adaptive_interpolation::interpolate(gaussian, -1e308, 1e308));
    LOTFI_EXPECT(!lotfi::detail::adaptive_interpolation::interpolate(gaussian, -1e307, 1e307));
    LOTFI_EXPECT(!lotfi::detail::adaptive_interpolation::interpolate(gaussian, 0, lotfi::detail::infinity()));
    LOTFI_EXPECT_CONTAINS("cannot be interpolated: it must be finite with min < max and 63 (max - min) finite.",
                          lotfi::detail::adaptive_interpolation::interpolate(gaussian, -1e307, 1e307).error().message);
    LOTFI_EXPECT(lotfi::detail::adaptive_interpolation::interpolate(gaussian, -1e306, 1e306).has_value());
    LOTFI_EXPECT(lotfi::detail::adaptive_interpolation::interpolate(gaussian, 0, 2.8e306).has_value());
    LOTFI_EXPECT(!lotfi::detail::adaptive_interpolation::interpolate(gaussian, 0, 2.9e306));
}

// ---------------------------------------------------------------------------------------------------------------------
// StackSafetyTests: the nesting cap and chains of 100 000 propositions, parsed, resolved, compiled and evaluated without
// recursion proportional to their length.
// ---------------------------------------------------------------------------------------------------------------------

LOTFI_TEST(regression_parentheses_nested_beyond_the_cap_are_a_syntax_error_at_the_offending_parenthesis)
{
    static_assert(lotfi::detail::rule_parser::max_nesting == 64, "the C# Expression.MaxNesting");
    const auto deepest = lotfi_test::load(stack_model(nested(64)));
    LOTFI_EXPECT(deepest.has_value());
    if (deepest)
    {
        LOTFI_EXPECT_EQ(0.25, deepest->explain({0.25})->rules[0].antecedent_degree);
    }

    // " rule: " precedes the rule on its line: the 65th '(' is at column 8 + 3 + 65 - 1.
    for (const int depth : {65, 2000})
    {
        const auto failed = lotfi::read_fll(stack_model(nested(depth)));
        LOTFI_EXPECT(!failed);
        if (!failed)
        {
            LOTFI_EXPECT_EQ(7 + 4 + 64, failed.error().column);
            LOTFI_EXPECT_CONTAINS("Rule 1, column 75: parentheses are nested more than 64 levels deep", failed.error().message);
        }
    }
}

LOTFI_TEST(regression_long_text_chains_build_evaluate_and_keep_the_left_fold)
{
    constexpr int long_chain = 100000;
    const std::pair<const char*, const char*> norms[] = {{"AlgebraicProduct", "AlgebraicSum"}, {"Minimum", "Maximum"}, {"EinsteinProduct", "EinsteinSum"}};
    for (const auto& pair : norms)
    {
        const lotfi::tnorm conjunction = *lotfi::tnorm_from_name(pair.first);
        const lotfi::snorm disjunction = *lotfi::snorm_from_name(pair.second);
        for (const char* connective : {"and", "or"})
        {
            const std::string rule = chain(long_chain, connective);
            const auto system = lotfi_test::load(stack_model(rule, pair.first, pair.second));
            LOTFI_EXPECT(system.has_value());
            if (!system)
            {
                continue;
            }

            LOTFI_EXPECT(system->rules()[0] == rule);
            for (const double x : {0.2, 0.7})
            {
                const double a = membership_function::ramp(0, 1).value().evaluate(x);
                const double b = membership_function::ramp(1, 0).value().evaluate(x);
                double expected = a;
                for (int i = 1; i < long_chain; ++i)
                {
                    const double next = i % 2 == 0 ? a : b;
                    expected = std::string(connective) == "and" ? lotfi::compute(conjunction, expected, next) : lotfi::compute(disjunction, expected, next);
                }

                const auto explained = system->explain({x});
                LOTFI_EXPECT(explained.has_value());
                if (explained)
                {
                    LOTFI_EXPECT_EQ(expected, explained->rules[0].antecedent_degree);
                    LOTFI_EXPECT(!explained->rules[0].single_proposition);
                }

                LOTFI_EXPECT(!std::isnan(system->evaluate({x})[0]));
            }
        }
    }

    // 'and' binds tighter than 'or' in a long mixed chain: x is a and x is b or x is a and x is b or ... (50 000 groups).
    std::string mixed = "if x is a";
    for (int i = 1; i < long_chain; ++i)
    {
        mixed += i % 2 == 0 ? " or x is a" : " and x is b";
    }

    mixed += " then y is t";
    const auto system = lotfi_test::load(stack_model(mixed, "AlgebraicProduct", "AlgebraicSum"));
    LOTFI_EXPECT(system.has_value());
    if (system)
    {
        const double x = 0.3;
        const double group = lotfi::compute(lotfi::tnorm::algebraic_product, membership_function::ramp(0, 1).value().evaluate(x),
                                            membership_function::ramp(1, 0).value().evaluate(x));
        double expected = group;
        for (int i = 2; i < long_chain; i += 2)
        {
            expected = lotfi::compute(lotfi::snorm::algebraic_sum, expected, group);
        }

        LOTFI_EXPECT_EQ(expected, system->explain({x})->rules[0].antecedent_degree);
    }
}

// ---------------------------------------------------------------------------------------------------------------------
// ApiRegressionTests
// ---------------------------------------------------------------------------------------------------------------------

LOTFI_TEST(regression_explain_with_a_nan_input_reports_nan_even_when_another_input_would_be_rejected)
{
    const auto system = lotfi_test::load("InputVariable: x\n range: 0 10\n # lotfi: out-of-range Throw\n term: up Ramp 0 10\n"
                                         "InputVariable: w\n range: 0 1\n # lotfi: out-of-range Throw\n term: up Ramp 0 1\n"
                                         "OutputVariable: y\n range: 0 1\n aggregation: Maximum\n defuzzifier: Centroid\n default: 0.5\n"
                                         " term: t Triangle 0 0.5 1\n term: u Triangle 0.5 1 1\n"
                                         "RuleBlock: r\n conjunction: Minimum\n disjunction: Maximum\n implication: Minimum\n"
                                         " rule: if x is up and w is up then y is u\n",
                                         {lotfi::integration::automatic()});
    LOTFI_EXPECT(system.has_value());
    if (!system)
    {
        return;
    }

    const double nan = lotfi::detail::nan();
    LOTFI_EXPECT(std::isnan(system->evaluate({nan, 5.0})[0]));
    const auto explained = system->explain({nan, 5.0});
    LOTFI_EXPECT(explained.has_value());
    if (explained)
    {
        LOTFI_EXPECT(std::isnan(explained->outputs[0]));
        LOTFI_EXPECT(std::isnan(explained->inputs[0]));
        LOTFI_EXPECT_EQ(5.0, explained->inputs[1]);
        LOTFI_EXPECT(std::isnan(explained->rules[0].antecedent_degree));
        LOTFI_EXPECT(std::isnan(explained->rules[0].activation));
        LOTFI_EXPECT_EQ(1.0, explained->rules[0].weight);
        LOTFI_EXPECT(explained->rules[0].consequents.size() == 1 && explained->rules[0].consequents[0].term == 1);
    }

    // Without a NaN the policy still applies.
    LOTFI_EXPECT(!system->explain({1.0, 5.0}).has_value());
    LOTFI_EXPECT(std::isnan(system->explain({1.0, nan})->outputs[0]));
    LOTFI_EXPECT(system->explain({1.0, 0.5}).has_value());
}

LOTFI_TEST(regression_a_zero_weight_is_positive_zero)
{
    const auto system = lotfi_test::load(stack_model("if x is a then y is t with 0"));
    const auto decimal = lotfi_test::load(stack_model("if x is a then y is t with 0.000"));
    LOTFI_EXPECT(system && decimal);
    if (system && decimal)
    {
        LOTFI_EXPECT(!std::signbit(system->explain({0.5})->rules[0].weight));
        LOTFI_EXPECT(!std::signbit(decimal->explain({0.5})->rules[0].weight));
        LOTFI_EXPECT_EQ(0.5, system->evaluate({0.5})[0]);
    }

    // The rule language has no signed numbers: "with -0" is a syntax error, as in C#.
    LOTFI_EXPECT(!lotfi::read_fll(stack_model("if x is a then y is t with -0")));
}

LOTFI_TEST(regression_empty_rules_are_a_rule_syntax_error)
{
    const auto failed = lotfi::read_fll(stack_model("   // nothing here"));
    LOTFI_EXPECT(!failed);
    if (!failed)
    {
        LOTFI_EXPECT_CONTAINS("Rule 1, column ", failed.error().message);
        LOTFI_EXPECT_CONTAINS(": the rule is empty: expected 'if <antecedent> then <consequent>'.", failed.error().message);
    }
}
