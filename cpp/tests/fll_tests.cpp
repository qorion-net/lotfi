// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi
//
// The rule language (syntax, precedence, errors with columns and suggestions) and the .fll reader.

#include <cmath>
#include <string>
#include <vector>

#include <lotfi/lotfi.hpp>

#include "framework.hpp"
#include "support.hpp"

namespace
{
/// The tipper with its third rule replaced.
std::string tipper_with_rule(const std::string& rule)
{
    std::string text = lotfi_test::tipper_fll();
    const std::string third = "  rule: if service is excellent or food is delicious then tip is generous\n";
    text.replace(text.find(third), third.size(), "  rule: " + rule + "\n");
    return text;
}

std::string rule_error(const std::string& rule)
{
    const auto loaded = lotfi::read_fll(tipper_with_rule(rule));
    return loaded ? std::string("(loaded)") : loaded.error().message;
}

/// A Sugeno probe whose output is the activation of the single rule.
std::string probe(const std::string& antecedent, const std::string& conjunction = "Minimum", const std::string& disjunction = "Maximum")
{
    return "InputVariable: a\n range: 0 1\n term: on Ramp 0 1\n"
           "InputVariable: b\n range: 0 1\n term: on Ramp 0 1\n"
           "InputVariable: c\n range: 0 1\n term: on Ramp 0 1\n"
           "OutputVariable: p\n range: 0 1\n aggregation: none\n defuzzifier: WeightedSum\n default: 0\n term: one Constant 1\n"
           "RuleBlock: probe\n conjunction: "
        + conjunction + "\n disjunction: " + disjunction + "\n implication: none\n activation: General\n rule: if " + antecedent + " then p is one\n";
}

double probe_value(const std::string& antecedent, std::vector<double> inputs, const std::string& conjunction = "Minimum",
                   const std::string& disjunction = "Maximum")
{
    const auto system = lotfi_test::load(probe(antecedent, conjunction, disjunction));
    return system ? system->evaluate(inputs)[0] : lotfi::detail::nan();
}

std::string load_error(const std::string& text, int& line)
{
    const auto loaded = lotfi::read_fll(text);
    line = loaded ? -1 : loaded.error().line;
    return loaded ? std::string("(loaded)") : loaded.error().message;
}
} // namespace

LOTFI_TEST(rules_errors_show_rule_column_caret_and_suggestion)
{
    const auto loaded = lotfi::read_fll(tipper_with_rule("if service is excelent then tip is generous"));
    LOTFI_EXPECT(!loaded);
    LOTFI_EXPECT_TEXT("Rule 3, column 23: unknown term 'excelent' for variable 'service'. Did you mean 'excellent'?\n"
                      "      rule: if service is excelent then tip is generous\n"
                      "                          ^^^^^^^^",
                      loaded.error().message);
    LOTFI_EXPECT_EQ(26, loaded.error().line);
    LOTFI_EXPECT_EQ(23, loaded.error().column);
    LOTFI_EXPECT_TEXT("line 26, column 23: Rule 3, column 23: unknown term 'excelent' for variable 'service'. Did you mean 'excellent'?",
                      loaded.error().to_string().substr(0, loaded.error().to_string().find('\n')));
}

LOTFI_TEST(rules_syntax_errors_name_the_problem)
{
    const std::pair<const char*, const char*> cases[] = {
        {"service is poor then tip is cheap", "a rule must start with 'if', but found 'service'."},
        {"if service poor then tip is cheap", "expected 'is' after 'service', but found 'poor'."},
        {"if service is poor tip is cheap", "expected 'and', 'or' or 'then', but found 'tip'."},
        {"if service is poor then tip is very cheap", "hedges are not allowed in consequents, but found 'very cheap'."},
        {"if service is poor then tip is cheap with 1.5", "the rule weight must be a number in [0, 1], but is '1.5'."},
        {"if service is poor then tip is cheap with high", "expected the rule weight (a number in [0, 1]) after 'with', but found 'high'."},
        {"if (service is poor then tip is cheap", "expected ')', but found 'then'."},
        {"if service is poor then tip is cheap extra", "hedges are not allowed in consequents, but found 'cheap extra'."},
        {"if service is poor then tip is cheap 5", "expected 'and', 'with' or the end of the rule, but found '5'."},
        {"if service is poor then tip is cheap with 0.5 0.5", "expected 'and', 'with' or the end of the rule, but found '0.5'."},
        {"if service is poor then tip is cheap if", "unexpected 'if': a rule line holds exactly one rule."},
        {"if service is $ then tip is cheap", "unexpected character '$'."},
        {"if service is then tip is cheap", "expected a term name after 'service is', but found 'then'."},
        {"if service is poor then", "expected an output variable name, but found the end of the rule."},
        {"if servise is poor then tip is cheap", "unknown input variable 'servise'. Did you mean 'service'?"},
        {"if tip is cheap then tip is cheap", "'tip' is an output variable; the 'if' part of a rule can only use input variables."},
        {"if service is poor then food is rancid", "'food' is an input variable; the 'then' part of a rule can only use output variables."},
        {"if service is poor then tipp is cheap", "unknown output variable 'tipp'. Did you mean 'tip'?"},
        {"if service is poor then tip is cheep", "unknown term 'cheep' for variable 'tip'. Did you mean 'cheap'?"},
        {"if service is vary poor then tip is cheap", "unknown hedge 'vary'. Did you mean 'very'?"},
        {"if service is poor good then tip is cheap", "unexpected 'good' after 'service is poor'; expected 'and', 'or' or 'then'."},
        {"if service is very then tip is cheap", "expected a term of variable 'service' after hedge 'very'."},
        {"if service is any poor then tip is cheap", "the FuzzyLite hedge 'any' ('service is any') is not supported."},
    };

    for (const auto& c : cases)
    {
        LOTFI_EXPECT_CONTAINS(c.second, rule_error(c.first));
    }

    std::string deep = "if ";
    for (int i = 0; i < 200; ++i)
    {
        deep += "(";
    }

    deep += "service is poor then tip is cheap";
    LOTFI_EXPECT_CONTAINS("parentheses are nested more than 64 levels deep.", rule_error(deep));
    LOTFI_EXPECT_CONTAINS("Rule 3, column ", rule_error(""));
    LOTFI_EXPECT_CONTAINS(": the rule is empty: expected 'if <antecedent> then <consequent>'.", rule_error(""));
}

