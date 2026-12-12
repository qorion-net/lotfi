// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi
//
// fll.hpp - reads FuzzyLite Language (.fll) models into a compiled fuzzy_system, with the behaviour of the C# reader
// (src/Lotfi/IO/FllReader.cs, SPEC section 3):
//
// * Fidelity by default: `defuzzifier: Centroid 100` means FuzzyLite-compatible midpoint(100) sampling and a
//   defuzzifier without a resolution means midpoint(default_resolution), 1000 like pyfuzzylite 8.
//   fll_read_options::integration_override replaces that, e.g. with integration::automatic() for exact results.
// * Lotfi directives in comments record what the format cannot: `# lotfi: integration Auto|Exact|Midpoint <n>` in an
//   output and `# lotfi: out-of-range Clamp|Allow|Throw` in an input, so a file written by the C# library evaluates
//   identically here. Precedence: read option, then directive, then the file's FuzzyLite settings.
// * `lock-range` on an input clamps out-of-range values (missing: values are used as is); on an output it clamps the
//   crisp result, including the default. A missing `default:` is NaN.
// * Keys, operator names, term types and booleans are case-insensitive; FuzzyLite 5 keys are accepted
//   (`accumulation:`, `lock-valid:`, a T-norm in `activation:`). Disabled rule blocks are skipped. Rule blocks merge
//   when the operators their rules actually use agree.
// * The inference method follows the defuzzifiers: integral means Mamdani; weighted means Takagi-Sugeno with
//   Constant/Linear terms and Tsukamoto with monotonic terms (or as the FuzzyLite type after the name says).
// * Whatever would change the semantics is rejected with the offending line, never ignored: disabled variables,
//   `lock-previous: true`, activation methods other than General, Function/Arc/SemiEllipse terms, the hedge `any`,
//   hedges in consequents, and the C#-only Riemann/Trapezoid integration directives. Sampling resolutions (on
//   `defuzzifier:` lines and in directives) must be integers from 2 to 1 000 000, as in the C# library.
#ifndef LOTFI_FLL_HPP
#define LOTFI_FLL_HPP

#include <cstddef>
#include <optional>
#include <string>
#include <string_view>
#include <utility>
#include <vector>

#include "core.hpp"
#include "engine.hpp"
#include "membership.hpp"
#include "rules.hpp"
#include "unicode.hpp"

namespace lotfi
{
/// Options for <c>read_fll</c> (the C# <c>FllReadOptions</c>).
struct fll_read_options
{
    /// When set, replaces the integration of every integral (Mamdani) defuzzifier, e.g. <c>integration::automatic()</c>
    /// for exact results or <c>integration::exact()</c> to insist on them. When empty (the default) the file's
    /// FuzzyLite-compatible <c>midpoint(n)</c> sampling is kept, unless a Lotfi directive in the file says otherwise.
    std::optional<integration> integration_override;

    /// The number of samples for an integral defuzzifier written without a resolution (<c>defuzzifier: Centroid</c>):
    /// 1000, the default of pyfuzzylite 8. Must be from <c>integration::min_resolution</c> (2) to
    /// <c>integration::max_resolution</c> (1 000 000).
    int default_resolution = 1000;
};

namespace detail
{
/// The FuzzyLite type written after a weighted defuzzifier (<c>WeightedAverage TakagiSugeno</c>).
enum class fll_weighted_type : unsigned char
{
    automatic,
    takagi_sugeno,
    tsukamoto,
};

/// An operator setting and the line it was given on (<c>norm</c> empty for <c>none</c>).
template <class Norm>
struct fll_setting
{
    std::optional<Norm> norm;
    int line = 0;
};

/// A <c>term:</c> line.
struct fll_term
{
    std::string name;
    term_type type = term_type::triangle;
    std::vector<double> parameters;
    int line = 0;
    std::optional<membership_function> function;
};

/// A <c>range:</c> line.
struct fll_range
{
    double minimum = 0.0;
    double maximum = 0.0;
    int line = 0;
};

/// A <c>defuzzifier:</c> line; <c>kind</c> is empty for <c>none</c>.
struct fll_defuzzifier
{
    int line = 0;
    std::optional<defuzzifier_kind> kind;
    std::optional<int> resolution;
    fll_weighted_type type = fll_weighted_type::automatic;
};

/// An <c>InputVariable:</c> or <c>OutputVariable:</c> section.
struct fll_variable
{
    bool is_input = true;
    std::string name;
    int line = 0;
    std::optional<fll_range> range;
    bool lock_range = false;
    std::vector<fll_term> terms;
    std::optional<fll_setting<snorm>> aggregation;
    std::optional<fll_defuzzifier> defuzzifier;
    double default_value = nan();
    std::optional<out_of_range_policy> policy_directive;
    std::optional<integration> integration_directive;
    int integration_line = 0;

    [[nodiscard]] std::string label() const
    {
        return std::string(is_input ? "input" : "output") + " variable '" + name + "'";
    }
};

/// A <c>RuleBlock:</c> section.
struct fll_block
{
    std::string name;
    int line = 0;
    bool enabled = true;
    std::optional<fll_setting<tnorm>> conjunction;
    std::optional<fll_setting<snorm>> disjunction;
    std::optional<fll_setting<tnorm>> implication;
    std::string unsupported_activation;
    int activation_line = 0;
    std::vector<rule_definition> rules;
};

/// Merges one operator across rule blocks: blocks whose rules use it must agree.
template <class Norm>
struct fll_operator_merge
{
    const char* role;
    std::optional<Norm> used;
    std::string used_block;
    int used_line = 0;
    std::optional<Norm> declared;

