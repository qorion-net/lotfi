// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi
//
// Engine semantics (SPEC 2.4 / 2.5): exact pipeline against brute force, maxima on plateaus, sampled quadrature,
// automatic fallback, defaults, Sugeno and Tsukamoto closed forms, NaN and range handling, thread safety and
// allocation-free evaluation.

#include <atomic>
#include <cmath>
#include <cstdlib>
#include <new>
#include <random>
#include <string>
#include <thread>
#include <vector>

#include <lotfi/lotfi.hpp>

#include "framework.hpp"
#include "support.hpp"

namespace
{
std::atomic<bool> counting_allocations{false};
std::atomic<long> allocation_count{0};

void* allocate(std::size_t size)
{
    if (counting_allocations.load(std::memory_order_relaxed))
    {
        allocation_count.fetch_add(1, std::memory_order_relaxed);
    }

    void* memory = std::malloc(size == 0 ? 1 : size);
    if (memory == nullptr)
    {
        std::abort();
    }

    return memory;
}
} // namespace

// Replaced global allocation functions: count allocations while a test asks for it.
void* operator new(std::size_t size)
{
    return allocate(size);
}

void* operator new[](std::size_t size)
{
    return allocate(size);
}

// The nothrow forms too: std::stable_sort takes its buffer with operator new(nothrow) and releases it with the plain
// operator delete above, so leaving the library's nothrow new in place would pair its allocation with our free().
void* operator new(std::size_t size, const std::nothrow_t&) noexcept
{
    return allocate(size);
}

void* operator new[](std::size_t size, const std::nothrow_t&) noexcept
{
    return allocate(size);
}

void operator delete(void* memory, const std::nothrow_t&) noexcept
{
    std::free(memory);
}

void operator delete[](void* memory, const std::nothrow_t&) noexcept
{
    std::free(memory);
}

void operator delete(void* memory) noexcept
{
    std::free(memory);
}

void operator delete[](void* memory) noexcept
{
    std::free(memory);
}

void operator delete(void* memory, std::size_t) noexcept
{
    std::free(memory);
}

void operator delete[](void* memory, std::size_t) noexcept
{
    std::free(memory);
}

namespace
{
using lotfi::compute;
using lotfi::membership_function;

/// x in [0, 1] with low = 1 - x and high = x; output y in [0, 10] with three overlapping terms.
std::string ramp_model(const std::string& implication, const std::string& aggregation, const std::string& defuzzifier)
{
    return "InputVariable: x\n range: 0 1\n term: low Ramp 1 0\n term: high Ramp 0 1\n"
           "OutputVariable: y\n range: 0 10\n aggregation: "
        + aggregation + "\n defuzzifier: " + defuzzifier
        + "\n default: nan\n"
          " term: t Triangle 0 2 4\n term: u Triangle 3 8 10\n term: w Trapezoid 5 7 9 10 0.9\n"
          "RuleBlock: r\n conjunction: Minimum\n disjunction: Maximum\n implication: "
        + implication
        + "\n activation: General\n"
          " rule: if x is low then y is t\n"
          " rule: if x is high then y is u with 0.7\n"
          " rule: if x is very high then y is w\n"
          " rule: if x is somewhat low then y is u with 0.5\n";
}

/// Brute-force aggregated set of ramp_model: S over consequents of T(activation, term(y)), accumulation from 0.
double ramp_model_set(lotfi::tnorm implication, lotfi::snorm aggregation, double x, double y)
{
    const auto t = membership_function::triangle(0, 2, 4).value();
    const auto u = membership_function::triangle(3, 8, 10).value();
    const auto w = membership_function::trapezoid(5, 7, 9, 10, 0.9).value();
    const double low = 1 - x;
    const double high = x;
    const std::pair<double, const membership_function*> parts[] = {
        {low, &t}, {high * 0.7, &u}, {high * high, &w}, {std::sqrt(low) * 0.5, &u}};
    double accumulated = 0.0;
    for (const auto& part : parts)
    {
        if (part.first > 0)
        {
            accumulated = compute(aggregation, accumulated, compute(implication, part.first, part.second->evaluate(y)));
        }
    }

    return accumulated;
}
} // namespace

