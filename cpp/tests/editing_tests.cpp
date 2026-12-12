// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi
//
// The editing operations of editing.hpp: renaming with rule rewriting, adding, removing and reordering, the widest-gap
// rule for new terms, drag handles and their constraints, validation (every problem, located, in the runtime's words),
// the minimal new model and the lossless state text.

#include <cmath>
#include <limits>
#include <string>
#include <vector>

#include "framework.hpp"
#include "support.hpp"

namespace
{
lotfi::model_document document_of(const std::string& text)
{
    auto document = lotfi::read_document(text);
    if (!document)
    {
        lotfi_test::report_failure(__FILE__, __LINE__, "test model: " + document.error().to_string());
        return {};
    }

    return std::move(document).value();
}

/// Two inputs whose names are prefixes of each other, hedged and negated uses, an output.
std::string health_model()
{
    return "Engine: npc\n"
           "InputVariable: health\n  range: 0 100\n  term: low Triangle 0 0 50\n  term: high Triangle 50 100 100\n"
           "InputVariable: healthy\n  range: 0 1\n  term: low Ramp 1 0\n  term: lowest Ramp 0.5 0\n"
           "OutputVariable: speed\n  range: 0 10\n  aggregation: Maximum\n  defuzzifier: Centroid\n  term: slow Triangle 0 0 5\n  term: fast Triangle 5 10 10\n"
           "RuleBlock: rules\n  conjunction: Minimum\n  disjunction: Maximum\n  implication: Minimum\n"
           "  rule: if health is not very low and healthy is low then speed is slow\n"
           "  rule: if healthy is lowest or health is high then speed is fast with 0.5\n";
}

std::size_t problems_at(const lotfi::document_check& check, lotfi::document_part part)
{
    std::size_t count = 0;
    for (const lotfi::document_problem& problem : check.problems)
    {
        count += problem.where.part == part ? 1 : 0;
    }

    return count;
}

/// The first message the runtime's reader gives for the written document (for comparing with check_document).
std::string reader_message(const lotfi::model_document& document)
{
    const auto read = lotfi::read_fll(lotfi::write_fll(document));
    return read ? std::string() : read.error().message;
}
} // namespace

LOTFI_TEST(editing_rename_rewrites_rules_token_by_token)
{
    lotfi::model_document document = document_of(health_model());
    LOTFI_EXPECT(lotfi::check_document(document).problems.empty());

    LOTFI_EXPECT_TEXT("", lotfi::rename_variable(document, true, 0, "hp"));
    LOTFI_EXPECT_TEXT("if hp is not very low and healthy is low then speed is slow", document.rules[0].text);
    LOTFI_EXPECT_TEXT("if healthy is lowest or hp is high then speed is fast", document.rules[1].text);

    // A term of one variable is renamed where it belongs to that variable only; "lowest" is not "low".
    LOTFI_EXPECT_TEXT("", lotfi::rename_term(document, true, 1, 0, "weak"));
    LOTFI_EXPECT_TEXT("if hp is not very low and healthy is weak then speed is slow", document.rules[0].text);
    LOTFI_EXPECT_TEXT("if healthy is lowest or hp is high then speed is fast", document.rules[1].text);
    LOTFI_EXPECT_TEXT("", lotfi::rename_term(document, false, 0, 0, "crawl"));
    LOTFI_EXPECT_TEXT("if hp is not very low and healthy is weak then speed is crawl", document.rules[0].text);
    LOTFI_EXPECT(document.rules[1].weight == 0.5);
    LOTFI_EXPECT(lotfi::check_document(document).problems.empty());

    // Names the runtime would refuse are refused, with its message, and nothing changes.
    const lotfi::model_document before = document;
    LOTFI_EXPECT_TEXT("Input 'healthy': a variable with this name already exists (names must be unique across inputs and outputs).",
                      lotfi::rename_variable(document, true, 0, "healthy"));
    LOTFI_EXPECT_CONTAINS("is a reserved keyword", lotfi::rename_variable(document, true, 0, "IS"));
    LOTFI_EXPECT_CONTAINS("is reserved for the built-in hedge", lotfi::rename_term(document, true, 0, 0, "very"));
    LOTFI_EXPECT_CONTAINS("is not a valid name", lotfi::rename_variable(document, false, 0, "top speed"));
    LOTFI_EXPECT_TEXT("Input 'hp' already has a term named 'high'.", lotfi::rename_term(document, true, 0, 0, "high"));
    LOTFI_EXPECT_TEXT(lotfi::save_state(before), lotfi::save_state(document));

    // Rules that do not parse are rewritten too.
    lotfi::set_rule_text(document, 0, "if hp is low and then speed is crawl");
    LOTFI_EXPECT_TEXT("", lotfi::rename_variable(document, true, 0, "health"));
    LOTFI_EXPECT_TEXT("if health is low and then speed is crawl", document.rules[0].text);
    LOTFI_EXPECT_TEXT("if healthy is lowest or health is high then speed is fast",
                      lotfi::rename_variable_in_rule("if healthy is lowest or hp is high then speed is fast", "hp", "health"));
}

