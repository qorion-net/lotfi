// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi
//
// engine.hpp - the immutable, compiled fuzzy system and its evaluation: fuzzification of the referenced terms, rule
// activation, and one output pipeline per output variable (exact piecewise-linear Mamdani, FuzzyLite-compatible
// midpoint sampling, or weighted Sugeno / Tsukamoto). A port of the C# FuzzySystem, SystemCompiler, RuleResolver and
// Engine pipelines with the semantics of SPEC sections 2.4 and 2.5.
#ifndef LOTFI_ENGINE_HPP
#define LOTFI_ENGINE_HPP

#include <algorithm>
#include <cstddef>
#include <map>
#include <optional>
#include <string>
#include <string_view>
#include <utility>
#include <vector>

#include "core.hpp"
#include "membership.hpp"
#include "piecewise_linear.hpp"
#include "rules.hpp"

namespace lotfi
{
/// An input variable of a compiled system.
struct input_variable
{
    /// The variable name.
    std::string name;

    /// The lower end of the range.
    double minimum = 0.0;

    /// The upper end of the range.
    double maximum = 1.0;

    /// What happens to values outside the range.
    out_of_range_policy policy = out_of_range_policy::allow;

    /// The term names, in declaration order.
    std::vector<std::string> terms;

    /// The membership functions of the terms, parallel to <c>terms</c> (the C# <c>Term.Function</c>), for tools that
    /// plot or fuzzify a variable.
    std::vector<membership_function> term_functions;
};

/// An output variable of a compiled system.
struct output_variable
{
    /// The variable name.
    std::string name;

    /// The lower end of the range.
    double minimum = 0.0;

    /// The upper end of the range.
    double maximum = 1.0;

    /// The value returned when no rule fires or the aggregated set has no area (NaN is allowed).
    double default_value = detail::nan();

    /// Whether the crisp output (including the default) is clamped to the range (FuzzyLite <c>lock-range</c>).
    bool clamp_to_range = false;

    /// The aggregation operator (Mamdani; informational for Sugeno and Tsukamoto).
    snorm aggregation = snorm::maximum;

    /// The defuzzifier.
    defuzzifier_kind defuzzifier = defuzzifier_kind::centroid;

    /// The integration scheme of an integral defuzzifier.
    integration integration_scheme = integration::automatic();

    /// The term names, in declaration order.
    std::vector<std::string> terms;

    /// The membership functions of the terms, parallel to <c>terms</c> (the C# <c>Term.Function</c>), for tools that
    /// plot a variable.
    std::vector<membership_function> term_functions;
};

/// A consequent of a rule: an output variable and one of its terms, by position.
struct consequent_index
{
    /// The position of the output variable.
    std::size_t output = 0;

    /// The position of the term within the output variable.
    std::size_t term = 0;
};

/// One rule of an <c>explanation</c>.
struct rule_explanation
{
    /// The degree of the antecedent (before the weight).
    double antecedent_degree = 0.0;

    /// The rule weight (<c>with w</c>; 1 by default).
    double weight = 1.0;

    /// The activation: antecedent degree times weight.
    double activation = 0.0;

    /// Whether the antecedent is a single (possibly hedged) proposition.
    bool single_proposition = false;

    /// The consequents, in rule order.
    std::vector<consequent_index> consequents;
};

/// What one evaluation did, for tools and diagnostics (see <c>fuzzy_system::explain</c>).
struct explanation
{
    /// The input values after the out-of-range policy (as given when an input is NaN), in declared order.
    std::vector<double> inputs;

    /// Every rule, in order.
    std::vector<rule_explanation> rules;

    /// The crisp outputs, in declared order.
    std::vector<double> outputs;

    /// For every output, whether it is its <c>default:</c> because no rule fired or the aggregated set has no area
    /// (the C# <c>OutputExplanation.IsDefault</c>; false when an input is NaN).
    std::vector<bool> defaults;
};

class workspace;
class fuzzy_system;

namespace detail
{
/// A term of a model definition.
struct term_definition
{
    std::string name;
    membership_function function;
    int line = 0;
};

/// An input variable of a model definition.
struct input_definition
{
    std::string name;
    double minimum = 0.0;
    double maximum = 1.0;
    out_of_range_policy policy = out_of_range_policy::allow;
    std::vector<term_definition> terms;
    int line = 0;
};

/// An output variable of a model definition; unset operators fall back to the defaults of the system kind.
struct output_definition
{
    std::string name;
    double minimum = 0.0;
    double maximum = 1.0;
    double default_value = nan();
    bool clamp_to_range = false;
    std::optional<snorm> aggregation;
    std::optional<defuzzifier_kind> defuzzifier;
    integration scheme = integration::automatic();
    std::vector<term_definition> terms;
    int line = 0;
};

/// A rule of a model definition: the source line that holds it and the byte offset where the rule text starts.
struct rule_definition
{
    std::string line_text;
    std::size_t start = 0;
    int line = 0;
};

/// A complete, unvalidated model: what the <c>.fll</c> reader produces and the compiler consumes.
struct model_definition
{
    std::string name;
    system_kind kind = system_kind::mamdani;
    std::optional<tnorm> conjunction;
    std::optional<snorm> disjunction;
    std::optional<tnorm> implication;
    std::vector<input_definition> inputs;
    std::vector<output_definition> outputs;
    std::vector<rule_definition> rules;
    int rule_block_line = 0;
};

/// One step of a compiled antecedent, executed on a small value stack.
enum class op_code : unsigned char
{
    proposition,
    conjunction,
    disjunction,
};

/// A compiled antecedent step: push a (hedged) term degree, or combine the two topmost values.
struct instruction
{
    op_code code = op_code::proposition;
    std::size_t slot = 0;
    std::size_t hedge_begin = 0;
    std::size_t hedge_count = 0;
};

/// A compiled rule: its antecedent program <c>[begin, end)</c> and weight.
struct compiled_rule
{
    std::size_t begin = 0;
    std::size_t end = 0;
    double weight = 1.0;
};

/// How an output is computed.
enum class pipeline_kind : unsigned char
{
    exact,
    sampled,
    weighted,
};

/// Implications with an exact piecewise-linear form.
enum class exact_implication : unsigned char
{
    /// Minimum: <c>min(alpha, f)</c>.
    clip,
    /// AlgebraicProduct: <c>alpha f</c>.
    scale,
    /// BoundedDifference: <c>max(0, f + alpha - 1)</c>.
    lukasiewicz,
};

/// Aggregations with an exact piecewise-linear form.
enum class exact_aggregation : unsigned char
{
    /// Maximum: the upper envelope.
    maximum,
    /// BoundedSum: <c>min(1, f + g)</c>.
    bounded_sum,
    /// UnboundedSum: <c>f + g</c>.
    sum,
};

/// Computes one output from the rule activations. <c>consequent_rules[k]</c> and <c>consequent_terms[k]</c> list, in
/// rule order, every consequent that targets the output.
struct output_pipeline
{
    pipeline_kind kind = pipeline_kind::weighted;
    defuzzifier_kind defuzzifier = defuzzifier_kind::centroid;
    std::vector<std::size_t> consequent_rules;
    std::vector<std::size_t> consequent_terms;
    std::size_t term_count = 0;

    /// Whether rules that conclude the same term are merged first (max of their activations).
    bool merge = false;