LOTFI_TEST(rules_keywords_are_case_insensitive_and_comments_are_ignored)
{
    const auto plain = lotfi_test::load(lotfi_test::tipper_fll());
    const auto shouting = lotfi_test::load(tipper_with_rule("IF service IS excellent Or food is delicious THEN tip is generous // generous"));
    LOTFI_EXPECT(plain && shouting);
    if (plain && shouting)
    {
        for (const double service : {0.0, 3.0, 8.5})
        {
            LOTFI_EXPECT_EQ(plain->evaluate({service, 8.0})[0], shouting->evaluate({service, 8.0})[0]);
        }

        LOTFI_EXPECT_TEXT("IF service IS excellent Or food is delicious THEN tip is generous", shouting->rules()[2]);
    }

    LOTFI_EXPECT_CONTAINS("unknown term 'Poor'", rule_error("if service is Poor then tip is cheap"));
}

LOTFI_TEST(rules_and_binds_tighter_than_or_and_hedges_apply_right_to_left)
{
    // a = 0.9, b = 0.2, c = 0.4 with Ramp 0 1 terms.
    const std::vector<double> in{0.9, 0.2, 0.4};
    LOTFI_EXPECT_NEAR(0.9, probe_value("a is on or b is on and c is on", in), 1e-15);
    LOTFI_EXPECT_NEAR(0.4, probe_value("(a is on or b is on) and c is on", in), 1e-15);
    LOTFI_EXPECT_NEAR(0.2, probe_value("a is on and b is on or c is on and b is on", in), 1e-15);
    LOTFI_EXPECT_NEAR(0.9 * 0.2 + 0.4 - (0.9 * 0.2 * 0.4), probe_value("a is on and b is on or c is on", in, "AlgebraicProduct", "AlgebraicSum"), 1e-15);
    LOTFI_EXPECT_NEAR(1 - (0.9 * 0.9), probe_value("a is not very on", in), 1e-15);
    LOTFI_EXPECT_NEAR(std::sqrt(1 - 0.2), probe_value("b is somewhat not on", in), 1e-15);
    LOTFI_EXPECT_NEAR(0.5 * 0.4, probe_value("c is on", in) * 0.5, 1e-15);

    const auto weighted = lotfi_test::load(probe("c is on") + " rule: if a is on then p is one with 0.25\n");
    LOTFI_EXPECT(weighted.has_value());
    if (weighted)
    {
        LOTFI_EXPECT_NEAR(0.4 + (0.25 * 0.9), weighted->evaluate(in)[0], 1e-15);
    }
}

LOTFI_TEST(rules_unicode_names_and_columns_count_code_points)
{
    const std::string model = "InputVariable: obs\xC5\x82uga\n range: 0 10\n term: kiepska Ramp 10 0\n term: wy\xC5\x9Bmienita Ramp 0 10\n"
                              "OutputVariable: napiwek\n range: 0 25\n aggregation: Maximum\n defuzzifier: Centroid\n default: nan\n"
                              " term: sk\xC4\x85py Triangle 0 4 9\n term: hojny Triangle 16 21 25\n"
                              "RuleBlock: regu\xC5\x82y\n conjunction: Minimum\n disjunction: Maximum\n implication: Minimum\n activation: General\n"
                              " rule: if obs\xC5\x82uga is kiepska then napiwek is sk\xC4\x85py\n"
                              " rule: if obs\xC5\x82uga is wy\xC5\x9Bmienita then napiwek is hojny with 0.7\n";
    const auto system = lotfi_test::load(model, {lotfi::integration::automatic()});
    LOTFI_EXPECT(system.has_value());
    if (system)
    {
        LOTFI_EXPECT_EQ(std::size_t{0}, system->input_index("obs\xC5\x82uga"));
        LOTFI_EXPECT(std::isfinite(system->evaluate({7.0})[0]));
    }

    std::string broken = model;
    broken.replace(broken.find("is kiepska"), 10, "is kiepskaa");
    const auto failed = lotfi::read_fll(broken);
    LOTFI_EXPECT(!failed);
    // " rule: if obsługa is kiepskaa" - 'kiepskaa' starts at code point 22 (byte 23).
    LOTFI_EXPECT_EQ(22, failed.error().column);
    LOTFI_EXPECT_CONTAINS("unknown term 'kiepskaa' for variable 'obs\xC5\x82uga'. Did you mean 'kiepska'?", failed.error().message);
    LOTFI_EXPECT_CONTAINS("\n                         ^^^^^^^^", failed.error().message);
}

