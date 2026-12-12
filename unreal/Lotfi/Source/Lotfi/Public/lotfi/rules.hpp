// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi
//
// rules.hpp - the rule language (a port of the C# RuleParser):
//
//   rule        := 'if' or_expr 'then' consequent ('and' consequent)* ('with' number)?
//   or_expr     := and_expr ('or' and_expr)*
//   and_expr    := primary ('and' primary)*
//   primary     := '(' or_expr ')' | identifier 'is' hedge* identifier
//   consequent  := identifier 'is' identifier
//
// Keywords are case-insensitive (ASCII), names are case-sensitive; '#' and '//' start comments. Errors carry the rule
// number, the column of the offending token, the source line with a caret marker, and a "did you mean" suggestion.
#ifndef LOTFI_RULES_HPP
#define LOTFI_RULES_HPP

#include <cstddef>
#include <optional>
#include <string>
#include <string_view>
#include <utility>
#include <vector>

#include "core.hpp"
#include "unicode.hpp"

namespace lotfi
{
namespace detail
{
/// The tokens of the rule language.
enum class token_kind : unsigned char
{
    identifier,
    if_keyword,
    then_keyword,
    is_keyword,
    and_keyword,
    or_keyword,
    with_keyword,
    left_parenthesis,
    right_parenthesis,
    number,
    end,
};

/// A token with its 1-based column (in code points) in the source line.
struct token
{
    token_kind kind = token_kind::end;
    std::string_view text;
    int column = 1;
};

/// <c>'text'</c>, or <c>the end of the rule</c>.
[[nodiscard]] inline std::string describe(const token& at)
{
    return at.kind == token_kind::end ? std::string("the end of the rule") : "'" + std::string(at.text) + "'";
}

/// The keywords of the rule language, which are reserved as names (case-insensitive).
inline constexpr std::string_view keywords[] = {"if", "then", "is", "and", "or", "with"};

/// Whether a word is a keyword (ASCII case-insensitive, like the C# OrdinalIgnoreCase comparison for ASCII words).
[[nodiscard]] inline bool is_keyword(std::string_view word) noexcept
{
    for (const std::string_view keyword : keywords)
    {
        if (equals_ascii_ignore_case(word, keyword))
        {
            return true;
        }
    }

    return false;
}

/// Returns an empty string when <paramref name="name"/> is a valid, non-reserved name; otherwise the reason.
[[nodiscard]] inline std::string name_problem(std::string_view name)
{
    if (name.empty())
    {
        return "a name must not be empty";
    }

    if (!is_identifier(name))
    {
        return "'" + std::string(name) + "' is not a valid name (use letters, digits and '_', starting with a letter or '_')";
    }

    if (is_keyword(name))
    {
        return "'" + std::string(name) + "' is a reserved keyword of the rule language";
    }

    if (hedge_from_name(name))
    {
        return "'" + std::string(name) + "' is reserved for the built-in hedge '" + std::string(name) + "'";
    }

    return {};
}

/// The optimal-string-alignment distance (Levenshtein plus adjacent transpositions) between two texts, counted in code
/// points.
[[nodiscard]] inline std::size_t edit_distance(std::string_view first, std::string_view second)
{
    const auto split = [](std::string_view text) {
        std::vector<std::uint32_t> points;
        for (std::size_t i = 0; i < text.size();)
        {
            const code_point decoded = decode_utf8(text, i);
            points.push_back(decoded.value);
            i += decoded.length;
        }

        return points;
    };

    const std::vector<std::uint32_t> a = split(first);
    const std::vector<std::uint32_t> b = split(second);
    const std::size_t rows = a.size() + 1;
    const std::size_t columns = b.size() + 1;
    std::vector<std::size_t> d(rows * columns);
    for (std::size_t i = 0; i < rows; ++i)
    {
        d[i * columns] = i;
    }

    for (std::size_t j = 0; j < columns; ++j)
    {
        d[j] = j;
    }

    for (std::size_t i = 1; i < rows; ++i)
    {
        for (std::size_t j = 1; j < columns; ++j)
        {
            const std::size_t cost = a[i - 1] == b[j - 1] ? 0 : 1;
            std::size_t value = d[((i - 1) * columns) + j] + 1;
            const std::size_t insertion = d[(i * columns) + j - 1] + 1;
            const std::size_t substitution = d[((i - 1) * columns) + j - 1] + cost;
            value = insertion < value ? insertion : value;
            value = substitution < value ? substitution : value;
            if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1])
            {
                const std::size_t transposition = d[((i - 2) * columns) + j - 2] + 1;
                value = transposition < value ? transposition : value;
            }

            d[(i * columns) + j] = value;
        }
    }

    return d[(rows * columns) - 1];
}