LOTFI_TEST(editing_removing_a_used_term_marks_its_rules)
{
    lotfi::model_document document = document_of(health_model());
    lotfi::remove_term(document, true, 1, 0); // healthy.low, used by rule 1
    lotfi::remove_variable(document, true, 0); // health, used by both rules
    const lotfi::document_check check = lotfi::check_document(document);
    LOTFI_EXPECT(!check.system.has_value());
    LOTFI_EXPECT(check.problems.size() == 2);
    if (check.problems.size() == 2)
    {
        LOTFI_EXPECT(check.problems[0].where.part == lotfi::document_part::rule && check.problems[0].where.rule == 0);
        LOTFI_EXPECT_TEXT("unknown input variable 'health'. Did you mean 'healthy'?", check.problems[0].message);
        LOTFI_EXPECT(check.problems[0].where.column == 4);
        LOTFI_EXPECT(check.problems[1].where.rule == 1 && check.problems[1].where.column == 25);
        LOTFI_EXPECT_TEXT("unknown input variable 'health'. Did you mean 'healthy'?", check.problems[1].message);
    }

    // With the variable back, only the rule that used the removed term is left.
    lotfi::model_document restored = document_of(health_model());
    lotfi::remove_term(restored, true, 1, 0);
    const lotfi::document_check term_only = lotfi::check_document(restored);
    LOTFI_EXPECT(term_only.problems.size() == 1);
    if (term_only.problems.size() == 1)
    {
        LOTFI_EXPECT(term_only.problems[0].where.rule == 0 && term_only.problems[0].where.column == 42);
        LOTFI_EXPECT_TEXT("unknown term 'low' for variable 'healthy'.", term_only.problems[0].message);
    }
}