LOTFI_TEST(fll_reader_rejects_unsupported_or_invalid_input_naming_the_line)
{
    struct sample
    {
        std::string from;
        std::string to;
        const char* fragment;
        int line;
    };

    const sample cases[] = {
        {"  range: 0 30\n", "  range: 0 30\n  colour: red\n", "unknown key 'colour' in output variable 'tip'.", 13},
        {"  term: rancid Trapezoid 0 0 1 3\n", "  term: rancid Trapezoid 0 0 1 3\n  enabled: false\n",
         "input variable 'food' is disabled ('enabled: false'); disabled variables are not supported.", 10},
        {"  default: nan\n", "  default: nan\n  lock-previous: true\n",
         "'lock-previous: true' (keep the previous output when no rule fires) is not supported; Lotfi systems are stateless, use 'default:' instead.", 16},
        {"  default: nan\n", "  default: nan\n  lock-valid: true\n", "'lock-valid: true' (keep the previous output", 16},
        {"  activation: General\n", "  activation: Highest\n", "the activation method 'Highest' is not supported; Lotfi evaluates every rule (activation: General).", 23},
        {"  activation: General\n", "  activation: Sometimes\n", "unknown activation 'Sometimes'; expected General (or a T-norm, FuzzyLite 5).", 23},
        {"term: cheap Triangle 0 5 10", "term: cheap Triangel 0 5 10", "term 'cheap': unknown term type 'Triangel'; expected 'Triangle', 'Trapezoid',", 16},
        {"term: cheap Triangle 0 5 10", "term: cheap Function x*2", "term 'cheap': Function terms (formulas evaluated at run time) are not supported.", 16},
        {"term: cheap Triangle 0 5 10", "term: cheap Arc 0 5 10", "term 'cheap': the pyfuzzylite term type 'Arc' is not supported.", 16},
        {"term: cheap Triangle 0 5 10", "term: cheap Triangle 0 5", "term 'cheap' (Triangle): Triangle expects 3 parameters (or 4 with a height), but got 2.", 16},
        {"term: cheap Triangle 0 5 10", "term: cheap Triangle 5 0 10", "term 'cheap' (Triangle): Triangle requires a <= b <= c", 16},
        {"term: cheap Triangle 0 5 10", "term: cheap Triangle 0 five 10", "term 'cheap': 'five' is not a number (use '.' as the decimal separator).", 16},
        {"term: cheap Triangle 0 5 10", "term: cheap Triangle 0 5,5 10", "term 'cheap': '5,5' is not a number", 16},
        {"term: cheap Triangle 0 5 10", "term: very Triangle 0 5 10", "Output 'tip': invalid term name: 'very' is reserved for the built-in hedge 'very'.", 16},
        {"term: cheap Triangle 0 5 10", "term: average Triangle 0 5 10", "Output 'tip' already has a term named 'average'.", 17},
        {"term: cheap Triangle 0 5 10", "term: cheap Constant 5", "term 'cheap' is a Constant term (a Takagi-Sugeno consequent), but output variable 'tip' uses the integral defuzzifier Centroid", 16},
        {"term: rancid Trapezoid 0 0 1 3", "term: rancid Linear 1 2", "term 'rancid': Linear terms are Takagi-Sugeno consequents and cannot describe input variable 'food'.", 9},
        {"InputVariable: food\n", "InputVariable: If\n", "Input variable name is invalid: 'If' is a reserved keyword of the rule language.", 7},
        {"InputVariable: food\n", "InputVariable: service\n", "Input 'service': a variable with this name already exists", 7},
        {"InputVariable: food\n", "InputVariable: f-o-o-d\n", "'f-o-o-d' is not a valid name", 7},
        {"InputVariable: food\n", "InputVariable:\n", "InputVariable needs a name.", 7},
        {"  range: 0 30\n", "  range: 30 0\n", "the range of output variable 'tip' must be finite with min < max, but is [30, 0].", 12},
        {"  range: 0 30\n", "  range: 0 inf\n", "the range of output variable 'tip' must be finite with min < max, but is [0, inf].", 12},
        {"  range: 0 30\n", "  range: 0 30 60\n", "'range' needs two numbers (min and max), but has 3.", 12},
        {"  range: 0 30\n", "", "output variable 'tip' has no range; add 'range: <min> <max>'.", 11},
        {"  aggregation: Maximum\n", "  aggregation: Maximun\n", "unknown S-norm 'Maximun' for 'aggregation'; expected none or 'Maximum', 'AlgebraicSum',", 13},
        {"  aggregation: Maximum\n", "  aggregation: none\n",
         "output variable 'tip' has no aggregation operator ('aggregation: none' or missing), which a Mamdani output needs", 13},
        {"  aggregation: Maximum\n", "", "output variable 'tip' has no aggregation operator", 11},
        {"  implication: Minimum\n", "  implication: none\n", "rule block 'rules' has no implication operator ('implication: none' or missing), which Mamdani rules need", 22},
        {"  defuzzifier: Centroid\n", "  defuzzifier: Centroid 0\n", "the resolution of Centroid must be an integer from 2 to 1000000, but is '0'.", 14},
        {"  defuzzifier: Centroid\n", "  defuzzifier: Centroid 1\n", "the resolution of Centroid must be an integer from 2 to 1000000, but is '1'.", 14},
        {"  defuzzifier: Centroid\n", "  defuzzifier: Centroid 1000001\n", "the resolution of Centroid must be an integer from 2 to 1000000, but is '1000001'.", 14},
        {"  defuzzifier: Centroid\n", "  defuzzifier: Centroid 2.5\n", "the resolution of Centroid must be an integer from 2 to 1000000, but is '2.5'.", 14},
        {"  defuzzifier: Centroid\n", "  defuzzifier: Centroid many\n", "the resolution of Centroid must be an integer from 2 to 1000000, but is 'many'.", 14},
        {"  defuzzifier: Centroid\n", "  defuzzifier: Centroid 1e6\n", "", -1},
        {"  defuzzifier: Centroid\n", "  defuzzifier: Centroid 2\n", "", -1},
        {"  defuzzifier: Centroid\n", "  defuzzifier: Centroid 100 200\n", "'defuzzifier: Centroid' takes one optional resolution, but found 'Centroid 100 200'.", 14},
        {"  defuzzifier: Centroid\n", "  defuzzifier: none\n", "output variable 'tip' has 'defuzzifier: none'; every output needs a defuzzifier.", 14},
        {"  defuzzifier: Centroid\n", "", "output variable 'tip' has no defuzzifier; add for example 'defuzzifier: Centroid 100'", 11},
        {"  defuzzifier: Centroid\n", "  defuzzifier: Middle\n", "unknown defuzzifier 'Middle'; expected Centroid, Bisector,", 14},
        {"  defuzzifier: Centroid\n", "  defuzzifier: WeightedAverageCustom\n", "the defuzzifier 'WeightedAverageCustom' is not supported", 14},
        {"  defuzzifier: Centroid\n", "  defuzzifier: WeightedAverage Fancy\n", "takes an optional type (Automatic, TakagiSugeno or Tsukamoto), but found 'WeightedAverage Fancy'.", 14},
        {"  defuzzifier: Centroid\n", "  defuzzifier: WeightedAverage\n",
         "term 'cheap' (Triangle) is not monotonic, but output variable 'tip' uses WeightedAverage; weighted defuzzifiers need", 16},
        {"  default: nan\n", "  default: none\n", "'default' needs a number (or nan), but is 'none'.", 15},
        {"  range: 0 10\n  term: rancid", "  range: 0 10\n  defuzzifier: Centroid\n  term: rancid", "'defuzzifier' applies to output variables, not to input variable 'food'.", 9},
        {"  conjunction: Minimum\n", "  conjunction: Minimum\n  rule: if service is poor then tip is cheap\n", "", -1},
        {"  disjunction: Maximum\n", "  disjunction: none\n", "the rule uses 'or', but rule block 'rules' has no disjunction ('disjunction: none' or missing).", 24},
        {"  conjunction: Minimum\n", "  conjunction: none\n", "", -1},
        {"RuleBlock: rules\n", "RuleBlock: rules\n  range: 0 1\n", "unknown key 'range' in rule block 'rules'.", 20},
        {"Engine: tipper\n", "Engine: tipper\nthis line has no colon\n", "expected 'key: value', but found 'this line has no colon'.", 2},
        {"Engine: tipper\n", "Engine: tipper\nversion: 6\n", "unknown key 'version' in the Engine section (expected 'description').", 2},
        {"Engine: tipper\n", "description: before any section\nEngine: tipper\n", "'description:' must follow an 'Engine:', 'InputVariable:',", 1},
        {"  rule: if service is good then tip is average\n", "", "", -1},
        {"  rule: if service is good then tip is average\n", "  rule: if service is any then tip is average\n", "the FuzzyLite hedge 'any' ('service is any') is not supported.", 25},
        {"  default: nan\n", "  default: nan\n  # lotfi: integration Riemann 101\n", "the integration 'integration Riemann 101' is not supported by the C++ runtime", 16},
        {"  default: nan\n", "  default: nan\n  # lotfi: integration Midpoint 0\n", "invalid integration in Lotfi directive: 'resolution' must be from 2 to 1000000, but was 0.", 16},
        {"  default: nan\n", "  default: nan\n  # lotfi: integration Midpoint 1\n", "invalid integration in Lotfi directive: 'resolution' must be from 2 to 1000000, but was 1.", 16},
        {"  default: nan\n", "  default: nan\n  # lotfi: integration Midpoint 1000001\n", "'resolution' must be from 2 to 1000000, but was 1000001.", 16},
        {"  default: nan\n", "  default: nan\n  # lotfi: integration Midpoint 2147483647\n", "'resolution' must be from 2 to 1000000, but was 2147483647.", 16},
        {"  default: nan\n", "  default: nan\n  # lotfi: integration Midpoint 2147483648\n", "invalid Lotfi directive 'integration Midpoint 2147483648'", 16},
        {"  default: nan\n", "  default: nan\n  # lotfi: integration Midpoint 0001000\n", "", -1},
        {"  default: nan\n", "  default: nan\n  # lotfi: integration Sometimes\n", "invalid Lotfi directive 'integration Sometimes'", 16},
        {"  default: nan\n", "  default: nan\n  # lotfi: default nan\n",
         "the Lotfi directive 'default' is not valid in output variable 'tip' (an input accepts 'out-of-range', an output 'integration').", 16},
        {"  default: nan\n", "  default: nan\n  # lotfi:\n", "empty Lotfi directive: expected 'lotfi: <setting> <value>'.", 16},
        {"  range: 0 10\n  term: rancid", "  range: 0 10 # lotfi: out-of-range Sometimes\n  term: rancid", "expected 'out-of-range Clamp', 'out-of-range Allow' or", 8},
        {"Engine: tipper\n", "Engine: tipper\n# lotfi: integration Auto\n", "Lotfi directives must appear inside an InputVariable or OutputVariable section.", 2},
    };

    for (const sample& c : cases)
    {
        std::string text = lotfi_test::tipper_fll();
        const std::size_t at = text.find(c.from);
        if (at == std::string::npos)
        {
            ::lotfi_test::report_failure(__FILE__, __LINE__, "test setup: '" + c.from + "' not found");
            continue;
        }

        text.replace(at, c.from.size(), c.to);
        int line = 0;
        const std::string message = load_error(text, line);
        if (c.line < 0)
        {
            LOTFI_EXPECT_TEXT("(loaded)", message);
            continue;
        }

        LOTFI_EXPECT_CONTAINS(c.fragment, message);
        if (line != c.line)
        {
            ::lotfi_test::report_failure(__FILE__, __LINE__, "'" + std::string(c.fragment) + "' reported line " + std::to_string(line) + ", expected " + std::to_string(c.line));
        }
    }
}