/// The closest candidate within a length-dependent distance (<c>max(1, length / 3)</c>), or an empty view.
template <class Range>
[[nodiscard]] std::string_view closest_name(std::string_view name, const Range& candidates)
{
    const std::size_t length = code_point_count(name);
    const std::size_t threshold = length / 3 > 1 ? length / 3 : 1;
    std::string_view best;
    std::size_t best_distance = threshold + 1;
    for (const auto& candidate : candidates)
    {
        const std::string_view text(candidate);
        const std::size_t distance = edit_distance(name, text);
        if (distance <= threshold && distance < best_distance)
        {
            best = text;
            best_distance = distance;
        }
    }

    return best;
}

/// <c> Did you mean 'x'?</c>, or an empty string.
[[nodiscard]] inline std::string did_you_mean(std::string_view suggestion)
{
    return suggestion.empty() ? std::string() : " Did you mean '" + std::string(suggestion) + "'?";
}

/// Where a rule comes from: its 1-based number in the system and its source line.
struct rule_source
{
    /// The 1-based position of the rule in the system.
    int number = 1;

    /// The 1-based line of the rule in the source text.
    int line = 1;

    /// The whole source line (shown in error messages).
    std::string_view line_text;
};

/// Builds an error that shows the offending line with a caret under <paramref name="at"/>:
/// <c>Rule 2, column 15: unknown term 'excelent' ... Did you mean 'excellent'?</c>.
[[nodiscard]] inline error_info rule_error(const rule_source& source, const token& at, const std::string& message, std::string_view suggestion = {})
{
    std::string shown(source.line_text);
    for (char& c : shown)
    {
        if (c == '\t')
        {
            c = ' ';
        }
    }

    while (!shown.empty() && (shown.back() == ' ' || shown.back() == '\r' || shown.back() == '\n'))
    {
        shown.pop_back();
    }

    const std::size_t width = at.kind == token_kind::end ? 1 : code_point_count(at.text);
    std::string text = "Rule " + std::to_string(source.number) + ", column " + std::to_string(at.column) + ": " + message + did_you_mean(suggestion);
    text += "\n    " + shown + "\n    ";
    text.append(static_cast<std::size_t>(at.column > 1 ? at.column - 1 : 0), ' ');
    text.append(width > 0 ? width : 1, '^');
    return {text, source.line, at.column};
}

/// <c>variable is hedge* term</c> as written.
struct proposition_syntax
{
    token variable;
    std::vector<token> hedges;
    token term;
};

/// A node of a parsed antecedent: a proposition or a binary <c>and</c> / <c>or</c>.
struct expression_syntax
{
    /// Whether this node is a proposition (otherwise a binary operator).
    bool is_proposition = true;

    /// For operators: <c>and</c> (true) or <c>or</c> (false).
    bool is_and = false;

    /// For operators: the operand nodes; for propositions: the index into <c>rule_syntax::propositions</c>.
    std::size_t left = 0;
    std::size_t right = 0;
};

/// <c>variable is term</c> in the <c>then</c> part.
struct consequent_syntax
{
    token variable;
    token term;
};

/// A parsed, not yet resolved rule. Token texts point into the source line.
struct rule_syntax
{
    std::vector<expression_syntax> nodes;
    std::vector<proposition_syntax> propositions;
    std::size_t root = 0;
    std::vector<consequent_syntax> consequents;
    double weight = 1.0;
};

/// The offset of the first <c>#</c> or <c>//</c> in <paramref name="text"/> at or after <paramref name="start"/>, or
/// its size.
[[nodiscard]] inline std::size_t comment_start(std::string_view text, std::size_t start) noexcept
{
    for (std::size_t i = start; i < text.size(); ++i)
    {
        if (text[i] == '#' || (text[i] == '/' && i + 1 < text.size() && text[i + 1] == '/'))
        {
            return i;
        }
    }

    return text.size();
}

/// Recursive-descent parser for one rule written on one line.
class rule_parser
{
public:
    /// Maximum nesting of parentheses, as in the C# library: only a parenthesis recurses, so this bounds the recursion
    /// depth against hostile input; <c>and</c>/<c>or</c> chains of any length are parsed by loops.
    static constexpr int max_nesting = 64;

    /// Parses the rule that starts at byte <paramref name="start"/> of <c>source.line_text</c>.
    [[nodiscard]] static result<rule_syntax> parse(const rule_source& source, std::size_t start)
    {
        rule_parser parser(source);
        if (!parser.tokenize(start))
        {
            return parser.error_;
        }

        if (parser.tokens_.size() == 1)
        {
            return rule_error(source, parser.tokens_[0], "the rule is empty: expected 'if <antecedent> then <consequent>'.");
        }

        rule_syntax syntax;
        if (!parser.parse_rule(syntax))
        {
            return parser.error_;
        }

        return syntax;
    }

private:
    explicit rule_parser(const rule_source& source) : source_(source)
    {
    }