LOTFI_TEST(engine_exact_pipeline_matches_brute_force_for_every_exact_operator_pair)
{
    const lotfi::tnorm implications[] = {lotfi::tnorm::minimum, lotfi::tnorm::algebraic_product, lotfi::tnorm::bounded_difference};
    const lotfi::snorm aggregations[] = {lotfi::snorm::maximum, lotfi::snorm::bounded_sum, lotfi::snorm::unbounded_sum};
    for (const auto implication : implications)
    {
        for (const auto aggregation : aggregations)
        {
            for (const char* defuzzifier : {"Centroid", "Bisector"})
            {
                const auto system = lotfi_test::load(ramp_model(std::string(lotfi::name_of(implication)), std::string(lotfi::name_of(aggregation)), defuzzifier),
                                                     {lotfi::integration::exact()});
                if (!system)
                {
                    continue;
                }

                for (const double x : {0.1, 0.35, 0.62, 0.9})
                {
                    constexpr int n = 400000;
                    const double h = 10.0 / n;
                    std::vector<double> values(n);
                    double moment = 0.0;
                    double mass = 0.0;
                    for (int i = 0; i < n; ++i)
                    {
                        const double y = (i + 0.5) * h;
                        values[static_cast<std::size_t>(i)] = ramp_model_set(implication, aggregation, x, y);
                        moment += y * values[static_cast<std::size_t>(i)];
                        mass += values[static_cast<std::size_t>(i)];
                    }

                    double expected = moment / mass;
                    if (std::string(defuzzifier) == "Bisector")
                    {
                        double cumulative = 0.0;
                        for (int i = 0; i < n; ++i)
                        {
                            const double value = values[static_cast<std::size_t>(i)];
                            if (cumulative + value >= mass / 2)
                            {
                                expected = (i + (value > 0 ? ((mass / 2) - cumulative) / value : 0.5)) * h;
                                break;
                            }

                            cumulative += value;
                        }
                    }

                    const double actual = system->evaluate({x})[0];
                    if (!::lotfi_test::near(expected, actual, 1e-5))
                    {
                        ::lotfi_test::report_failure(__FILE__, __LINE__,
                                                     std::string(lotfi::name_of(implication)) + "/" + std::string(lotfi::name_of(aggregation)) + "/" + defuzzifier
                                                         + " at x = " + ::lotfi_test::show(x) + ": " + ::lotfi_test::show(actual) + ", expected "
                                                         + ::lotfi_test::show(expected));
                    }
                }
            }
        }
    }
}

LOTFI_TEST(engine_maxima_defuzzifiers_on_plateaus)
{
    const auto build = [](const char* defuzzifier) {
        return lotfi_test::load("InputVariable: x\n range: 0 1\n term: low Ramp 1 0\n term: high Ramp 0 1\n"
                                "OutputVariable: y\n range: 0 10\n aggregation: Maximum\n defuzzifier: "
                                    + std::string(defuzzifier)
                                    + "\n term: a Trapezoid 0 2 3 5\n term: b Triangle 4 7 10\n"
                                      "RuleBlock: r\n conjunction: Minimum\n disjunction: Maximum\n implication: Minimum\n"
                                      " rule: if x is low then y is a\n rule: if x is high then y is b\n",
                                {lotfi::integration::automatic()});
    };

    // x = 0.25: a is clipped at 0.75 -> plateau [1.5, 3.5]; b is clipped at 0.25 (lower).
    const auto mean = build("MeanOfMaximum");
    const auto smallest = build("SmallestOfMaximum");
    const auto largest = build("LargestOfMaximum");
    LOTFI_EXPECT(mean && smallest && largest);
    if (mean && smallest && largest)
    {
        LOTFI_EXPECT_NEAR(2.5, mean->evaluate({0.25})[0], 1e-12);
        LOTFI_EXPECT_NEAR(1.5, smallest->evaluate({0.25})[0], 1e-12);
        LOTFI_EXPECT_NEAR(3.5, largest->evaluate({0.25})[0], 1e-12);

        // x = 1: only b fires, unclipped: a single peak at 7.
        LOTFI_EXPECT_NEAR(7, mean->evaluate({1.0})[0], 1e-12);
    }
}

