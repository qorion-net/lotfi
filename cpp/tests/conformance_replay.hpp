// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi
//
// conformance_replay.hpp - replays one golden conformance suite (conformance/golden, format: SPEC section 4 and
// conformance/README.md) through the C++ runtime and applies the reviewed deviation list conformance/deviations.json.
//
// Shared by the standalone tests (conformance_tests.cpp) and the Unreal demo project (unreal/LotfiDemo), which replays
// the same suites through the plugin's ULotfiSystem as compiled by UnrealBuildTool. It has no test-framework
// dependency: problems are collected as messages, files are read through a callback (an Unreal packaged game reads
// from a .pak), models are compiled through a callback (lotfi::read_fll by default), and every actual value is kept so
// that two builds can be compared bit for bit.
//
// Like the C# GoldenSuiteTests, every value is asserted at its suite's tolerance unless an entry of the deviation list
// selects it; the conditions of that list are computed from this runtime's own evaluation (fuzzy_system::explain and
// aggregated_set), with the definitions of the C# DeviationList.
#ifndef LOTFI_TESTS_CONFORMANCE_REPLAY_HPP
#define LOTFI_TESTS_CONFORMANCE_REPLAY_HPP

#include <algorithm>
#include <cmath>
#include <cstddef>
#include <cstdio>
#include <functional>
#include <limits>
#include <memory>
#include <optional>
#include <string>
#include <utility>
#include <vector>

#include <lotfi/lotfi.hpp>

#include "json.hpp"

namespace lotfi_conformance
{
using lotfi_test::json_value;

/// Reads a file given its path; returns false when it cannot be read.
using file_reader = std::function<bool(const std::string& path, std::string& text)>;

/// A suite's model, compiled for the replay.
struct compiled_model
{
    /// The compiled system: variable names for the suite's columns, and explain / aggregated_set for the conditions of
    /// the deviation list. Null when compiling failed.
    const lotfi::fuzzy_system* system = nullptr;

    /// Evaluates one case (values in declared order). Empty: <c>system</c> is evaluated with a workspace.
    std::function<bool(const double* inputs, std::size_t input_count, double* outputs, std::size_t output_count)> evaluate;

    /// Keeps alive whatever <c>system</c> and <c>evaluate</c> refer to.
    std::shared_ptr<void> owner;

    /// Why compiling failed.
    std::string error;
};

/// Compiles a model's text with the read options a suite asks for.
using model_compiler = std::function<compiled_model(const std::string& model_text, const lotfi::fll_read_options& options)>;

/// The default compiler: lotfi::read_fll.
inline compiled_model compile_with_read_fll(const std::string& model_text, const lotfi::fll_read_options& options)
{
    compiled_model model;
    auto loaded = lotfi::read_fll(model_text, options);
    if (!loaded)
    {
        model.error = loaded.error().to_string();
        return model;
    }

    auto system = std::make_shared<lotfi::fuzzy_system>(std::move(loaded).value());
    model.system = system.get();
    model.owner = std::move(system);
    return model;
}

/// One entry of conformance/deviations.json.
struct deviation
{
    std::string id;
    std::string suite;
    std::string tag;
    std::vector<std::vector<double>> inputs;
    std::vector<std::pair<std::string, std::pair<double, double>>> ranges;
    std::vector<std::string> outputs;
    std::string condition;
    std::string kind;
    std::string reason;
    std::size_t excluded = 0;
    std::size_t differing = 0;
};

/// The result of replaying one suite.
struct outcome
{
    std::string suite;
    std::string mode;
    std::size_t cases = 0;
    std::size_t values = 0;
    std::size_t passed = 0;
    std::size_t failed = 0;
    std::size_t excluded = 0;

    /// The largest |expected - actual| of the compared (not excluded) values.
    double worst = 0.0;
    bool relative = false;

    /// Why the suite was not replayed (empty when it was).
    std::string skipped;

    /// Every actual value, case by case in the suite's output order (excluded values included).
    std::vector<double> actual;