    [[nodiscard]] static token_kind keyword_kind(std::string_view word) noexcept
    {
        if (equals_ascii_ignore_case(word, "if"))
        {
            return token_kind::if_keyword;
        }

        if (equals_ascii_ignore_case(word, "then"))
        {
            return token_kind::then_keyword;
        }

        if (equals_ascii_ignore_case(word, "is"))
        {
            return token_kind::is_keyword;
        }

        if (equals_ascii_ignore_case(word, "and"))
        {
            return token_kind::and_keyword;
        }

        if (equals_ascii_ignore_case(word, "or"))
        {
            return token_kind::or_keyword;
        }

        return equals_ascii_ignore_case(word, "with") ? token_kind::with_keyword : token_kind::identifier;
    }

    /// Splits the rule into tokens; columns count code points from the start of the line.
    bool tokenize(std::size_t start)
    {
        const std::string_view line = source_.line_text;
        const std::size_t stop = comment_start(line, start);
        int column = static_cast<int>(code_point_count(line.substr(0, start))) + 1;
        int end_column = column;
        std::size_t i = start;
        while (i < stop)
        {
            const code_point here = decode_utf8(line, i);
            if (is_white_space(here.value))
            {
                i += here.length;
                ++column;
                continue;
            }

            const std::size_t token_start = i;
            const int token_column = column;
            if (here.value == '(' || here.value == ')')
            {
                tokens_.push_back({here.value == '(' ? token_kind::left_parenthesis : token_kind::right_parenthesis, line.substr(i, 1), column});
                ++i;
                ++column;
            }
            else if (is_identifier_start(here.value))
            {
                i += here.length;
                ++column;
                while (i < stop)
                {
                    const code_point next = decode_utf8(line, i);
                    if (!is_identifier_part(next.value))
                    {
                        break;
                    }

                    i += next.length;
                    ++column;
                }

                const std::string_view word = line.substr(token_start, i - token_start);
                tokens_.push_back({keyword_kind(word), word, token_column});
            }
            else if (is_ascii_digit(line[i]) || (line[i] == '.' && i + 1 < stop && is_ascii_digit(line[i + 1])))
            {
                i = scan_number(line, i, stop);
                column += static_cast<int>(i - token_start);
                tokens_.push_back({token_kind::number, line.substr(token_start, i - token_start), token_column});
            }
            else
            {
                const token unexpected{token_kind::identifier, line.substr(i, here.length), column};
                error_ = rule_error(source_, unexpected, "unexpected character '" + std::string(unexpected.text) + "'.");
                return false;
            }

            end_column = column;
        }

        tokens_.push_back({token_kind::end, std::string_view(), end_column});
        return true;
    }

    [[nodiscard]] static std::size_t scan_digits(std::string_view line, std::size_t i, std::size_t stop) noexcept
    {
        while (i < stop && is_ascii_digit(line[i]))
        {
            ++i;
        }

        return i;
    }

    [[nodiscard]] static std::size_t scan_number(std::string_view line, std::size_t i, std::size_t stop) noexcept
    {
        i = scan_digits(line, i, stop);
        if (i < stop && line[i] == '.')
        {
            i = scan_digits(line, i + 1, stop);
        }

        if (i < stop && (line[i] == 'e' || line[i] == 'E'))
        {
            std::size_t j = i + 1;
            if (j < stop && (line[j] == '+' || line[j] == '-'))
            {
                ++j;
            }

            if (j < stop && is_ascii_digit(line[j]))
            {
                i = scan_digits(line, j, stop);
            }
        }

        return i;
    }

    [[nodiscard]] const token& current() const noexcept
    {
        return tokens_[position_];
    }

    bool fail(const token& at, const std::string& message, std::string_view suggestion = {})
    {
        error_ = rule_error(source_, at, message, suggestion);
        return false;
    }

    bool accept(token_kind kind) noexcept
    {
        if (current().kind != kind)
        {
            return false;
        }

        ++position_;
        return true;
    }

    bool expect(token_kind kind, const std::string& message)
    {
        if (!accept(kind))
        {
            return fail(current(), message + ", but found " + describe(current()) + ".");
        }

        return true;
    }

    bool expect_identifier(const std::string& message, token& out)
    {
        const token& candidate = current();
        if (candidate.kind != token_kind::identifier)
        {
            return fail(candidate, message + ", but found " + describe(candidate) + ".");
        }

        out = candidate;
        ++position_;
        return true;
    }