LOTFI_TEST(engine_midpoint_sampling_applies_fuzzylite_quadrature)
{
    const auto system = lotfi_test::load(lotfi_test::tipper_fll("Centroid 100"));
    LOTFI_EXPECT(system.has_value());
    if (!system)
    {
        return;
    }

    const double service = 3.0;
    const double food = 8.0;
    const double poor = membership_function::gaussian(0, 1.5).value().evaluate(service);
    const double good = membership_function::gaussian(5, 1.5).value().evaluate(service);
    const double excellent = membership_function::gaussian(10, 1.5).value().evaluate(service);
    const double rancid = membership_function::trapezoid(0, 0, 1, 3).value().evaluate(food);
    const double delicious = membership_function::trapezoid(7, 9, 10, 10).value().evaluate(food);
    const double a1 = lotfi::detail::max_of(poor, rancid);
    const double a2 = good;
    const double a3 = lotfi::detail::max_of(excellent, delicious);
    const auto cheap = membership_function::triangle(0, 5, 10).value();
    const auto average = membership_function::triangle(10, 15, 20).value();
    const auto generous = membership_function::triangle(20, 25, 30).value();
    double moment = 0.0;
    double mass = 0.0;
    for (int i = 0; i < 100; ++i)
    {
        const double x = 0 + ((i + 0.5) * (30.0 / 100));
        double mu = 0.0;
        mu = lotfi::detail::max_of(mu, lotfi::detail::min_of(a1, cheap.evaluate(x)));
        mu = lotfi::detail::max_of(mu, lotfi::detail::min_of(a2, average.evaluate(x)));
        mu = lotfi::detail::max_of(mu, lotfi::detail::min_of(a3, generous.evaluate(x)));
        moment += x * mu;
        mass += mu;
    }

    LOTFI_EXPECT_NEAR(moment / mass, system->evaluate({service, food})[0], 1e-12);

    // The sampled scheme converges to the exact value.
    const auto exact = lotfi_test::load(lotfi_test::tipper_fll(), {lotfi::integration::exact()});
    const auto fine = lotfi_test::load(lotfi_test::tipper_fll(), {lotfi::integration::midpoint(100000)});
    LOTFI_EXPECT(exact && fine);
    if (exact && fine)
    {
        LOTFI_EXPECT_NEAR(exact->evaluate({service, food})[0], fine->evaluate({service, food})[0], 1e-6);
    }
}

LOTFI_TEST(engine_automatic_falls_back_to_midpoint_1024_without_exact_operators)
{
    const auto automatic = lotfi_test::load(ramp_model("EinsteinProduct", "AlgebraicSum", "Centroid"), {lotfi::integration::automatic()});
    const auto midpoint = lotfi_test::load(ramp_model("EinsteinProduct", "AlgebraicSum", "Centroid"), {lotfi::integration::midpoint(1024)});
    LOTFI_EXPECT(automatic && midpoint);
    if (automatic && midpoint)
    {
        std::mt19937_64 random(9);
        std::uniform_real_distribution<double> unit(0.0, 1.0);
        for (int i = 0; i < 50; ++i)
        {
            const double x = unit(random);
            LOTFI_EXPECT_EQ(midpoint->evaluate({x})[0], automatic->evaluate({x})[0]);
        }
    }
}