LOTFI_TEST(fll_reader_handles_layout_variants_and_defaults)
{
    // Byte order mark, CRLF line ends, comments and blank lines.
    std::string text = lotfi_test::tipper_fll();
    std::string crlf = "\xEF\xBB\xBF# leading comment\r\n\r\n";
    for (const char c : text)
    {
        crlf += c == '\n' ? std::string("   # trailing comment\r\n") : std::string(1, c);
    }

    const auto plain = lotfi_test::load(text);
    const auto variant = lotfi_test::load(crlf);
    LOTFI_EXPECT(plain && variant);
    if (plain && variant)
    {
        LOTFI_EXPECT_EQ(plain->evaluate({3.0, 8.0})[0], variant->evaluate({3.0, 8.0})[0]);
        LOTFI_EXPECT_TEXT("tipper", variant->name());
        LOTFI_EXPECT(variant->kind() == lotfi::system_kind::mamdani);
        LOTFI_EXPECT(variant->outputs()[0].integration_scheme == lotfi::integration::midpoint(1000));
        LOTFI_EXPECT(std::isnan(variant->outputs()[0].default_value));
        LOTFI_EXPECT(variant->inputs()[0].policy == lotfi::out_of_range_policy::allow);
    }

    // A missing default is NaN (FuzzyLite), and lock-range on an output clamps the default too.
    std::string no_default = lotfi_test::tipper_fll();
    no_default.replace(no_default.find("  default: nan\n"), 15, "  lock-range: true\n");
    const auto clamped = lotfi_test::load(no_default);
    LOTFI_EXPECT(clamped.has_value());
    if (clamped)
    {
        LOTFI_EXPECT(std::isnan(clamped->outputs()[0].default_value));
        LOTFI_EXPECT(clamped->outputs()[0].clamp_to_range);
    }
}