    // Exact Mamdani: the used terms as piecewise-linear sets without zero tails, and untrimmed on the whole range (for
    // BoundedDifference with an activation above 1: then max(0, mu + alpha - 1) is positive where mu = 0, so the zero
    // tails matter).
    std::vector<std::vector<double>> term_xs;
    std::vector<std::vector<double>> term_ys;
    std::vector<std::vector<double>> full_xs;
    std::vector<std::vector<double>> full_ys;
    exact_implication implication = exact_implication::clip;
    exact_aggregation aggregation = exact_aggregation::maximum;
    std::size_t set_capacity = 0;

    // Sampled Mamdani: the midpoint grid and the term memberships tabulated on it.
    std::vector<double> grid;
    std::vector<std::vector<double>> membership;
    tnorm sampled_implication = tnorm::minimum;
    snorm sampled_aggregation = snorm::maximum;

    // Weighted (Sugeno / Tsukamoto).
    std::vector<membership_function> functions;
    bool tsukamoto = false;
    bool average = true;
    double minimum = 0.0;
    double maximum = 1.0;
};

/// Buffer sizes a workspace needs for a particular system.
struct workspace_layout
{
    std::size_t inputs = 0;
    std::size_t slots = 0;
    std::size_t rules = 0;
    std::size_t max_terms = 0;
    std::size_t max_samples = 0;
    std::size_t set_capacity = 0;
    std::size_t stack_depth = 0;
};

struct compiler;
} // namespace detail

/// Scratch buffers for evaluating a <c>fuzzy_system</c> without allocating. A workspace is not thread-safe: use one per
/// thread (the system itself is). Any workspace works with any system; it grows on first use and is then reused
/// without allocating. <c>fuzzy_system::create_workspace</c> returns one that is already sized.
class workspace
{
public:
    /// Creates an empty workspace (it grows on first use).
    workspace() = default;

private:
    friend class fuzzy_system;

    void prepare(const detail::workspace_layout& layout)
    {
        grow(admitted_, layout.inputs);
        grow(memberships_, layout.slots);
        grow(activations_, layout.rules);
        grow(term_activations_, layout.max_terms);
        grow(samples_, layout.max_samples);
        grow(stack_, layout.stack_depth);
        set_a_.reserve(layout.set_capacity);
        set_b_.reserve(layout.set_capacity);
        set_c_.reserve(layout.set_capacity);
    }

    static void grow(std::vector<double>& values, std::size_t size)
    {
        if (values.size() < size)
        {
            values.resize(size);
        }
    }

    std::vector<double> admitted_;
    std::vector<double> memberships_;
    std::vector<double> activations_;
    std::vector<double> term_activations_;
    std::vector<double> samples_;
    std::vector<double> stack_;
    detail::pwl_buffer set_a_;
    detail::pwl_buffer set_b_;
    detail::pwl_buffer set_c_;

    /// Which of the three set buffers holds the aggregated set of the latest exact output (-1 when nothing fired).
    int last_set_ = -1;

    [[nodiscard]] const detail::pwl_buffer* last_set() const noexcept
    {
        return last_set_ == 0 ? &set_a_ : last_set_ == 1 ? &set_b_ : last_set_ == 2 ? &set_c_ : nullptr;
    }
};

/// An immutable, compiled fuzzy inference system (Mamdani, Sugeno or Tsukamoto). Create one with <c>read_fll</c>.
/// All const member functions are thread-safe; evaluation with a caller-provided <c>workspace</c> allocates nothing
/// once the workspace has grown to the system's needs.
class fuzzy_system
{
public:
    /// Returned by <c>input_index</c> and <c>output_index</c> for an unknown name.
    static constexpr std::size_t npos = ~std::size_t{0};

    /// The system name (the <c>Engine:</c> line of a <c>.fll</c> file; may be empty).
    [[nodiscard]] const std::string& name() const noexcept
    {
        return name_;
    }

    /// The inference method.
    [[nodiscard]] system_kind kind() const noexcept
    {
        return kind_;
    }

    /// The T-norm for <c>and</c>.
    [[nodiscard]] tnorm conjunction() const noexcept
    {
        return conjunction_;
    }

    /// The S-norm for <c>or</c>.
    [[nodiscard]] snorm disjunction() const noexcept
    {
        return disjunction_;
    }

    /// The implication T-norm (Mamdani; informational for Sugeno and Tsukamoto).
    [[nodiscard]] tnorm implication() const noexcept
    {
        return implication_;
    }

    /// The input variables, in declared order (the order of positional inputs).
    [[nodiscard]] const std::vector<input_variable>& inputs() const noexcept
    {
        return inputs_;
    }

    /// The output variables, in declared order (the order of positional outputs).
    [[nodiscard]] const std::vector<output_variable>& outputs() const noexcept
    {
        return outputs_;
    }

    /// The rule texts (without comments), in order.
    [[nodiscard]] const std::vector<std::string>& rules() const noexcept
    {
        return rule_texts_;
    }

    /// The position of the input variable named <paramref name="variable"/> (case-sensitive), or <c>npos</c>.
    [[nodiscard]] std::size_t input_index(std::string_view variable) const noexcept
    {
        for (std::size_t i = 0; i < inputs_.size(); ++i)
        {
            if (inputs_[i].name == variable)
            {
                return i;
            }
        }

        return npos;
    }

    /// The position of the output variable named <paramref name="variable"/> (case-sensitive), or <c>npos</c>.
    [[nodiscard]] std::size_t output_index(std::string_view variable) const noexcept
    {
        for (std::size_t i = 0; i < outputs_.size(); ++i)
        {
            if (outputs_[i].name == variable)
            {
                return i;
            }
        }

        return npos;
    }

    /// A workspace already sized for this system.
    [[nodiscard]] workspace create_workspace() const
    {
        workspace scratch;
        scratch.prepare(layout_);
        return scratch;
    }

    /// Evaluates the system. Thread-safe for distinct workspaces; allocates nothing once <paramref name="scratch"/> has
    /// grown to this system's needs (always true for a workspace from <c>create_workspace</c>).
    /// <param name="input_values">One value per input variable, in declared order. A NaN input makes every output NaN.</param>
    /// <param name="input_count">Must equal <c>inputs().size()</c>.</param>
    /// <param name="output_values">Receives one value per output variable, in declared order.</param>
    /// <param name="output_capacity">Must be at least <c>outputs().size()</c>.</param>
    /// <returns>False when a count is wrong or a pointer is null (nothing written), or when an input with the
    /// <c>reject</c> policy is outside its range (every output NaN); true otherwise.</returns>
    bool evaluate(const double* input_values, std::size_t input_count, double* output_values, std::size_t output_capacity, workspace& scratch) const
    {
        if (input_count != inputs_.size() || output_capacity < outputs_.size() || (input_count > 0 && input_values == nullptr)
            || (!outputs_.empty() && output_values == nullptr))
        {
            return false;
        }

        for (std::size_t i = 0; i < input_count; ++i)
        {
            if (detail::is_nan(input_values[i]))
            {
                std::fill(output_values, output_values + outputs_.size(), detail::nan());
                return true;
            }
        }

        scratch.prepare(layout_);
        double* admitted = scratch.admitted_.data();
        for (std::size_t i = 0; i < input_count; ++i)
        {
            const input_variable& variable = inputs_[i];
            const double x = input_values[i];
            if (variable.policy == out_of_range_policy::reject && !(x >= variable.minimum && x <= variable.maximum))
            {
                std::fill(output_values, output_values + outputs_.size(), detail::nan());
                return false;
            }

            admitted[i] = admit(variable, x);
        }

        fire(admitted, scratch);
        for (std::size_t o = 0; o < pipelines_.size(); ++o)
        {
            double value = 0.0;
            const bool fired = evaluate_output(pipelines_[o], scratch.activations_.data(), admitted, scratch, value);
            output_values[o] = finish(outputs_[o], fired ? value : outputs_[o].default_value);
        }

        return true;
    }

