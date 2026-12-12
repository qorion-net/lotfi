// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi
//
// editing.hpp - what a model editor does with a model_document (document.hpp), as plain functions without any UI:
//
// * Validation (check_document): every problem the runtime would report, located at its field. Problems of a single
//   element (names, ranges, term parameters) are checked one by one with the reader's messages; then the written text
//   is compiled by the runtime itself, and a rule it rejects is set aside so that every broken rule is reported.
// * Edits: add, remove, reorder and rename variables, terms and rules. Renaming rewrites the rules token by token
//   (a name that is a prefix of another name, hedged and negated uses); removing leaves the rules that still use the
//   name in place, to be reported as unknown. New terms go into the widest gap of the variable's range.
// * Plot support: term curves, drag handles with the constraints that keep a term valid, snapping.
// * The minimal new model, and a lossless text form of a document for undo buffers.
#ifndef LOTFI_EDITING_HPP
#define LOTFI_EDITING_HPP

#include <algorithm>
#include <cmath>
#include <cstddef>
#include <optional>
#include <string>
#include <string_view>
#include <tuple>
#include <utility>
#include <vector>

#include "core.hpp"
#include "document.hpp"
#include "engine.hpp"
#include "fll.hpp"
#include "membership.hpp"
#include "rules.hpp"
#include "unicode.hpp"

namespace lotfi
{
/// A problem of a document, located at the field that causes it, in the words of the runtime.
struct document_problem
{
    document_location where;

    /// The reader's or compiler's message (for a rule: without the "Rule n, column c:" prefix and the quoted source
    /// line, since the location says which rule and where).
    std::string message;
};

/// The result of <c>check_document</c>.
struct document_check
{
    /// Every problem found; empty when the document is valid.
    std::vector<document_problem> problems;

    /// The compiled system (read without options, i.e. with the file's own integration) when there is no problem.
    std::optional<fuzzy_system> system;
};

/// The inputs or outputs of a document.
[[nodiscard]] inline std::vector<document_variable>& variables_of(model_document& document, bool input) noexcept
{
    return input ? document.inputs : document.outputs;
}

/// The inputs or outputs of a document.
[[nodiscard]] inline const std::vector<document_variable>& variables_of(const model_document& document, bool input) noexcept
{
    return input ? document.inputs : document.outputs;
}

namespace detail
{
// ---------------------------------------------------------------------------------------------------------------------
// Rule tokens with their positions (the tokenizer of rule_parser, which keeps only views).
// ---------------------------------------------------------------------------------------------------------------------

enum class rule_word : unsigned char
{
    name,
    keyword_is,
    keyword_with,
    keyword_other,
    other,
};

struct rule_word_token
{
    rule_word kind = rule_word::other;
    std::size_t offset = 0;
    std::size_t length = 0;
};

[[nodiscard]] inline std::vector<rule_word_token> tokenize_rule_words(std::string_view text)
{
    std::vector<rule_word_token> tokens;
    const std::size_t stop = comment_start(text, 0);
    std::size_t i = 0;
    while (i < stop)
    {
        const code_point here = decode_utf8(text, i);
        if (is_white_space(here.value))
        {
            i += here.length;
            continue;
        }

        const std::size_t start = i;
        if (is_identifier_start(here.value))
        {
            i += here.length;
            while (i < stop)
            {
                const code_point next = decode_utf8(text, i);
                if (!is_identifier_part(next.value))
                {
                    break;
                }

                i += next.length;
            }

            const std::string_view word = text.substr(start, i - start);
            const rule_word kind = equals_ascii_ignore_case(word, "is") ? rule_word::keyword_is
                : equals_ascii_ignore_case(word, "with")                ? rule_word::keyword_with
                : is_keyword(word)                                      ? rule_word::keyword_other
                                                                        : rule_word::name;
            tokens.push_back({kind, start, i - start});
            continue;
        }

        i += here.length;
        tokens.push_back({rule_word::other, start, i - start});
    }

    return tokens;
}

/// A proposition or consequent of a rule as written: the variable token and the term token (or none).
struct rule_reference
{
    std::size_t variable = 0;
    std::size_t term = no_index;
};

/// Finds every <c>name is [hedge...] term</c> the way the parser reads it: a name followed by <c>is</c> is a variable,
/// and of the names after <c>is</c> the last one is the term (a name followed by <c>is</c> starts the next proposition).
/// Works on rules that do not parse as well.
[[nodiscard]] inline std::vector<rule_reference> find_rule_references(const std::vector<rule_word_token>& tokens)
{
    std::vector<rule_reference> references;
    for (std::size_t i = 0; i + 1 < tokens.size(); ++i)
    {
        if (tokens[i].kind != rule_word::name || tokens[i + 1].kind != rule_word::keyword_is)
        {
            continue;
        }

        rule_reference reference;
        reference.variable = i;
        std::size_t j = i + 2;
        bool any = false;
        while (j < tokens.size() && tokens[j].kind == rule_word::name && !(any && j + 1 < tokens.size() && tokens[j + 1].kind == rule_word::keyword_is))
        {
            reference.term = j;
            any = true;
            ++j;
        }

        references.push_back(reference);
    }

    return references;
}

/// Replaces tokens (offset, length) of a text, given in increasing order of offset, by new text.
[[nodiscard]] inline std::string replace_tokens(std::string_view text, const std::vector<std::pair<rule_word_token, std::string_view>>& edits)
{
    std::string result;
    std::size_t from = 0;
    for (const auto& edit : edits)
    {
        result.append(text.substr(from, edit.first.offset - from));
        result.append(edit.second);
        from = edit.first.offset + edit.first.length;
    }

    result.append(text.substr(from));
    return result;
}

[[nodiscard]] inline std::string label_of(bool input, std::string_view name)
{
    return std::string(input ? "input" : "output") + " variable '" + std::string(name) + "'";
}

[[nodiscard]] inline const char* role_of(bool input) noexcept
{
    return input ? "Input" : "Output";
}

/// The number of parameters of a term type before the optional height (Linear: one per input; Discrete: none fixed).
[[nodiscard]] inline std::size_t shape_parameter_count(term_type type, std::size_t input_count) noexcept
{
    switch (type)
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
    case term_type::linear:
        return input_count + 1;
    case term_type::discrete:
        return 0;
    default:
        return 2;
    }
}

/// Whether a term type has a height parameter.
[[nodiscard]] inline bool has_height(term_type type) noexcept
{
    return type != term_type::constant && type != term_type::linear;
}

/// Increases or decreases a value to the next representable double.
[[nodiscard]] inline double step_toward(double value, double direction) noexcept
{
    return std::nextafter(value, direction);
}
} // namespace detail

// -------------------------------------------------------------------------------------------------------------------------
// Names.
// -------------------------------------------------------------------------------------------------------------------------