    /// The operator used by the rules, else the first one declared, else nothing (the kind's default).
    [[nodiscard]] std::optional<Norm> result_norm() const
    {
        return used ? used : declared;
    }
};

/// Line-oriented reader of the FuzzyLite Language: the file is parsed into sections first and then converted, so
/// every error can name its line.
class fll_reader
{
public:
    fll_reader(std::string_view text, const fll_read_options& options) : text_(text), options_(options)
    {
    }

    [[nodiscard]] result<fuzzy_system> read()
    {
        auto definition = read_definition();
        if (!definition)
        {
            return definition.error();
        }

        return compiler::compile(definition.value());
    }

    /// Parses and converts the text into a model definition without compiling it: the rules are parsed but not
    /// resolved against the variables (the model document of document.hpp builds on this).
    [[nodiscard]] result<model_definition> read_definition()
    {
        if (!integration::is_valid_resolution(options_.default_resolution))
        {
            return error_info{"fll_read_options::default_resolution must be from " + std::to_string(integration::min_resolution) + " to "
                                  + std::to_string(integration::max_resolution) + ", but is " + std::to_string(options_.default_resolution) + ".",
                              0, 0};
        }

        if (options_.integration_override && options_.integration_override->kind == integration_kind::midpoint
            && !integration::is_valid_resolution(options_.integration_override->resolution))
        {
            return error_info{"fll_read_options::integration_override: the midpoint resolution must be from " + std::to_string(integration::min_resolution)
                                  + " to " + std::to_string(integration::max_resolution) + ", but is "
                                  + std::to_string(options_.integration_override->resolution) + ".",
                              0, 0};
        }

        model_definition model;
        if (!scan() || !convert(model))
        {
            return error_;
        }

        return model;
    }

private:
    enum class section_kind : unsigned char
    {
        none,
        engine,
        input,
        output,
        block,
    };


    // ---------------------------------------------------------------------------------------------------------------
    // Text helpers (whitespace as .NET char.IsWhiteSpace; ASCII case-insensitive names).
    // ---------------------------------------------------------------------------------------------------------------

    [[nodiscard]] static std::string_view trim(std::string_view text) noexcept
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

    [[nodiscard]] static std::vector<std::string_view> words_of(std::string_view text)
    {
        std::vector<std::string_view> words;
        std::size_t start = std::string_view::npos;
        for (std::size_t i = 0; i < text.size();)
        {
            const code_point decoded = decode_utf8(text, i);
            if (is_white_space(decoded.value))
            {
                if (start != std::string_view::npos)
                {
                    words.push_back(text.substr(start, i - start));
                    start = std::string_view::npos;
                }
            }
            else if (start == std::string_view::npos)
            {
                start = i;
            }

            i += decoded.length;
        }

        if (start != std::string_view::npos)
        {
            words.push_back(text.substr(start));
        }

        return words;
    }

    [[nodiscard]] static bool is(std::string_view text, std::string_view keyword) noexcept
    {
        return equals_ascii_ignore_case(text, keyword);
    }

    [[nodiscard]] static bool parse_boolean_text(std::string_view text, bool& value) noexcept
    {
        value = is(text, "true");
        return value || is(text, "false");
    }

    [[nodiscard]] static std::string joined(const std::vector<std::string_view>& words)
    {
        std::string text;
        for (const std::string_view word : words)
        {
            text += (text.empty() ? "" : " ") + std::string(word);
        }

        return text;
    }

    /// <c>'a', 'b' or 'c'</c>.
    [[nodiscard]] static std::string alternatives(const std::vector<std::string_view>& names)
    {
        std::string text;
        for (std::size_t i = 0; i < names.size(); ++i)
        {
            if (i > 0)
            {
                text += i == names.size() - 1 ? " or " : ", ";
            }

            text += "'" + std::string(names[i]) + "'";
        }

        return text;
    }

    template <class Norm, int Last>
    [[nodiscard]] static std::optional<Norm> find_norm(std::string_view text) noexcept
    {
        for (int i = 0; i <= Last; ++i)
        {
            if (is(name_of(static_cast<Norm>(i)), text))
            {
                return static_cast<Norm>(i);
            }
        }

        return std::nullopt;
    }

    template <class Norm, int Last>
    [[nodiscard]] static std::vector<std::string_view> norm_names()
    {
        std::vector<std::string_view> names;
        for (int i = 0; i <= Last; ++i)
        {
            names.push_back(name_of(static_cast<Norm>(i)));
        }

        return names;
    }

    static constexpr int last_tnorm = static_cast<int>(tnorm::nilpotent_minimum);
    static constexpr int last_snorm = static_cast<int>(snorm::unbounded_sum);
    static constexpr int last_term = static_cast<int>(term_type::linear);

    bool fail(int line, std::string message, int column = 0)
    {
        error_ = error_info{std::move(message), line, column};
        return false;
    }

    // ---------------------------------------------------------------------------------------------------------------
    // Parsing: lines into sections.
    // ---------------------------------------------------------------------------------------------------------------

    bool scan()
    {
        std::string_view rest = text_;
        if (rest.substr(0, 3) == "\xEF\xBB\xBF")
        {
            rest.remove_prefix(3);
        }

        int line = 0;
        for (;;)
        {
            const std::size_t end = rest.find_first_of("\r\n");
            const std::string_view raw = rest.substr(0, end);
            ++line;
            if (!parse_line(raw, line))
            {
                return false;
            }

            if (end == std::string_view::npos)
            {
                return true;
            }

            rest.remove_prefix(end + (rest[end] == '\r' && end + 1 < rest.size() && rest[end + 1] == '\n' ? 2 : 1));
        }
    }