    /// Convenience overload that allocates a temporary workspace and the result: returns one value per output, or an
    /// empty vector when <paramref name="input_values"/> does not hold one value per input.
    [[nodiscard]] std::vector<double> evaluate(const std::vector<double>& input_values) const
    {
        std::vector<double> output_values(outputs_.size());
        workspace scratch = create_workspace();
        if (!evaluate(input_values.data(), input_values.size(), output_values.data(), output_values.size(), scratch))
        {
            return {};
        }

        return output_values;
    }

    /// Evaluates the system and reports what every rule did, for diagnostics and tools (allocates). As in
    /// <c>evaluate</c>, a NaN input is checked first: then nothing is evaluated and no input policy applies; the inputs
    /// are reported as given, and every degree, activation and output is NaN. Empty when <paramref name="input_values"/>
    /// does not hold one value per input, or when (no input being NaN) an input with the <c>reject</c> policy is outside
    /// its range.
    [[nodiscard]] std::optional<explanation> explain(const std::vector<double>& input_values) const
    {
        if (input_values.size() != inputs_.size())
        {
            return std::nullopt;
        }

        explanation result;
        result.outputs.resize(outputs_.size());
        result.defaults.assign(outputs_.size(), false);
        if (std::any_of(input_values.begin(), input_values.end(), [](double value) { return detail::is_nan(value); }))
        {
            result.inputs = input_values;
            std::fill(result.outputs.begin(), result.outputs.end(), detail::nan());
            for (std::size_t r = 0; r < rules_.size(); ++r)
            {
                rule_explanation rule;
                rule.antecedent_degree = detail::nan();
                rule.weight = rules_[r].weight;
                rule.activation = detail::nan();
                rule.single_proposition = rules_[r].end - rules_[r].begin == 1;
                rule.consequents = rule_consequents_[r];
                result.rules.push_back(std::move(rule));
            }

            return result;
        }

        workspace scratch = create_workspace();
        if (!evaluate(input_values.data(), input_values.size(), result.outputs.data(), result.outputs.size(), scratch))
        {
            return std::nullopt;
        }

        for (std::size_t i = 0; i < input_values.size(); ++i)
        {
            result.inputs.push_back(admit(inputs_[i], input_values[i]));
        }

        fire(result.inputs.data(), scratch);
        for (std::size_t r = 0; r < rules_.size(); ++r)
        {
            rule_explanation rule;
            rule.antecedent_degree = antecedent_degree(rules_[r], scratch.memberships_.data(), scratch.stack_.data());
            rule.weight = rules_[r].weight;
            rule.activation = scratch.activations_[r];
            rule.single_proposition = rules_[r].end - rules_[r].begin == 1;
            rule.consequents = rule_consequents_[r];
            result.rules.push_back(std::move(rule));
        }

        for (std::size_t o = 0; o < pipelines_.size(); ++o)
        {
            double value = 0.0;
            result.defaults[o] = !evaluate_output(pipelines_[o], scratch.activations_.data(), result.inputs.data(), scratch, value);
        }

        return result;
    }

    /// The aggregated fuzzy set of a Mamdani output for the given inputs, for diagnostics and tools (allocates): the
    /// exact set of an exact pipeline, or the polygon through the samples of a sampled one. Empty for Sugeno and
    /// Tsukamoto outputs, invalid arguments, NaN inputs, or when no rule fired for the output.
    [[nodiscard]] std::optional<piecewise_linear> aggregated_set(const std::vector<double>& input_values, std::size_t output) const
    {
        if (input_values.size() != inputs_.size() || output >= outputs_.size() || pipelines_[output].kind == detail::pipeline_kind::weighted)
        {
            return std::nullopt;
        }

        for (const double value : input_values)
        {
            if (detail::is_nan(value))
            {
                return std::nullopt;
            }
        }

        workspace scratch = create_workspace();
        double* admitted = scratch.admitted_.data();
        for (std::size_t i = 0; i < input_values.size(); ++i)
        {
            const input_variable& variable = inputs_[i];
            if (variable.policy == out_of_range_policy::reject && !(input_values[i] >= variable.minimum && input_values[i] <= variable.maximum))
            {
                return std::nullopt;
            }

            admitted[i] = admit(variable, input_values[i]);
        }

        fire(admitted, scratch);
        const detail::output_pipeline& pipeline = pipelines_[output];
        double value = 0.0;
        if (pipeline.kind == detail::pipeline_kind::exact)
        {
            evaluate_exact(pipeline, scratch.activations_.data(), scratch, value);
            const detail::pwl_buffer* set = scratch.last_set();
            if (set == nullptr)
            {
                return std::nullopt;
            }

            return piecewise_linear::from_buffer(*set);
        }

        evaluate_sampled(pipeline, scratch.activations_.data(), scratch, value);
        std::vector<double> samples(scratch.samples_.begin(), scratch.samples_.begin() + static_cast<std::ptrdiff_t>(pipeline.grid.size()));
        if (std::none_of(samples.begin(), samples.end(), [](double sample) { return sample > 0; }))
        {
            return std::nullopt;
        }

        auto polygon = piecewise_linear::create(pipeline.grid, std::move(samples));
        if (!polygon)
        {
            return std::nullopt;
        }

        return std::move(polygon).value();
    }

private:
    friend struct detail::compiler;

    fuzzy_system() = default;

    [[nodiscard]] static double admit(const input_variable& variable, double x) noexcept
    {
        if (x >= variable.minimum && x <= variable.maximum)
        {
            return x;
        }

        if (variable.policy == out_of_range_policy::clamp && !detail::is_nan(x))
        {
            return detail::min_of(detail::max_of(x, variable.minimum), variable.maximum);
        }

        return x;
    }

    [[nodiscard]] static double finish(const output_variable& variable, double value) noexcept
    {
        return variable.clamp_to_range ? detail::min_of(detail::max_of(value, variable.minimum), variable.maximum) : value;
    }

    /// Fuzzifies the referenced (input, term) pairs and computes every rule activation.
    void fire(const double* admitted, workspace& scratch) const
    {
        double* memberships = scratch.memberships_.data();
        for (std::size_t s = 0; s < slot_inputs_.size(); ++s)
        {
            memberships[s] = slot_functions_[s].evaluate(admitted[slot_inputs_[s]]);
        }

        double* stack = scratch.stack_.data();
        double* activations = scratch.activations_.data();
        for (std::size_t r = 0; r < rules_.size(); ++r)
        {
            activations[r] = antecedent_degree(rules_[r], memberships, stack) * rules_[r].weight;
        }
    }