    bool parse_rule(rule_syntax& syntax)
    {
        if (current().kind != token_kind::if_keyword)
        {
            return fail(current(), "a rule must start with 'if', but found " + describe(current()) + ".");
        }

        ++position_;
        std::size_t root = 0;
        if (!parse_or(syntax, 0, root))
        {
            return false;
        }

        syntax.root = root;
        if (!expect(token_kind::then_keyword, "expected 'and', 'or' or 'then'"))
        {
            return false;
        }

        do
        {
            consequent_syntax consequent;
            if (!expect_identifier("expected an output variable name", consequent.variable)
                || !expect(token_kind::is_keyword, "expected 'is' after '" + std::string(consequent.variable.text) + "'")
                || !expect_identifier("expected a term name after '" + std::string(consequent.variable.text) + " is'", consequent.term))
            {
                return false;
            }

            if (current().kind == token_kind::identifier)
            {
                return fail(consequent.term, "hedges are not allowed in consequents, but found '" + std::string(consequent.term.text) + " "
                                                 + std::string(current().text) + "'.");
            }

            syntax.consequents.push_back(consequent);
        } while (accept(token_kind::and_keyword));

        if (accept(token_kind::with_keyword))
        {
            const token number = current();
            if (number.kind != token_kind::number)
            {
                return fail(number, "expected the rule weight (a number in [0, 1]) after 'with', but found " + describe(number) + ".");
            }

            double weight = 0.0;
            if (!parse_double(number.text, weight) || !(weight >= 0 && weight <= 1))
            {
                return fail(number, "the rule weight must be a number in [0, 1], but is '" + std::string(number.text) + "'.");
            }

            // -0 would render as "with -0", which the rule language cannot read back.
            syntax.weight = weight == 0 ? 0.0 : weight;
            ++position_;
        }

        if (current().kind != token_kind::end)
        {
            const std::string message = current().kind == token_kind::if_keyword
                ? std::string("unexpected 'if': a rule line holds exactly one rule.")
                : "expected 'and', 'with' or the end of the rule, but found " + describe(current()) + ".";
            return fail(current(), message);
        }

        return true;
    }

    bool parse_or(rule_syntax& syntax, int depth, std::size_t& node)
    {
        if (!parse_and(syntax, depth, node))
        {
            return false;
        }

        while (accept(token_kind::or_keyword))
        {
            std::size_t right = 0;
            if (!parse_and(syntax, depth, right))
            {
                return false;
            }

            syntax.nodes.push_back({false, false, node, right});
            node = syntax.nodes.size() - 1;
        }

        return true;
    }

    bool parse_and(rule_syntax& syntax, int depth, std::size_t& node)
    {
        if (!parse_primary(syntax, depth, node))
        {
            return false;
        }

        while (accept(token_kind::and_keyword))
        {
            std::size_t right = 0;
            if (!parse_primary(syntax, depth, right))
            {
                return false;
            }

            syntax.nodes.push_back({false, true, node, right});
            node = syntax.nodes.size() - 1;
        }

        return true;
    }

    bool parse_primary(rule_syntax& syntax, int depth, std::size_t& node)
    {
        if (current().kind == token_kind::left_parenthesis)
        {
            if (depth >= max_nesting)
            {
                return fail(current(), "parentheses are nested more than " + std::to_string(max_nesting) + " levels deep.");
            }

            ++position_;
            if (!parse_or(syntax, depth + 1, node))
            {
                return false;
            }

            return expect(token_kind::right_parenthesis, "expected ')'");
        }

        proposition_syntax proposition;
        if (!expect_identifier("expected an input variable name or '('", proposition.variable)
            || !expect(token_kind::is_keyword, "expected 'is' after '" + std::string(proposition.variable.text) + "'"))
        {
            return false;
        }

        // Hedges and the term; a word followed by 'is' starts the next proposition (a missing 'and'/'or').
        std::vector<token> words;
        while (current().kind == token_kind::identifier && !(!words.empty() && tokens_[position_ + 1].kind == token_kind::is_keyword))
        {
            words.push_back(current());
            ++position_;
        }

        if (words.empty())
        {
            return fail(current(), "expected a term name after '" + std::string(proposition.variable.text) + " is', but found " + describe(current()) + ".");
        }

        proposition.term = words.back();
        words.pop_back();
        proposition.hedges = std::move(words);
        syntax.propositions.push_back(std::move(proposition));
        syntax.nodes.push_back({true, false, syntax.propositions.size() - 1, 0});
        node = syntax.nodes.size() - 1;
        return true;
    }

    const rule_source& source_;
    std::vector<token> tokens_;
    std::size_t position_ = 0;
    error_info error_;
};
} // namespace detail
} // namespace lotfi

#endif // LOTFI_RULES_HPP