LOTFI_TEST(engine_smooth_output_terms_are_interpolated_accurately)
{
    const auto system = lotfi_test::load("InputVariable: x\n range: 0 1\n term: low Ramp 1 0\n term: high Ramp 0 1\n"
                                         "OutputVariable: y\n range: 0 10\n aggregation: Maximum\n defuzzifier: Centroid\n"
                                         " term: a Gaussian 3 1\n term: b Bell 7 1.5 2\n"
                                         "RuleBlock: r\n conjunction: Minimum\n disjunction: Maximum\n implication: Minimum\n"
                                         " rule: if x is low then y is a\n rule: if x is high then y is b\n",
                                         {lotfi::integration::automatic()});
    LOTFI_EXPECT(system.has_value());
    if (!system)
    {
        return;
    }

    const auto a = membership_function::gaussian(3, 1).value();
    const auto b = membership_function::bell(7, 1.5, 2).value();
    for (const double x : {0.1, 0.35, 0.8})
    {
        constexpr int n = 1000000;
        double moment = 0.0;
        double mass = 0.0;
        for (int i = 0; i < n; ++i)
        {
            const double y = (i + 0.5) * (10.0 / n);
            const double mu = lotfi::detail::max_of(lotfi::detail::min_of(1 - x, a.evaluate(y)), lotfi::detail::min_of(x, b.evaluate(y)));
            moment += y * mu;
            mass += mu;
        }

        LOTFI_EXPECT_NEAR(moment / mass, system->evaluate({x})[0], 1e-5);
    }
}

LOTFI_TEST(engine_aggregated_set_and_gap_bisector)
{
    const std::string model = "InputVariable: x\n range: 0 1\n term: on Ramp 0 1\n"
                              "OutputVariable: y\n range: 0 10\n aggregation: Maximum\n defuzzifier: Bisector\n default: nan\n"
                              " term: t Triangle 0 1 2\n term: u Triangle 8 9 10\n"
                              "RuleBlock: r\n conjunction: Minimum\n disjunction: Maximum\n implication: Minimum\n"
                              " rule: if x is on then y is t\n rule: if x is on then y is u\n";
    const auto exact = lotfi_test::load(model, {lotfi::integration::automatic()});
    const auto sampled = lotfi_test::load(model, {lotfi::integration::midpoint(100)});
    LOTFI_EXPECT(exact && sampled);
    if (!(exact && sampled))
    {
        return;
    }

    // Half of the area falls on the zero-density gap [2, 8]: the exact bisector is its midpoint.
    LOTFI_EXPECT_NEAR(5.0, exact->evaluate({1.0})[0], 1e-12);
    const auto set = exact->aggregated_set({1.0}, 0);
    LOTFI_EXPECT(set.has_value());
    if (set)
    {
        LOTFI_EXPECT_NEAR(2.0, set->area(), 1e-12);
        LOTFI_EXPECT_EQ(0.0, set->evaluate(5.0));
        LOTFI_EXPECT_EQ(1.0, set->evaluate(9.0));
    }

    const auto polygon = sampled->aggregated_set({1.0}, 0);
    LOTFI_EXPECT(polygon.has_value() && polygon->size() == 100);
    LOTFI_EXPECT(!exact->aggregated_set({0.0}, 0).has_value());
    LOTFI_EXPECT(!exact->aggregated_set({1.0}, 1).has_value());
    LOTFI_EXPECT(!exact->aggregated_set({lotfi::detail::nan()}, 0).has_value());
}