    bool parse_line(std::string_view raw, int line)
    {
        std::string_view text = trim(raw);
        std::optional<std::vector<std::string_view>> directive;
        const std::size_t hash = text.find('#');
        if (hash != std::string_view::npos)
        {
            const std::string_view comment = trim(text.substr(hash + 1));
            if (comment.size() >= 6 && is(comment.substr(0, 6), "lotfi:"))
            {
                directive = words_of(comment.substr(6));
            }

            text = trim(text.substr(0, hash));
        }

        if (!text.empty() && !parse_entry(raw, text, line))
        {
            return false;
        }

        return !directive || apply_directive(*directive, line);
    }

    [[nodiscard]] fll_variable& current_variable()
    {
        return section_ == section_kind::input ? inputs_.back() : outputs_.back();
    }

    bool parse_entry(std::string_view raw, std::string_view text, int line)
    {
        const std::size_t colon = text.find(':');
        if (colon == std::string_view::npos || colon == 0)
        {
            return fail(line, "expected 'key: value', but found '" + std::string(text) + "'.");
        }

        const std::string_view key = trim(text.substr(0, colon));
        const std::string_view value = trim(text.substr(colon + 1));
        if (is(key, "Engine"))
        {
            name_ = std::string(value);
            section_ = section_kind::engine;
            return true;
        }

        if (is(key, "InputVariable") || is(key, "OutputVariable"))
        {
            const bool input = is(key, "InputVariable");
            if (value.empty())
            {
                return fail(line, std::string(input ? "InputVariable" : "OutputVariable") + " needs a name.");
            }

            fll_variable variable;
            variable.is_input = input;
            variable.name = std::string(value);
            variable.line = line;
            (input ? inputs_ : outputs_).push_back(std::move(variable));
            section_ = input ? section_kind::input : section_kind::output;
            return true;
        }

        if (is(key, "RuleBlock"))
        {
            fll_block block;
            block.name = std::string(value);
            block.line = line;
            blocks_.push_back(std::move(block));
            section_ = section_kind::block;
            return true;
        }

        switch (section_)
        {
        case section_kind::input:
        case section_kind::output:
            return parse_variable_key(current_variable(), key, value, line);
        case section_kind::block:
            return parse_block_key(blocks_.back(), key, value, raw, line);
        case section_kind::none:
            return fail(line, "'" + std::string(key) + ":' must follow an 'Engine:', 'InputVariable:', 'OutputVariable:' or 'RuleBlock:' line.");
        case section_kind::engine:
            break;
        }

        return is(key, "description") || fail(line, "unknown key '" + std::string(key) + "' in the Engine section (expected 'description').");
    }

    bool parse_boolean(std::string_view key, std::string_view value, int line, bool& out)
    {
        return parse_boolean_text(value, out) || fail(line, "'" + std::string(key) + "' must be true or false, but is '" + std::string(value) + "'.");
    }

    bool parse_numbers(const std::vector<std::string_view>& words, std::size_t first, int line, const std::string& what, std::vector<double>& out)
    {
        for (std::size_t i = first; i < words.size(); ++i)
        {
            double number = 0.0;
            if (!parse_double(words[i], number))
            {
                return fail(line, what + ": '" + std::string(words[i]) + "' is not a number (use '.' as the decimal separator).");
            }

            out.push_back(number);
        }

        return true;
    }

    bool parse_variable_key(fll_variable& variable, std::string_view key, std::string_view value, int line)
    {
        if (is(key, "description"))
        {
            return true;
        }

        if (is(key, "enabled"))
        {
            bool enabled = true;
            return parse_boolean(key, value, line, enabled)
                && (enabled || fail(line, variable.label() + " is disabled ('enabled: false'); disabled variables are not supported."));
        }

        if (is(key, "range"))
        {
            std::vector<double> bounds;
            if (!parse_numbers(words_of(value), 0, line, "range", bounds))
            {
                return false;
            }

            if (bounds.size() != 2)
            {
                return fail(line, "'range' needs two numbers (min and max), but has " + std::to_string(bounds.size()) + ".");
            }

            variable.range = fll_range{bounds[0], bounds[1], line};
            return true;
        }

        if (is(key, "lock-range"))
        {
            return parse_boolean(key, value, line, variable.lock_range);
        }

        if (is(key, "term"))
        {
            return parse_term(variable, value, line);
        }

        const bool output_key = is(key, "aggregation") || is(key, "accumulation") || is(key, "defuzzifier") || is(key, "default")
            || is(key, "lock-previous") || is(key, "lock-valid");
        if (variable.is_input || !output_key)
        {
            return fail(line, output_key ? "'" + std::string(key) + "' applies to output variables, not to " + variable.label() + "."
                                         : "unknown key '" + std::string(key) + "' in " + variable.label() + ".");
        }

        if (is(key, "aggregation") || is(key, "accumulation"))
        {
            fll_setting<snorm> aggregation{std::nullopt, line};
            if (!is(value, "none"))
            {
                aggregation.norm = find_norm<snorm, last_snorm>(value);
                if (!aggregation.norm)
                {
                    return fail(line, "unknown S-norm '" + std::string(value) + "' for '" + std::string(key) + "'; expected none or "
                                          + alternatives(norm_names<snorm, last_snorm>()) + ".");
                }
            }

            variable.aggregation = aggregation;
            return true;
        }

        if (is(key, "defuzzifier"))
        {
            return parse_defuzzifier(variable, value, line);
        }

        if (is(key, "default"))
        {
            return parse_double(value, variable.default_value) || fail(line, "'default' needs a number (or nan), but is '" + std::string(value) + "'.");
        }

        bool locked = false;
        return parse_boolean(key, value, line, locked)
            && (!locked
                || fail(line, "'" + std::string(key)
                                  + ": true' (keep the previous output when no rule fires) is not supported; Lotfi systems are stateless, use 'default:' instead."));
    }