LOTFI_TEST(editing_check_reports_every_broken_rule_in_the_readers_words)
{
    lotfi::model_document document = document_of(health_model());
    lotfi::set_rule_text(document, 0, "if health is very then speed is slow");
    const std::size_t added = lotfi::add_rule(document);
    LOTFI_EXPECT(added == 2);
    lotfi::add_rule(document);
    lotfi::set_rule_text(document, 3, "if healthy is low then speed is fasst");
    lotfi::set_rule_weight(document, 1, 1.5);

    // Syntax problems are found by the reader, unknown names by the compiler; all are listed in rule order, each at its
    // rule and column (counted in the rule's text). There is no system while any rule is broken (regression: the
    // system compiled without the broken rules was returned as the document's).
    const lotfi::document_check check = lotfi::check_document(document);
    LOTFI_EXPECT(check.problems.size() == 4);
    LOTFI_EXPECT(!check.system.has_value());
    lotfi::model_document one_broken = document_of(health_model());
    lotfi::set_rule_text(one_broken, 1, "if healthy is lowest then speed is fastest");
    const lotfi::document_check partial = lotfi::check_document(one_broken);
    LOTFI_EXPECT(partial.problems.size() == 1 && !partial.system.has_value());
    LOTFI_EXPECT(problems_at(check, lotfi::document_part::rule) == 4);
    if (check.problems.size() == 4)
    {
        LOTFI_EXPECT(check.problems[0].where.rule == 0 && check.problems[0].where.column == 14);
        LOTFI_EXPECT_TEXT("expected a term of variable 'health' after hedge 'very'.", check.problems[0].message);
        LOTFI_EXPECT(check.problems[1].where.rule == 1 && check.problems[1].where.field == lotfi::document_field::weight);
        LOTFI_EXPECT_TEXT("the rule weight must be a number in [0, 1], but is '1.5'.", check.problems[1].message);
        LOTFI_EXPECT(check.problems[2].where.rule == 2 && check.problems[2].where.column == 1);
        LOTFI_EXPECT_TEXT("the rule is empty: expected 'if <antecedent> then <consequent>'.", check.problems[2].message);
        LOTFI_EXPECT(check.problems[3].where.rule == 3 && check.problems[3].where.column == 33 && check.problems[3].where.field == lotfi::document_field::text);
        LOTFI_EXPECT_TEXT("unknown term 'fasst' for variable 'speed'. Did you mean 'fast'?", check.problems[3].message);
    }

    // The message is the reader's own (without the rule number and the quoted line).
    lotfi::model_document single = document_of(health_model());
    lotfi::set_rule_text(single, 1, "if healthy is lowest or health is hgh then speed is fast");
    const lotfi::document_check one = lotfi::check_document(single);
    LOTFI_EXPECT(one.problems.size() == 1);
    LOTFI_EXPECT_CONTAINS(": " + (one.problems.empty() ? std::string("?") : one.problems[0].message) + "\n", reader_message(single));

    // Fixing the rules makes the model valid again.
    lotfi::set_rule_text(document, 0, "if health is very low then speed is slow");
    lotfi::set_rule_weight(document, 1, 0.75);
    lotfi::remove_rule(document, 2);
    lotfi::set_rule_text(document, 2, "if healthy is low then speed is fast");
    lotfi::set_rule_text(document, 2, "if healthy is low then speed is fast with 0.25");
    const lotfi::document_check fixed = lotfi::check_document(document);
    LOTFI_EXPECT(fixed.problems.empty() && fixed.system.has_value());
    LOTFI_EXPECT(document.rules.size() == 3 && document.rules[2].weight == 0.25);
}

LOTFI_TEST(editing_element_problems_use_the_readers_messages)
{
    const lotfi::model_document valid = document_of(health_model());
    const auto check_single = [](const lotfi::model_document& document, lotfi::document_part part, lotfi::document_field field) {
        const lotfi::document_check check = lotfi::check_document(document);
        LOTFI_EXPECT(check.problems.size() == 1);
        if (check.problems.size() == 1)
        {
            LOTFI_EXPECT(check.problems[0].where.part == part && check.problems[0].where.field == field);
            LOTFI_EXPECT_TEXT(reader_message(document), check.problems[0].message);
        }
    };

    lotfi::model_document triangle = valid;
    triangle.inputs[0].terms[1].parameters = {60, 50, 100};
    check_single(triangle, lotfi::document_part::term, lotfi::document_field::parameters);

    lotfi::model_document count = valid;
    count.outputs[0].terms[0].parameters = {0, 1};
    check_single(count, lotfi::document_part::term, lotfi::document_field::parameters);

    lotfi::model_document range = valid;
    range.inputs[1].maximum = -1;
    check_single(range, lotfi::document_part::variable, lotfi::document_field::range);

    lotfi::model_document wide = valid;
    wide.outputs[0].minimum = -1e306;
    wide.outputs[0].maximum = 2e306;
    check_single(wide, lotfi::document_part::variable, lotfi::document_field::range);

    lotfi::model_document duplicate = valid;
    duplicate.outputs[0].name = "health";
    duplicate.rules.clear();
    duplicate.rules.push_back(lotfi::document_rule{"if healthy is low then health is slow", 1.0});
    check_single(duplicate, lotfi::document_part::variable, lotfi::document_field::name);

    lotfi::model_document duplicate_term = valid;
    duplicate_term.inputs[1].terms[1].name = "low";
    check_single(duplicate_term, lotfi::document_part::term, lotfi::document_field::name);

    lotfi::model_document constant = valid;
    constant.inputs[1].terms[1].type = lotfi::term_type::constant;
    constant.inputs[1].terms[1].parameters = {0.5};
    check_single(constant, lotfi::document_part::term, lotfi::document_field::parameters);

    // Problems of the whole model come from the compiler, at the variable they concern.
    lotfi::model_document mixed = valid;
    lotfi::add_variable(mixed, false);
    mixed.outputs[1].defuzzifier = lotfi::defuzzifier_kind::weighted_average;
    const lotfi::document_check kinds = lotfi::check_document(mixed);
    LOTFI_EXPECT(kinds.problems.size() == 1);
    if (!kinds.problems.empty())
    {
        LOTFI_EXPECT(kinds.problems[0].where.part == lotfi::document_part::term && !kinds.problems[0].where.input && kinds.problems[0].where.variable == 1);
        LOTFI_EXPECT_TEXT(reader_message(mixed), kinds.problems[0].message);
    }

    // Several element problems are reported together.
    lotfi::model_document several = valid;
    several.name = "npc # 2";
    several.inputs[0].name = "1st";
    several.inputs[1].terms[0].parameters = {1, 1};
    several.outputs[0].maximum = std::numeric_limits<double>::infinity();
    const lotfi::document_check all = lotfi::check_document(several);
    LOTFI_EXPECT(all.problems.size() == 4);
    LOTFI_EXPECT(problems_at(all, lotfi::document_part::model) == 1);

    lotfi::model_document no_rules = valid;
    no_rules.rules.clear();
    const lotfi::document_check empty = lotfi::check_document(no_rules);
    LOTFI_EXPECT(empty.problems.size() == 1 && empty.problems[0].where.part == lotfi::document_part::rule && empty.problems[0].where.rule == lotfi::no_index);
}

