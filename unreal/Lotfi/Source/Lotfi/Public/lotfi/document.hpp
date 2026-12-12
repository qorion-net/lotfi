// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi
//
// document.hpp - the model document: an editable description of a fuzzy model (variables with their ranges and
// settings, terms with their type and parameters, rules as text with weights, the operators, defuzzifiers and
// integrations, and the out-of-range policies of the Lotfi directives), read from FuzzyLite Language text and written
// back as text.
//
// * Reading goes through the runtime's own reader (fll.hpp), so a document holds exactly what the runtime would
//   evaluate: the settings the C# reader derives (operator defaults of the system kind, a directive over lock-range,
//   the integration of the file) are explicit fields. Rules are kept as canonical text plus a weight.
// * Writing is a port of the C# writer (src/Lotfi/IO/FllWriter.cs, FuzzyLite 6 layout, shortest round-trip numbers in
//   the .NET format): for the same model both write the same text, byte for byte. conformance/models/written-by-lotfi-fll
//   pins that for every .fll model of the conformance suite.
// * What the writer cannot keep (free comments, description lines, disabled rule blocks) is listed by
//   find_unsaved_content, so that a tool can say so before it overwrites a hand-written file.
//
// Editing operations, validation and the editor's helpers are in editing.hpp.
#ifndef LOTFI_DOCUMENT_HPP
#define LOTFI_DOCUMENT_HPP

#include <algorithm>
#include <cmath>
#include <cstddef>
#include <cstdio>
#include <optional>
#include <string>
#include <string_view>
#include <utility>
#include <vector>

#include "core.hpp"
#include "engine.hpp"
#include "fll.hpp"
#include "membership.hpp"
#include "rules.hpp"
#include "unicode.hpp"

namespace lotfi
{
/// A term of a document variable: a name, a FuzzyLite term type and its parameters as the writer writes them (the
/// type's parameters followed by the height when it is not 1; Discrete: x y pairs; Linear: one coefficient per input,
/// then the constant).
struct document_term
{
    std::string name;
    term_type type = term_type::triangle;
    std::vector<double> parameters;
};

/// An input or output variable of a document. The input settings are ignored for outputs and the reverse.
struct document_variable
{
    std::string name;
    double minimum = 0.0;
    double maximum = 1.0;
    std::vector<document_term> terms;

    /// Inputs: what happens to values outside the range (Clamp is <c>lock-range: true</c>; Throw is the directive
    /// <c># lotfi: out-of-range Throw</c>).
    out_of_range_policy policy = out_of_range_policy::clamp;

    /// Outputs: whether the crisp result (the default included) is clamped to the range (<c>lock-range</c>).
    bool lock_range = false;

    /// Outputs: the value when no rule fires (NaN is allowed).
    double default_value = detail::nan();

    /// Outputs: the aggregation operator.
    snorm aggregation = snorm::maximum;

    /// Outputs: the defuzzifier.
    defuzzifier_kind defuzzifier = defuzzifier_kind::centroid;