LOTFI_TEST(fll_reader_accepts_fuzzylite5_keys_and_merges_rule_blocks)
{
    std::string legacy = lotfi_test::tipper_fll();
    legacy.replace(legacy.find("  aggregation: Maximum\n"), 23, "  accumulation: Maximum\n");
    legacy.replace(legacy.find("  implication: Minimum\n  activation: General\n"), 45, "  activation: Minimum\n");
    const auto modern = lotfi_test::load(lotfi_test::tipper_fll());
    const auto old = lotfi_test::load(legacy);
    LOTFI_EXPECT(modern && old);
    if (modern && old)
    {
        LOTFI_EXPECT_EQ(modern->evaluate({3.0, 8.0})[0], old->evaluate({3.0, 8.0})[0]);
    }

    std::string split = lotfi_test::tipper_fll();
    split.replace(split.find("  rule: if service is good"), 0,
                  "RuleBlock: more\n  conjunction: Minimum\n  disjunction: Maximum\n  implication: Minimum\n  activation: General\n");
    const auto merged = lotfi_test::load(split);
    LOTFI_EXPECT(merged.has_value());
    if (merged && modern)
    {
        LOTFI_EXPECT_EQ(std::size_t{3}, merged->rules().size());
        LOTFI_EXPECT_EQ(modern->evaluate({6.0, 2.0})[0], merged->evaluate({6.0, 2.0})[0]);
    }

    // Operators merge where the rules use them: no rule of block 'more' uses 'and', so its conjunction may differ.
    const auto unused = lotfi_test::load(lotfi_test::replaced(split, "RuleBlock: more\n  conjunction: Minimum", "RuleBlock: more\n  conjunction: AlgebraicProduct"));
    LOTFI_EXPECT(unused.has_value());
    if (unused && modern)
    {
        LOTFI_EXPECT(unused->conjunction() == lotfi::tnorm::minimum);
        LOTFI_EXPECT_EQ(modern->evaluate({6.0, 2.0})[0], unused->evaluate({6.0, 2.0})[0]);
    }

    // Rule 3 (in block 'more') uses 'or', as does rule 1 (block 'rules'): their disjunctions must agree.
    const std::string conflicting = lotfi_test::replaced(split, "RuleBlock: more\n  conjunction: Minimum\n  disjunction: Maximum",
                                                         "RuleBlock: more\n  conjunction: Minimum\n  disjunction: AlgebraicSum");
    int line = 0;
    LOTFI_EXPECT_CONTAINS("rule blocks 'rules' (line 21) and 'more' use different disjunction operators (Maximum and AlgebraicSum)", load_error(conflicting, line));
    LOTFI_EXPECT_EQ(27, line);

    // A disabled rule block is skipped, including its unsupported activation.
    const auto disabled = lotfi_test::load(lotfi_test::replaced(split, "RuleBlock: more\n", "RuleBlock: more\n  enabled: false\n  activation: Highest\n"));
    LOTFI_EXPECT(disabled.has_value());
    if (disabled)
    {
        LOTFI_EXPECT_EQ(std::size_t{1}, disabled->rules().size());
    }
}