LOTFI_TEST(editing_new_terms_go_into_the_widest_gap)
{
    lotfi::model_document document = document_of(health_model());
    const std::size_t first = lotfi::add_term(document, true, 0); // peaks at 0 and 100: the gap is the whole range
    LOTFI_EXPECT(first == 2);
    LOTFI_EXPECT(document.inputs[0].terms[2].name == "term" && document.inputs[0].terms[2].type == lotfi::term_type::triangle);
    LOTFI_EXPECT(document.inputs[0].terms[2].parameters == (std::vector<double>{0, 50, 100}));
    lotfi::add_term(document, true, 0); // peaks 0, 50, 100: the first of two equal gaps
    LOTFI_EXPECT(document.inputs[0].terms[3].name == "term2" && document.inputs[0].terms[3].parameters == (std::vector<double>{0, 25, 50}));
    lotfi::add_term(document, true, 0);
    LOTFI_EXPECT(document.inputs[0].terms[4].parameters == (std::vector<double>{50, 75, 100}));
    LOTFI_EXPECT(lotfi::check_document(document).problems.empty());

    // A Takagi-Sugeno output gets a Constant, a Tsukamoto output a ramp.
    lotfi::model_document sugeno = document_of("InputVariable: x\n  range: 0 1\n  term: t Ramp 0 1\n"
                                               "OutputVariable: y\n  range: 0 10\n  defuzzifier: WeightedAverage\n  term: a Constant 2\n"
                                               "RuleBlock: r\n  rule: if x is t then y is a\n");
    lotfi::add_term(sugeno, false, 0);
    LOTFI_EXPECT(sugeno.outputs[0].terms[1].type == lotfi::term_type::constant && sugeno.outputs[0].terms[1].parameters == (std::vector<double>{6}));
    lotfi::model_document tsukamoto = document_of("InputVariable: x\n  range: 0 1\n  term: t Ramp 0 1\n"
                                                  "OutputVariable: y\n  range: 0 10\n  defuzzifier: WeightedAverage\n  term: a Ramp 0 4\n"
                                                  "RuleBlock: r\n  rule: if x is t then y is a\n");
    lotfi::add_term(tsukamoto, false, 0);
    // (the ramp's highest region is [4, 10], so its peak counts at 7)
    LOTFI_EXPECT(tsukamoto.outputs[0].terms[1].type == lotfi::term_type::ramp && tsukamoto.outputs[0].terms[1].parameters == (std::vector<double>{0, 7}));
    LOTFI_EXPECT(lotfi::check_document(sugeno).problems.empty() && lotfi::check_document(tsukamoto).problems.empty());

    // Changing the type keeps the term where it was.
    lotfi::model_document shapes = document_of(health_model());
    lotfi::set_term_type(shapes, false, 0, 1, lotfi::term_type::gaussian); // fast: Triangle 5 10 10
    LOTFI_EXPECT(shapes.outputs[0].terms[1].parameters == (std::vector<double>{10, 1.25}));
    for (int type = 0; type <= static_cast<int>(lotfi::term_type::discrete); ++type)
    {
        lotfi::set_term_type(shapes, true, 0, 0, static_cast<lotfi::term_type>(type));
        LOTFI_EXPECT(lotfi::function_of(shapes.inputs[0].terms[0], shapes.inputs.size()).has_value());
    }

    LOTFI_EXPECT(lotfi::parameter_names(lotfi::document_term{"t", lotfi::term_type::trapezoid, {0, 1, 2, 3, 0.5}}, 2)
                 == (std::vector<std::string>{"a", "b", "c", "d", "height"}));
    LOTFI_EXPECT(lotfi::parameter_names(lotfi::document_term{"t", lotfi::term_type::linear, {1, 2, 3}}, 2) == (std::vector<std::string>{"c1", "c2", "constant"}));
}