    /// Outputs with an integral defuzzifier: how the aggregated set is integrated (Auto and Exact are written as
    /// directives, Midpoint as the resolution of the defuzzifier line).
    integration scheme = integration::automatic();
};

/// A rule: its text without the weight (canonical when it parses) and its weight.
struct document_rule
{
    std::string text;
    double weight = 1.0;
};

/// An editable fuzzy model. The system kind is not stored: like the reader, the writer infers it from the outputs
/// (<c>infer_kind</c>).
struct model_document
{
    std::string name;
    tnorm conjunction = tnorm::minimum;
    snorm disjunction = snorm::maximum;
    tnorm implication = tnorm::minimum;
    std::vector<document_variable> inputs;
    std::vector<document_variable> outputs;
    std::vector<document_rule> rules;
};

/// Which part of a document something refers to.
enum class document_part : unsigned char
{
    /// The model as a whole (its name, or nothing in particular).
    model,
    /// The rule-block settings: the operators.
    settings,
    /// A variable (<c>document_location::input</c> and <c>variable</c>).
    variable,
    /// A term of a variable (<c>term</c> as well).
    term,
    /// A rule (<c>rule</c>).
    rule,
};

/// Which field of that part.
enum class document_field : unsigned char
{
    none,
    name,
    range,
    policy,
    lock_range,
    aggregation,
    defuzzifier,
    integration,
    default_value,
    parameters,
    conjunction,
    disjunction,
    implication,
    text,
    weight,
};

/// An index that refers to no element (e.g. the rule list as a whole).
inline constexpr std::size_t no_index = static_cast<std::size_t>(-1);

/// A place in a document, e.g. where a problem is.
struct document_location
{
    document_part part = document_part::model;
    document_field field = document_field::none;
    bool input = true;
    std::size_t variable = 0;
    std::size_t term = 0;
    std::size_t rule = 0;

    /// For a rule: the 1-based column (in code points) in the rule's text, 0 when unknown. For a written rule line: the
    /// number of code points before the rule's text.
    int column = 0;
};

/// Value equality of locations (the column included).
[[nodiscard]] inline bool operator==(const document_location& left, const document_location& right) noexcept
{
    return left.part == right.part && left.field == right.field && left.input == right.input && left.variable == right.variable && left.term == right.term
        && left.rule == right.rule && left.column == right.column;
}

/// Options of <c>write_fll</c> (the C# <c>FllWriteOptions</c>).
struct fll_write_options
{
    /// The indentation of the lines inside a section (spaces or tabs; FuzzyLite writes two spaces).
    std::string indent = "  ";