LOTFI_TEST(engine_explain_reports_every_rule)
{
    const auto system = lotfi_test::load(ramp_model("Minimum", "Maximum", "Centroid"), {lotfi::integration::automatic()});
    LOTFI_EXPECT(system.has_value());
    if (!system)
    {
        return;
    }

    const auto explained = system->explain({0.36});
    LOTFI_EXPECT(explained.has_value() && explained->rules.size() == 4);
    if (!explained || explained->rules.size() != 4)
    {
        return;
    }

    LOTFI_EXPECT_NEAR(1 - 0.36, explained->rules[0].antecedent_degree, 1e-15);
    LOTFI_EXPECT_NEAR(0.36, explained->rules[1].antecedent_degree, 1e-15);
    LOTFI_EXPECT_NEAR(0.7, explained->rules[1].weight, 1e-15);
    LOTFI_EXPECT_NEAR(0.36 * 0.7, explained->rules[1].activation, 1e-15);
    LOTFI_EXPECT_NEAR(0.36 * 0.36, explained->rules[2].activation, 1e-15);
    LOTFI_EXPECT_NEAR(std::sqrt(1 - 0.36) * 0.5, explained->rules[3].activation, 1e-15);
    LOTFI_EXPECT(explained->rules[2].single_proposition);
    LOTFI_EXPECT(explained->rules[1].consequents.size() == 1 && explained->rules[1].consequents[0].output == 0 && explained->rules[1].consequents[0].term == 1);
    LOTFI_EXPECT_EQ(system->evaluate({0.36})[0], explained->outputs[0]);
    LOTFI_EXPECT(!system->explain({0.1, 0.2}).has_value());

    const auto tipper = lotfi_test::load(lotfi_test::tipper_fll());
    LOTFI_EXPECT(tipper.has_value());
    if (tipper)
    {
        const auto rules = tipper->explain({3.0, 8.0});
        LOTFI_EXPECT(rules.has_value() && !rules->rules[0].single_proposition && rules->rules[1].single_proposition);
    }
}

LOTFI_TEST(engine_variables_expose_term_functions_and_explain_reports_defaults)
{
    // Tools (the Unreal plugin's GetInputVariables, Explain) plot and fuzzify variables from term_functions.
    const auto tipper = lotfi_test::load(lotfi_test::tipper_fll());
    LOTFI_EXPECT(tipper.has_value());
    if (!tipper)
    {
        return;
    }

    const lotfi::input_variable& service = tipper->inputs()[0];
    LOTFI_EXPECT(service.term_functions.size() == service.terms.size() && service.terms.size() == 3);
    const lotfi::output_variable& tip = tipper->outputs()[0];
    LOTFI_EXPECT(tip.term_functions.size() == tip.terms.size() && tip.terms.size() == 3);
    if (service.term_functions.size() == 3 && tip.term_functions.size() == 3)
    {
        LOTFI_EXPECT_EQ(membership_function::gaussian(5, 1.5).value().evaluate(3.0), service.term_functions[1].evaluate(3.0));
        LOTFI_EXPECT(service.term_functions[2].type() == lotfi::term_type::gaussian);
        LOTFI_EXPECT_EQ(membership_function::triangle(10, 15, 20).value().evaluate(12.5), tip.term_functions[1].evaluate(12.5));
        LOTFI_EXPECT(tipper->inputs()[1].term_functions[0].type() == lotfi::term_type::trapezoid);
    }

    const auto fired = tipper->explain({3.0, 8.0});
    LOTFI_EXPECT(fired.has_value() && fired->defaults.size() == 1 && !fired->defaults[0]);
    const auto nan = tipper->explain({lotfi::detail::nan(), 8.0});
    LOTFI_EXPECT(nan.has_value() && nan->defaults.size() == 1 && !nan->defaults[0]);

    // Nothing fires: the default applies; a zero-width spike has no area: the default applies too.
    const auto quiet = lotfi_test::load("InputVariable: x\n range: 0 10\n term: mid Triangle 4 5 6\n"
                                        "OutputVariable: y\n range: 0 30\n aggregation: Maximum\n defuzzifier: MeanOfMaximum\n default: 15\n"
                                        " term: t Triangle 0 5 10\n term: s Triangle 7 7 7\n"
                                        "OutputVariable: z\n range: 0 30\n aggregation: Maximum\n defuzzifier: Centroid\n default: 1\n"
                                        " term: t Triangle 0 5 10\n"
                                        "RuleBlock: r\n conjunction: Minimum\n disjunction: Maximum\n implication: Minimum\n"
                                        " rule: if x is mid then y is s and z is t\n",
                                        {lotfi::integration::automatic()});
    LOTFI_EXPECT(quiet.has_value());
    if (quiet)
    {
        const auto none = quiet->explain({1.0});
        LOTFI_EXPECT(none.has_value() && none->defaults.size() == 2 && none->defaults[0] && none->defaults[1]);
        const auto spike = quiet->explain({5.0});
        LOTFI_EXPECT(spike.has_value() && spike->defaults.size() == 2 && spike->defaults[0] && !spike->defaults[1]);
        if (spike)
        {
            LOTFI_EXPECT_EQ(15.0, spike->outputs[0]);
            LOTFI_EXPECT_NEAR(5.0, spike->outputs[1], 1e-12);
        }
    }
}