    bool parse_term(fll_variable& variable, std::string_view value, int line)
    {
        const std::vector<std::string_view> words = words_of(value);
        if (words.size() < 2)
        {
            return fail(line, "expected 'term: <name> <type> <parameters>'.");
        }

        const std::string name(words[0]);
        if (is(words[1], "Function"))
        {
            return fail(line, "term '" + name + "': Function terms (formulas evaluated at run time) are not supported.");
        }

        if (is(words[1], "Arc") || is(words[1], "SemiEllipse"))
        {
            return fail(line, "term '" + name + "': the pyfuzzylite term type '" + std::string(words[1]) + "' is not supported.");
        }

        std::optional<term_type> type;
        std::vector<std::string_view> names;
        for (int i = 0; i <= last_term; ++i)
        {
            const auto candidate = static_cast<term_type>(i);
            names.push_back(name_of(candidate));
            type = !type && is(name_of(candidate), words[1]) ? std::optional<term_type>(candidate) : type;
        }

        if (!type)
        {
            return fail(line, "term '" + name + "': unknown term type '" + std::string(words[1]) + "'; expected " + alternatives(names) + ".");
        }

        fll_term term;
        term.name = name;
        term.type = *type;
        term.line = line;
        if (!parse_numbers(words, 2, line, "term '" + name + "'", term.parameters))
        {
            return false;
        }

        variable.terms.push_back(std::move(term));
        return true;
    }

    bool parse_defuzzifier(fll_variable& output, std::string_view value, int line)
    {
        const std::vector<std::string_view> words = words_of(value);
        if (words.empty())
        {
            return fail(line, "'defuzzifier' needs a name, e.g. 'Centroid 100' or 'WeightedAverage'.");
        }

        fll_defuzzifier defuzzifier;
        defuzzifier.line = line;
        const std::string name(words[0]);
        if (is(name, "none") && words.size() == 1)
        {
            output.defuzzifier = defuzzifier;
            return true;
        }

        const defuzzifier_kind integral[] = {defuzzifier_kind::centroid, defuzzifier_kind::bisector, defuzzifier_kind::mean_of_maxima,
                                             defuzzifier_kind::smallest_of_maxima, defuzzifier_kind::largest_of_maxima};
        for (const defuzzifier_kind kind : integral)
        {
            if (!is(name, name_of(kind)))
            {
                continue;
            }

            const std::string canonical(name_of(kind));
            if (words.size() > 2)
            {
                return fail(line, "'defuzzifier: " + canonical + "' takes one optional resolution, but found '" + std::string(value) + "'.");
            }

            if (words.size() == 2)
            {
                double number = 0.0;
                if (!parse_double(words[1], number) || !integration::is_valid_resolution(number))
                {
                    return fail(line, "the resolution of " + canonical + " must be an integer from " + std::to_string(integration::min_resolution) + " to "
                                          + std::to_string(integration::max_resolution) + ", but is '" + std::string(words[1]) + "'.");
                }

                defuzzifier.resolution = static_cast<int>(number);
            }

            defuzzifier.kind = kind;
            output.defuzzifier = defuzzifier;
            return true;
        }

        if (is(name, "WeightedAverage") || is(name, "WeightedSum"))
        {
            defuzzifier.kind = is(name, "WeightedAverage") ? defuzzifier_kind::weighted_average : defuzzifier_kind::weighted_sum;
            bool valid = words.size() == 1;
            const std::pair<const char*, fll_weighted_type> types[] = {
                {"Automatic", fll_weighted_type::automatic}, {"TakagiSugeno", fll_weighted_type::takagi_sugeno}, {"Tsukamoto", fll_weighted_type::tsukamoto}};
            for (const auto& candidate : types)
            {
                if (words.size() == 2 && is(words[1], candidate.first))
                {
                    defuzzifier.type = candidate.second;
                    valid = true;
                }
            }

            if (!valid)
            {
                return fail(line, "'defuzzifier: " + name + "' takes an optional type (Automatic, TakagiSugeno or Tsukamoto), but found '" + std::string(value)
                                      + "'.");
            }

            output.defuzzifier = defuzzifier;
            return true;
        }

        if (is(name, "WeightedAverageCustom") || is(name, "WeightedSumCustom"))
        {
            return fail(line, "the defuzzifier '" + name + "' is not supported; use WeightedAverage or WeightedSum.");
        }

        return fail(line, "unknown defuzzifier '" + name
                              + "'; expected Centroid, Bisector, MeanOfMaximum, SmallestOfMaximum, LargestOfMaximum, WeightedAverage or WeightedSum.");
    }