    /// Runs the antecedent program of a rule on a value stack.
    [[nodiscard]] double antecedent_degree(const detail::compiled_rule& rule, const double* memberships, double* stack) const noexcept
    {
        std::size_t depth = 0;
        for (std::size_t k = rule.begin; k < rule.end; ++k)
        {
            const detail::instruction& step = program_[k];
            if (step.code == detail::op_code::proposition)
            {
                double degree = memberships[step.slot];
                for (std::size_t h = step.hedge_count; h-- > 0;)
                {
                    degree = apply(hedges_[step.hedge_begin + h], degree);
                }

                stack[depth++] = degree;
            }
            else
            {
                const double right = stack[--depth];
                const double left = stack[depth - 1];
                stack[depth - 1] = step.code == detail::op_code::conjunction ? compute(conjunction_, left, right) : compute(disjunction_, left, right);
            }
        }

        return stack[0];
    }

    /// Writes, for every term of the output, the largest activation of the rules that conclude it, and returns whether
    /// any is positive.
    [[nodiscard]] static bool merge_activations(const detail::output_pipeline& pipeline, const double* activations, double* term_activations) noexcept
    {
        std::fill(term_activations, term_activations + pipeline.term_count, 0.0);
        bool any = false;
        for (std::size_t k = 0; k < pipeline.consequent_rules.size(); ++k)
        {
            const double activation = activations[pipeline.consequent_rules[k]];
            if (activation > 0)
            {
                double& slot = term_activations[pipeline.consequent_terms[k]];
                slot = detail::max_of(slot, activation);
                any = true;
            }
        }

        return any;
    }

    /// Computes the crisp value of one output; false when nothing fired or the result is undefined.
    bool evaluate_output(const detail::output_pipeline& pipeline, const double* activations, const double* admitted, workspace& scratch, double& value) const
    {
        switch (pipeline.kind)
        {
        case detail::pipeline_kind::exact:
            return evaluate_exact(pipeline, activations, scratch, value);
        case detail::pipeline_kind::sampled:
            return evaluate_sampled(pipeline, activations, scratch, value);
        case detail::pipeline_kind::weighted:
            return evaluate_weighted(pipeline, activations, admitted, value);
        }

        return false;
    }

    static bool evaluate_exact(const detail::output_pipeline& pipeline, const double* activations, workspace& scratch, double& value)
    {
        detail::pwl_buffer* set = &scratch.set_a_;
        detail::pwl_buffer* implied = &scratch.set_b_;
        detail::pwl_buffer* spare = &scratch.set_c_;
        bool any = false;
        if (pipeline.merge)
        {
            double* term_activations = scratch.term_activations_.data();
            if (merge_activations(pipeline, activations, term_activations))
            {
                for (std::size_t t = 0; t < pipeline.term_count; ++t)
                {
                    if (term_activations[t] > 0)
                    {
                        accumulate_exact(pipeline, t, term_activations[t], set, implied, spare, any);
                    }
                }
            }
        }
        else
        {
            for (std::size_t k = 0; k < pipeline.consequent_rules.size(); ++k)
            {
                const double activation = activations[pipeline.consequent_rules[k]];
                if (activation > 0)
                {
                    accumulate_exact(pipeline, pipeline.consequent_terms[k], activation, set, implied, spare, any);
                }
            }
        }

        scratch.last_set_ = !any ? -1 : set == &scratch.set_a_ ? 0 : set == &scratch.set_b_ ? 1 : 2;
        value = any ? defuzzify_exact(pipeline.defuzzifier, set->view()) : detail::nan();
        return !detail::is_nan(value);
    }

    /// Implies one term and aggregates it into <paramref name="set"/>, starting from the zero set:
    /// <c>aggregation(accumulated, implication(alpha, mu))</c> as FuzzyLite does, also when degrees exceed 1.
    static void accumulate_exact(const detail::output_pipeline& pipeline, std::size_t term, double activation, detail::pwl_buffer*& set,
                                 detail::pwl_buffer*& implied, detail::pwl_buffer*& spare, bool& any)
    {
        // BoundedSum aggregates the first implied set with the zero set: min(1, 0 + implied).
        const double cap = !any && pipeline.aggregation == detail::exact_aggregation::bounded_sum ? 1.0 : detail::infinity();
        const detail::pwl_view shape{pipeline.term_xs[term].data(), pipeline.term_ys[term].data(), pipeline.term_xs[term].size()};
        switch (pipeline.implication)
        {
        case detail::exact_implication::scale:
            detail::transform(shape, activation, 0.0, -detail::infinity(), cap, *implied);
            break;
        case detail::exact_implication::lukasiewicz:
            if (activation > 1)
            {
                const detail::pwl_view full{pipeline.full_xs[term].data(), pipeline.full_ys[term].data(), pipeline.full_xs[term].size()};
                detail::transform(full, 1.0, activation - 1.0, 0.0, cap, *implied);
            }
            else
            {
                detail::transform(shape, 1.0, activation - 1.0, 0.0, cap, *implied);
            }

            break;
        case detail::exact_implication::clip:
            detail::transform(shape, 1.0, 0.0, -detail::infinity(), detail::min_of(activation, cap), *implied);
            break;
        }

        if (!any)
        {
            std::swap(set, implied);
            any = true;
            return;
        }

        switch (pipeline.aggregation)
        {
        case detail::exact_aggregation::sum:
            detail::add(set->view(), implied->view(), *spare);
            std::swap(set, spare);
            break;
        case detail::exact_aggregation::bounded_sum:
            detail::add(set->view(), implied->view(), *spare);
            detail::transform(spare->view(), 1.0, 0.0, -detail::infinity(), 1.0, *implied);
            std::swap(set, implied);
            break;
        case detail::exact_aggregation::maximum:
            detail::envelope(set->view(), implied->view(), *spare);
            std::swap(set, spare);
            break;
        }
    }

    /// The crisp value, or NaN (the default applies) when the set has no area, for every defuzzifier.
    [[nodiscard]] static double defuzzify_exact(defuzzifier_kind defuzzifier, detail::pwl_view set) noexcept
    {
        switch (defuzzifier)
        {
        case defuzzifier_kind::centroid:
            return detail::centroid(set);
        case defuzzifier_kind::bisector:
            return detail::bisector(set);
        case defuzzifier_kind::smallest_of_maxima:
            return detail::maxima_smallest(set);
        case defuzzifier_kind::largest_of_maxima:
            return detail::maxima_largest(set);
        default:
            return detail::maxima_mean(set);
        }
    }

    static bool evaluate_sampled(const detail::output_pipeline& pipeline, const double* activations, workspace& scratch, double& value)
    {
        const std::size_t count = pipeline.grid.size();
        double* samples = scratch.samples_.data();
        std::fill(samples, samples + count, 0.0);
        bool any = false;
        if (pipeline.merge)
        {
            double* term_activations = scratch.term_activations_.data();
            if (merge_activations(pipeline, activations, term_activations))
            {
                for (std::size_t t = 0; t < pipeline.term_count; ++t)
                {
                    if (term_activations[t] > 0)
                    {
                        accumulate_sampled(pipeline, pipeline.membership[t], term_activations[t], samples);
                        any = true;
                    }
                }
            }
        }
        else
        {
            for (std::size_t k = 0; k < pipeline.consequent_rules.size(); ++k)
            {
                const double activation = activations[pipeline.consequent_rules[k]];
                if (activation > 0)
                {
                    accumulate_sampled(pipeline, pipeline.membership[pipeline.consequent_terms[k]], activation, samples);
                    any = true;
                }
            }
        }

        value = any ? defuzzify_midpoint(pipeline.defuzzifier, pipeline.grid.data(), samples, count) : detail::nan();
        return !detail::is_nan(value);
    }