    /// The first failing cases, one line each.
    std::vector<std::string> failures;
};

/// Formats a double with full precision for messages.
inline std::string show(double value)
{
    char buffer[64];
    std::snprintf(buffer, sizeof buffer, "%.17g", value);
    return buffer;
}

namespace detail
{
constexpr double infinity = std::numeric_limits<double>::infinity();

/// The conditions the deviation list may use (C# DeviationList.Conditions). ruleWithoutOutputFired is only used by
/// MATLAB .fis suites, which this runner does not replay.
const char* const known_conditions[] = {"sameTermFiredTwice", "noRuleFired", "singlePropositionPartial", "skfuzzyBisectorAfterGap", "bisectorNotUnique", "ruleWithoutOutputFired"};

/// The deviation kinds (C# DeviationList.Kinds).
const char* const known_kinds[] = {"tool-bug", "tool-error", "tool-semantics"};

inline bool contains(const char* const* first, const char* const* last, const std::string& value)
{
    return std::find_if(first, last, [&value](const char* item) { return value == item; }) != last;
}

inline std::vector<double> numbers_of(const json_value* array)
{
    std::vector<double> values;
    if (array != nullptr)
    {
        for (const json_value& item : array->items)
        {
            values.push_back(item.type == json_value::kind::number ? item.number : lotfi::detail::nan());
        }
    }

    return values;
}

inline std::string describe_integration(const lotfi::integration& scheme)
{
    switch (scheme.kind)
    {
    case lotfi::integration_kind::automatic:
        return "automatic";
    case lotfi::integration_kind::exact:
        return "exact";
    case lotfi::integration_kind::midpoint:
        return "midpoint(" + std::to_string(scheme.resolution) + ")";
    }

    return "?";
}

/// |expected - actual|: 0 for two NaNs, +inf when exactly one is NaN.
inline double difference(double expected, double actual)
{
    if (std::isnan(expected) || std::isnan(actual))
    {
        return std::isnan(expected) && std::isnan(actual) ? 0.0 : infinity;
    }

    return std::fabs(expected - actual);
}

/// The facts the deviation conditions use, from this runtime's own evaluation of a case (C# CaseFacts).
class case_facts
{
public:
    case_facts(const lotfi::fuzzy_system& system, const std::vector<double>& inputs) : system_(system), inputs_(inputs)
    {
        auto explained = system.explain(inputs);
        if (explained)
        {
            explanation_ = std::move(*explained);
        }
    }

    /// Two or more rules with a positive activation conclude the same term of the output.
    [[nodiscard]] bool same_term_fired_twice(std::size_t output) const
    {
        std::vector<std::size_t> terms;
        for (const lotfi::rule_explanation& rule : explanation_.rules)
        {
            for (const lotfi::consequent_index& consequent : rule.consequents)
            {
                if (rule.activation > 0 && consequent.output == output)
                {
                    if (std::find(terms.begin(), terms.end(), consequent.term) != terms.end())
                    {
                        return true;
                    }

                    terms.push_back(consequent.term);
                }
            }
        }

        return false;
    }

    /// No rule that concludes the output has a positive activation.
    [[nodiscard]] bool no_rule_fired(std::size_t output) const
    {
        for (const lotfi::rule_explanation& rule : explanation_.rules)
        {
            if (rule.activation > 0 && concludes(rule, output))
            {
                return false;
            }
        }

        return true;
    }

    /// A rule that concludes the output has a single-proposition antecedent with a degree strictly inside (0, 1).
    [[nodiscard]] bool single_proposition_partial(std::size_t output) const
    {
        for (const lotfi::rule_explanation& rule : explanation_.rules)
        {
            if (concludes(rule, output) && rule.single_proposition && rule.antecedent_degree > 0 && rule.antecedent_degree < 1)
            {
                return true;
            }
        }

        return false;
    }