LOTFI_TEST(fll_reader_is_case_insensitive_for_keys_names_and_booleans)
{
    std::string text = lotfi_test::tipper_fll();
    text = lotfi_test::replaced(text, "InputVariable: food\n  range: 0 10\n", "inputvariable: food\n  RANGE: 0 10\n  Lock-Range: TRUE\n");
    text = lotfi_test::replaced(text, "aggregation: Maximum", "AGGREGATION: maximum");
    text = lotfi_test::replaced(text, "defuzzifier: Centroid", "defuzzifier: centroid");
    text = lotfi_test::replaced(text, "term: cheap Triangle", "term: cheap TRIANGLE");
    text = lotfi_test::replaced(text, "conjunction: Minimum", "Conjunction: minimum");
    const auto system = lotfi_test::load(text);
    LOTFI_EXPECT(system.has_value());
    if (system)
    {
        LOTFI_EXPECT(system->inputs()[1].policy == lotfi::out_of_range_policy::clamp);
        LOTFI_EXPECT(system->outputs()[0].aggregation == lotfi::snorm::maximum);
        LOTFI_EXPECT(system->outputs()[0].defuzzifier == lotfi::defuzzifier_kind::centroid);
    }
}

LOTFI_TEST(fll_reader_honours_lotfi_directives)
{
    // The layout FllWriter (C#) produces for a system with automatic integration and a throwing input.
    const std::string written = "Engine: tipper\n"
                                "InputVariable: service\n  enabled: true\n  range: 0 10\n  lock-range: false\n  # lotfi: out-of-range Throw\n"
                                "  term: poor Gaussian 0 1.5\n  term: good Gaussian 5 1.5\n  term: excellent Gaussian 10 1.5\n"
                                "InputVariable: food\n  enabled: true\n  range: 0 10\n  lock-range: false\n"
                                "  term: rancid Trapezoid 0 0 1 3\n  term: delicious Trapezoid 7 9 10 10\n"
                                "OutputVariable: tip\n  enabled: true\n  range: 0 30\n  lock-range: false\n  aggregation: Maximum\n"
                                "  # lotfi: integration Auto\n  defuzzifier: Centroid 1000\n  default: nan\n  lock-previous: false\n"
                                "  term: cheap Triangle 0 5 10\n  term: average Triangle 10 15 20\n  term: generous Triangle 20 25 30\n"
                                "RuleBlock: mamdani\n  enabled: true\n  conjunction: Minimum\n  disjunction: Maximum\n  implication: Minimum\n"
                                "  activation: General\n"
                                "  rule: if service is poor or food is rancid then tip is cheap\n"
                                "  rule: if service is good then tip is average\n"
                                "  rule: if service is excellent or food is delicious then tip is generous\n";
    const auto system = lotfi_test::load(written);
    const auto automatic = lotfi_test::load(lotfi_test::tipper_fll(), {lotfi::integration::automatic()});
    const auto overridden = lotfi_test::load(written, {lotfi::integration::midpoint(1000)});
    LOTFI_EXPECT(system && automatic && overridden);
    if (!(system && automatic && overridden))
    {
        return;
    }

    LOTFI_EXPECT(system->outputs()[0].integration_scheme == lotfi::integration::automatic());
    LOTFI_EXPECT(system->inputs()[0].policy == lotfi::out_of_range_policy::reject);
    LOTFI_EXPECT(system->inputs()[1].policy == lotfi::out_of_range_policy::allow);
    LOTFI_EXPECT_EQ(automatic->evaluate({3.0, 8.0})[0], system->evaluate({3.0, 8.0})[0]);

    // The read option wins over the directive.
    LOTFI_EXPECT(overridden->outputs()[0].integration_scheme == lotfi::integration::midpoint(1000));

    // out-of-range Throw: evaluate refuses out-of-range values of that input (C# throws) and writes NaN.
    lotfi::workspace scratch = system->create_workspace();
    double in[2] = {11.0, 5.0};
    double out[1] = {0.0};
    LOTFI_EXPECT(!system->evaluate(in, 2, out, 1, scratch));
    LOTFI_EXPECT(std::isnan(out[0]));
    in[0] = 10.0;
    LOTFI_EXPECT(system->evaluate(in, 2, out, 1, scratch));
    LOTFI_EXPECT(std::isfinite(out[0]));
    in[1] = 12.0;
    LOTFI_EXPECT(system->evaluate(in, 2, out, 1, scratch));

    // out-of-range Clamp overrides lock-range: false; integration Exact and Midpoint n are honoured.
    std::string clamp = lotfi_test::replaced(written, "  # lotfi: out-of-range Throw\n", "  # lotfi: out-of-range Clamp\n");
    clamp = lotfi_test::replaced(clamp, "# lotfi: integration Auto", "#lotfi: integration Midpoint 300");
    const auto clamped = lotfi_test::load(clamp);
    LOTFI_EXPECT(clamped.has_value());
    if (clamped)
    {
        LOTFI_EXPECT(clamped->inputs()[0].policy == lotfi::out_of_range_policy::clamp);
        LOTFI_EXPECT(clamped->outputs()[0].integration_scheme == lotfi::integration::midpoint(300));
    }

    const auto exact = lotfi_test::load(lotfi_test::replaced(written, "integration Auto", "integration Exact"));
    LOTFI_EXPECT(exact && exact->outputs()[0].integration_scheme == lotfi::integration::exact());

    // The directive applies to integral defuzzifiers only.
    const std::string weighted = "InputVariable: x\n range: 0 1\n term: on Ramp 0 1\n"
                                 "OutputVariable: y\n range: 0 1\n # lotfi: integration Auto\n defuzzifier: WeightedSum\n term: one Constant 1\n"
                                 "RuleBlock: r\n rule: if x is on then y is one\n";
    int line = 0;
    LOTFI_EXPECT_CONTAINS("the Lotfi directive 'integration' applies to integral defuzzifiers, but output variable 'y' uses WeightedSum.",
                          load_error(weighted, line));
    LOTFI_EXPECT_EQ(6, line);
}