/// Why <paramref name="name"/> cannot name variable <paramref name="index"/> of the inputs or outputs (the reader's
/// message), or an empty string when it can. Names are unique across inputs and outputs.
[[nodiscard]] inline std::string variable_name_problem(const model_document& document, bool input, std::size_t index, std::string_view name)
{
    const std::string problem = detail::name_problem(name);
    if (!problem.empty())
    {
        return std::string(detail::role_of(input)) + " variable name is invalid: " + problem + ".";
    }

    for (const bool group : {true, false})
    {
        const std::vector<document_variable>& variables = variables_of(document, group);
        for (std::size_t i = 0; i < variables.size(); ++i)
        {
            if ((group != input || i != index) && variables[i].name == name)
            {
                return std::string(detail::role_of(input)) + " '" + std::string(name)
                    + "': a variable with this name already exists (names must be unique across inputs and outputs).";
            }
        }
    }

    return {};
}

/// Why <paramref name="name"/> cannot name term <paramref name="index"/> of a variable (the reader's message), or an
/// empty string when it can.
[[nodiscard]] inline std::string term_name_problem(const document_variable& variable, bool input, std::size_t index, std::string_view name)
{
    const std::string problem = detail::name_problem(name);
    if (!problem.empty())
    {
        return std::string(detail::role_of(input)) + " '" + variable.name + "': invalid term name: " + problem + ".";
    }

    for (std::size_t i = 0; i < variable.terms.size(); ++i)
    {
        if (i != index && variable.terms[i].name == name)
        {
            return std::string(detail::role_of(input)) + " '" + variable.name + "' already has a term named '" + std::string(name) + "'.";
        }
    }

    return {};
}

/// <paramref name="base"/> when <paramref name="taken"/> says it is free, else <c>base2</c>, <c>base3</c>, ...
template <class Taken>
[[nodiscard]] std::string unique_name(std::string_view base, const Taken& taken)
{
    std::string name(base);
    for (int suffix = 2; taken(name); ++suffix)
    {
        name = std::string(base) + std::to_string(suffix);
    }

    return name;
}

/// Rewrites the variable references of a rule: every <c>old is ...</c> becomes <c>name is ...</c>. Other text,
/// including names that merely start with <c>old</c>, is kept as written.
[[nodiscard]] inline std::string rename_variable_in_rule(std::string_view rule, std::string_view old_name, std::string_view new_name)
{
    const std::vector<detail::rule_word_token> tokens = detail::tokenize_rule_words(rule);
    std::vector<std::pair<detail::rule_word_token, std::string_view>> edits;
    for (const detail::rule_reference& reference : detail::find_rule_references(tokens))
    {
        const detail::rule_word_token& token = tokens[reference.variable];
        if (rule.substr(token.offset, token.length) == old_name)
        {
            edits.emplace_back(token, new_name);
        }
    }

    return detail::replace_tokens(rule, edits);
}

/// Rewrites the term references of a rule for one variable: <c>variable is [hedges] old</c> becomes
/// <c>variable is [hedges] name</c>; the same term name of another variable is kept.
[[nodiscard]] inline std::string rename_term_in_rule(std::string_view rule, std::string_view variable, std::string_view old_name, std::string_view new_name)
{
    const std::vector<detail::rule_word_token> tokens = detail::tokenize_rule_words(rule);
    std::vector<std::pair<detail::rule_word_token, std::string_view>> edits;
    for (const detail::rule_reference& reference : detail::find_rule_references(tokens))
    {
        const detail::rule_word_token& owner = tokens[reference.variable];
        if (reference.term == no_index || rule.substr(owner.offset, owner.length) != variable)
        {
            continue;
        }

        const detail::rule_word_token& token = tokens[reference.term];
        if (rule.substr(token.offset, token.length) == old_name)
        {
            edits.emplace_back(token, new_name);
        }
    }

    return detail::replace_tokens(rule, edits);
}

/// Renames a variable and rewrites the rules that use it. Returns the reason when the name cannot be used (nothing
/// changes then), or an empty string.
inline std::string rename_variable(model_document& document, bool input, std::size_t index, std::string_view name)
{
    std::vector<document_variable>& variables = variables_of(document, input);
    if (index >= variables.size())
    {
        return "There is no such variable.";
    }

    std::string problem = variable_name_problem(document, input, index, name);
    if (!problem.empty())
    {
        return problem;
    }

    const std::string old_name = variables[index].name;
    for (document_rule& rule : document.rules)
    {
        rule.text = rename_variable_in_rule(rule.text, old_name, name);
    }

    variables[index].name = std::string(name);
    return {};
}

/// Renames a term and rewrites the rules that use it (only where it belongs to this variable). Returns the reason
/// when the name cannot be used (nothing changes then), or an empty string.
inline std::string rename_term(model_document& document, bool input, std::size_t variable, std::size_t term, std::string_view name)
{
    std::vector<document_variable>& variables = variables_of(document, input);
    if (variable >= variables.size() || term >= variables[variable].terms.size())
    {
        return "There is no such term.";
    }

    std::string problem = term_name_problem(variables[variable], input, term, name);
    if (!problem.empty())
    {
        return problem;
    }

    const std::string old_name = variables[variable].terms[term].name;
    for (document_rule& rule : document.rules)
    {
        rule.text = rename_term_in_rule(rule.text, variables[variable].name, old_name, name);
    }

    variables[variable].terms[term].name = std::string(name);
    return {};
}

// -------------------------------------------------------------------------------------------------------------------------
// Terms: shapes, curves and handles.
// -------------------------------------------------------------------------------------------------------------------------

/// The membership function of a term, or the reason its parameters are invalid.
[[nodiscard]] inline result<membership_function> function_of(const document_term& term, std::size_t input_count)
{
    return membership_function::from_parameters(term.type, term.parameters, input_count);
}

/// The height of a term (its last parameter when present; 1 otherwise).
[[nodiscard]] inline double term_height(const document_term& term, std::size_t input_count) noexcept
{
    if (!detail::has_height(term.type))
    {
        return 1.0;
    }

    const std::size_t shape = detail::shape_parameter_count(term.type, input_count);
    const bool present = term.type == term_type::discrete ? term.parameters.size() % 2 == 1 : term.parameters.size() == shape + 1;
    return present ? term.parameters.back() : 1.0;
}

/// Sets the height of a term: a height of 1 is not written (as the writer of the C# library does).
inline void set_term_height(document_term& term, double height, std::size_t input_count)
{
    if (!detail::has_height(term.type))
    {
        return;
    }

    const std::size_t shape = detail::shape_parameter_count(term.type, input_count);
    const bool present = term.type == term_type::discrete ? term.parameters.size() % 2 == 1 : term.parameters.size() == shape + 1;
    if (present)
    {
        term.parameters.pop_back();
    }

    if (height != 1.0)
    {
        term.parameters.push_back(height);
    }
}