LOTFI_TEST(engine_defaults_apply_when_nothing_fires)
{
    const auto build = [](const std::string& extra) {
        return lotfi_test::load("InputVariable: x\n range: 0 10\n term: mid Triangle 4 5 6\n"
                                "OutputVariable: y\n range: 0 30\n aggregation: Maximum\n defuzzifier: Centroid\n"
                                    + extra
                                    + " term: t Triangle 0 5 10\n term: s Triangle 7 7 7\n"
                                      "RuleBlock: r\n conjunction: Minimum\n disjunction: Maximum\n implication: Minimum\n rule: if x is mid then y is t\n",
                                {lotfi::integration::automatic()});
    };

    const auto fifteen = build(" default: 15\n");
    const auto negative = build(" default: -1\n");
    const auto clamped = build(" default: -1\n lock-range: true\n");
    const auto nan_default = build("");
    LOTFI_EXPECT(fifteen && negative && clamped && nan_default);
    if (fifteen && negative && clamped && nan_default)
    {
        LOTFI_EXPECT_EQ(15.0, fifteen->evaluate({1.0})[0]);
        LOTFI_EXPECT_EQ(-1.0, negative->evaluate({1.0})[0]);
        LOTFI_EXPECT_EQ(0.0, clamped->evaluate({1.0})[0]);
        LOTFI_EXPECT(std::isnan(nan_default->evaluate({1.0})[0]));
        LOTFI_EXPECT_NEAR(5, fifteen->evaluate({5.0})[0], 1e-12);
    }

    // A set without area (a zero-width spike) also yields the default.
    const auto spike = lotfi_test::load("InputVariable: x\n range: 0 10\n term: mid Triangle 4 5 6\n"
                                        "OutputVariable: y\n range: 0 30\n aggregation: Maximum\n defuzzifier: MeanOfMaximum\n default: 15\n"
                                        " term: s Triangle 7 7 7\n"
                                        "RuleBlock: r\n conjunction: Minimum\n disjunction: Maximum\n implication: Minimum\n rule: if x is mid then y is s\n",
                                        {lotfi::integration::automatic()});
    LOTFI_EXPECT(spike.has_value());
    if (spike)
    {
        LOTFI_EXPECT_EQ(15.0, spike->evaluate({5.0})[0]);
    }
}