    /// The line ending: <c>"\n"</c> or <c>"\r\n"</c>.
    std::string new_line = "\n";
};

namespace detail
{
/// The shortest decimal text that reads back as <paramref name="value"/>, laid out like .NET's round-trip format ("R",
/// which the C# writer uses): fixed notation for decimal exponents from -5 to 16, otherwise <c>1.5E+17</c> /
/// <c>1E-05</c> (an upper-case E, a sign and at least two exponent digits); <c>-0</c> for negative zero;
/// <c>nan</c>, <c>inf</c> and <c>-inf</c> as FuzzyLite spells them. Independent of the C locale.
[[nodiscard]] inline std::string format_round_trip(double value)
{
    if (is_nan(value))
    {
        return "nan";
    }

    if (std::isinf(value))
    {
        return value > 0 ? "inf" : "-inf";
    }

    if (value == 0.0)
    {
        return std::signbit(value) ? "-0" : "0";
    }

    // The fewest significant digits that read back exactly: printf rounds correctly, so the first precision whose
    // result reads back gives the digits a shortest round-trip algorithm gives (the closest among the shortest).
    std::string digits;
    int exponent = 0;
    for (int precision = 1; precision <= 17; ++precision)
    {
        char buffer[64];
        const int written = std::snprintf(buffer, sizeof buffer, "%.*e", precision - 1, value);
        digits.clear();
        exponent = 0;
        bool in_exponent = false;
        bool negative_exponent = false;
        for (int k = 0; k < written && k < static_cast<int>(sizeof buffer); ++k)
        {
            const char c = buffer[k];
            if (c == 'e' || c == 'E')
            {
                in_exponent = true;
            }
            else if (in_exponent && c == '-')
            {
                negative_exponent = true;
            }
            else if (is_ascii_digit(c))
            {
                if (in_exponent)
                {
                    exponent = (exponent * 10) + (c - '0');
                }
                else
                {
                    digits += c;
                }
            }
        }

        exponent = negative_exponent ? -exponent : exponent;
        std::string candidate = std::string(value < 0 ? "-" : "") + digits + "e" + std::to_string(exponent - static_cast<int>(digits.size()) + 1);
        double parsed = 0.0;
        if (parse_double(candidate, parsed) && parsed == value)
        {
            break;
        }
    }

    while (digits.size() > 1 && digits.back() == '0')
    {
        digits.pop_back();
    }

    // .NET's FormatGeneral with as many digits as the round trip needs, at least 17: scientific when the decimal point
    // would fall more than 17 places right of the first digit or more than 3 places left of it.
    const int count = static_cast<int>(digits.size());
    const int scale = exponent + 1;
    std::string text = value < 0 ? "-" : "";
    if (scale > 17 || scale < -3)
    {
        text += digits[0];
        if (count > 1)
        {
            text += '.';
            text.append(digits, 1, std::string::npos);
        }

        const int magnitude = exponent < 0 ? -exponent : exponent;
        text += exponent < 0 ? "E-" : "E+";
        text += magnitude < 10 ? "0" + std::to_string(magnitude) : std::to_string(magnitude);
        return text;
    }

    if (scale <= 0)
    {
        text += "0.";
        text.append(static_cast<std::size_t>(-scale), '0');
        return text + digits;
    }

    if (scale >= count)
    {
        text += digits;
        text.append(static_cast<std::size_t>(scale - count), '0');
        return text;
    }

    text.append(digits, 0, static_cast<std::size_t>(scale));
    text += '.';
    text.append(digits, static_cast<std::size_t>(scale), std::string::npos);
    return text;
}

/// The lines of a text as the readers split it: a byte order mark is skipped and LF, CRLF and CR end lines.
[[nodiscard]] inline std::vector<std::string_view> split_lines(std::string_view text)
{
    if (text.substr(0, 3) == "\xEF\xBB\xBF")
    {
        text.remove_prefix(3);
    }

    std::vector<std::string_view> lines;
    for (;;)
    {
        const std::size_t end = text.find_first_of("\r\n");
        lines.push_back(text.substr(0, end));
        if (end == std::string_view::npos)
        {
            return lines;
        }

        text.remove_prefix(end + (text[end] == '\r' && end + 1 < text.size() && text[end + 1] == '\n' ? 2 : 1));
    }
}

/// Removes leading and trailing white space (as .NET <c>char.IsWhiteSpace</c>).
[[nodiscard]] inline std::string_view trim_text(std::string_view text) noexcept
{
    std::size_t first = text.size();
    std::size_t end = 0;
    for (std::size_t i = 0; i < text.size();)
    {
        const code_point decoded = decode_utf8(text, i);
        if (!is_white_space(decoded.value))
        {
            first = first == text.size() ? i : first;
            end = i + decoded.length;
        }

        i += decoded.length;
    }

    return first == text.size() ? std::string_view() : text.substr(first, end - first);
}

/// A line of a <c>.fll</c> file split as the reader splits it: the entry before <c>#</c> and the comment after it.
struct fll_line
{
    std::string_view key;
    std::string_view value;
    std::string_view comment;
    bool has_entry = false;
    bool has_comment = false;
};

[[nodiscard]] inline fll_line split_fll_line(std::string_view raw) noexcept
{
    fll_line line;
    std::string_view text = trim_text(raw);
    const std::size_t hash = text.find('#');
    if (hash != std::string_view::npos)
    {
        line.has_comment = true;
        line.comment = trim_text(text.substr(hash + 1));
        text = trim_text(text.substr(0, hash));
    }

    const std::size_t colon = text.find(':');
    if (!text.empty() && colon != std::string_view::npos && colon > 0)
    {
        line.has_entry = true;
        line.key = trim_text(text.substr(0, colon));
        line.value = trim_text(text.substr(colon + 1));
    }

    return line;
}

/// Writes one antecedent group: a chain of one connective is written left to right without parentheses; an operand is
/// parenthesised when it binds more loosely than its parent, or as a right operand of the same connective (the C#
/// <c>Expression.WriteGroup</c>). Recursion only enters parenthesised groups, so its depth is bounded by the nesting.
inline void write_rule_group(const rule_syntax& syntax, std::size_t index, int parent_precedence, bool right_operand, std::string& text)
{
    const expression_syntax& node = syntax.nodes[index];
    if (node.is_proposition)
    {
        const proposition_syntax& proposition = syntax.propositions[node.left];
        text += proposition.variable.text;
        text += " is ";
        for (const token& word : proposition.hedges)
        {
            text += word.text;
            text += ' ';
        }

        text += proposition.term.text;
        return;
    }

    const int precedence = node.is_and ? 2 : 1;
    const bool parenthesise = precedence < parent_precedence || (precedence == parent_precedence && right_operand);
    if (parenthesise)
    {
        text += '(';
    }

    // The operands of the chain: the left spine of nodes with the same connective, flattened.
    std::vector<std::size_t> operands;
    std::size_t current = index;
    while (!syntax.nodes[current].is_proposition && syntax.nodes[current].is_and == node.is_and)
    {
        operands.push_back(syntax.nodes[current].right);
        current = syntax.nodes[current].left;
    }

    operands.push_back(current);
    for (std::size_t i = operands.size(); i-- > 0;)
    {
        if (i + 1 < operands.size())
        {
            text += node.is_and ? " and " : " or ";
        }

        write_rule_group(syntax, operands[i], precedence, i + 1 < operands.size(), text);
    }

    if (parenthesise)
    {
        text += ')';
    }
}

/// The canonical text of a parsed rule without its weight (the C# <c>Rule.Text</c> up to <c>with</c>).
[[nodiscard]] inline std::string canonical_rule_text(const rule_syntax& syntax)
{
    std::string text = "if ";
    write_rule_group(syntax, syntax.root, 0, false, text);
    text += " then ";
    for (std::size_t i = 0; i < syntax.consequents.size(); ++i)
    {
        text += i > 0 ? " and " : "";
        text += syntax.consequents[i].variable.text;
        text += " is ";
        text += syntax.consequents[i].term.text;
    }

    return text;
}

/// The text of a rule line's rule: after <c>rule:</c>, without a <c>#</c> or <c>//</c> comment, trimmed.
[[nodiscard]] inline std::string_view rule_text_of(std::string_view line_text, std::size_t start) noexcept
{
    const std::size_t stop = comment_start(line_text, start);
    return trim_text(line_text.substr(start, stop - start));
}

/// The reader's messages for problems in a rule line (syntax, or the hedge <c>any</c>), which the document can keep
/// as a broken rule instead of refusing the whole text.
[[nodiscard]] inline bool is_rule_line_problem(std::string_view raw_line, const error_info& error)
{
    const fll_line line = split_fll_line(raw_line);
    if (!line.has_entry || !equals_ascii_ignore_case(line.key, "rule"))
    {
        return false;
    }

    return error.message.compare(0, 5, "Rule ") == 0 || error.message.find("the FuzzyLite hedge 'any'") != std::string::npos;
}
} // namespace detail

/// Parses one rule written in the rule language (it may end with <c>with w</c>): the canonical text without the
/// weight, and the weight. The error is the parser's, with columns counted in <paramref name="text"/>.
[[nodiscard]] inline result<document_rule> parse_rule_text(std::string_view text)
{
    const std::string line(text);
    const detail::rule_source source{1, 1, line};
    auto parsed = detail::rule_parser::parse(source, 0);
    if (!parsed)
    {
        return parsed.error();
    }

    return document_rule{detail::canonical_rule_text(parsed.value()), parsed.value().weight};
}

/// The rule as it is written after <c>rule:</c>: its text, followed by <c>with w</c> when the weight is not 1.
[[nodiscard]] inline std::string rule_line_text(const document_rule& rule)
{
    return rule.weight == 1.0 ? rule.text : rule.text + " with " + detail::format_round_trip(rule.weight);
}

/// The system kind the reader infers from the outputs: the first output that decides it (an integral defuzzifier:
/// Mamdani; a weighted one with terms: Takagi-Sugeno with Constant/Linear terms, Tsukamoto otherwise); Takagi-Sugeno
/// when none does.
[[nodiscard]] inline system_kind infer_kind(const model_document& document) noexcept
{
    for (const document_variable& output : document.outputs)
    {
        if (!is_weighted(output.defuzzifier))
        {
            return system_kind::mamdani;
        }

        if (output.terms.empty())
        {
            continue;
        }

        for (const document_term& term : output.terms)
        {
            if (term.type == term_type::constant || term.type == term_type::linear)
            {
                return system_kind::sugeno;
            }
        }

        return system_kind::tsukamoto;
    }

    return system_kind::sugeno;
}

namespace detail
{
/// Writes a document line by line and records what every line belongs to.
class fll_document_writer
{
public:
    fll_document_writer(const fll_write_options& options, std::vector<document_location>* lines) : options_(options), lines_(lines)
    {
    }