    bool parse_block_key(fll_block& block, std::string_view key, std::string_view value, std::string_view raw, int line)
    {
        if (is(key, "description"))
        {
            return true;
        }

        if (is(key, "enabled"))
        {
            return parse_boolean(key, value, line, block.enabled);
        }

        if (is(key, "conjunction") || is(key, "implication"))
        {
            fll_setting<tnorm> norm{std::nullopt, line};
            if (!is(value, "none"))
            {
                norm.norm = find_norm<tnorm, last_tnorm>(value);
                if (!norm.norm)
                {
                    return fail(line, "unknown T-norm '" + std::string(value) + "' for '" + std::string(key) + "'; expected none or "
                                          + alternatives(norm_names<tnorm, last_tnorm>()) + ".");
                }
            }

            (is(key, "conjunction") ? block.conjunction : block.implication) = norm;
            return true;
        }

        if (is(key, "disjunction"))
        {
            fll_setting<snorm> norm{std::nullopt, line};
            if (!is(value, "none"))
            {
                norm.norm = find_norm<snorm, last_snorm>(value);
                if (!norm.norm)
                {
                    return fail(line, "unknown S-norm '" + std::string(value) + "' for 'disjunction'; expected none or "
                                          + alternatives(norm_names<snorm, last_snorm>()) + ".");
                }
            }

            block.disjunction = norm;
            return true;
        }

        if (is(key, "activation"))
        {
            return parse_activation(block, value, line);
        }

        if (is(key, "rule"))
        {
            // An empty value is an empty view, not a pointer into the line: the (empty) rule then starts after the colon.
            const std::size_t start = value.empty() ? raw.find(':') + 1 : static_cast<std::size_t>(value.data() - raw.data());
            block.rules.push_back({std::string(raw), start, line});
            return true;
        }

        return fail(line, "unknown key '" + std::string(key) + "' in rule block '" + block.name + "'.");
    }

    bool parse_activation(fll_block& block, std::string_view value, int line)
    {
        const std::vector<std::string_view> words = words_of(value);
        const std::string_view method = words.empty() ? std::string_view() : words[0];
        if (method.empty() || is(method, "General") || is(method, "none"))
        {
            return true;
        }

        // FuzzyLite 5 used 'activation' for the implication T-norm.
        if (const auto legacy = find_norm<tnorm, last_tnorm>(value))
        {
            block.implication = fll_setting<tnorm>{legacy, line};
            return true;
        }

        for (const char* unsupported : {"First", "Last", "Highest", "Lowest", "Proportional", "Threshold"})
        {
            if (is(method, unsupported))
            {
                // Only an error when the block is enabled (checked when the blocks are merged).
                block.unsupported_activation = std::string(value);
                block.activation_line = line;
                return true;
            }
        }

        return fail(line, "unknown activation '" + std::string(value) + "'; expected General (or a T-norm, FuzzyLite 5).");
    }

    bool apply_directive(const std::vector<std::string_view>& words, int line)
    {
        if (section_ != section_kind::input && section_ != section_kind::output)
        {
            return fail(line, "Lotfi directives must appear inside an InputVariable or OutputVariable section.");
        }

        fll_variable& variable = current_variable();
        const std::string_view key = words.empty() ? std::string_view() : words[0];
        if (variable.is_input && is(key, "out-of-range"))
        {
            if (words.size() == 2)
            {
                const std::pair<const char*, out_of_range_policy> policies[] = {
                    {"Clamp", out_of_range_policy::clamp}, {"Allow", out_of_range_policy::allow}, {"Throw", out_of_range_policy::reject}};
                for (const auto& policy : policies)
                {
                    if (is(words[1], policy.first))
                    {
                        variable.policy_directive = policy.second;
                        return true;
                    }
                }
            }

            return fail(line, "invalid Lotfi directive '" + joined(words) + "': expected 'out-of-range Clamp', 'out-of-range Allow' or 'out-of-range Throw'.");
        }

        if (!variable.is_input && is(key, "integration"))
        {
            return parse_integration_directive(variable, words, line);
        }

        if (words.empty())
        {
            return fail(line, "empty Lotfi directive: expected 'lotfi: <setting> <value>'.");
        }

        return fail(line, "the Lotfi directive '" + std::string(words[0]) + "' is not valid in " + variable.label()
                              + " (an input accepts 'out-of-range', an output 'integration').");
    }

    bool parse_integration_directive(fll_variable& output, const std::vector<std::string_view>& words, int line)
    {
        const std::string usage = "expected 'integration Auto', 'integration Exact', or 'integration Midpoint|Riemann|Trapezoid <n>'";
        if (words.size() < 2)
        {
            return fail(line, "incomplete Lotfi directive: " + usage + ".");
        }

        output.integration_line = line;
        if (words.size() == 2 && is(words[1], "Auto"))
        {
            output.integration_directive = integration::automatic();
            return true;
        }

        if (words.size() == 2 && is(words[1], "Exact"))
        {
            output.integration_directive = integration::exact();
            return true;
        }

        // An int written with digits only (the C# int.TryParse with NumberStyles.None): any number of leading zeros, at
        // most 2147483647.
        bool digits = words.size() == 3 && !words[2].empty();
        long long samples = 0;
        for (const char c : words.size() == 3 ? words[2] : std::string_view())
        {
            digits = digits && is_ascii_digit(c) && (samples * 10) + (c - '0') <= 2147483647LL;
            samples = digits ? (samples * 10) + (c - '0') : 0;
        }

        if (digits && is(words[1], "Midpoint"))
        {
            if (!integration::is_valid_resolution(static_cast<double>(samples)))
            {
                return fail(line, "invalid integration in Lotfi directive: 'resolution' must be from " + std::to_string(integration::min_resolution) + " to "
                                      + std::to_string(integration::max_resolution) + ", but was " + std::to_string(samples) + ".");
            }

            output.integration_directive = integration::midpoint(static_cast<int>(samples));
            return true;
        }

        if (digits && (is(words[1], "Riemann") || is(words[1], "Trapezoid")))
        {
            return fail(line, "the integration '" + joined(words) + "' is not supported by the C++ runtime (Riemann and Trapezoid sampling are C#-only); use Auto, "
                                  "Exact or Midpoint <n>.");
        }

        return fail(line, "invalid Lotfi directive '" + joined(words) + "': " + usage + ".");
    }