LOTFI_TEST(editing_handles_keep_terms_valid)
{
    lotfi::document_term triangle{"t", lotfi::term_type::triangle, {0, 5, 10}};
    const std::vector<lotfi::term_handle> handles = lotfi::term_handles(triangle, 0, 10, 1);
    LOTFI_EXPECT(handles.size() == 3 && handles[1].x == 5 && handles[1].y == 1 && handles[2].y == 0);
    LOTFI_EXPECT(lotfi::drag_handle(triangle, handles[1], 12, 0, 10, false));
    LOTFI_EXPECT(triangle.parameters == (std::vector<double>{0, 10, 10}));
    LOTFI_EXPECT(lotfi::drag_handle(triangle, handles[0], 11, 0, 10, false));
    LOTFI_EXPECT(triangle.parameters == (std::vector<double>{10, 10, 10}));
    LOTFI_EXPECT(lotfi::drag_handle(triangle, handles[0], 2.334, 0, 10, true));
    LOTFI_EXPECT(triangle.parameters[0] == 2.3);
    LOTFI_EXPECT(!lotfi::drag_handle(triangle, handles[0], 2.3, 0, 10, false));

    // A shoulder has no handle at infinity; a height moves the top handles.
    const lotfi::document_term shoulder{"s", lotfi::term_type::trapezoid, {-std::numeric_limits<double>::infinity(), 0, 2, 4, 0.5}};
    const std::vector<lotfi::term_handle> shoulder_handles = lotfi::term_handles(shoulder, 0, 10, 1);
    LOTFI_EXPECT(shoulder_handles.size() == 3 && shoulder_handles[0].parameter == 1 && shoulder_handles[0].y == 0.5);

    // A ramp keeps its direction; a rectangle its order.
    lotfi::document_term ramp{"r", lotfi::term_type::ramp, {2, 8}};
    LOTFI_EXPECT(lotfi::drag_handle(ramp, lotfi::term_handles(ramp, 0, 10, 1)[0], 9, 0, 10, false));
    LOTFI_EXPECT(ramp.parameters[0] < ramp.parameters[1] && ramp.parameters[0] == std::nextafter(8.0, 0.0));
    lotfi::document_term down{"d", lotfi::term_type::ramp, {8, 2}};
    LOTFI_EXPECT(lotfi::drag_handle(down, lotfi::term_handles(down, 0, 10, 1)[1], 9, 0, 10, false));
    LOTFI_EXPECT(down.parameters[1] < down.parameters[0]);
    lotfi::document_term rectangle{"q", lotfi::term_type::rectangle, {3, 6}};
    LOTFI_EXPECT(lotfi::drag_handle(rectangle, lotfi::term_handles(rectangle, 0, 10, 1)[1], 1, 0, 10, false));
    LOTFI_EXPECT(rectangle.parameters == (std::vector<double>{3, 3}));

    // A Gaussian's width handle sets sigma, which stays positive.
    lotfi::document_term gaussian{"g", lotfi::term_type::gaussian, {5, 1}};
    const std::vector<lotfi::term_handle> smooth = lotfi::term_handles(gaussian, 0, 10, 1);
    LOTFI_EXPECT(smooth.size() == 2 && smooth[1].kind == lotfi::handle_kind::width && smooth[1].x == 6);
    LOTFI_EXPECT(lotfi::drag_handle(gaussian, smooth[1], 2, 0, 10, false) && gaussian.parameters[1] == 3);
    LOTFI_EXPECT(lotfi::drag_handle(gaussian, smooth[1], 5, 0, 10, false) && gaussian.parameters[1] == 0.01);
    LOTFI_EXPECT(lotfi::drag_handle(gaussian, smooth[0], -3, 0, 10, false) && gaussian.parameters[0] == 0);

    // Other types have none.
    LOTFI_EXPECT(lotfi::term_handles(lotfi::document_term{"z", lotfi::term_type::sigmoid, {5, 1}}, 0, 10, 1).empty());
    LOTFI_EXPECT(!lotfi::drag_handle(ramp, lotfi::term_handle{2, 0, 0, lotfi::handle_kind::point}, 1, 0, 10, false));

    // Curves: exact breakpoints for piecewise-linear terms, none for Takagi-Sugeno consequents or invalid parameters.
    const auto curve = lotfi::term_curve(lotfi::document_term{"t", lotfi::term_type::triangle, {0, 5, 10}}, 0, 10, 1);
    LOTFI_EXPECT(curve.has_value() && curve->xs() == (std::vector<double>{0, 5, 10}));
    LOTFI_EXPECT(!lotfi::term_curve(lotfi::document_term{"c", lotfi::term_type::constant, {1}}, 0, 10, 1).has_value());
    LOTFI_EXPECT(!lotfi::term_curve(lotfi::document_term{"t", lotfi::term_type::triangle, {5, 0, 10}}, 0, 10, 1).has_value());
}