/// The names of a term's parameters, in order (the height included when present).
[[nodiscard]] inline std::vector<std::string> parameter_names(const document_term& term, std::size_t input_count)
{
    std::vector<std::string> names;
    switch (term.type)
    {
    case term_type::triangle:
        names = {"a", "b", "c"};
        break;
    case term_type::trapezoid:
        names = {"a", "b", "c", "d"};
        break;
    case term_type::gaussian:
        names = {"center", "sigma"};
        break;
    case term_type::gaussian_product:
        names = {"center1", "sigma1", "center2", "sigma2"};
        break;
    case term_type::bell:
        names = {"center", "width", "slope"};
        break;
    case term_type::sigmoid:
        names = {"inflection", "slope"};
        break;
    case term_type::sigmoid_difference:
    case term_type::sigmoid_product:
        names = {"left", "rising", "falling", "right"};
        break;
    case term_type::z_shape:
    case term_type::s_shape:
    case term_type::ramp:
    case term_type::rectangle:
        names = {"start", "end"};
        break;
    case term_type::pi_shape:
        names = {"bottomLeft", "topLeft", "topRight", "bottomRight"};
        break;
    case term_type::cosine:
    case term_type::spike:
        names = {"center", "width"};
        break;
    case term_type::concave:
        names = {"inflection", "end"};
        break;
    case term_type::binary:
        names = {"start", "direction"};
        break;
    case term_type::discrete:
        for (std::size_t i = 0; i + 1 < term.parameters.size(); i += 2)
        {
            names.push_back("x" + std::to_string((i / 2) + 1));
            names.push_back("y" + std::to_string((i / 2) + 1));
        }

        break;
    case term_type::constant:
        names = {"value"};
        break;
    case term_type::linear:
        for (std::size_t i = 0; i < input_count; ++i)
        {
            names.push_back("c" + std::to_string(i + 1));
        }

        names.emplace_back("constant");
        break;
    }

    if (term.type != term_type::discrete && term.type != term_type::linear && term.type != term_type::constant && term.parameters.size() > names.size())
    {
        names.emplace_back("height");
    }
    else if (term.type == term_type::discrete && term.parameters.size() % 2 == 1)
    {
        names.emplace_back("height");
    }

    return names;
}

/// A term as a polyline on <c>[minimum, maximum]</c> for plotting: the exact breakpoints of piecewise-linear terms,
/// <paramref name="segments"/> uniform segments plus the characteristic points of smooth ones. Empty for Constant and
/// Linear terms (Takagi-Sugeno consequents are not fuzzy sets) and for invalid parameters.
[[nodiscard]] inline std::optional<piecewise_linear> term_curve(const document_term& term, double minimum, double maximum, std::size_t input_count, int segments = 256)
{
    if (!detail::is_finite(minimum) || !detail::is_finite(maximum) || !(minimum < maximum))
    {
        return std::nullopt;
    }

    auto function = function_of(term, input_count);
    if (!function || function.value().is_sugeno_consequent())
    {
        return std::nullopt;
    }

    auto curve = function.value().to_piecewise_linear(minimum, maximum, segments);
    if (!curve)
    {
        return std::nullopt;
    }

    return std::move(curve).value();
}

/// What a drag handle changes.
enum class handle_kind : unsigned char
{
    /// A breakpoint of a piecewise-linear term: the parameter is the handle's x.
    point,
    /// The centre of a Gaussian or bell term.
    center,
    /// The width of a Gaussian (sigma) or bell term: the distance of the handle from the centre.
    width,
};

/// A drag handle of a term: where it is drawn and which parameter it moves.
struct term_handle
{
    std::size_t parameter = 0;
    double x = 0.0;
    double y = 0.0;
    handle_kind kind = handle_kind::point;
};

/// The drag handles of a term within <c>[minimum, maximum]</c>: one per finite breakpoint of a triangle, trapezoid,
/// ramp or rectangle; the centre and a width handle of a Gaussian or bell term; none for other types or invalid
/// parameters.
[[nodiscard]] inline std::vector<term_handle> term_handles(const document_term& term, double minimum, double maximum, std::size_t input_count)
{
    std::vector<term_handle> handles;
    if (!function_of(term, input_count))
    {
        return handles;
    }

    const double h = term_height(term, input_count);
    const std::vector<double>& p = term.parameters;
    const auto add = [&](std::size_t parameter, double x, double y, handle_kind kind) {
        if (detail::is_finite(x) && x >= minimum && x <= maximum)
        {
            handles.push_back(term_handle{parameter, x, y, kind});
        }
    };

    switch (term.type)
    {
    case term_type::triangle:
        add(0, p[0], 0.0, handle_kind::point);
        add(1, p[1], h, handle_kind::point);
        add(2, p[2], 0.0, handle_kind::point);
        break;
    case term_type::trapezoid:
        add(0, p[0], 0.0, handle_kind::point);
        add(1, p[1], h, handle_kind::point);
        add(2, p[2], h, handle_kind::point);
        add(3, p[3], 0.0, handle_kind::point);
        break;
    case term_type::ramp:
        add(0, p[0], 0.0, handle_kind::point);
        add(1, p[1], h, handle_kind::point);
        break;
    case term_type::rectangle:
        add(0, p[0], h, handle_kind::point);
        add(1, p[1], h, handle_kind::point);
        break;
    case term_type::gaussian:
    {
        add(0, p[0], h, handle_kind::center);
        const double right = p[0] + p[1];
        add(1, right <= maximum ? right : p[0] - p[1], h * std::exp(-0.5), handle_kind::width);
        break;
    }
    case term_type::bell:
    {
        add(0, p[0], h, handle_kind::center);
        const double width = std::fabs(p[1]);
        add(1, p[0] + width <= maximum ? p[0] + width : p[0] - width, 0.5 * h, handle_kind::width);
        break;
    }
    default:
        break;
    }

    return handles;
}

/// <paramref name="x"/> rounded to the nearest hundredth of the range (Ctrl while dragging).
[[nodiscard]] inline double snap_to_range(double x, double minimum, double maximum) noexcept
{
    const double span = maximum - minimum;
    const double steps = std::round((x - minimum) / span * 100.0);
    return minimum + (span * steps / 100.0);
}