    // ---------------------------------------------------------------------------------------------------------------
    // Conversion: sections into a model definition.
    // ---------------------------------------------------------------------------------------------------------------

    bool convert(model_definition& model)
    {
        model.name = name_;
        if (!create_terms() || !check_names())
        {
            return false;
        }

        std::optional<system_kind> kind;
        const fll_variable* first = nullptr;
        for (const fll_variable& output : outputs_)
        {
            std::optional<system_kind> output_kind;
            if (!infer_output_kind(output, output_kind))
            {
                return false;
            }

            if (!output_kind)
            {
                continue;
            }

            if (!kind)
            {
                kind = output_kind;
                first = &output;
            }
            else if (*output_kind != *kind)
            {
                return fail(output.line, output.label() + " is " + describe_kind(*output_kind) + ", but " + first->label() + " (line " + std::to_string(first->line)
                                             + ") is " + describe_kind(*kind)
                                             + "; a Lotfi system has a single kind, so Mamdani, Takagi-Sugeno and Tsukamoto outputs cannot be mixed.");
            }
        }

        model.kind = kind.value_or(system_kind::sugeno);
        return merge_rule_blocks(model) && configure_outputs(model) && configure_inputs(model);
    }

    [[nodiscard]] static std::string describe_kind(system_kind kind)
    {
        switch (kind)
        {
        case system_kind::mamdani:
            return "Mamdani (integral defuzzifier)";
        case system_kind::sugeno:
            return "Takagi-Sugeno (Constant/Linear terms with a weighted defuzzifier)";
        case system_kind::tsukamoto:
            return "Tsukamoto (monotonic terms with a weighted defuzzifier)";
        }

        return {};
    }

    bool create_terms()
    {
        for (std::vector<fll_variable>* group : {&inputs_, &outputs_})
        {
            for (fll_variable& variable : *group)
            {
                for (fll_term& term : variable.terms)
                {
                    auto function = membership_function::from_parameters(term.type, term.parameters, inputs_.size());
                    if (!function)
                    {
                        return fail(term.line, "term '" + term.name + "' (" + std::string(name_of(term.type)) + "): " + function.error().message);
                    }

                    if (variable.is_input && function.value().is_sugeno_consequent())
                    {
                        return fail(term.line, "term '" + term.name + "': " + std::string(name_of(term.type))
                                                   + " terms are Takagi-Sugeno consequents and cannot describe " + variable.label() + ".");
                    }

                    term.function = std::move(function).value();
                }
            }
        }

        return true;
    }

    /// Variable and term names: valid identifiers, not reserved, unique (the checks of the C# builders).
    bool check_names()
    {
        std::vector<std::string_view> seen;
        for (const std::vector<fll_variable>* group : {&inputs_, &outputs_})
        {
            for (const fll_variable& variable : *group)
            {
                const std::string role = variable.is_input ? "Input" : "Output";
                const std::string problem = name_problem(variable.name);
                if (!problem.empty())
                {
                    return fail(variable.line, role + " variable name is invalid: " + problem + ".");
                }

                for (const std::string_view name : seen)
                {
                    if (name == variable.name)
                    {
                        return fail(variable.line, role + " '" + variable.name
                                                       + "': a variable with this name already exists (names must be unique across inputs and outputs).");
                    }
                }

                seen.emplace_back(variable.name);
                for (std::size_t t = 0; t < variable.terms.size(); ++t)
                {
                    const fll_term& term = variable.terms[t];
                    const std::string term_problem = name_problem(term.name);
                    if (!term_problem.empty())
                    {
                        return fail(term.line, role + " '" + variable.name + "': invalid term name: " + term_problem + ".");
                    }

                    for (std::size_t other = 0; other < t; ++other)
                    {
                        if (variable.terms[other].name == term.name)
                        {
                            return fail(term.line, role + " '" + variable.name + "' already has a term named '" + term.name + "'.");
                        }
                    }
                }
            }
        }

        return true;
    }