    /// Half of the aggregated set's area lies left of a zero-membership interval of positive length (relative
    /// tolerance 1e-9), so every point of that interval bisects the area. Also returns the interval.
    [[nodiscard]] bool bisector_not_unique(std::size_t output, double* gap_low = nullptr, double* gap_high = nullptr) const
    {
        const auto set = system_.aggregated_set(inputs_, output);
        if (!set)
        {
            return false;
        }

        const std::vector<double>& x = set->xs();
        const std::vector<double>& y = set->ys();
        const double total = set->area();
        double before = 0.0;
        for (std::size_t i = 1; i < x.size() && total > 0; ++i)
        {
            if (x[i] > x[i - 1] && y[i - 1] == 0 && y[i] == 0 && before > 0 && before < total && std::fabs(before - (total / 2)) <= 1e-9 * total)
            {
                if (gap_low != nullptr && gap_high != nullptr)
                {
                    *gap_low = x[i - 1];
                    *gap_high = x[i];
                }

                return true;
            }

            before += (x[i] - x[i - 1]) * (y[i - 1] + y[i]) / 2;
        }

        return false;
    }

private:
    [[nodiscard]] static bool concludes(const lotfi::rule_explanation& rule, std::size_t output)
    {
        return std::any_of(rule.consequents.begin(), rule.consequents.end(), [output](const lotfi::consequent_index& c) { return c.output == output; });
    }