/// Moves a handle of a term to <paramref name="x"/> (snapped first when <paramref name="snap"/>), within the range and
/// the term's neighbouring parameters so that the term stays valid (a <= b <= c, a ramp keeps its direction, a width
/// stays positive). Returns whether the term changed.
inline bool drag_handle(document_term& term, const term_handle& handle, double x, double minimum, double maximum, bool snap)
{
    const std::size_t k = handle.parameter;
    std::size_t movable = 0;
    switch (term.type)
    {
    case term_type::triangle:
        movable = 3;
        break;
    case term_type::trapezoid:
        movable = 4;
        break;
    case term_type::ramp:
    case term_type::rectangle:
    case term_type::gaussian:
    case term_type::bell:
        movable = 2;
        break;
    default:
        break;
    }

    if (!detail::is_finite(x) || k >= movable || term.parameters.size() < movable)
    {
        return false;
    }

    x = snap ? snap_to_range(x, minimum, maximum) : x;
    std::vector<double>& p = term.parameters;
    double lower = minimum;
    double upper = maximum;
    double value = x;
    const double infinity = detail::infinity();
    switch (term.type)
    {
    case term_type::triangle:
    case term_type::trapezoid:
    {
        const std::size_t last = movable - 1;
        lower = (std::max)(lower, k > 0 ? p[k - 1] : -infinity);
        upper = (std::min)(upper, k < last ? p[k + 1] : infinity);
        break;
    }
    case term_type::ramp:
    {
        const std::size_t other = 1 - k;
        const bool before = k == 0 ? p[0] < p[1] : p[1] < p[0];
        if (before)
        {
            upper = (std::min)(upper, detail::step_toward(p[other], -infinity));
        }
        else
        {
            lower = (std::max)(lower, detail::step_toward(p[other], infinity));
        }

        break;
    }
    case term_type::rectangle:
    {
        const std::size_t other = 1 - k;
        if (k == 0 ? p[0] <= p[1] : p[1] < p[0])
        {
            upper = (std::min)(upper, p[other]);
        }
        else
        {
            lower = (std::max)(lower, p[other]);
        }

        break;
    }
    case term_type::gaussian:
    case term_type::bell:
        if (handle.kind == handle_kind::width)
        {
            // The distance from the centre, at least a thousandth of the range.
            lower = (maximum - minimum) / 1000.0;
            upper = infinity;
            value = std::fabs(x - p[0]);
        }

        break;
    default:
        return false;
    }

    if (lower > upper)
    {
        return false;
    }

    value = (std::min)((std::max)(value, lower), upper);
    if (p[k] == value)
    {
        return false;
    }

    p[k] = value;
    return true;
}

namespace detail
{
/// Where a term is: its support and the middle of its highest region, as seen on the variable's range.
struct term_extent
{
    double left = 0.0;
    double peak = 0.0;
    double right = 0.0;
};

[[nodiscard]] inline std::optional<term_extent> extent_of(const document_term& term, double minimum, double maximum, std::size_t input_count)
{
    if (term.type == term_type::constant && term.parameters.size() == 1 && is_finite(term.parameters[0]))
    {
        const double value = min_of(max_of(term.parameters[0], minimum), maximum);
        return term_extent{value, value, value};
    }

    const std::optional<piecewise_linear> curve = term_curve(term, minimum, maximum, input_count, 256);
    if (!curve || curve->xs().empty())
    {
        return std::nullopt;
    }

    const std::vector<double>& x = curve->xs();
    const std::vector<double>& y = curve->ys();
    double highest = 0.0;
    for (const double value : y)
    {
        highest = max_of(highest, value);
    }

    if (!(highest > 0))
    {
        return std::nullopt;
    }

    std::size_t first = x.size();
    std::size_t last = 0;
    std::size_t support_first = x.size();
    std::size_t support_last = 0;
    for (std::size_t i = 0; i < x.size(); ++i)
    {
        if (y[i] == highest)
        {
            first = first == x.size() ? i : first;
            last = i;
        }

        if (y[i] > 0)
        {
            support_first = support_first == x.size() ? i : support_first;
            support_last = i;
        }
    }

    const double left = support_first > 0 ? x[support_first - 1] : x[support_first];
    const double right = support_last + 1 < x.size() ? x[support_last + 1] : x[support_last];
    return term_extent{left, 0.5 * (x[first] + x[last]), right};
}

/// The widest interval between the peaks of the existing terms and the range ends.
[[nodiscard]] inline std::pair<double, double> widest_gap(const document_variable& variable, std::size_t input_count)
{
    std::vector<double> stops{variable.minimum, variable.maximum};
    for (const document_term& term : variable.terms)
    {
        if (const auto extent = extent_of(term, variable.minimum, variable.maximum, input_count))
        {
            stops.push_back(extent->peak);
        }
    }

    std::sort(stops.begin(), stops.end());
    std::pair<double, double> best{variable.minimum, variable.maximum};
    double widest = -1.0;
    for (std::size_t i = 0; i + 1 < stops.size(); ++i)
    {
        if (stops[i + 1] - stops[i] > widest)
        {
            widest = stops[i + 1] - stops[i];
            best = {stops[i], stops[i + 1]};
        }
    }

    return best;
}

/// Parameters of a new term of <paramref name="type"/> that covers <c>[left, right]</c> with its peak at
/// <paramref name="peak"/>.
[[nodiscard]] inline std::vector<double> default_parameters(term_type type, double left, double peak, double right, std::size_t input_count)
{
    const double width = right > left ? right - left : 1.0;
    switch (type)
    {
    case term_type::triangle:
        return {left, peak, right};
    case term_type::trapezoid:
        return {left, left + (0.25 * width), right - (0.25 * width), right};
    case term_type::gaussian:
        return {peak, 0.25 * width};
    case term_type::gaussian_product:
        return {peak - (0.125 * width), 0.125 * width, peak + (0.125 * width), 0.125 * width};
    case term_type::bell:
        return {peak, 0.25 * width, 2.0};
    case term_type::sigmoid:
        return {peak, 10.0 / width};
    case term_type::sigmoid_difference:
        return {left + (0.25 * width), 20.0 / width, 20.0 / width, right - (0.25 * width)};
    case term_type::sigmoid_product:
        return {left + (0.25 * width), 20.0 / width, -20.0 / width, right - (0.25 * width)};
    case term_type::z_shape:
    case term_type::s_shape:
    case term_type::ramp:
        return {left, right};
    case term_type::pi_shape:
        return {left, left + (0.25 * width), right - (0.25 * width), right};
    case term_type::rectangle:
        return {left + (0.25 * width), right - (0.25 * width)};
    case term_type::cosine:
        return {peak, width};
    case term_type::concave:
        return {left + (0.5 * width), right};
    case term_type::spike:
        return {peak, width};
    case term_type::binary:
        return {peak, infinity()};
    case term_type::discrete:
        return {left, 0.0, peak, 1.0, right, 0.0};
    case term_type::constant:
        return {peak};
    case term_type::linear:
    {
        std::vector<double> values(input_count, 0.0);
        values.push_back(peak);
        return values;
    }
    }

    return {};
}
} // namespace detail