    /// The kind an output implies; empty for a weighted output without terms and without an explicit type.
    bool infer_output_kind(const fll_variable& output, std::optional<system_kind>& kind)
    {
        if (!output.defuzzifier)
        {
            return fail(output.line, output.label() + " has no defuzzifier; add for example 'defuzzifier: Centroid 100' or 'defuzzifier: WeightedAverage'.");
        }

        const fll_defuzzifier& defuzzifier = *output.defuzzifier;
        if (!defuzzifier.kind)
        {
            return fail(defuzzifier.line, output.label() + " has 'defuzzifier: none'; every output needs a defuzzifier.");
        }

        const std::string name(name_of(*defuzzifier.kind));
        std::vector<const fll_term*> sugeno_terms;
        std::vector<const fll_term*> other_terms;
        for (const fll_term& term : output.terms)
        {
            (term.function->is_sugeno_consequent() ? sugeno_terms : other_terms).push_back(&term);
        }

        if (!is_weighted(*defuzzifier.kind))
        {
            if (!sugeno_terms.empty())
            {
                const fll_term& term = *sugeno_terms.front();
                return fail(term.line, "term '" + term.name + "' is a " + std::string(name_of(term.type)) + " term (a Takagi-Sugeno consequent), but "
                                           + output.label() + " uses the integral defuzzifier " + name + "; use WeightedAverage or WeightedSum.");
            }

            kind = system_kind::mamdani;
            return true;
        }

        bool sugeno = false;
        switch (defuzzifier.type)
        {
        case fll_weighted_type::takagi_sugeno:
            sugeno = true;
            break;
        case fll_weighted_type::tsukamoto:
            sugeno = false;
            break;
        case fll_weighted_type::automatic:
            if (output.terms.empty())
            {
                kind.reset();
                return true;
            }

            if (!sugeno_terms.empty() && !other_terms.empty())
            {
                const fll_term& sugeno_term = *sugeno_terms.front();
                const fll_term& other_term = *other_terms.front();
                return fail(other_term.line, output.label() + " mixes Takagi-Sugeno terms ('" + sugeno_term.name + "' is " + std::string(name_of(sugeno_term.type))
                                                 + ") with other terms ('" + other_term.name + "' is " + std::string(name_of(other_term.type)) + "); " + name
                                                 + " needs either Constant/Linear terms (Takagi-Sugeno) or monotonic terms (Tsukamoto).");
            }

            sugeno = !sugeno_terms.empty();
            break;
        }

        for (const fll_term& term : output.terms)
        {
            if (sugeno && !term.function->is_sugeno_consequent())
            {
                return fail(term.line, "term '" + term.name + "' (" + std::string(name_of(term.type)) + ") is not a Takagi-Sugeno consequent, but " + output.label()
                                           + " uses '" + name + " TakagiSugeno'; use Constant or Linear terms.");
            }

            if (!sugeno && !term.function->is_monotonic())
            {
                return fail(term.line, "term '" + term.name + "' (" + std::string(name_of(term.type)) + ") is not monotonic, but " + output.label() + " uses " + name
                                           + "; weighted defuzzifiers need Constant/Linear terms (Takagi-Sugeno) or monotonic terms (Tsukamoto: Ramp, Sigmoid, "
                                             "SShape, ZShape or Concave).");
            }
        }

        kind = sugeno ? system_kind::sugeno : system_kind::tsukamoto;
        return true;
    }

    template <class Norm>
    bool merge_operator(fll_operator_merge<Norm>& merge, const fll_block& block, const std::optional<fll_setting<Norm>>& declared, bool used)
    {
        if (!declared || !declared->norm)
        {
            return true;
        }

        const Norm norm = *declared->norm;
        merge.declared = merge.declared ? merge.declared : declared->norm;
        if (!used)
        {
            return true;
        }

        if (merge.used && *merge.used != norm)
        {
            return fail(declared->line, "rule blocks '" + merge.used_block + "' (line " + std::to_string(merge.used_line) + ") and '" + block.name + "' use different "
                                            + merge.role + " operators (" + std::string(name_of(*merge.used)) + " and " + std::string(name_of(norm))
                                            + "); Lotfi merges rule blocks into one system, so the operators their rules use must be identical.");
        }

        if (!merge.used)
        {
            merge.used = norm;
            merge.used_block = block.name;
            merge.used_line = declared->line;
        }

        return true;
    }

    /// Validates the rules of the enabled rule blocks and merges the blocks' operators. Operators must agree where the
    /// rules use them (conjunction for 'and', disjunction for 'or', implication for Mamdani rules).
    bool merge_rule_blocks(model_definition& model)
    {
        fll_operator_merge<tnorm> conjunction{"conjunction", std::nullopt, {}, 0, std::nullopt};
        fll_operator_merge<snorm> disjunction{"disjunction", std::nullopt, {}, 0, std::nullopt};
        fll_operator_merge<tnorm> implication{"implication", std::nullopt, {}, 0, std::nullopt};
        for (fll_block& block : blocks_)
        {
            if (!block.enabled)
            {
                continue;
            }

            model.rule_block_line = model.rule_block_line == 0 ? block.line : model.rule_block_line;
            if (!block.unsupported_activation.empty())
            {
                return fail(block.activation_line, "the activation method '" + block.unsupported_activation
                                                       + "' is not supported; Lotfi evaluates every rule (activation: General).");
            }

            bool uses_and = false;
            bool uses_or = false;
            for (rule_definition& rule : block.rules)
            {
                const rule_source source{static_cast<int>(model.rules.size() + 1), rule.line, rule.line_text};
                auto parsed = rule_parser::parse(source, rule.start);
                if (!parsed)
                {
                    error_ = parsed.error();
                    return false;
                }

                const rule_syntax& syntax = parsed.value();
                for (const proposition_syntax& proposition : syntax.propositions)
                {
                    for (const token& word : proposition.hedges)
                    {
                        if (word.text == "any")
                        {
                            return reject_any(proposition, word, rule.line);
                        }
                    }

                    if (proposition.term.text == "any")
                    {
                        return reject_any(proposition, proposition.term, rule.line);
                    }
                }

                bool rule_and = false;
                bool rule_or = false;
                for (const expression_syntax& node : syntax.nodes)
                {
                    rule_and = rule_and || (!node.is_proposition && node.is_and);
                    rule_or = rule_or || (!node.is_proposition && !node.is_and);
                }

                if (rule_and && !(block.conjunction && block.conjunction->norm))
                {
                    return fail(rule.line, "the rule uses 'and', but rule block '" + block.name + "' has no conjunction ('conjunction: none' or missing).");
                }

                if (rule_or && !(block.disjunction && block.disjunction->norm))
                {
                    return fail(rule.line, "the rule uses 'or', but rule block '" + block.name + "' has no disjunction ('disjunction: none' or missing).");
                }

                uses_and = uses_and || rule_and;
                uses_or = uses_or || rule_or;
                model.rules.push_back(std::move(rule));
            }

            const bool has_rules = !block.rules.empty();
            if (model.kind == system_kind::mamdani && has_rules && !(block.implication && block.implication->norm))
            {
                return fail(block.implication.has_value() ? block.implication->line : block.line,
                            "rule block '" + block.name
                                + "' has no implication operator ('implication: none' or missing), which Mamdani rules need; add for example 'implication: Minimum'.");
            }

            if (!merge_operator(conjunction, block, block.conjunction, uses_and) || !merge_operator(disjunction, block, block.disjunction, uses_or)
                || !merge_operator(implication, block, block.implication, model.kind == system_kind::mamdani && has_rules))
            {
                return false;
            }
        }

        model.conjunction = conjunction.result_norm();
        model.disjunction = disjunction.result_norm();
        model.implication = implication.result_norm();
        return true;
    }