    const lotfi::fuzzy_system& system_;
    std::vector<double> inputs_;
    lotfi::explanation explanation_;
};

/// Whether a deviation entry selects one output of a case (C# Deviation.Excludes).
inline bool excludes(const deviation& entry, const std::vector<std::string>& input_names, const std::string& output_name, const std::string& tag,
                     const std::vector<double>& given, std::size_t system_output, const case_facts& facts, const std::string& suite,
                     std::vector<std::string>& problems)
{
    if (!entry.outputs.empty() && std::find(entry.outputs.begin(), entry.outputs.end(), output_name) == entry.outputs.end())
    {
        return false;
    }

    if (!entry.tag.empty() && entry.tag != tag)
    {
        return false;
    }

    if (!entry.inputs.empty() && std::find(entry.inputs.begin(), entry.inputs.end(), given) == entry.inputs.end())
    {
        return false;
    }

    for (const auto& range : entry.ranges)
    {
        const auto at = std::find(input_names.begin(), input_names.end(), range.first);
        if (at == input_names.end())
        {
            problems.push_back("deviation '" + entry.id + "': suite " + suite + " has no input '" + range.first + "'");
            return false;
        }

        const double value = given[static_cast<std::size_t>(at - input_names.begin())];
        if (!(value >= range.second.first && value <= range.second.second))
        {
            return false;
        }
    }

    if (entry.condition.empty())
    {
        return true;
    }

    if (entry.condition == "sameTermFiredTwice")
    {
        return facts.same_term_fired_twice(system_output);
    }

    if (entry.condition == "noRuleFired")
    {
        return facts.no_rule_fired(system_output);
    }

    if (entry.condition == "singlePropositionPartial")
    {
        return facts.single_proposition_partial(system_output);
    }

    if (entry.condition == "bisectorNotUnique")
    {
        return facts.bisector_not_unique(system_output);
    }

    // skfuzzyBisectorAfterGap replays scikit-fuzzy's bookkeeping on a trapezoid-sampled polygon, which only the C#
    // library produces, and ruleWithoutOutputFired describes MATLAB .fis suites; no suite the C++ runtime replays uses
    // them.
    problems.push_back("deviation '" + entry.id + "': the condition '" + entry.condition + "' is not available in the C++ runner");
    return false;
}
} // namespace detail

/// Whether the C++ runtime replays a golden file of this name: the pyfuzzylite fl-*, the lotfi-* and the scikit-fuzzy
/// control skctrl-* suites (the others need .fis models or Riemann/Trapezoid integration, which are C#-only).
inline bool is_replayed_family(const std::string& file_name)
{
    return file_name.rfind("fl-", 0) == 0 || file_name.rfind("lotfi-", 0) == 0 || file_name.rfind("skctrl-", 0) == 0;
}

/// Reads and validates the deviation list like the C# DeviationList.Load; appends a message to <c>problems</c> for a
/// malformed file or entry.
inline std::vector<deviation> load_deviations(const std::string& text, std::vector<std::string>& problems)
{
    std::vector<deviation> entries;
    json_value document;
    std::string error;
    if (!lotfi_test::json_parser(text).parse(document, error))
    {
        problems.push_back("deviations.json: invalid JSON " + error);
        return entries;
    }

    const char* const known_properties[] = {"id", "suite", "tag", "inputs", "range", "outputs", "condition", "kind", "reason"};
    const json_value* list = document.find("deviations");
    for (const json_value& item : list != nullptr ? list->items : std::vector<json_value>())
    {
        deviation entry;
        for (const std::string& key : item.keys)
        {
            if (!detail::contains(std::begin(known_properties), std::end(known_properties), key))
            {
                problems.push_back("deviations.json: unknown property '" + key + "'");
            }
        }

        entry.id = item.string_or_empty("id");
        entry.suite = item.string_or_empty("suite");
        entry.tag = item.string_or_empty("tag");
        entry.condition = item.string_or_empty("condition");
        entry.kind = item.string_or_empty("kind");
        entry.reason = item.string_or_empty("reason");
        if (const json_value* vectors = item.find("inputs"))
        {
            for (const json_value& vector : vectors->items)
            {
                std::vector<double> values;
                for (const json_value& value : vector.items)
                {
                    values.push_back(value.number);
                }

                entry.inputs.push_back(values);
            }
        }

        if (const json_value* range = item.find("range"))
        {
            for (std::size_t k = 0; k < range->keys.size(); ++k)
            {
                const std::vector<json_value>& bounds = range->items[k].items;
                const double low = bounds.size() == 2 && bounds[0].type == json_value::kind::number ? bounds[0].number : -detail::infinity;
                const double high = bounds.size() == 2 && bounds[1].type == json_value::kind::number ? bounds[1].number : detail::infinity;
                entry.ranges.emplace_back(range->keys[k], std::make_pair(low, high));
            }
        }

        if (const json_value* outputs = item.find("outputs"))
        {
            for (const json_value& name : outputs->items)
            {
                entry.outputs.push_back(name.text);
            }
        }

        const bool duplicate = std::any_of(entries.begin(), entries.end(), [&entry](const deviation& other) { return other.id == entry.id; });
        if (entry.id.empty() || entry.suite.empty() || entry.reason.empty() || duplicate
            || !detail::contains(std::begin(detail::known_kinds), std::end(detail::known_kinds), entry.kind)
            || (!entry.condition.empty() && !detail::contains(std::begin(detail::known_conditions), std::end(detail::known_conditions), entry.condition))
            || (entry.tag.empty() && entry.inputs.empty() && entry.ranges.empty() && entry.condition.empty()))
        {
            problems.push_back("deviations.json: invalid entry '" + entry.id + "'");
        }

        entries.push_back(std::move(entry));
    }

    if (entries.empty())
    {
        problems.push_back("deviations.json holds no entries");
    }

    return entries;
}

/// Replays one golden suite.
/// <param name="suite">The suite name (the file name without .json); deviation entries are matched by it.</param>
/// <param name="suite_text">The golden file's JSON text.</param>
/// <param name="read_model">Reads a model given the path written in the golden file (relative to conformance/).</param>
/// <param name="deviations">The deviation list; the counters of the applicable entries are updated.</param>
/// <param name="problems">Receives a message for every failure (values outside the tolerance, unreadable files, ...).</param>
/// <param name="compile">Compiles the model (default: lotfi::read_fll).</param>
inline outcome replay(const std::string& suite, const std::string& suite_text, const file_reader& read_model, std::vector<deviation>& deviations,
                      std::vector<std::string>& problems, const model_compiler& compile = compile_with_read_fll)
{
    outcome result;
    result.suite = suite;
    json_value document;
    std::string error;
    if (!lotfi_test::json_parser(suite_text).parse(document, error))
    {
        problems.push_back(suite + ": invalid JSON " + error);
        result.skipped = "invalid file";
        return result;
    }

    const json_value* model = document.find("model");
    const json_value* integration = document.find("integration");
    if (model == nullptr || integration == nullptr || model->string_or_empty("format") != "fll")
    {
        result.skipped = "the model is not .fll (the C++ runtime reads .fll only)";
        return result;
    }

    std::string model_text;
    const std::string model_path = model->string_or_empty("path");
    if (!read_model(model_path, model_text))
    {
        problems.push_back(suite + ": cannot read the model " + model_path);
        result.skipped = "model unreadable";
        return result;
    }

    // The integration the suite asks for (C# ConformanceData.IntegrationOf).
    lotfi::fll_read_options options;
    std::string kind = integration->string_or_empty("kind");
    for (char& c : kind)
    {
        c = lotfi::detail::ascii_lower(c);
    }

    const json_value* resolution = integration->find("resolution");
    const bool has_resolution = resolution != nullptr && resolution->type == json_value::kind::number;
    if (document.string_or_empty("compare") == "exact")
    {
        options.integration_override = lotfi::integration::exact();
    }
    else if (kind == "midpoint" && has_resolution)
    {
        options.integration_override = lotfi::integration::midpoint(static_cast<int>(resolution->number));
    }
    else if (kind == "exact")
    {
        options.integration_override = lotfi::integration::exact();
    }
    else if (kind == "auto")
    {
        options.integration_override = lotfi::integration::automatic();
    }
    else if (kind != "midpoint" && kind != "none" && kind != "model")
    {
        result.skipped = "integration '" + kind + "' is outside the C++ runtime (Riemann and Trapezoid are C#-only)";
        return result;
    }

    const compiled_model compiled = compile(model_text, options);
    if (compiled.system == nullptr)
    {
        problems.push_back(suite + ": the model does not load: " + compiled.error);
        result.skipped = "model error";
        return result;
    }

    const lotfi::fuzzy_system& system = *compiled.system;
    result.mode = options.integration_override ? detail::describe_integration(*options.integration_override) : kind == "none" ? "weighted" : "from model";
    if (const json_value* per_output = integration->find("perOutput"); per_output != nullptr && !options.integration_override)
    {
        for (std::size_t k = 0; k < per_output->keys.size(); ++k)
        {
            const std::size_t index = system.output_index(per_output->keys[k]);
            if (index == lotfi::fuzzy_system::npos
                || system.outputs()[index].integration_scheme != lotfi::integration::midpoint(static_cast<int>(per_output->items[k].number)))
            {
                problems.push_back(suite + ": per-output resolution of '" + per_output->keys[k] + "' differs from the model");
            }
        }

        result.mode = "midpoint (per output, from model)";
    }

    const json_value* tolerance_value = document.find("tolerance");
    const double tolerance = tolerance_value != nullptr ? tolerance_value->number : 0.0;
    result.relative = document.string_or_empty("toleranceMode") == "relative";
    std::vector<std::string> input_names;
    std::vector<std::string> output_names;
    const json_value* inputs = document.find("inputs");
    const json_value* outputs = document.find("outputs");
    const json_value* cases = document.find("cases");
    if (inputs == nullptr || outputs == nullptr || cases == nullptr)
    {
        problems.push_back(suite + ": the file has no inputs, outputs or cases");
        result.skipped = "invalid file";
        return result;
    }

    for (const json_value& name : inputs->items)
    {
        input_names.push_back(name.text);
    }

    for (const json_value& name : outputs->items)
    {
        output_names.push_back(name.text);
    }

    std::vector<std::size_t> input_order;
    std::vector<std::size_t> output_order;
    for (const std::string& name : input_names)
    {
        input_order.push_back(system.input_index(name));
    }

    for (const std::string& name : output_names)
    {
        output_order.push_back(system.output_index(name));
    }

    if (std::count(input_order.begin(), input_order.end(), lotfi::fuzzy_system::npos) > 0
        || std::count(output_order.begin(), output_order.end(), lotfi::fuzzy_system::npos) > 0 || input_order.size() != system.inputs().size())
    {
        problems.push_back(suite + ": the suite's variable names do not match the model");
        result.skipped = "variable mismatch";
        return result;
    }

    std::vector<deviation*> applicable;
    for (deviation& entry : deviations)
    {
        if (entry.suite == suite)
        {
            applicable.push_back(&entry);
            for (const std::string& name : entry.outputs)
            {
                if (std::find(output_names.begin(), output_names.end(), name) == output_names.end())
                {
                    problems.push_back("deviation '" + entry.id + "': suite " + suite + " has no output '" + name + "'");
                }
            }
        }
    }

    lotfi::workspace scratch = system.create_workspace();
    std::vector<double> in(system.inputs().size());
    std::vector<double> out(system.outputs().size());
    for (const json_value& item : cases->items)
    {
        const std::vector<double> given = detail::numbers_of(item.find("in"));
        const std::vector<double> expected = detail::numbers_of(item.find("out"));
        const std::string tag = item.string_or_empty("tag");
        ++result.cases;
        for (std::size_t i = 0; i < given.size() && i < input_order.size(); ++i)
        {
            in[input_order[i]] = given[i];
        }

        if (compiled.evaluate)
        {
            compiled.evaluate(in.data(), in.size(), out.data(), out.size());
        }
        else
        {
            system.evaluate(in.data(), in.size(), out.data(), out.size(), scratch);
        }

        std::optional<detail::case_facts> facts;
        if (!applicable.empty())
        {
            facts.emplace(system, in);
        }

        std::string description;
        bool case_failed = expected.size() != output_order.size();
        if (case_failed)
        {
            // A case with the wrong number of outputs fails as a whole, even when the values it does have agree.
            ++result.failed;
        }

        for (std::size_t o = 0; o < expected.size() && o < output_order.size(); ++o)
        {
            const double actual = out[output_order[o]];
            result.actual.push_back(actual);
            const double delta = detail::difference(expected[o], actual);
            const double bound = result.relative && !std::isnan(expected[o]) ? tolerance * (std::max)(1.0, std::fabs(expected[o])) : tolerance;
            ++result.values;
            deviation* selected = nullptr;
            for (deviation* entry : applicable)
            {
                if (selected == nullptr && detail::excludes(*entry, input_names, output_names[o], tag, given, output_order[o], *facts, suite, problems))
                {
                    selected = entry;
                }
            }

            if (selected != nullptr)
            {
                ++result.excluded;
                ++selected->excluded;
                selected->differing += delta <= bound ? 0 : 1;
                double low = 0.0;
                double high = 0.0;
                if (selected->condition == "bisectorNotUnique" && facts->bisector_not_unique(output_order[o], &low, &high)
                    && std::fabs(actual - (0.5 * (low + high))) > 1e-9 * (high - low))
                {
                    // Self-check: where every point of a gap bisects the area, SPEC 2.4 returns the gap's midpoint.
                    problems.push_back(suite + ": a bisector on a zero-membership gap is not the gap's midpoint");
                }

                continue;
            }

            if (delta <= bound)
            {
                ++result.passed;
                result.worst = (std::max)(result.worst, std::isnan(actual) ? 0.0 : delta);
                continue;
            }

            ++result.failed;
            case_failed = true;
            description += " " + output_names[o] + "=" + show(actual) + " (expected " + show(expected[o]) + ", |d| " + show(delta) + ")";
        }

        if (case_failed && result.failures.size() < 5)
        {
            std::string where;
            for (const double value : given)
            {
                where += (where.empty() ? "" : ", ") + show(value);
            }

            result.failures.push_back(suite + ": in [" + where + "] [" + tag + "]:" + description);
        }
    }

    if (result.failed > 0)
    {
        problems.push_back(suite + ": " + std::to_string(result.failed) + " value(s) outside the tolerance " + show(tolerance) + (result.relative ? " (relative)" : ""));
    }

    return result;
}

/// Checks, after every suite has been replayed, that each deviation entry whose suite was replayed selected at least
/// one value that actually differs (as the C# DeviationListTests do); appends a message per stale entry.
inline void check_deviations_used(const std::vector<deviation>& deviations, const std::vector<outcome>& outcomes, std::vector<std::string>& problems)
{
    for (const deviation& entry : deviations)
    {
        const bool replayed = std::any_of(outcomes.begin(), outcomes.end(), [&entry](const outcome& o) { return o.suite == entry.suite && o.skipped.empty(); });
        if (replayed && entry.differing == 0)
        {
            problems.push_back("deviation '" + entry.id + "' excludes no value that differs");
        }
    }
}
} // namespace lotfi_conformance

#endif // LOTFI_TESTS_CONFORMANCE_REPLAY_HPP