/// Adds a term in the widest gap between the peaks of the existing terms (the range ends count as peaks): a triangle
/// for an input or a Mamdani output, a Constant at the gap's middle for a Takagi-Sugeno output, a ramp across the gap
/// for a Tsukamoto output. It gets a free name (<c>term</c>, <c>term2</c>, ...). Returns its index.
inline std::size_t add_term(model_document& document, bool input, std::size_t variable)
{
    std::vector<document_variable>& variables = variables_of(document, input);
    if (variable >= variables.size())
    {
        return no_index;
    }

    document_variable& target = variables[variable];
    const std::size_t inputs = document.inputs.size();
    const std::pair<double, double> gap = detail::widest_gap(target, inputs);
    const double middle = gap.first + (0.5 * (gap.second - gap.first));
    const system_kind kind = input ? system_kind::mamdani : infer_kind(document);
    const term_type type = kind == system_kind::sugeno ? term_type::constant : kind == system_kind::tsukamoto ? term_type::ramp : term_type::triangle;
    const std::vector<document_term>& existing = target.terms;
    document_term term;
    term.name = unique_name("term", [&existing](const std::string& name) {
        return std::any_of(existing.begin(), existing.end(), [&name](const document_term& other) { return other.name == name; });
    });
    term.type = type;
    term.parameters = detail::default_parameters(type, gap.first, middle, gap.second, inputs);
    target.terms.push_back(std::move(term));
    return target.terms.size() - 1;
}

/// Changes a term's type, with parameters that keep it where it was (its support and peak on the variable's range;
/// the whole range when its parameters are invalid). The height is reset to 1.
inline void set_term_type(model_document& document, bool input, std::size_t variable, std::size_t term, term_type type)
{
    std::vector<document_variable>& variables = variables_of(document, input);
    if (variable >= variables.size() || term >= variables[variable].terms.size())
    {
        return;
    }

    document_variable& owner = variables[variable];
    document_term& target = owner.terms[term];
    if (target.type == type)
    {
        return;
    }

    const std::size_t inputs = document.inputs.size();
    const double middle = owner.minimum + (0.5 * (owner.maximum - owner.minimum));
    detail::term_extent extent{owner.minimum, middle, owner.maximum};
    if (const auto found = detail::extent_of(target, owner.minimum, owner.maximum, inputs); found && found->right > found->left)
    {
        extent = *found;
    }

    target.type = type;
    target.parameters = detail::default_parameters(type, extent.left, extent.peak, extent.right, inputs);
}

/// Removes a term. Rules that use it stay and are reported as naming an unknown term.
inline void remove_term(model_document& document, bool input, std::size_t variable, std::size_t term)
{
    std::vector<document_variable>& variables = variables_of(document, input);
    if (variable < variables.size() && term < variables[variable].terms.size())
    {
        variables[variable].terms.erase(variables[variable].terms.begin() + static_cast<std::ptrdiff_t>(term));
    }
}

namespace detail
{
template <class Item>
bool move_item(std::vector<Item>& items, std::size_t from, std::size_t to)
{
    if (from >= items.size() || to >= items.size() || from == to)
    {
        return false;
    }

    Item item = std::move(items[from]);
    items.erase(items.begin() + static_cast<std::ptrdiff_t>(from));
    items.insert(items.begin() + static_cast<std::ptrdiff_t>(to), std::move(item));
    return true;
}
} // namespace detail

/// Moves a term to another position in its variable (the order of the terms is the order of the file).
inline bool move_term(model_document& document, bool input, std::size_t variable, std::size_t from, std::size_t to)
{
    std::vector<document_variable>& variables = variables_of(document, input);
    return variable < variables.size() && detail::move_item(variables[variable].terms, from, to);
}

// -------------------------------------------------------------------------------------------------------------------------
// Variables.
// -------------------------------------------------------------------------------------------------------------------------

namespace detail
{
/// Two terms for a new variable: <c>low</c> and <c>high</c> over the range, of a type that suits the system kind.
inline void add_default_terms(document_variable& variable, bool input, system_kind kind)
{
    const double low = variable.minimum;
    const double high = variable.maximum;
    if (input || kind == system_kind::mamdani)
    {
        variable.terms.push_back(document_term{"low", term_type::triangle, {low, low, high}});
        variable.terms.push_back(document_term{"high", term_type::triangle, {low, high, high}});
    }
    else if (kind == system_kind::sugeno)
    {
        variable.terms.push_back(document_term{"low", term_type::constant, {low}});
        variable.terms.push_back(document_term{"high", term_type::constant, {high}});
    }
    else
    {
        variable.terms.push_back(document_term{"low", term_type::ramp, {high, low}});
        variable.terms.push_back(document_term{"high", term_type::ramp, {low, high}});
    }
}

[[nodiscard]] inline bool variable_name_taken(const model_document& document, std::string_view name)
{
    for (const bool group : {true, false})
    {
        for (const document_variable& variable : variables_of(document, group))
        {
            if (variable.name == name)
            {
                return true;
            }
        }
    }

    return false;
}
} // namespace detail

/// Adds a variable with a free name (<c>input</c>, <c>input2</c>, ... or <c>output</c>, ...), the range [0, 1] and two
/// terms. A new output takes the defuzzifier, integration and aggregation of the first output, so the system kind does
/// not change; Linear terms get a zero coefficient for a new input. Returns its index.
inline std::size_t add_variable(model_document& document, bool input)
{
    // A first output brings its own defuzzifier (Centroid): the model is then Mamdani.
    const system_kind kind = !input && document.outputs.empty() ? system_kind::mamdani : infer_kind(document);
    document_variable variable;
    variable.name = unique_name(input ? "input" : "output", [&](const std::string& name) { return detail::variable_name_taken(document, name); });
    variable.minimum = 0.0;
    variable.maximum = 1.0;
    if (input)
    {
        variable.policy = out_of_range_policy::clamp;
        for (document_variable& output : document.outputs)
        {
            for (document_term& term : output.terms)
            {
                if (term.type == term_type::linear && term.parameters.size() == document.inputs.size() + 1)
                {
                    term.parameters.insert(term.parameters.end() - 1, 0.0);
                }
            }
        }
    }
    else
    {
        variable.default_value = 0.5;
        if (!document.outputs.empty())
        {
            const document_variable& first = document.outputs.front();
            variable.aggregation = first.aggregation;
            variable.defuzzifier = first.defuzzifier;
            variable.scheme = first.scheme;
        }
    }

    detail::add_default_terms(variable, input, kind);
    std::vector<document_variable>& variables = variables_of(document, input);
    variables.push_back(std::move(variable));
    return variables.size() - 1;
}

/// Removes a variable. Rules that use it stay and are reported as naming an unknown variable; removing an input also
/// removes its coefficient from the Linear terms.
inline void remove_variable(model_document& document, bool input, std::size_t index)
{
    std::vector<document_variable>& variables = variables_of(document, input);
    if (index >= variables.size())
    {
        return;
    }

    if (input)
    {
        for (document_variable& output : document.outputs)
        {
            for (document_term& term : output.terms)
            {
                if (term.type == term_type::linear && term.parameters.size() == document.inputs.size() + 1)
                {
                    term.parameters.erase(term.parameters.begin() + static_cast<std::ptrdiff_t>(index));
                }
            }
        }
    }

    variables.erase(variables.begin() + static_cast<std::ptrdiff_t>(index));
}