    static void accumulate_sampled(const detail::output_pipeline& pipeline, const std::vector<double>& membership, double activation, double* samples) noexcept
    {
        for (std::size_t i = 0; i < membership.size(); ++i)
        {
            samples[i] = compute(pipeline.sampled_aggregation, samples[i], compute(pipeline.sampled_implication, activation, membership[i]));
        }
    }

    /// FuzzyLite-compatible midpoint quadrature (the C# MidpointScheme and SamplingScheme): centroid
    /// <c>sum x mu / sum mu</c>; bisector = mean of the samples whose normalised cumulative sum is closest to one half;
    /// maxima = samples exactly equal to the largest sample. NaN when no sample is positive.
    [[nodiscard]] static double defuzzify_midpoint(defuzzifier_kind defuzzifier, const double* x, const double* mu, std::size_t count) noexcept
    {
        double peak = -detail::infinity();
        for (std::size_t i = 0; i < count; ++i)
        {
            peak = detail::max_of(peak, mu[i]);
        }

        if (!(peak > 0))
        {
            return detail::nan();
        }

        switch (defuzzifier)
        {
        case defuzzifier_kind::centroid:
        {
            double moment = 0.0;
            double mass = 0.0;
            for (std::size_t i = 0; i < count; ++i)
            {
                moment += x[i] * mu[i];
                mass += mu[i];
            }

            return moment / mass;
        }
        case defuzzifier_kind::bisector:
        {
            double total = 0.0;
            for (std::size_t i = 0; i < count; ++i)
            {
                total += mu[i];
            }

            double best = detail::infinity();
            double cumulative = 0.0;
            double sum = 0.0;
            int ties = 0;
            for (std::size_t i = 0; i < count; ++i)
            {
                cumulative += mu[i];
                const double distance = std::fabs((cumulative / total) - 0.5);
                if (distance < best)
                {
                    best = distance;
                    sum = x[i];
                    ties = 1;
                }
                else if (distance == best)
                {
                    sum += x[i];
                    ++ties;
                }
            }

            return sum / ties;
        }
        case defuzzifier_kind::mean_of_maxima:
        {
            double sum = 0.0;
            int ties = 0;
            for (std::size_t i = 0; i < count; ++i)
            {
                if (mu[i] == peak)
                {
                    sum += x[i];
                    ++ties;
                }
            }

            return sum / ties;
        }
        case defuzzifier_kind::smallest_of_maxima:
        {
            std::size_t i = 0;
            while (mu[i] != peak)
            {
                ++i;
            }

            return x[i];
        }
        case defuzzifier_kind::largest_of_maxima:
        {
            std::size_t i = count - 1;
            while (mu[i] != peak)
            {
                --i;
            }

            return x[i];
        }
        default:
            return detail::nan();
        }
    }

    static bool evaluate_weighted(const detail::output_pipeline& pipeline, const double* activations, const double* admitted, double& value) noexcept
    {
        double weights = 0.0;
        double weighted = 0.0;
        for (std::size_t k = 0; k < pipeline.consequent_rules.size(); ++k)
        {
            const double w = activations[pipeline.consequent_rules[k]];
            if (w > 0)
            {
                const membership_function& function = pipeline.functions[pipeline.consequent_terms[k]];
                double z = 0.0;
                if (pipeline.tsukamoto)
                {
                    z = function.inverse(w, pipeline.minimum, pipeline.maximum);
                }
                else if (function.type() == term_type::linear)
                {
                    z = function.evaluate_linear(admitted);
                }
                else
                {
                    z = function.constant_value();
                }

                weights += w;
                weighted += w * z;
            }
        }

        if (!(weights > 0))
        {
            value = detail::nan();
            return false;
        }

        value = pipeline.average ? weighted / weights : weighted;
        return true;
    }

    std::string name_;
    system_kind kind_ = system_kind::mamdani;
    tnorm conjunction_ = tnorm::minimum;
    snorm disjunction_ = snorm::maximum;
    tnorm implication_ = tnorm::minimum;
    std::vector<input_variable> inputs_;
    std::vector<output_variable> outputs_;
    std::vector<std::string> rule_texts_;
    std::vector<std::size_t> slot_inputs_;
    std::vector<membership_function> slot_functions_;
    std::vector<hedge> hedges_;
    std::vector<detail::instruction> program_;
    std::vector<detail::compiled_rule> rules_;
    std::vector<std::vector<consequent_index>> rule_consequents_;
    std::vector<detail::output_pipeline> pipelines_;
    detail::workspace_layout layout_;
};

namespace detail
{
/// Validates a model definition and compiles it into a <c>fuzzy_system</c> (the C# SystemCompiler and RuleResolver).
struct compiler
{
    /// The resolution of the sampling fallback of automatic integration (operators without an exact form), also passed
    /// to <c>to_piecewise_linear</c> for piecewise-linear terms (which ignore it).
    static constexpr int auto_resolution = 1024;