LOTFI_TEST(engine_sugeno_weighted_average_and_sum)
{
    const std::string base = "InputVariable: x\n range: 0 10\n term: low Triangle 0 0 10\n term: high Triangle 0 10 10\n"
                             "InputVariable: u\n range: 0 1\n term: any Ramp -1 0\n"
                             "OutputVariable: z\n range: 0 100\n aggregation: none\n defuzzifier: WeightedAverage\n default: 50\n"
                             " term: a Constant 10\n term: b Linear 5 0 2\n term: steep Linear 20 0 0\n"
                             "RuleBlock: r\n conjunction: AlgebraicProduct\n disjunction: AlgebraicSum\n implication: none\n";
    const auto average = lotfi_test::load(base + " rule: if x is low then z is a\n rule: if x is high then z is b\n");
    const auto weighted = lotfi_test::load(base + " rule: if x is low then z is a\n rule: if x is high then z is b with 0.5\n");
    std::string sum_text = base + " rule: if x is low then z is a\n rule: if x is high then z is b with 0.5\n";
    sum_text.replace(sum_text.find("WeightedAverage"), 15, "WeightedSum");
    const auto sum = lotfi_test::load(sum_text);
    const auto partial = lotfi_test::load(base + " rule: if x is high then z is b\n");
    std::string clamp_text = base + " rule: if x is high then z is steep\n";
    clamp_text.replace(clamp_text.find(" default: 50\n"), 13, " default: 50\n lock-range: true\n");
    const auto clamped = lotfi_test::load(clamp_text);
    LOTFI_EXPECT(average && weighted && sum && partial && clamped);
    if (!(average && weighted && sum && partial && clamped))
    {
        return;
    }

    LOTFI_EXPECT(average->kind() == lotfi::system_kind::sugeno);
    LOTFI_EXPECT_NEAR((0.6 * 10) + (0.4 * 22), average->evaluate({4.0, 0.5})[0], 1e-12);
    LOTFI_EXPECT_NEAR(((0.6 * 10) + (0.2 * 22)) / 0.8, weighted->evaluate({4.0, 0.5})[0], 1e-12);
    LOTFI_EXPECT_NEAR((0.6 * 10) + (0.2 * 22), sum->evaluate({4.0, 0.5})[0], 1e-12);
    LOTFI_EXPECT_EQ(50.0, partial->evaluate({0.0, 0.5})[0]);
    LOTFI_EXPECT_NEAR(52, partial->evaluate({10.0, 0.5})[0], 1e-12);
    LOTFI_EXPECT_EQ(100.0, clamped->evaluate({9.0, 0.5})[0]);
}

LOTFI_TEST(engine_tsukamoto_weighted_average_of_inverses)
{
    const auto system = lotfi_test::load("InputVariable: x\n range: 0 10\n term: small Ramp 10 0\n term: big Ramp 0 10\n"
                                         "OutputVariable: y\n range: 0 100\n aggregation: none\n defuzzifier: WeightedAverage\n default: nan\n"
                                         " term: low Ramp 100 0\n term: high Sigmoid 50 0.1\n"
                                         "RuleBlock: r\n conjunction: Minimum\n disjunction: Maximum\n implication: none\n"
                                         " rule: if x is small then y is low\n rule: if x is big then y is high\n");
    LOTFI_EXPECT(system.has_value());
    if (system)
    {
        LOTFI_EXPECT(system->kind() == lotfi::system_kind::tsukamoto);
        const double expected = ((0.8 * 20) + (0.2 * (50 + (std::log((1 / 0.2) - 1) / -0.1)))) / 1.0;
        LOTFI_EXPECT_NEAR(expected, system->evaluate({2.0})[0], 1e-12);
    }
}

LOTFI_TEST(engine_nan_inputs_ranges_and_argument_checks)
{
    const std::string text = lotfi_test::replaced(lotfi_test::tipper_fll(), "InputVariable: food\n  range: 0 10\n",
                                                  "InputVariable: food\n  range: 0 10\n  lock-range: true\n");
    const auto system = lotfi_test::load(text, {lotfi::integration::automatic()});
    LOTFI_EXPECT(system.has_value());
    if (!system)
    {
        return;
    }

    const auto nan_out = system->evaluate({lotfi::detail::nan(), 3.0});
    LOTFI_EXPECT(nan_out.size() == 1 && std::isnan(nan_out[0]));

    // food is clamped (lock-range: true): 12 behaves like 10. service is not: -3 is evaluated as is.
    LOTFI_EXPECT_EQ(system->evaluate({5.0, 10.0})[0], system->evaluate({5.0, 12.0})[0]);
    LOTFI_EXPECT(system->evaluate({-3.0, 5.0})[0] != system->evaluate({0.0, 5.0})[0]);

    lotfi::workspace scratch = system->create_workspace();
    double in[2] = {3.0, 8.0};
    double out[2] = {0.0, 0.0};
    LOTFI_EXPECT(!system->evaluate(in, 1, out, 1, scratch));
    LOTFI_EXPECT(!system->evaluate(in, 2, out, 0, scratch));
    LOTFI_EXPECT(!system->evaluate(nullptr, 2, out, 1, scratch));
    LOTFI_EXPECT(system->evaluate(in, 2, out, 2, scratch));
    LOTFI_EXPECT(system->evaluate({1.0}).empty());
    LOTFI_EXPECT_EQ(std::size_t{1}, system->input_index("food"));
    LOTFI_EXPECT_EQ(lotfi::fuzzy_system::npos, system->input_index("tip"));
    LOTFI_EXPECT_EQ(std::size_t{0}, system->output_index("tip"));

    // Any workspace works with any system: it grows on first use.
    lotfi::workspace fresh;
    double again = 0.0;
    LOTFI_EXPECT(system->evaluate(in, 2, &again, 1, fresh));
    LOTFI_EXPECT_EQ(out[0], again);
}