/// Moves a variable to another position among the inputs or outputs (Linear coefficients follow their input).
inline bool move_variable(model_document& document, bool input, std::size_t from, std::size_t to)
{
    std::vector<document_variable>& variables = variables_of(document, input);
    if (from >= variables.size() || to >= variables.size() || from == to)
    {
        return false;
    }

    if (input)
    {
        for (document_variable& output : document.outputs)
        {
            for (document_term& term : output.terms)
            {
                if (term.type == term_type::linear && term.parameters.size() == document.inputs.size() + 1)
                {
                    std::vector<double> coefficients(term.parameters.begin(), term.parameters.end() - 1);
                    detail::move_item(coefficients, from, to);
                    std::copy(coefficients.begin(), coefficients.end(), term.parameters.begin());
                }
            }
        }
    }

    return detail::move_item(variables, from, to);
}

// -------------------------------------------------------------------------------------------------------------------------
// Rules.
// -------------------------------------------------------------------------------------------------------------------------

/// Sets a rule's text. A text that parses is stored in canonical form; a <c>with w</c> in it becomes the weight (without
/// one, the weight stays). A text that does not parse is stored as typed (line breaks become spaces) and reported.
inline void set_rule_text(model_document& document, std::size_t index, std::string_view text)
{
    if (index >= document.rules.size())
    {
        return;
    }

    std::string typed(text);
    std::replace(typed.begin(), typed.end(), '\r', ' ');
    std::replace(typed.begin(), typed.end(), '\n', ' ');
    document_rule& rule = document.rules[index];
    auto parsed = parse_rule_text(typed);
    if (!parsed)
    {
        rule.text = std::string(detail::trim_text(typed));
        return;
    }

    const std::vector<detail::rule_word_token> tokens = detail::tokenize_rule_words(typed);
    const bool weighted = std::any_of(tokens.begin(), tokens.end(), [](const detail::rule_word_token& token) { return token.kind == detail::rule_word::keyword_with; });
    rule.text = parsed.value().text;
    rule.weight = weighted ? parsed.value().weight : rule.weight;
}

/// Sets a rule's weight (-0 is stored as 0, as the rule language reads it). A weight outside [0, 1] is reported.
inline void set_rule_weight(model_document& document, std::size_t index, double weight)
{
    if (index < document.rules.size())
    {
        document.rules[index].weight = weight == 0 ? 0.0 : weight;
    }
}

/// Inserts an empty rule at <paramref name="index"/> (at the end for <c>no_index</c>) and returns its index; it is
/// reported as empty until it has a text.
inline std::size_t add_rule(model_document& document, std::size_t index = no_index)
{
    const std::size_t at = index > document.rules.size() ? document.rules.size() : index;
    document.rules.insert(document.rules.begin() + static_cast<std::ptrdiff_t>(at), document_rule{});
    return at;
}

/// Removes a rule.
inline void remove_rule(model_document& document, std::size_t index)
{
    if (index < document.rules.size())
    {
        document.rules.erase(document.rules.begin() + static_cast<std::ptrdiff_t>(index));
    }
}

/// Moves a rule to another position.
inline bool move_rule(model_document& document, std::size_t from, std::size_t to)
{
    return detail::move_item(document.rules, from, to);
}

// -------------------------------------------------------------------------------------------------------------------------
// Validation.
// -------------------------------------------------------------------------------------------------------------------------

namespace detail
{
[[nodiscard]] inline document_problem problem_at(const document_location& where, std::string message)
{
    return document_problem{where, std::move(message)};
}

/// Problems of single elements, in the reader's words: names, ranges, term parameters.
inline void check_elements(const model_document& document, std::vector<document_problem>& problems)
{
    // The C# writer refuses a name that would not read back unchanged.
    const char* name_problem_text = document.name.find_first_of("\r\n") != std::string::npos ? "a line break"
        : document.name.find('#') != std::string::npos                                       ? "'#', which starts a comment"
        : trim_text(document.name).size() != document.name.size()                            ? "leading or trailing whitespace, which is trimmed when it is read"
                                                                                             : nullptr;
    if (name_problem_text != nullptr)
    {
        document_location where;
        where.field = document_field::name;
        problems.push_back(problem_at(where, "The system name '" + document.name + "' contains " + name_problem_text
                                                 + ", so it cannot be written to .fll and read back unchanged."));
    }

    // Names as the reader checks them: inputs, then outputs; a duplicate is reported at its later occurrence.
    const std::size_t inputs = document.inputs.size();
    std::vector<std::string_view> seen;
    for (const bool input : {true, false})
    {
        const std::vector<document_variable>& variables = variables_of(document, input);
        for (std::size_t v = 0; v < variables.size(); ++v)
        {
            const document_variable& variable = variables[v];
            const std::string invalid = name_problem(variable.name);
            if (!invalid.empty())
            {
                problems.push_back(problem_at(variable_location(input, v, document_field::name),
                                              std::string(role_of(input)) + " variable name is invalid: " + invalid + "."));
            }
            else if (std::find(seen.begin(), seen.end(), variable.name) != seen.end())
            {
                problems.push_back(problem_at(variable_location(input, v, document_field::name),
                                              std::string(role_of(input)) + " '" + variable.name
                                                  + "': a variable with this name already exists (names must be unique across inputs and outputs)."));
            }

            seen.emplace_back(variable.name);

            if (!is_finite(variable.minimum) || !is_finite(variable.maximum) || !(variable.minimum < variable.maximum))
            {
                problems.push_back(problem_at(variable_location(input, v, document_field::range),
                                              "the range of " + label_of(input, variable.name) + " must be finite with min < max, but is ["
                                                  + format_number(variable.minimum) + ", " + format_number(variable.maximum) + "]."));
            }
            else if (!is_finite((variable.maximum - variable.minimum) * static_cast<double>(adaptive_interpolation::seed_segments)))
            {
                problems.push_back(problem_at(variable_location(input, v, document_field::range),
                                              std::string(role_of(input)) + " '" + variable.name + "': the range [" + format_number(variable.minimum) + ", "
                                                  + format_number(variable.maximum) + "] is too wide to compute with; its width must stay below about 1e306."));
            }

            for (std::size_t t = 0; t < variable.terms.size(); ++t)
            {
                const document_term& term = variable.terms[t];
                document_location where = variable_location(input, v, document_field::name);
                where.part = document_part::term;
                where.term = t;
                const std::string invalid_term = name_problem(term.name);
                bool duplicate = false;
                for (std::size_t o = 0; o < t; ++o)
                {
                    duplicate = duplicate || variable.terms[o].name == term.name;
                }

                if (!invalid_term.empty())
                {
                    problems.push_back(problem_at(where, std::string(role_of(input)) + " '" + variable.name + "': invalid term name: " + invalid_term + "."));
                }
                else if (duplicate)
                {
                    problems.push_back(problem_at(where, std::string(role_of(input)) + " '" + variable.name + "' already has a term named '" + term.name + "'."));
                }

                where.field = document_field::parameters;
                const auto function = function_of(term, inputs);
                if (!function)
                {
                    problems.push_back(problem_at(where, "term '" + term.name + "' (" + std::string(name_of(term.type)) + "): " + function.error().message));
                }
                else if (input && function.value().is_sugeno_consequent())
                {
                    problems.push_back(problem_at(where, "term '" + term.name + "': " + std::string(name_of(term.type))
                                                             + " terms are Takagi-Sugeno consequents and cannot describe " + label_of(true, variable.name) + "."));
                }
            }
        }
    }
}

/// The first line of a message without the parser's "Rule n, column c: " prefix.
[[nodiscard]] inline std::string rule_message(const std::string& message)
{
    std::string first = message.substr(0, message.find('\n'));
    if (first.compare(0, 5, "Rule ") == 0)
    {
        const std::size_t colon = first.find(": ");
        if (colon != std::string::npos && first.find(", column ") < colon)
        {
            first.erase(0, colon + 2);
        }
    }

    return first;
}
} // namespace detail