    [[nodiscard]] static result<fuzzy_system> compile(const model_definition& model)
    {
        if (model.inputs.empty())
        {
            return error_info{"The model has no input variables.", 0, 0};
        }

        if (model.outputs.empty())
        {
            return error_info{"The model has no output variables.", 0, 0};
        }

        if (model.rules.empty())
        {
            return error_info{"The model has no rules.", model.rule_block_line, 0};
        }

        fuzzy_system compiled;
        compiled.name_ = model.name;
        compiled.kind_ = model.kind;
        const bool mamdani = model.kind == system_kind::mamdani;
        const bool sugeno = model.kind == system_kind::sugeno;
        compiled.conjunction_ = model.conjunction.value_or(sugeno ? tnorm::algebraic_product : tnorm::minimum);
        compiled.disjunction_ = model.disjunction.value_or(sugeno ? snorm::algebraic_sum : snorm::maximum);
        if (mamdani && !model.implication)
        {
            return error_info{"A Mamdani model needs an implication operator (e.g. 'implication: Minimum' in the rule block).", model.rule_block_line, 0};
        }

        compiled.implication_ = model.implication.value_or(sugeno ? tnorm::algebraic_product : tnorm::minimum);

        if (auto problem = check_terms(model); problem)
        {
            return *problem;
        }

        for (const input_definition& input : model.inputs)
        {
            input_variable variable;
            variable.name = input.name;
            variable.minimum = input.minimum;
            variable.maximum = input.maximum;
            variable.policy = input.policy;
            for (const term_definition& term : input.terms)
            {
                variable.terms.push_back(term.name);
                variable.term_functions.push_back(term.function);
            }

            compiled.inputs_.push_back(std::move(variable));
        }

        for (const output_definition& output : model.outputs)
        {
            output_variable variable;
            variable.name = output.name;
            variable.minimum = output.minimum;
            variable.maximum = output.maximum;
            variable.default_value = output.default_value;
            variable.clamp_to_range = output.clamp_to_range;
            variable.aggregation = output.aggregation.value_or(sugeno ? snorm::unbounded_sum : snorm::maximum);
            variable.defuzzifier = *output.defuzzifier;
            variable.integration_scheme = output.scheme;
            for (const term_definition& term : output.terms)
            {
                variable.terms.push_back(term.name);
                variable.term_functions.push_back(term.function);
            }

            compiled.outputs_.push_back(std::move(variable));
        }

        std::map<std::pair<std::size_t, std::size_t>, std::size_t> slots;
        std::vector<std::vector<std::pair<std::size_t, std::size_t>>> consequents(model.rules.size());
        std::size_t stack_depth = 1;
        for (std::size_t r = 0; r < model.rules.size(); ++r)
        {
            const rule_definition& definition = model.rules[r];
            const rule_source source{static_cast<int>(r + 1), definition.line, definition.line_text};
            auto parsed = rule_parser::parse(source, definition.start);
            if (!parsed)
            {
                return parsed.error();
            }

            const rule_syntax& syntax = parsed.value();
            compiled_rule rule;
            rule.begin = compiled.program_.size();
            rule.weight = syntax.weight;
            std::size_t depth = 0;
            if (auto problem = resolve_antecedent(model, compiled, source, syntax, slots, depth); problem)
            {
                return *problem;
            }

            rule.end = compiled.program_.size();
            stack_depth = (std::max)(stack_depth, depth);
            if (auto problem = resolve_consequents(model, source, syntax, consequents[r]); problem)
            {
                return *problem;
            }

            compiled.rules_.push_back(rule);
            std::vector<consequent_index> targets;
            for (const auto& consequent : consequents[r])
            {
                targets.push_back({consequent.first, consequent.second});
            }

            compiled.rule_consequents_.push_back(std::move(targets));
            const std::string_view text(definition.line_text);
            const std::size_t stop = comment_start(text, definition.start);
            compiled.rule_texts_.push_back(std::string(trim(text.substr(definition.start, stop - definition.start))));
        }

        compiled.slot_inputs_.resize(slots.size());
        compiled.slot_functions_.reserve(slots.size());
        std::vector<std::pair<std::size_t, std::size_t>> slot_terms(slots.size());
        for (const auto& entry : slots)
        {
            slot_terms[entry.second] = entry.first;
        }

        for (std::size_t s = 0; s < slot_terms.size(); ++s)
        {
            compiled.slot_inputs_[s] = slot_terms[s].first;
            compiled.slot_functions_.push_back(model.inputs[slot_terms[s].first].terms[slot_terms[s].second].function);
        }

        layout(compiled, slots.size(), stack_depth);
        for (std::size_t o = 0; o < model.outputs.size(); ++o)
        {
            auto pipeline = create_pipeline(model, compiled, o, consequents);
            if (!pipeline)
            {
                return pipeline.error();
            }

            compiled.pipelines_.push_back(std::move(pipeline).value());
        }

        for (const output_pipeline& pipeline : compiled.pipelines_)
        {
            compiled.layout_.max_samples = (std::max)(compiled.layout_.max_samples, pipeline.grid.size());
            compiled.layout_.set_capacity = (std::max)(compiled.layout_.set_capacity, pipeline.set_capacity);
        }

        return compiled;
    }

private:
    [[nodiscard]] static std::string_view trim(std::string_view text) noexcept
    {
        while (!text.empty() && (text.front() == ' ' || text.front() == '\t'))
        {
            text.remove_prefix(1);
        }

        while (!text.empty() && (text.back() == ' ' || text.back() == '\t' || text.back() == '\r'))
        {
            text.remove_suffix(1);
        }

        return text;
    }

    static void layout(fuzzy_system& compiled, std::size_t slot_count, std::size_t stack_depth)
    {
        workspace_layout& sizes = compiled.layout_;
        sizes.inputs = compiled.inputs_.size();
        sizes.slots = slot_count;
        sizes.rules = compiled.rules_.size();
        sizes.stack_depth = stack_depth;
        for (const output_variable& output : compiled.outputs_)
        {
            sizes.max_terms = (std::max)(sizes.max_terms, output.terms.size());
        }
    }

    /// Checks that every term and defuzzifier suits the system kind.
    [[nodiscard]] static std::optional<error_info> check_terms(const model_definition& model)
    {
        for (const input_definition& input : model.inputs)
        {
            for (const term_definition& term : input.terms)
            {
                if (term.function.is_sugeno_consequent())
                {
                    return error_info{"Input '" + input.name + "', term '" + term.name + "': " + std::string(term.function.type_name())
                                          + " terms are Sugeno consequents and cannot describe an input.",
                                      term.line, 0};
                }
            }
        }

        for (const output_definition& output : model.outputs)
        {
            const std::string label = "Output '" + output.name + "'";
            if (!output.defuzzifier)
            {
                return error_info{label + " has no defuzzifier.", output.line, 0};
            }

            const defuzzifier_kind defuzzifier = *output.defuzzifier;
            if (model.kind == system_kind::mamdani && is_weighted(defuzzifier))
            {
                return error_info{label + ": " + std::string(name_of(defuzzifier))
                                      + " needs a Sugeno or Tsukamoto system; Mamdani outputs use Centroid, Bisector, MeanOfMaximum, SmallestOfMaximum or LargestOfMaximum.",
                                  output.line, 0};
            }

            if (model.kind != system_kind::mamdani && !is_weighted(defuzzifier))
            {
                return error_info{label + ": " + std::string(name_of(model.kind)) + " outputs need WeightedAverage or WeightedSum, not "
                                      + std::string(name_of(defuzzifier)) + ".",
                                  output.line, 0};
            }

            if (model.kind == system_kind::mamdani && !output.aggregation)
            {
                return error_info{label + " needs an aggregation operator (e.g. 'aggregation: Maximum').", output.line, 0};
            }

            for (const term_definition& term : output.terms)
            {
                const std::string problem = term_problem(model.kind, term.function);
                if (!problem.empty())
                {
                    return error_info{label + ", term '" + term.name + "': " + problem, term.line, 0};
                }
            }
        }

        return std::nullopt;
    }

    [[nodiscard]] static std::string term_problem(system_kind kind, const membership_function& function)
    {
        const std::string type(function.type_name());
        switch (kind)
        {
        case system_kind::sugeno:
            return function.is_sugeno_consequent() ? std::string() : "Sugeno outputs need Constant or Linear terms, but this is a " + type + ".";
        case system_kind::tsukamoto:
            return function.is_monotonic()
                ? std::string()
                : "Tsukamoto outputs need strictly monotonic terms (Ramp, Sigmoid, SShape, ZShape or Concave with a positive height), but this " + type
                    + " is not.";
        case system_kind::mamdani:
            return function.is_sugeno_consequent() ? type + " terms are Sugeno consequents; Mamdani outputs need fuzzy sets such as Triangle or Gaussian."
                                                   : std::string();
        }

        return {};
    }

    [[nodiscard]] static std::size_t find_input(const model_definition& model, std::string_view variable) noexcept
    {
        for (std::size_t i = 0; i < model.inputs.size(); ++i)
        {
            if (model.inputs[i].name == variable)
            {
                return i;
            }
        }

        return fuzzy_system::npos;
    }

    [[nodiscard]] static std::size_t find_output(const model_definition& model, std::string_view variable) noexcept
    {
        for (std::size_t i = 0; i < model.outputs.size(); ++i)
        {
            if (model.outputs[i].name == variable)
            {
                return i;
            }
        }

        return fuzzy_system::npos;
    }

    [[nodiscard]] static std::size_t find_term(const std::vector<term_definition>& terms, std::string_view term) noexcept
    {
        for (std::size_t i = 0; i < terms.size(); ++i)
        {
            if (terms[i].name == term)
            {
                return i;
            }
        }

        return fuzzy_system::npos;
    }