LOTFI_TEST(editing_variables_keep_linear_terms_consistent)
{
    lotfi::model_document document = document_of("InputVariable: a\n  range: 0 1\n  term: t Ramp 0 1\n"
                                                 "InputVariable: b\n  range: 0 1\n  term: t Ramp 0 1\n"
                                                 "OutputVariable: y\n  range: 0 10\n  defuzzifier: WeightedAverage\n  term: f Linear 1 2 3\n"
                                                 "RuleBlock: r\n  conjunction: AlgebraicProduct\n  rule: if a is t and b is t then y is f\n");
    if (document.outputs.empty())
    {
        return;
    }

    const std::size_t added = lotfi::add_variable(document, true);
    LOTFI_EXPECT(added == 2 && document.inputs[2].name == "input");
    LOTFI_EXPECT(document.outputs[0].terms[0].parameters == (std::vector<double>{1, 2, 0, 3}));
    LOTFI_EXPECT(lotfi::check_document(document).problems.empty());
    LOTFI_EXPECT(lotfi::move_variable(document, true, 2, 0));
    LOTFI_EXPECT(document.outputs[0].terms[0].parameters == (std::vector<double>{0, 1, 2, 3}) && document.inputs[0].name == "input");
    lotfi::remove_variable(document, true, 1);
    LOTFI_EXPECT(document.outputs[0].terms[0].parameters == (std::vector<double>{0, 2, 3}));
    LOTFI_EXPECT(lotfi::check_document(document).problems.size() == 1); // the rule still names 'a'

    // A new output follows the kind of the model.
    lotfi::add_variable(document, false);
    LOTFI_EXPECT(document.outputs[1].name == "output" && document.outputs[1].terms[0].type == lotfi::term_type::constant);
    LOTFI_EXPECT(document.outputs[1].defuzzifier == lotfi::defuzzifier_kind::weighted_average);
    LOTFI_EXPECT(lotfi::move_term(document, false, 1, 0, 1) && document.outputs[1].terms[0].name == "high");
}

LOTFI_TEST(editing_rule_text_and_weight)
{
    lotfi::model_document document = document_of(health_model());
    lotfi::set_rule_text(document, 0, "IF health IS low\nTHEN speed IS slow WITH 0.5");
    LOTFI_EXPECT_TEXT("if health is low then speed is slow", document.rules[0].text);
    LOTFI_EXPECT(document.rules[0].weight == 0.5);
    lotfi::set_rule_text(document, 0, "if health is high then speed is slow");
    LOTFI_EXPECT(document.rules[0].weight == 0.5); // no 'with': the weight stays
    lotfi::set_rule_text(document, 0, "  if health is   then speed is slow ");
    LOTFI_EXPECT_TEXT("if health is   then speed is slow", document.rules[0].text);
    lotfi::set_rule_weight(document, 0, -0.0);
    LOTFI_EXPECT(!std::signbit(document.rules[0].weight));
    LOTFI_EXPECT(lotfi::move_rule(document, 0, 1) && document.rules[1].text == "if health is   then speed is slow");
}