    bool reject_any(const proposition_syntax& proposition, const token& word, int line)
    {
        return fail(line, "the FuzzyLite hedge 'any' ('" + std::string(proposition.variable.text) + " is any') is not supported.", word.column);
    }

    bool check_range(const fll_variable& variable)
    {
        if (!variable.range)
        {
            return fail(variable.line, variable.label() + " has no range; add 'range: <min> <max>'.");
        }

        const fll_range& range = *variable.range;
        if (!is_finite(range.minimum) || !is_finite(range.maximum) || !(range.minimum < range.maximum))
        {
            return fail(range.line, "the range of " + variable.label() + " must be finite with min < max, but is [" + format_number(range.minimum) + ", "
                                        + format_number(range.maximum) + "].");
        }

        // As the C# variable builders: grid and interpolation arithmetic multiplies the width by small integers, and a
        // width that overflows there would silently give non-finite breakpoints instead of results.
        if (!is_finite((range.maximum - range.minimum) * static_cast<double>(adaptive_interpolation::seed_segments)))
        {
            return fail(variable.line, std::string(variable.is_input ? "Input '" : "Output '") + variable.name + "': the range [" + format_number(range.minimum) + ", "
                                           + format_number(range.maximum) + "] is too wide to compute with; its width must stay below about 1e306.");
        }

        return true;
    }

    std::vector<term_definition> definitions(const fll_variable& variable)
    {
        std::vector<term_definition> terms;
        for (const fll_term& term : variable.terms)
        {
            terms.push_back(term_definition{term.name, *term.function, term.line});
        }

        return terms;
    }

    bool configure_outputs(model_definition& model)
    {
        for (const fll_variable& output : outputs_)
        {
            const defuzzifier_kind defuzzifier = *output.defuzzifier->kind;
            if (model.kind == system_kind::mamdani && !(output.aggregation && output.aggregation->norm))
            {
                return fail(output.aggregation.has_value() ? output.aggregation->line : output.line,
                            output.label()
                                + " has no aggregation operator ('aggregation: none' or missing), which a Mamdani output needs; add for example 'aggregation: Maximum'.");
            }

            if (is_weighted(defuzzifier) && output.integration_directive)
            {
                return fail(output.integration_line, "the Lotfi directive 'integration' applies to integral defuzzifiers, but " + output.label() + " uses "
                                                         + std::string(name_of(defuzzifier)) + ".");
            }

            if (!check_range(output))
            {
                return false;
            }

            output_definition definition;
            definition.name = output.name;
            definition.minimum = output.range->minimum;
            definition.maximum = output.range->maximum;
            definition.default_value = output.default_value;
            definition.clamp_to_range = output.lock_range;
            definition.aggregation = output.aggregation ? output.aggregation->norm : std::nullopt;
            definition.defuzzifier = defuzzifier;
            definition.scheme = options_.integration_override.value_or(
                output.integration_directive.value_or(integration::midpoint(output.defuzzifier->resolution.value_or(options_.default_resolution))));
            definition.terms = definitions(output);
            definition.line = output.line;
            model.outputs.push_back(std::move(definition));
        }

        return true;
    }

    bool configure_inputs(model_definition& model)
    {
        for (const fll_variable& input : inputs_)
        {
            if (!check_range(input))
            {
                return false;
            }

            input_definition definition;
            definition.name = input.name;
            definition.minimum = input.range->minimum;
            definition.maximum = input.range->maximum;
            definition.policy = input.policy_directive.value_or(input.lock_range ? out_of_range_policy::clamp : out_of_range_policy::allow);
            definition.terms = definitions(input);
            definition.line = input.line;
            model.inputs.push_back(std::move(definition));
        }

        return true;
    }

    std::string_view text_;
    const fll_read_options& options_;
    error_info error_;
    section_kind section_ = section_kind::none;
    std::string name_;
    std::vector<fll_variable> inputs_;
    std::vector<fll_variable> outputs_;
    std::vector<fll_block> blocks_;
};
} // namespace detail

/// Reads a FuzzyLite Language (<c>.fll</c>) model and compiles it. The text must be UTF-8 (a byte order mark is
/// skipped). Never throws: problems are reported through the result, with the 1-based line (and, for rules, column)
/// of the offending element.
[[nodiscard]] inline result<fuzzy_system> read_fll(std::string_view text, const fll_read_options& options = {})
{
    return detail::fll_reader(text, options).read();
}
} // namespace lotfi

#endif // LOTFI_FLL_HPP