    template <class Items>
    [[nodiscard]] static std::vector<std::string_view> names_of(const Items& items)
    {
        std::vector<std::string_view> names;
        for (const auto& item : items)
        {
            names.emplace_back(item.name);
        }

        return names;
    }

    [[nodiscard]] static std::vector<std::string_view> hedge_names()
    {
        return {"not", "very", "somewhat", "extremely", "seldom"};
    }

    /// Resolves the propositions of a rule and emits its antecedent program in post-order (left operand first).
    [[nodiscard]] static std::optional<error_info> resolve_antecedent(const model_definition& model, fuzzy_system& compiled, const rule_source& source,
                                                                      const rule_syntax& syntax, std::map<std::pair<std::size_t, std::size_t>, std::size_t>& slots,
                                                                      std::size_t& max_depth)
    {
        std::vector<std::pair<std::size_t, bool>> pending{{syntax.root, false}};
        std::size_t depth = 0;
        while (!pending.empty())
        {
            const auto [index, expanded] = pending.back();
            pending.pop_back();
            const expression_syntax& node = syntax.nodes[index];
            if (node.is_proposition)
            {
                instruction step;
                if (auto problem = resolve_proposition(model, compiled, source, syntax.propositions[node.left], slots, step); problem)
                {
                    return problem;
                }

                compiled.program_.push_back(step);
                max_depth = (std::max)(max_depth, ++depth);
                continue;
            }

            if (!expanded)
            {
                pending.emplace_back(index, true);
                pending.emplace_back(node.right, false);
                pending.emplace_back(node.left, false);
                continue;
            }

            if (node.is_and && !model.conjunction)
            {
                return error_info{"Rule " + std::to_string(source.number) + " uses 'and', but the rule block defines no conjunction (conjunction: none).",
                                  source.line, 0};
            }

            if (!node.is_and && !model.disjunction)
            {
                return error_info{"Rule " + std::to_string(source.number) + " uses 'or', but the rule block defines no disjunction (disjunction: none).",
                                  source.line, 0};
            }

            instruction step;
            step.code = node.is_and ? op_code::conjunction : op_code::disjunction;
            compiled.program_.push_back(step);
            --depth;
        }

        return std::nullopt;
    }

    [[nodiscard]] static std::optional<error_info> resolve_proposition(const model_definition& model, fuzzy_system& compiled, const rule_source& source,
                                                                       const proposition_syntax& proposition,
                                                                       std::map<std::pair<std::size_t, std::size_t>, std::size_t>& slots, instruction& step)
    {
        const token& variable = proposition.variable;
        const std::size_t input = find_input(model, variable.text);
        if (input == fuzzy_system::npos)
        {
            if (find_output(model, variable.text) != fuzzy_system::npos)
            {
                return rule_error(source, variable,
                                  "'" + std::string(variable.text) + "' is an output variable; the 'if' part of a rule can only use input variables.");
            }

            return rule_error(source, variable, "unknown input variable '" + std::string(variable.text) + "'.",
                              closest_name(variable.text, names_of(model.inputs)));
        }

        const input_definition& definition = model.inputs[input];
        step.hedge_begin = compiled.hedges_.size();
        step.hedge_count = proposition.hedges.size();
        for (std::size_t i = 0; i < proposition.hedges.size(); ++i)
        {
            const token& word = proposition.hedges[i];
            if (const auto modifier = hedge_from_name(word.text))
            {
                compiled.hedges_.push_back(*modifier);
                continue;
            }

            if (word.text == "any")
            {
                return rule_error(source, word, "the hedge 'any' is not supported.");
            }

            if (find_term(definition.terms, word.text) != fuzzy_system::npos)
            {
                const token& next = i + 1 < proposition.hedges.size() ? proposition.hedges[i + 1] : proposition.term;
                return rule_error(source, next,
                                  "unexpected '" + std::string(next.text) + "' after '" + std::string(variable.text) + " is " + std::string(word.text)
                                      + "'; expected 'and', 'or' or 'then'.");
            }

            return rule_error(source, word, "unknown hedge '" + std::string(word.text) + "'.", closest_name(word.text, hedge_names()));
        }

        const token& term = proposition.term;
        const std::size_t term_index = find_term(definition.terms, term.text);
        if (term_index == fuzzy_system::npos)
        {
            if (hedge_from_name(term.text))
            {
                return rule_error(source, term, "expected a term of variable '" + definition.name + "' after hedge '" + std::string(term.text) + "'.");
            }

            return rule_error(source, term, "unknown term '" + std::string(term.text) + "' for variable '" + definition.name + "'.",
                              closest_name(term.text, names_of(definition.terms)));
        }

        const auto key = std::make_pair(input, term_index);
        auto found = slots.find(key);
        if (found == slots.end())
        {
            found = slots.emplace(key, slots.size()).first;
        }

        step.code = op_code::proposition;
        step.slot = found->second;
        return std::nullopt;
    }

    [[nodiscard]] static std::optional<error_info> resolve_consequents(const model_definition& model, const rule_source& source, const rule_syntax& syntax,
                                                                       std::vector<std::pair<std::size_t, std::size_t>>& resolved)
    {
        for (const consequent_syntax& consequent : syntax.consequents)
        {
            const std::size_t output = find_output(model, consequent.variable.text);
            if (output == fuzzy_system::npos)
            {
                if (find_input(model, consequent.variable.text) != fuzzy_system::npos)
                {
                    return rule_error(source, consequent.variable,
                                      "'" + std::string(consequent.variable.text)
                                          + "' is an input variable; the 'then' part of a rule can only use output variables.");
                }

                return rule_error(source, consequent.variable, "unknown output variable '" + std::string(consequent.variable.text) + "'.",
                                  closest_name(consequent.variable.text, names_of(model.outputs)));
            }

            const std::size_t term = find_term(model.outputs[output].terms, consequent.term.text);
            if (term == fuzzy_system::npos)
            {
                return rule_error(source, consequent.term,
                                  "unknown term '" + std::string(consequent.term.text) + "' for variable '" + model.outputs[output].name + "'.",
                                  closest_name(consequent.term.text, names_of(model.outputs[output].terms)));
            }

            resolved.emplace_back(output, term);
        }

        return std::nullopt;
    }

    [[nodiscard]] static std::optional<exact_implication> exact_implication_of(tnorm implication) noexcept
    {
        switch (implication)
        {
        case tnorm::minimum:
            return exact_implication::clip;
        case tnorm::algebraic_product:
            return exact_implication::scale;
        case tnorm::bounded_difference:
            return exact_implication::lukasiewicz;
        default:
            return std::nullopt;
        }
    }

    [[nodiscard]] static std::optional<exact_aggregation> exact_aggregation_of(snorm aggregation) noexcept
    {
        switch (aggregation)
        {
        case snorm::maximum:
            return exact_aggregation::maximum;
        case snorm::bounded_sum:
            return exact_aggregation::bounded_sum;
        case snorm::unbounded_sum:
            return exact_aggregation::sum;
        default:
            return std::nullopt;
        }
    }