LOTFI_TEST(editing_new_model_is_minimal_and_valid)
{
    const lotfi::model_document document = lotfi::new_model_document("Fuzzy Model");
    LOTFI_EXPECT(document.inputs.size() == 1 && document.outputs.size() == 1 && document.rules.size() == 1);
    LOTFI_EXPECT(document.inputs[0].terms.size() == 2 && document.outputs[0].terms.size() == 2);
    const lotfi::document_check check = lotfi::check_document(document);
    LOTFI_EXPECT(check.problems.empty() && check.system.has_value());
    const std::string text = lotfi::write_fll(document);
    LOTFI_EXPECT_TEXT("Engine: Fuzzy Model\n"
                      "InputVariable: input\n  enabled: true\n  range: 0 1\n  lock-range: true\n  term: low Triangle 0 0 1\n  term: high Triangle 0 1 1\n"
                      "OutputVariable: output\n  enabled: true\n  range: 0 1\n  lock-range: false\n  aggregation: Maximum\n  # lotfi: integration Auto\n"
                      "  defuzzifier: Centroid 1000\n  default: 0.5\n  lock-previous: false\n  term: low Triangle 0 0 1\n  term: high Triangle 0 1 1\n"
                      "RuleBlock: mamdani\n  enabled: true\n  conjunction: Minimum\n  disjunction: Maximum\n  implication: Minimum\n  activation: General\n"
                      "  rule: if input is low then output is low\n",
                      text);
    if (check.system)
    {
        LOTFI_EXPECT_NEAR(1.0 / 3.0, check.system->evaluate({0.0})[0], 1e-15);
        LOTFI_EXPECT(check.system->evaluate({1.0})[0] == 0.5);
    }

    const auto again = lotfi::read_document(text);
    LOTFI_EXPECT(again.has_value() && lotfi::write_fll(again.value()) == text);
}

LOTFI_TEST(editing_state_text_is_lossless)
{
    lotfi::model_document document = document_of(health_model());
    document.name = "a % b\twith\nbreaks ";
    document.inputs[0].name = "";
    document.inputs[1].terms[0].parameters = {std::numeric_limits<double>::infinity(), -0.0, 5e-324, 0.1 + 0.2};
    document.outputs[0].default_value = std::numeric_limits<double>::quiet_NaN();
    document.outputs[0].scheme = lotfi::integration::midpoint(123);
    document.outputs[0].lock_range = true;
    document.inputs[1].policy = lotfi::out_of_range_policy::reject;
    document.rules.push_back(lotfi::document_rule{"", 1.0});
    document.rules.push_back(lotfi::document_rule{"if %20 is broken", 0.125});

    const std::string state = lotfi::save_state(document);
    const auto loaded = lotfi::load_state(state);
    LOTFI_EXPECT(loaded.has_value());
    if (!loaded)
    {
        return;
    }

    const lotfi::model_document& copy = loaded.value();
    LOTFI_EXPECT_TEXT(state, lotfi::save_state(copy));
    LOTFI_EXPECT_TEXT(document.name, copy.name);
    LOTFI_EXPECT(copy.inputs[0].name.empty());
    LOTFI_EXPECT(std::signbit(copy.inputs[1].terms[0].parameters[1]) && copy.inputs[1].terms[0].parameters[2] == 5e-324);
    LOTFI_EXPECT(std::isnan(copy.outputs[0].default_value) && copy.outputs[0].scheme == lotfi::integration::midpoint(123));
    LOTFI_EXPECT(copy.inputs[1].policy == lotfi::out_of_range_policy::reject && copy.outputs[0].lock_range);
    LOTFI_EXPECT(copy.rules.size() == 4 && copy.rules[2].text.empty() && copy.rules[3].text == "if %20 is broken" && copy.rules[3].weight == 0.125);
    LOTFI_EXPECT_TEXT(lotfi::write_fll(document), lotfi::write_fll(copy));

    LOTFI_EXPECT(!lotfi::load_state("not a state").has_value());
    LOTFI_EXPECT(!lotfi::load_state("lotfi-document 1\nname %4").has_value());
    LOTFI_EXPECT(!lotfi::load_state("lotfi-document 1\nterm x Triangle 0 1 2\n").has_value());
}