LOTFI_TEST(engine_evaluation_is_thread_safe)
{
    const auto system = lotfi_test::load(lotfi_test::tipper_fll(), {lotfi::integration::automatic()});
    LOTFI_EXPECT(system.has_value());
    if (!system)
    {
        return;
    }

    constexpr std::size_t count = 4000;
    std::vector<double> inputs(2 * count);
    std::mt19937_64 random(11);
    std::uniform_real_distribution<double> unit(0.0, 10.0);
    for (double& value : inputs)
    {
        value = unit(random);
    }

    std::vector<double> sequential(count);
    lotfi::workspace scratch = system->create_workspace();
    for (std::size_t i = 0; i < count; ++i)
    {
        system->evaluate(&inputs[2 * i], 2, &sequential[i], 1, scratch);
    }

    constexpr std::size_t threads = 4;
    std::vector<std::vector<double>> parallel(threads, std::vector<double>(count));
    std::vector<std::thread> workers;
    for (std::size_t t = 0; t < threads; ++t)
    {
        workers.emplace_back([&system, &inputs, &parallel, t]() {
            lotfi::workspace own = system->create_workspace();
            for (std::size_t round = 0; round < 3; ++round)
            {
                for (std::size_t i = 0; i < count; ++i)
                {
                    system->evaluate(&inputs[2 * i], 2, &parallel[t][i], 1, own);
                }
            }
        });
    }

    for (std::thread& worker : workers)
    {
        worker.join();
    }

    for (std::size_t t = 0; t < threads; ++t)
    {
        LOTFI_EXPECT(parallel[t] == sequential);
    }
}

LOTFI_TEST(engine_evaluation_allocates_nothing_at_steady_state)
{
    const std::string models[] = {lotfi_test::tipper_fll(), lotfi_test::tipper_fll("Bisector 500"), ramp_model("AlgebraicProduct", "BoundedSum", "MeanOfMaximum")};
    for (const std::string& model : models)
    {
        for (const bool automatic : {true, false})
        {
            lotfi::fll_read_options options;
            if (automatic)
            {
                options.integration_override = lotfi::integration::automatic();
            }

            const auto system = lotfi_test::load(model, options);
            if (!system)
            {
                continue;
            }

            lotfi::workspace scratch = system->create_workspace();
            const std::size_t inputs = system->inputs().size();
            std::vector<double> in(inputs);
            std::vector<double> out(system->outputs().size());
            std::mt19937_64 random(1);
            std::uniform_real_distribution<double> unit(0.0, 1.0);
            const auto next = [&]() {
                for (std::size_t i = 0; i < inputs; ++i)
                {
                    in[i] = system->inputs()[i].minimum + ((system->inputs()[i].maximum - system->inputs()[i].minimum) * unit(random));
                }
            };

            for (int warm = 0; warm < 200; ++warm)
            {
                next();
                system->evaluate(in.data(), in.size(), out.data(), out.size(), scratch);
            }

            allocation_count.store(0);
            counting_allocations.store(true);
            for (int i = 0; i < 2000; ++i)
            {
                next();
                system->evaluate(in.data(), in.size(), out.data(), out.size(), scratch);
            }

            counting_allocations.store(false);
            if (allocation_count.load() != 0)
            {
                ::lotfi_test::report_failure(__FILE__, __LINE__, std::to_string(allocation_count.load()) + " allocation(s) at steady state");
            }
        }
    }
}