    [[nodiscard]] static result<output_pipeline> create_pipeline(const model_definition& model, const fuzzy_system& compiled, std::size_t index,
                                                                 const std::vector<std::vector<std::pair<std::size_t, std::size_t>>>& consequents)
    {
        const output_definition& output = model.outputs[index];
        const output_variable& variable = compiled.outputs_[index];
        output_pipeline pipeline;
        pipeline.defuzzifier = variable.defuzzifier;
        pipeline.term_count = output.terms.size();
        for (std::size_t r = 0; r < consequents.size(); ++r)
        {
            for (const auto& consequent : consequents[r])
            {
                if (consequent.first == index)
                {
                    pipeline.consequent_rules.push_back(r);
                    pipeline.consequent_terms.push_back(consequent.second);
                }
            }
        }

        if (model.kind != system_kind::mamdani)
        {
            pipeline.kind = pipeline_kind::weighted;
            pipeline.tsukamoto = model.kind == system_kind::tsukamoto;
            pipeline.average = variable.defuzzifier == defuzzifier_kind::weighted_average;
            pipeline.minimum = output.minimum;
            pipeline.maximum = output.maximum;
            for (const term_definition& term : output.terms)
            {
                pipeline.functions.push_back(term.function);
            }

            return pipeline;
        }

        std::vector<bool> used(output.terms.size(), false);
        for (const std::size_t term : pipeline.consequent_terms)
        {
            used[term] = true;
        }

        const integration scheme = variable.integration_scheme;
        const auto implication = exact_implication_of(compiled.implication_);
        const auto aggregation = exact_aggregation_of(variable.aggregation);
        if (scheme.kind == integration_kind::exact)
        {
            const std::string label = "Output '" + output.name + "' uses exact integration, but";
            if (!implication)
            {
                return error_info{label + " the implication " + std::string(name_of(compiled.implication_))
                                      + " has no exact piecewise-linear form (exact implications: Minimum, AlgebraicProduct, BoundedDifference).",
                                  output.line, 0};
            }

            if (!aggregation)
            {
                return error_info{label + " the aggregation " + std::string(name_of(variable.aggregation))
                                      + " has no exact piecewise-linear form (exact aggregations: Maximum, BoundedSum, UnboundedSum).",
                                  output.line, 0};
            }

            for (std::size_t t = 0; t < used.size(); ++t)
            {
                if (used[t] && !output.terms[t].function.is_piecewise_linear())
                {
                    return error_info{label + " term '" + output.terms[t].name + "' (" + std::string(output.terms[t].function.type_name())
                                          + ") is not piecewise-linear; use automatic integration to approximate it, or a piecewise-linear term.",
                                      output.terms[t].line, 0};
                }
            }
        }

        if ((scheme.kind == integration_kind::exact || scheme.kind == integration_kind::automatic) && implication && aggregation)
        {
            pipeline.kind = pipeline_kind::exact;
            pipeline.implication = *implication;
            pipeline.aggregation = *aggregation;

            // Rules that conclude the same term can be merged first: implying the largest activation once gives the same
            // envelope as implying each activation separately, because every supported implication is monotonic.
            pipeline.merge = *aggregation == exact_aggregation::maximum;
            pipeline.term_xs.resize(output.terms.size());
            pipeline.term_ys.resize(output.terms.size());
            pipeline.full_xs.resize(output.terms.size());
            pipeline.full_ys.resize(output.terms.size());
            std::size_t breakpoints = 0;
            for (std::size_t t = 0; t < output.terms.size(); ++t)
            {
                if (!used[t])
                {
                    continue;
                }

                auto set = term_set(output, output.terms[t].function);
                if (!set)
                {
                    return error_info{"Output '" + output.name + "', term '" + output.terms[t].name + "': " + set.error().message, output.terms[t].line, 0};
                }

                trim_zero_tails(set.value(), pipeline.term_xs[t], pipeline.term_ys[t]);
                pipeline.full_xs[t] = set.value().xs();
                pipeline.full_ys[t] = set.value().ys();
                breakpoints += 2 * pipeline.full_xs[t].size();
            }

            pipeline.set_capacity = (4 * breakpoints) + 16;
            return pipeline;
        }

        pipeline.kind = pipeline_kind::sampled;
        pipeline.sampled_implication = compiled.implication_;
        pipeline.sampled_aggregation = variable.aggregation;
        const int resolution = scheme.kind == integration_kind::midpoint ? scheme.resolution : auto_resolution;
        if (!integration::is_valid_resolution(resolution))
        {
            return error_info{"Output '" + output.name + "': the midpoint resolution must be from " + std::to_string(integration::min_resolution) + " to "
                                  + std::to_string(integration::max_resolution) + ", but is " + std::to_string(resolution) + ".",
                              output.line, 0};
        }

        const auto count = static_cast<std::size_t>(resolution);
        const double dx = (output.maximum - output.minimum) / static_cast<double>(resolution);
        pipeline.grid.resize(count);
        for (std::size_t i = 0; i < count; ++i)
        {
            pipeline.grid[i] = output.minimum + ((static_cast<double>(i) + 0.5) * dx);
        }

        pipeline.membership.resize(output.terms.size());
        for (std::size_t t = 0; t < output.terms.size(); ++t)
        {
            if (used[t])
            {
                pipeline.membership[t].resize(count);
                for (std::size_t i = 0; i < count; ++i)
                {
                    pipeline.membership[t][i] = output.terms[t].function.evaluate(pipeline.grid[i]);
                }
            }
        }

        // With Maximum aggregation, implying the largest activation of a term once equals the maximum of the separate
        // implications for the monotonic built-in implications, so rules on one term are merged first.
        pipeline.merge = variable.aggregation == snorm::maximum
            && (compiled.implication_ == tnorm::minimum || compiled.implication_ == tnorm::algebraic_product || compiled.implication_ == tnorm::bounded_difference);
        return pipeline;
    }

    /// The term on the output range: the exact set of a piecewise-linear term (restricted to the range, zero outside,
    /// should its breakpoints reach beyond it, so outputs cannot leave the range), otherwise the adaptive interpolant.
    [[nodiscard]] static result<piecewise_linear> term_set(const output_definition& output, const membership_function& function)
    {
        if (!function.is_piecewise_linear())
        {
            return adaptive_interpolation::interpolate(function, output.minimum, output.maximum);
        }

        auto set = function.to_piecewise_linear(output.minimum, output.maximum, auto_resolution);
        if (!set || (set.value().xs().front() >= output.minimum && set.value().xs().back() <= output.maximum))
        {
            return set;
        }

        const piecewise_linear& wide = set.value();
        pwl_buffer buffer((3 * wide.size()) + 4);
        restrict_to(wide.view(), output.minimum, output.maximum, buffer, true);
        return piecewise_linear::from_buffer(buffer);
    }

    /// Drops leading and trailing zero runs: sets are zero outside their breakpoints, so the function is unchanged
    /// while every later operation touches fewer breakpoints.
    static void trim_zero_tails(const piecewise_linear& set, std::vector<double>& x_values, std::vector<double>& y_values)
    {
        const std::vector<double>& x = set.xs();
        const std::vector<double>& y = set.ys();
        std::size_t first = 0;
        std::size_t last = x.size() - 1;
        while (last > first && y[first] == 0 && y[first + 1] == 0)
        {
            ++first;
        }

        while (last > first && y[last] == 0 && y[last - 1] == 0)
        {
            --last;
        }

        x_values.assign(x.begin() + static_cast<std::ptrdiff_t>(first), x.begin() + static_cast<std::ptrdiff_t>(last) + 1);
        y_values.assign(y.begin() + static_cast<std::ptrdiff_t>(first), y.begin() + static_cast<std::ptrdiff_t>(last) + 1);
    }
};
} // namespace detail
} // namespace lotfi

#endif // LOTFI_ENGINE_HPP