/// Checks a document: every problem, located at its field (see the header comment), and the compiled system when
/// there is none. The text is read without read options, so the system integrates as the file says.
[[nodiscard]] inline document_check check_document(const model_document& document)
{
    document_check check;
    detail::check_elements(document, check.problems);
    if (!check.problems.empty())
    {
        return check;
    }

    // The runtime reports one problem at a time: a rule it rejects is set aside and the rest is read again, so that
    // every broken rule is found. Any other problem ends the search.
    model_document scratch = document;
    std::vector<std::size_t> rule_numbers(document.rules.size());
    for (std::size_t r = 0; r < rule_numbers.size(); ++r)
    {
        rule_numbers[r] = r;
    }

    for (;;)
    {
        std::vector<document_location> lines;
        const std::string text = write_fll(scratch, lines);
        auto compiled = read_fll(text);
        if (compiled)
        {
            // Without the rules set aside it may compile; it is the document's system only when nothing was set aside.
            if (check.problems.empty())
            {
                check.system = std::move(compiled).value();
            }

            break;
        }

        const error_info& error = compiled.error();
        const bool located = error.line > 0 && static_cast<std::size_t>(error.line) <= lines.size();
        document_location where = located ? lines[static_cast<std::size_t>(error.line) - 1] : document_location{};
        if (where.part == document_part::rule)
        {
            const std::size_t local = where.rule;
            const document_rule& rule = scratch.rules[local];
            const int column = error.column > 0 ? (std::max)(1, error.column - where.column) : 0;
            where.rule = rule_numbers[local];
            where.column = column;
            where.field = rule.weight != 1.0 && column > static_cast<int>(detail::code_point_count(rule.text)) ? document_field::weight : document_field::text;
            check.problems.push_back(detail::problem_at(where, detail::rule_message(error.message)));
            scratch.rules.erase(scratch.rules.begin() + static_cast<std::ptrdiff_t>(local));
            rule_numbers.erase(rule_numbers.begin() + static_cast<std::ptrdiff_t>(local));
            if (scratch.rules.empty())
            {
                break;
            }

            continue;
        }

        if (error.message == "The model has no rules.")
        {
            if (document.rules.empty())
            {
                document_location rules;
                rules.part = document_part::rule;
                rules.rule = no_index;
                check.problems.push_back(detail::problem_at(rules, error.message));
            }

            break;
        }

        where.column = 0;
        check.problems.push_back(detail::problem_at(where, detail::rule_message(error.message)));
        break;
    }

    // In document order: the model, the inputs, the outputs (each variable before its terms), the settings, the rules.
    const auto rank = [](const document_location& where) {
        const int group = where.part == document_part::model ? 0
            : where.part == document_part::variable || where.part == document_part::term ? (where.input ? 1 : 2)
            : where.part == document_part::settings ? 3
                                                    : 4;
        const std::size_t term = where.part == document_part::term ? where.term + 1 : 0;
        return std::make_tuple(group, where.part == document_part::rule ? where.rule : where.variable, term);
    };
    std::stable_sort(check.problems.begin(), check.problems.end(),
                     [&rank](const document_problem& left, const document_problem& right) { return rank(left.where) < rank(right.where); });
    return check;
}

/// Compiles a valid document with read options (e.g. the integration override of a game asset); fails with the first
/// problem otherwise.
[[nodiscard]] inline result<fuzzy_system> compile_document(const model_document& document, const fll_read_options& options = {})
{
    return read_fll(write_fll(document), options);
}

// -------------------------------------------------------------------------------------------------------------------------
// New models and the state text.
// -------------------------------------------------------------------------------------------------------------------------

/// The smallest useful model: input <c>input</c> and output <c>output</c> on [0, 1], two triangles each (<c>low</c>,
/// <c>high</c>), one rule; Mamdani with the C# library's defaults (Minimum, Maximum, Centroid with automatic, i.e.
/// exact, integration; inputs clamped; the output's default is the middle of its range).
[[nodiscard]] inline model_document new_model_document(std::string_view name)
{
    model_document document;
    document.name = std::string(name);
    add_variable(document, true);
    add_variable(document, false);
    document.outputs[0].scheme = integration::automatic();
    document.rules.push_back(document_rule{"if input is low then output is low", 1.0});
    return document;
}

namespace detail
{
[[nodiscard]] inline std::string escape_state(std::string_view text)
{
    if (text.empty())
    {
        return "%";
    }

    std::string escaped;
    for (const char c : text)
    {
        if (c == '%' || c == ' ' || c == '\t' || c == '\r' || c == '\n')
        {
            const char* digits = "0123456789ABCDEF";
            const auto byte = static_cast<unsigned char>(c);
            escaped += '%';
            escaped += digits[byte >> 4U];
            escaped += digits[byte & 0x0FU];
        }
        else
        {
            escaped += c;
        }
    }

    return escaped;
}

[[nodiscard]] inline bool unescape_state(std::string_view text, std::string& out)
{
    out.clear();
    if (text == "%")
    {
        return true;
    }

    for (std::size_t i = 0; i < text.size(); ++i)
    {
        if (text[i] != '%')
        {
            out += text[i];
            continue;
        }

        if (i + 2 >= text.size())
        {
            return false;
        }

        int value = 0;
        for (std::size_t k = 1; k <= 2; ++k)
        {
            const char c = text[i + k];
            const int digit = c >= '0' && c <= '9' ? c - '0' : c >= 'A' && c <= 'F' ? c - 'A' + 10 : -1;
            if (digit < 0)
            {
                return false;
            }

            value = (value * 16) + digit;
        }

        out += static_cast<char>(static_cast<unsigned char>(value));
        i += 2;
    }

    return true;
}

[[nodiscard]] inline std::vector<std::string_view> state_words(std::string_view line)
{
    std::vector<std::string_view> words;
    std::size_t start = 0;
    while (start <= line.size())
    {
        const std::size_t end = line.find(' ', start);
        words.push_back(line.substr(start, end == std::string_view::npos ? std::string_view::npos : end - start));
        if (end == std::string_view::npos)
        {
            break;
        }

        start = end + 1;
    }

    return words;
}

[[nodiscard]] inline const char* policy_word(out_of_range_policy policy) noexcept
{
    return policy == out_of_range_policy::clamp ? "clamp" : policy == out_of_range_policy::allow ? "allow" : "throw";
}

[[nodiscard]] inline const char* integration_word(integration_kind kind) noexcept
{
    return kind == integration_kind::automatic ? "auto" : kind == integration_kind::exact ? "exact" : "midpoint";
}
} // namespace detail