LOTFI_TEST(fll_reader_infers_the_inference_method)
{
    const std::string sugeno = "InputVariable: x\n range: 0 10\n term: low Triangle 0 0 10\n term: high Triangle 0 10 10\n"
                               "InputVariable: u\n range: 0 1\n term: any Ramp -1 0\n"
                               "OutputVariable: z\n range: 0 100\n aggregation: none\n defuzzifier: WeightedAverage TakagiSugeno\n default: nan\n"
                               " term: a Constant 10\n term: b Linear 5 0 2\n"
                               "RuleBlock: r\n conjunction: AlgebraicProduct\n disjunction: AlgebraicSum\n implication: none\n activation: General\n"
                               " rule: if x is low then z is a\n rule: if x is high then z is b\n";
    const auto system = lotfi_test::load(sugeno);
    LOTFI_EXPECT(system.has_value());
    if (system)
    {
        LOTFI_EXPECT(system->kind() == lotfi::system_kind::sugeno);
        LOTFI_EXPECT(system->outputs()[0].aggregation == lotfi::snorm::unbounded_sum);
        LOTFI_EXPECT(system->implication() == lotfi::tnorm::algebraic_product);
    }

    std::string mixed = sugeno;
    mixed += "OutputVariable: m\n range: 0 1\n aggregation: Maximum\n defuzzifier: Centroid\n term: t Triangle 0 0.5 1\n";
    int line = 0;
    LOTFI_EXPECT_CONTAINS("output variable 'm' is Mamdani (integral defuzzifier), but output variable 'z' (line 8) is Takagi-Sugeno (Constant/Linear terms "
                          "with a weighted defuzzifier); a Lotfi system has a single kind",
                          load_error(mixed, line));
    LOTFI_EXPECT_EQ(22, line);

    const std::string tsukamoto = lotfi_test::replaced(sugeno, "WeightedAverage TakagiSugeno", "WeightedAverage Tsukamoto");
    LOTFI_EXPECT_CONTAINS("term 'a' (Constant) is not monotonic, but output variable 'z' uses WeightedAverage", load_error(tsukamoto, line));

    const std::string forced = lotfi_test::replaced(sugeno, "term: a Constant 10", "term: a Ramp 0 100");
    LOTFI_EXPECT_CONTAINS("term 'a' (Ramp) is not a Takagi-Sugeno consequent, but output variable 'z' uses 'WeightedAverage TakagiSugeno'", load_error(forced, line));

    const std::string automatic = lotfi_test::replaced(lotfi_test::replaced(sugeno, "term: a Constant 10", "term: a Ramp 0 100"), "WeightedAverage TakagiSugeno",
                                                       "WeightedAverage");
    LOTFI_EXPECT_CONTAINS("output variable 'z' mixes Takagi-Sugeno terms ('b' is Linear) with other terms ('a' is Ramp)", load_error(automatic, line));

    const std::string constant_input = lotfi_test::replaced(sugeno, "term: any Ramp -1 0", "term: any Constant 1");
    LOTFI_EXPECT_CONTAINS("term 'any': Constant terms are Takagi-Sugeno consequents and cannot describe input variable 'u'.", load_error(constant_input, line));

    // A weighted output without terms implies no kind; a model whose outputs imply none is Takagi-Sugeno.
    const auto empty = lotfi::read_fll("InputVariable: x\n range: 0 1\n term: on Ramp 0 1\n"
                                       "OutputVariable: y\n range: 0 1\n defuzzifier: WeightedAverage\n"
                                       "RuleBlock: r\n");
    LOTFI_EXPECT(!empty);
    LOTFI_EXPECT_CONTAINS("The model has no rules.", empty.error().message);
}