    void line(int depth, const std::string& text, const document_location& where)
    {
        if (depth > 0)
        {
            text_ += options_.indent;
        }

        // A line break in a name would split the line: it is written as a space (such a document has a problem and
        // cannot be saved, but its other lines must keep their numbers for validation).
        for (const char c : text)
        {
            text_ += c == '\r' || c == '\n' ? ' ' : c;
        }

        text_ += options_.new_line;
        if (lines_ != nullptr)
        {
            lines_->push_back(where);
        }
    }

    [[nodiscard]] const fll_write_options& options() const noexcept
    {
        return options_;
    }

    [[nodiscard]] std::string take() noexcept
    {
        return std::move(text_);
    }

private:
    const fll_write_options& options_;
    std::vector<document_location>* lines_;
    std::string text_;
};

[[nodiscard]] inline document_location variable_location(bool input, std::size_t variable, document_field field) noexcept
{
    document_location where;
    where.part = document_part::variable;
    where.field = field;
    where.input = input;
    where.variable = variable;
    return where;
}

inline void write_terms(fll_document_writer& writer, const document_variable& variable, bool input, std::size_t index)
{
    for (std::size_t t = 0; t < variable.terms.size(); ++t)
    {
        const document_term& term = variable.terms[t];
        std::string text = "term: " + term.name + " " + std::string(name_of(term.type));
        for (const double parameter : term.parameters)
        {
            text += ' ';
            text += format_round_trip(parameter);
        }

        document_location where = variable_location(input, index, document_field::parameters);
        where.part = document_part::term;
        where.term = t;
        writer.line(1, text, where);
    }
}

[[nodiscard]] inline std::string write_document(const model_document& document, const fll_write_options& options, std::vector<document_location>* lines)
{
    fll_document_writer writer(options, lines);
    document_location model;
    model.field = document_field::name;
    writer.line(0, document.name.empty() ? "Engine:" : "Engine: " + document.name, model);
    for (std::size_t i = 0; i < document.inputs.size(); ++i)
    {
        const document_variable& input = document.inputs[i];
        writer.line(0, "InputVariable: " + input.name, variable_location(true, i, document_field::name));
        writer.line(1, "enabled: true", variable_location(true, i, document_field::none));
        writer.line(1, "range: " + format_round_trip(input.minimum) + " " + format_round_trip(input.maximum), variable_location(true, i, document_field::range));
        writer.line(1, std::string("lock-range: ") + (input.policy == out_of_range_policy::clamp ? "true" : "false"),
                    variable_location(true, i, document_field::policy));
        if (input.policy == out_of_range_policy::reject)
        {
            writer.line(1, "# lotfi: out-of-range Throw", variable_location(true, i, document_field::policy));
        }

        write_terms(writer, input, true, i);
    }

    for (std::size_t i = 0; i < document.outputs.size(); ++i)
    {
        const document_variable& output = document.outputs[i];
        writer.line(0, "OutputVariable: " + output.name, variable_location(false, i, document_field::name));
        writer.line(1, "enabled: true", variable_location(false, i, document_field::none));
        writer.line(1, "range: " + format_round_trip(output.minimum) + " " + format_round_trip(output.maximum), variable_location(false, i, document_field::range));
        writer.line(1, std::string("lock-range: ") + (output.lock_range ? "true" : "false"), variable_location(false, i, document_field::lock_range));
        writer.line(1, "aggregation: " + std::string(name_of(output.aggregation)), variable_location(false, i, document_field::aggregation));
        const std::string defuzzifier(name_of(output.defuzzifier));
        if (is_weighted(output.defuzzifier))
        {
            writer.line(1, "defuzzifier: " + defuzzifier, variable_location(false, i, document_field::defuzzifier));
        }
        else
        {
            // FuzzyLite has no Auto or Exact integration: a directive keeps it, and the defuzzifier line carries the
            // C# writer's fallback resolution (pyfuzzylite's default), which FuzzyLite then uses.
            const integration_kind kind = output.scheme.kind;
            if (kind != integration_kind::midpoint)
            {
                writer.line(1, std::string("# lotfi: integration ") + (kind == integration_kind::exact ? "Exact" : "Auto"),
                            variable_location(false, i, document_field::integration));
            }

            const int resolution = kind == integration_kind::midpoint ? output.scheme.resolution : 1000;
            writer.line(1, "defuzzifier: " + defuzzifier + " " + std::to_string(resolution),
                        variable_location(false, i, kind == integration_kind::midpoint ? document_field::integration : document_field::defuzzifier));
        }

        writer.line(1, "default: " + format_round_trip(output.default_value), variable_location(false, i, document_field::default_value));
        writer.line(1, "lock-previous: false", variable_location(false, i, document_field::none));
        write_terms(writer, output, false, i);
    }

    document_location settings;
    settings.part = document_part::settings;
    const system_kind kind = infer_kind(document);
    writer.line(0, kind == system_kind::mamdani ? "RuleBlock: mamdani" : kind == system_kind::sugeno ? "RuleBlock: sugeno" : "RuleBlock: tsukamoto", settings);
    writer.line(1, "enabled: true", settings);
    settings.field = document_field::conjunction;
    writer.line(1, "conjunction: " + std::string(name_of(document.conjunction)), settings);
    settings.field = document_field::disjunction;
    writer.line(1, "disjunction: " + std::string(name_of(document.disjunction)), settings);
    settings.field = document_field::implication;
    writer.line(1, "implication: " + std::string(name_of(document.implication)), settings);
    settings.field = document_field::none;
    writer.line(1, "activation: General", settings);
    const int prefix = static_cast<int>(code_point_count(writer.options().indent)) + 6;
    for (std::size_t r = 0; r < document.rules.size(); ++r)
    {
        document_location where;
        where.part = document_part::rule;
        where.field = document_field::text;
        where.rule = r;
        where.column = prefix;
        writer.line(1, "rule: " + rule_line_text(document.rules[r]), where);
    }

    return writer.take();
}
} // namespace detail

/// Writes a document in the FuzzyLite Language, as the C# <c>FllFormat.Write</c> writes the same model. Never fails: a
/// document with problems (see <c>check_document</c>) is written as it is, and reading it back reports them.
[[nodiscard]] inline std::string write_fll(const model_document& document, const fll_write_options& options = {})
{
    return detail::write_document(document, options, nullptr);
}

/// Writes a document like <c>write_fll</c> and fills <paramref name="lines"/> with what every line belongs to
/// (element <c>n - 1</c> for line <c>n</c>), so that a reader's error can be traced to its field.
[[nodiscard]] inline std::string write_fll(const model_document& document, std::vector<document_location>& lines, const fll_write_options& options = {})
{
    lines.clear();
    return detail::write_document(document, options, &lines);
}

/// Reads FuzzyLite Language text into a document. The text goes through the runtime's reader (as <c>read_fll</c>
/// without read options), so the document holds what the runtime evaluates; it is not compiled, so rules that name
/// unknown variables or terms are kept (<c>check_document</c> reports them). A rule that does not parse is kept as
/// written as well. Everything else the reader rejects is an error with its line and column.
[[nodiscard]] inline result<model_document> read_document(std::string_view text)
{
    const std::vector<std::string_view> raw_lines = detail::split_lines(text);
    std::vector<std::string> lines(raw_lines.begin(), raw_lines.end());
    std::vector<std::pair<int, std::string>> broken_rules;
    const fll_read_options options;
    for (;;)
    {
        std::string joined;
        for (const std::string& line : lines)
        {
            joined += line;
            joined += '\n';
        }

        auto definition = detail::fll_reader(joined, options).read_definition();
        if (!definition)
        {
            const error_info& error = definition.error();
            const std::size_t at = static_cast<std::size_t>(error.line) - 1;
            if (error.line <= 0 || at >= lines.size() || !detail::is_rule_line_problem(lines[at], error))
            {
                return error;
            }

            // Keep the rule as written and read the rest without it; the line stays (empty) so numbers do not shift.
            const std::string_view raw = lines[at];
            const std::size_t colon = raw.find(':');
            broken_rules.emplace_back(error.line, std::string(detail::rule_text_of(raw, colon + 1)));
            lines[at].clear();
            continue;
        }

        const detail::model_definition& model = definition.value();
        const bool sugeno = model.kind == system_kind::sugeno;
        model_document document;
        document.name = model.name;
        document.conjunction = model.conjunction.value_or(sugeno ? tnorm::algebraic_product : tnorm::minimum);
        document.disjunction = model.disjunction.value_or(sugeno ? snorm::algebraic_sum : snorm::maximum);
        document.implication = model.implication.value_or(sugeno ? tnorm::algebraic_product : tnorm::minimum);
        for (const detail::input_definition& input : model.inputs)
        {
            document_variable variable;
            variable.name = input.name;
            variable.minimum = input.minimum;
            variable.maximum = input.maximum;
            variable.policy = input.policy;
            for (const detail::term_definition& term : input.terms)
            {
                variable.terms.push_back(document_term{term.name, term.function.type(), term.function.parameters()});
            }

            document.inputs.push_back(std::move(variable));
        }

        for (const detail::output_definition& output : model.outputs)
        {
            document_variable variable;
            variable.name = output.name;
            variable.minimum = output.minimum;
            variable.maximum = output.maximum;
            variable.lock_range = output.clamp_to_range;
            variable.default_value = output.default_value;
            variable.aggregation = output.aggregation.value_or(sugeno ? snorm::unbounded_sum : snorm::maximum);
            variable.defuzzifier = output.defuzzifier.value_or(defuzzifier_kind::centroid);
            variable.scheme = output.scheme;
            for (const detail::term_definition& term : output.terms)
            {
                variable.terms.push_back(document_term{term.name, term.function.type(), term.function.parameters()});
            }

            document.outputs.push_back(std::move(variable));
        }

        // The rules in file order: those the reader parsed (canonical text) and those it could not (as written).
        std::size_t next_broken = 0;
        std::sort(broken_rules.begin(), broken_rules.end());
        for (const detail::rule_definition& rule : model.rules)
        {
            for (; next_broken < broken_rules.size() && broken_rules[next_broken].first < rule.line; ++next_broken)
            {
                document.rules.push_back(document_rule{broken_rules[next_broken].second, 1.0});
            }

            const std::string_view rule_text = detail::rule_text_of(rule.line_text, rule.start);
            auto parsed = parse_rule_text(rule_text);
            document.rules.push_back(parsed ? std::move(parsed).value() : document_rule{std::string(rule_text), 1.0});
        }

        for (; next_broken < broken_rules.size(); ++next_broken)
        {
            document.rules.push_back(document_rule{broken_rules[next_broken].second, 1.0});
        }

        return document;
    }
}

/// What writing a document would not keep from the text it was read from.
enum class unsaved_kind : unsigned char
{
    /// A <c>#</c> comment (other than a Lotfi directive) or a <c>//</c> comment in a rule.
    comment,
    /// A <c>description:</c> line.
    description,
    /// A rule block with <c>enabled: false</c>, which the reader skips (its rules are not part of the model).
    disabled_rule_block,
};

/// Something of a text that writing its document would drop.
struct unsaved_content
{
    /// The 1-based line.
    int line = 0;
    unsaved_kind kind = unsaved_kind::comment;
    /// The comment or description text, or the name of the disabled rule block.
    std::string text;
    /// For a disabled rule block: how many rules it holds.
    std::size_t rules = 0;
};

/// Lists what writing the document of <paramref name="text"/> would drop: free comments, descriptions and disabled
/// rule blocks with rules. Layout, the case of keywords, the rule block's name and redundant settings are not listed:
/// they do not change the model. Lotfi directives are not listed either: the writer writes what they say.
[[nodiscard]] inline std::vector<unsaved_content> find_unsaved_content(std::string_view text)
{
    std::vector<unsaved_content> found;
    const std::vector<std::string_view> lines = detail::split_lines(text);
    std::size_t block = static_cast<std::size_t>(-1);
    bool in_block = false;
    std::vector<unsaved_content> blocks;
    std::vector<bool> enabled;
    for (std::size_t i = 0; i < lines.size(); ++i)
    {
        const int number = static_cast<int>(i + 1);
        const detail::fll_line line = detail::split_fll_line(lines[i]);
        if (line.has_comment && !line.comment.empty() && !(line.comment.size() >= 6 && detail::equals_ascii_ignore_case(line.comment.substr(0, 6), "lotfi:")))
        {
            found.push_back(unsaved_content{number, unsaved_kind::comment, std::string(line.comment), 0});
        }

        if (!line.has_entry)
        {
            continue;
        }

        if (detail::equals_ascii_ignore_case(line.key, "RuleBlock"))
        {
            in_block = true;
            block = blocks.size();
            blocks.push_back(unsaved_content{number, unsaved_kind::disabled_rule_block, std::string(line.value), 0});
            enabled.push_back(true);
        }
        else if (detail::equals_ascii_ignore_case(line.key, "Engine") || detail::equals_ascii_ignore_case(line.key, "InputVariable")
                 || detail::equals_ascii_ignore_case(line.key, "OutputVariable"))
        {
            in_block = false;
        }
        else if (detail::equals_ascii_ignore_case(line.key, "description") && !line.value.empty())
        {
            found.push_back(unsaved_content{number, unsaved_kind::description, std::string(line.value), 0});
        }
        else if (in_block && detail::equals_ascii_ignore_case(line.key, "enabled"))
        {
            enabled[block] = !detail::equals_ascii_ignore_case(line.value, "false");
        }
        else if (in_block && detail::equals_ascii_ignore_case(line.key, "rule"))
        {
            ++blocks[block].rules;
            const std::size_t slashes = line.value.find("//");
            if (slashes != std::string_view::npos)
            {
                const std::string_view comment = detail::trim_text(line.value.substr(slashes + 2));
                if (!comment.empty())
                {
                    found.push_back(unsaved_content{number, unsaved_kind::comment, std::string(comment), 0});
                }
            }
        }
    }

    for (std::size_t b = 0; b < blocks.size(); ++b)
    {
        if (!enabled[b] && blocks[b].rules > 0)
        {
            found.push_back(blocks[b]);
        }
    }

    std::stable_sort(found.begin(), found.end(), [](const unsaved_content& left, const unsaved_content& right) { return left.line < right.line; });
    return found;
}
} // namespace lotfi

#endif // LOTFI_DOCUMENT_HPP