/// A lossless text form of a document, including states that are not valid models (for undo buffers: what the
/// <c>.fll</c> writer writes cannot always be read back while the document has problems). Numbers round-trip exactly.
[[nodiscard]] inline std::string save_state(const model_document& document)
{
    using detail::escape_state;
    using detail::format_round_trip;
    std::string text = "lotfi-document 1\n";
    text += "name " + escape_state(document.name) + "\n";
    text += "operators " + std::string(name_of(document.conjunction)) + " " + std::string(name_of(document.disjunction)) + " "
        + std::string(name_of(document.implication)) + "\n";
    const auto terms = [&text](const document_variable& variable) {
        for (const document_term& term : variable.terms)
        {
            text += "term " + escape_state(term.name) + " " + std::string(name_of(term.type));
            for (const double parameter : term.parameters)
            {
                text += " " + format_round_trip(parameter);
            }

            text += "\n";
        }
    };

    for (const document_variable& input : document.inputs)
    {
        text += "input " + escape_state(input.name) + " " + format_round_trip(input.minimum) + " " + format_round_trip(input.maximum) + " "
            + detail::policy_word(input.policy) + "\n";
        terms(input);
    }

    for (const document_variable& output : document.outputs)
    {
        text += "output " + escape_state(output.name) + " " + format_round_trip(output.minimum) + " " + format_round_trip(output.maximum) + " "
            + (output.lock_range ? "1" : "0") + " " + format_round_trip(output.default_value) + " " + std::string(name_of(output.aggregation)) + " "
            + std::string(name_of(output.defuzzifier)) + " " + detail::integration_word(output.scheme.kind) + " " + std::to_string(output.scheme.resolution)
            + "\n";
        terms(output);
    }

    for (const document_rule& rule : document.rules)
    {
        text += "rule " + format_round_trip(rule.weight) + " " + escape_state(rule.text) + "\n";
    }

    return text;
}

/// Reads the text of <c>save_state</c> back.
[[nodiscard]] inline result<model_document> load_state(std::string_view text)
{
    const auto fail = [](int line, const std::string& what) { return error_info{"invalid document state: " + what + ".", line, 0}; };
    const std::vector<std::string_view> lines = detail::split_lines(text);
    if (lines.empty() || lines[0] != "lotfi-document 1")
    {
        return fail(1, "expected 'lotfi-document 1'");
    }

    model_document document;
    document_variable* current = nullptr;
    for (std::size_t i = 1; i < lines.size(); ++i)
    {
        const int number = static_cast<int>(i + 1);
        if (lines[i].empty())
        {
            continue;
        }

        const std::vector<std::string_view> words = detail::state_words(lines[i]);
        const std::string_view key = words[0];
        const auto number_at = [&words](std::size_t k, double& value) { return k < words.size() && detail::parse_double(words[k], value); };
        if (key == "name" && words.size() == 2)
        {
            if (!detail::unescape_state(words[1], document.name))
            {
                return fail(number, "bad name");
            }
        }
        else if (key == "operators" && words.size() == 4)
        {
            const auto conjunction = tnorm_from_name(words[1]);
            const auto disjunction = snorm_from_name(words[2]);
            const auto implication = tnorm_from_name(words[3]);
            if (!conjunction || !disjunction || !implication)
            {
                return fail(number, "bad operators");
            }

            document.conjunction = *conjunction;
            document.disjunction = *disjunction;
            document.implication = *implication;
        }
        else if (key == "input" && words.size() == 5)
        {
            document_variable variable;
            if (!detail::unescape_state(words[1], variable.name) || !number_at(2, variable.minimum) || !number_at(3, variable.maximum))
            {
                return fail(number, "bad input");
            }

            variable.policy = words[4] == "clamp" ? out_of_range_policy::clamp : words[4] == "allow" ? out_of_range_policy::allow : out_of_range_policy::reject;
            document.inputs.push_back(std::move(variable));
            current = &document.inputs.back();
        }
        else if (key == "output" && words.size() == 10)
        {
            document_variable variable;
            const auto aggregation = snorm_from_name(words[6]);
            const auto defuzzifier = defuzzifier_from_name(words[7]);
            double resolution = 0.0;
            if (!detail::unescape_state(words[1], variable.name) || !number_at(2, variable.minimum) || !number_at(3, variable.maximum)
                || !number_at(5, variable.default_value) || !aggregation || !defuzzifier || !number_at(9, resolution))
            {
                return fail(number, "bad output");
            }

            variable.lock_range = words[4] == "1";
            variable.aggregation = *aggregation;
            variable.defuzzifier = *defuzzifier;
            variable.scheme.kind = words[8] == "auto" ? integration_kind::automatic : words[8] == "exact" ? integration_kind::exact : integration_kind::midpoint;
            variable.scheme.resolution = static_cast<int>(resolution);
            document.outputs.push_back(std::move(variable));
            current = &document.outputs.back();
        }
        else if (key == "term" && words.size() >= 3 && current != nullptr)
        {
            document_term term;
            const auto type = term_type_from_name(words[2]);
            if (!detail::unescape_state(words[1], term.name) || !type)
            {
                return fail(number, "bad term");
            }

            term.type = *type;
            for (std::size_t k = 3; k < words.size(); ++k)
            {
                double value = 0.0;
                if (!number_at(k, value))
                {
                    return fail(number, "bad term parameter");
                }

                term.parameters.push_back(value);
            }

            current->terms.push_back(std::move(term));
        }
        else if (key == "rule" && words.size() == 3)
        {
            document_rule rule;
            if (!number_at(1, rule.weight) || !detail::unescape_state(words[2], rule.text))
            {
                return fail(number, "bad rule");
            }

            document.rules.push_back(std::move(rule));
        }
        else
        {
            return fail(number, "unexpected line");
        }
    }

    return document;
}
} // namespace lotfi

#endif // LOTFI_EDITING_HPP