LOTFI_TEST(fll_reader_integration_options)
{
    const auto sampled = lotfi_test::load(lotfi_test::tipper_fll("Centroid 100"));
    const auto automatic = lotfi_test::load(lotfi_test::tipper_fll("Centroid 100"), {lotfi::integration::automatic()});
    const auto midpoint = lotfi_test::load(lotfi_test::tipper_fll(), {lotfi::integration::midpoint(100)});
    LOTFI_EXPECT(sampled && automatic && midpoint);
    if (sampled && automatic && midpoint)
    {
        LOTFI_EXPECT(sampled->outputs()[0].integration_scheme == lotfi::integration::midpoint(100));
        LOTFI_EXPECT(automatic->outputs()[0].integration_scheme == lotfi::integration::automatic());
        LOTFI_EXPECT_EQ(sampled->evaluate({3.0, 8.0})[0], midpoint->evaluate({3.0, 8.0})[0]);
        LOTFI_EXPECT(std::fabs(sampled->evaluate({3.0, 8.0})[0] - automatic->evaluate({3.0, 8.0})[0]) > 1e-9);
    }

    std::string smooth = lotfi_test::tipper_fll();
    smooth.replace(smooth.find("term: generous Triangle 20 25 30"), 32, "term: generous Gaussian 25 2");
    const auto exact = lotfi::read_fll(smooth, {lotfi::integration::exact()});
    LOTFI_EXPECT(!exact);
    LOTFI_EXPECT_TEXT("Output 'tip' uses exact integration, but term 'generous' (Gaussian) is not piecewise-linear; use automatic integration to approximate "
                      "it, or a piecewise-linear term.",
                      exact.error().message);
    std::string einstein = lotfi_test::tipper_fll();
    einstein.replace(einstein.find("  implication: Minimum"), 22, "  implication: EinsteinProduct");
    LOTFI_EXPECT_CONTAINS("the implication EinsteinProduct has no exact piecewise-linear form", lotfi::read_fll(einstein, {lotfi::integration::exact()}).error().message);
    std::string algebraic = lotfi_test::tipper_fll();
    algebraic.replace(algebraic.find("  aggregation: Maximum"), 22, "  aggregation: AlgebraicSum");
    LOTFI_EXPECT_CONTAINS("the aggregation AlgebraicSum has no exact piecewise-linear form", lotfi::read_fll(algebraic, {lotfi::integration::exact()}).error().message);
}

LOTFI_TEST(fll_reader_resolutions_are_limited_to_2_through_1000000)
{
    // Like the C# Integration.Midpoint and FllReadOptions.DefaultResolution: [2, 1 000 000].
    LOTFI_EXPECT(lotfi::integration::is_valid_resolution(2) && lotfi::integration::is_valid_resolution(1000000));
    LOTFI_EXPECT(!lotfi::integration::is_valid_resolution(1) && !lotfi::integration::is_valid_resolution(1000001));
    LOTFI_EXPECT(!lotfi::integration::is_valid_resolution(2.5) && !lotfi::integration::is_valid_resolution(lotfi::detail::nan()));

    lotfi::fll_read_options too_few;
    too_few.default_resolution = 1;
    const auto few = lotfi::read_fll(lotfi_test::tipper_fll(), too_few);
    LOTFI_EXPECT(!few);
    LOTFI_EXPECT_TEXT("fll_read_options::default_resolution must be from 2 to 1000000, but is 1.", few.error().message);

    lotfi::fll_read_options too_many;
    too_many.default_resolution = 1000001;
    LOTFI_EXPECT(!lotfi::read_fll(lotfi_test::tipper_fll(), too_many));

    lotfi::fll_read_options largest;
    largest.default_resolution = 1000000;
    const auto most = lotfi_test::load(lotfi_test::tipper_fll(), largest);
    LOTFI_EXPECT(most && most->outputs()[0].integration_scheme == lotfi::integration::midpoint(1000000));

    const auto overridden = lotfi::read_fll(lotfi_test::tipper_fll(), {lotfi::integration::midpoint(1)});
    LOTFI_EXPECT(!overridden);
    LOTFI_EXPECT_TEXT("fll_read_options::integration_override: the midpoint resolution must be from 2 to 1000000, but is 1.", overridden.error().message);
}
