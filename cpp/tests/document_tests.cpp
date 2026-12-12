// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi
//
// The model document and its .fll writer (document.hpp): byte-identical output with the C# writer on every .fll model
// of the conformance suite (conformance/models/written-by-lotfi-fll, written by Lotfi.GoldenGen fll-write), round
// trips that evaluate bit for bit like the original, number formatting, canonical rule text, lenient reading and the
// report of what saving would drop.

#include <clocale>
#include <cmath>
#include <cstdint>
#include <cstdio>
#include <cstring>
#include <filesystem>
#include <limits>
#include <map>
#include <optional>
#include <sstream>
#include <string>
#include <utility>
#include <vector>

#include "framework.hpp"
#include "support.hpp"

namespace
{
std::uint64_t bits_of(double value)
{
    std::uint64_t bits = 0;
    std::memcpy(&bits, &value, sizeof bits);
    return bits;
}

/// Deterministic pseudo-random numbers (SplitMix64).
struct split_mix
{
    std::uint64_t state;

    std::uint64_t next()
    {
        std::uint64_t z = (state += 0x9E3779B97F4A7C15ULL);
        z = (z ^ (z >> 30U)) * 0xBF58476D1CE4E5B9ULL;
        z = (z ^ (z >> 27U)) * 0x94D049BB133111EBULL;
        return z ^ (z >> 31U);
    }

    double unit()
    {
        return static_cast<double>(next() >> 11U) * 0x1p-53;
    }
};

/// One line of written-by-lotfi-fll/index.txt.
struct reference_entry
{
    std::string written;
    std::string source;
    bool excluded = false;
};

std::vector<reference_entry> read_index(const std::string& folder)
{
    std::vector<reference_entry> entries;
    std::string text;
    if (!lotfi_test::read_file(folder + "/index.txt", text))
    {
        lotfi_test::report_failure(__FILE__, __LINE__, "cannot read " + folder + "/index.txt (run Lotfi.GoldenGen fll-write)");
        return entries;
    }

    std::istringstream lines(text);
    std::string line;
    while (std::getline(lines, line))
    {
        if (line.empty())
        {
            continue;
        }

        const std::size_t space = line.find(' ');
        reference_entry entry;
        entry.written = line.substr(0, space);
        entry.excluded = entry.written == "excluded";
        const std::size_t source_end = entry.excluded ? line.find(' ', space + 1) : std::string::npos;
        entry.source = line.substr(space + 1, source_end == std::string::npos ? std::string::npos : source_end - space - 1);
        entries.push_back(entry);
    }

    return entries;
}

/// The input points a round trip is checked on: per input its ends, seven interior points and a point beyond each end;
/// the full grid for up to three inputs, otherwise 3000 points drawn from those values and from the widened range.
std::vector<std::vector<double>> probe_points(const lotfi::fuzzy_system& system)
{
    std::vector<std::vector<double>> values;
    for (const lotfi::input_variable& input : system.inputs())
    {
        const double span = input.maximum - input.minimum;
        std::vector<double> column{input.minimum - (0.1 * span), input.minimum, input.maximum, input.maximum + (0.1 * span)};
        for (int k = 1; k < 8; ++k)
        {
            column.push_back(input.minimum + (span * k / 8.0));
        }

        values.push_back(column);
    }

    std::vector<std::vector<double>> points;
    if (values.size() <= 3)
    {
        std::vector<std::size_t> index(values.size(), 0);
        for (;;)
        {
            std::vector<double> point;
            for (std::size_t i = 0; i < values.size(); ++i)
            {
                point.push_back(values[i][index[i]]);
            }

            points.push_back(point);
            std::size_t i = 0;
            while (i < index.size() && ++index[i] == values[i].size())
            {
                index[i++] = 0;
            }

            if (i == index.size())
            {
                break;
            }
        }

        return points;
    }

    split_mix random{0x5EEDULL};
    for (int n = 0; n < 3000; ++n)
    {
        std::vector<double> point;
        for (std::size_t i = 0; i < values.size(); ++i)
        {
            const lotfi::input_variable& input = system.inputs()[i];
            const double span = input.maximum - input.minimum;
            point.push_back(random.next() % 2 == 0 ? values[i][random.next() % values[i].size()]
                                                   : input.minimum - (0.1 * span) + (1.2 * span * random.unit()));
        }

        points.push_back(point);
    }

    return points;
}

/// Evaluates both systems on the probe points and counts the outputs whose bits differ.
std::size_t differing_outputs(const lotfi::fuzzy_system& original, const lotfi::fuzzy_system& rewritten, std::size_t& compared)
{
    std::size_t differing = 0;
    lotfi::workspace first = original.create_workspace();
    lotfi::workspace second = rewritten.create_workspace();
    std::vector<double> a(original.outputs().size());
    std::vector<double> b(rewritten.outputs().size());
    for (const std::vector<double>& point : probe_points(original))
    {
        const bool evaluated_a = original.evaluate(point.data(), point.size(), a.data(), a.size(), first);
        const bool evaluated_b = rewritten.evaluate(point.data(), point.size(), b.data(), b.size(), second);
        differing += evaluated_a == evaluated_b ? std::size_t{0} : std::size_t{1};
        for (std::size_t o = 0; o < a.size() && o < b.size(); ++o)
        {
            ++compared;
            const bool same = bits_of(a[o]) == bits_of(b[o]) || (std::isnan(a[o]) && std::isnan(b[o]));
            differing += same ? std::size_t{0} : std::size_t{1};
        }
    }

    return differing;
}

std::string written_folder()
{
    return lotfi_test::options().conformance_directory + "/models/written-by-lotfi-fll";
}
} // namespace

LOTFI_TEST(document_writer_matches_the_csharp_writer_on_every_model)
{
    const std::string folder = written_folder();
    const std::vector<reference_entry> entries = read_index(folder);
    std::size_t models = 0;
    std::size_t values = 0;
    for (const reference_entry& entry : entries)
    {
        if (entry.excluded)
        {
            // Lotfi.GoldenGen lists here what the C# library cannot read or write; nothing is today.
            lotfi_test::report_failure(__FILE__, __LINE__, "the C# writer excluded " + entry.source + " (see index.txt)");
            continue;
        }

        std::string expected;
        if (!lotfi_test::read_file(folder + "/" + entry.written, expected))
        {
            lotfi_test::report_failure(__FILE__, __LINE__, "cannot read the reference " + entry.written);
            continue;
        }

        // The synthetic model has no source file: the C# text itself is read and written again.
        std::string original = expected;
        if (entry.source != "generated" && !lotfi_test::read_file(lotfi_test::options().conformance_directory + "/" + entry.source, original))
        {
            lotfi_test::report_failure(__FILE__, __LINE__, "cannot read the model " + entry.source);
            continue;
        }

        ++models;
        const auto document = lotfi::read_document(original);
        if (!document)
        {
            lotfi_test::report_failure(__FILE__, __LINE__, entry.source + " does not read as a document: " + document.error().to_string());
            continue;
        }

        // (a) Byte for byte what the C# writer wrote.
        const std::string written = lotfi::write_fll(document.value());
        if (written != expected)
        {
            lotfi_test::report_failure(__FILE__, __LINE__, entry.written + " differs from the C# writer:\n--- C++\n" + written + "--- C#\n" + expected);
            continue;
        }

        // (c) Writing what was written gives the same text again.
        const auto again = lotfi::read_document(written);
        LOTFI_EXPECT(again.has_value());
        if (again)
        {
            LOTFI_EXPECT_TEXT(written, lotfi::write_fll(again.value()));
        }

        // (b) The written model evaluates bit for bit like the original.
        auto source_system = lotfi::read_fll(original);
        auto written_system = lotfi::read_fll(written);
        if (!source_system || !written_system)
        {
            lotfi_test::report_failure(__FILE__, __LINE__, entry.source + ": " + (source_system ? written_system.error() : source_system.error()).to_string());
            continue;
        }

        std::size_t compared = 0;
        const std::size_t differing = differing_outputs(source_system.value(), written_system.value(), compared);
        values += compared;
        if (differing != 0)
        {
            lotfi_test::report_failure(__FILE__, __LINE__, entry.source + ": " + std::to_string(differing) + " of " + std::to_string(compared) + " outputs differ after writing");
        }
    }

    std::printf("    %zu models written byte-identically to the C# writer; %zu outputs compared bit for bit after a round trip\n", models, values);
    LOTFI_EXPECT(models >= 51);
}

LOTFI_TEST(document_reference_set_covers_every_fll_model)
{
    // Every .fll model under conformance/models must have a reference written by the C# library (index.txt), so a new
    // model cannot slip past the comparison.
    const std::vector<reference_entry> entries = read_index(written_folder());
    const std::filesystem::path models = std::filesystem::path(lotfi_test::options().conformance_directory) / "models";
    std::size_t found = 0;
    for (const auto& file : std::filesystem::recursive_directory_iterator(models))
    {
        if (!file.is_regular_file() || file.path().extension() != ".fll")
        {
            continue;
        }

        const std::string relative = "models/" + std::filesystem::relative(file.path(), models).generic_string();
        if (relative.rfind("models/written-by-lotfi-fll/", 0) == 0)
        {
            continue;
        }

        ++found;
        bool listed = false;
        for (const reference_entry& entry : entries)
        {
            listed = listed || entry.source == relative;
        }

        if (!listed)
        {
            lotfi_test::report_failure(__FILE__, __LINE__, relative + " has no reference in written-by-lotfi-fll (run Lotfi.GoldenGen fll-write)");
        }
    }

    LOTFI_EXPECT(found >= 49);
}

LOTFI_TEST(document_numbers_use_the_dotnet_round_trip_format)
{
    // Expected texts: .NET 10 double.ToString("R", CultureInfo.InvariantCulture).
    const std::pair<double, const char*> cases[] = {
        {1e16, "10000000000000000"},
        {1e17, "1E+17"},
        {1.5e17, "1.5E+17"},
        {123456789012345678.0, "1.2345678901234568E+17"},
        {12345678901234567.0, "12345678901234568"},
        {0.001, "0.001"},
        {1e-4, "0.0001"},
        {1.5e-5, "1.5E-05"},
        {1e-5, "1E-05"},
        {0.00012, "0.00012"},
        {-0.0, "-0"},
        {0.0, "0"},
        {5e-324, "5E-324"},
        {1.7976931348623157e308, "1.7976931348623157E+308"},
        {100.0, "100"},
        {1e15, "1000000000000000"},
        {2e16, "20000000000000000"},
        {1.23e17, "1.23E+17"},
        {99999999999999999.0, "1E+17"},
        {4.35e17, "4.35E+17"},
        {0.1 + 0.2, "0.30000000000000004"},
        {-2.5, "-2.5"},
        {1.0 / 3.0, "0.3333333333333333"},
        {std::numeric_limits<double>::infinity(), "inf"},
        {-std::numeric_limits<double>::infinity(), "-inf"},
        {std::numeric_limits<double>::quiet_NaN(), "nan"},
    };
    for (const auto& entry : cases)
    {
        LOTFI_EXPECT_TEXT(entry.second, lotfi::detail::format_round_trip(entry.first));
    }

    // Every finite double reads back exactly, in any C locale.
    const char* locales[] = {"pl_PL.UTF-8", "pl_PL.utf8", "de_DE.UTF-8", "Polish_Poland.1250"};
    for (const char* name : locales)
    {
        if (std::setlocale(LC_ALL, name) != nullptr)
        {
            break;
        }
    }

    split_mix random{42};
    int failures = 0;
    for (int n = 0; n < 200000 && failures < 5; ++n)
    {
        double value = 0.0;
        const std::uint64_t bits = random.next();
        std::memcpy(&value, &bits, sizeof value);
        if (!std::isfinite(value))
        {
            continue;
        }

        const std::string text = lotfi::detail::format_round_trip(value);
        double parsed = 0.0;
        if (!lotfi::detail::parse_double(text, parsed) || bits_of(parsed) != bits || text.find(',') != std::string::npos)
        {
            ++failures;
            lotfi_test::report_failure(__FILE__, __LINE__, "does not round-trip: " + text);
        }
    }

    LOTFI_EXPECT_TEXT("0.5", lotfi::detail::format_round_trip(0.5));
    std::setlocale(LC_ALL, "C");
}

LOTFI_TEST(document_rules_are_written_in_canonical_form)
{
    const std::pair<const char*, const char*> cases[] = {
        {"IF a IS b THEN c IS d", "if a is b then c is d"},
        {"if  a  is  not   very b then c is d and e is f", "if a is not very b then c is d and e is f"},
        {"if ((a is b)) then c is d", "if a is b then c is d"},
        {"if (a is b and a is c) and a is d then c is d", "if a is b and a is c and a is d then c is d"},
        {"if a is b and (a is c and a is d) then c is d", "if a is b and (a is c and a is d) then c is d"},
        {"if a is b or a is c and a is d then c is d", "if a is b or a is c and a is d then c is d"},
        {"if (a is b or a is c) and a is d then c is d", "if (a is b or a is c) and a is d then c is d"},
        {"if a is b and (a is c or a is d) then c is d", "if a is b and (a is c or a is d) then c is d"},
        {"if a is b or (a is c or a is d) then c is d", "if a is b or (a is c or a is d) then c is d"},
        {"if (a is b) or a is c then c is d", "if a is b or a is c then c is d"},
    };
    for (const auto& entry : cases)
    {
        const auto rule = lotfi::parse_rule_text(entry.first);
        LOTFI_EXPECT(rule.has_value());
        if (rule)
        {
            LOTFI_EXPECT_TEXT(entry.second, rule.value().text);
            LOTFI_EXPECT(rule.value().weight == 1.0);
        }
    }

    const auto weighted = lotfi::parse_rule_text("if a is b then c is d WITH .25");
    LOTFI_EXPECT(weighted.has_value() && weighted.value().weight == 0.25 && weighted.value().text == "if a is b then c is d");
    LOTFI_EXPECT_TEXT("if a is b then c is d with 0.25", lotfi::rule_line_text(weighted.value()));
    LOTFI_EXPECT_TEXT("x with 0", lotfi::rule_line_text(lotfi::document_rule{"x", 0.0}));
    const auto zero = lotfi::parse_rule_text("if a is b then c is d with -0");
    LOTFI_EXPECT(!zero.has_value());

    const auto broken = lotfi::parse_rule_text("if a is then c is d");
    LOTFI_EXPECT(!broken.has_value());
    LOTFI_EXPECT(broken.error().column == 9);
}

LOTFI_TEST(document_keeps_rules_the_reader_cannot_parse)
{
    const std::string text = "Engine: e\n"
                             "InputVariable: x\n  range: 0 1\n  term: low Triangle 0 0 1\n"
                             "OutputVariable: y\n  range: 0 1\n  aggregation: Maximum\n  defuzzifier: Centroid 100\n  term: t Triangle 0 0.5 1\n"
                             "RuleBlock: rules\n  conjunction: Minimum\n  implication: Minimum\n"
                             "  rule: if x is low then y is t\n"
                             "  rule: if x is then y is t   # broken\n"
                             "  rule: if x is lowe then y is t\n"
                             "  rule: if x is any then y is t\n"
                             "  rule: if x is low then y is t with 0.5\n";
    const auto document = lotfi::read_document(text);
    LOTFI_EXPECT(document.has_value());
    if (!document)
    {
        return;
    }

    const std::vector<lotfi::document_rule>& rules = document.value().rules;
    LOTFI_EXPECT(rules.size() == 5);
    if (rules.size() == 5)
    {
        LOTFI_EXPECT_TEXT("if x is low then y is t", rules[0].text);
        LOTFI_EXPECT_TEXT("if x is then y is t", rules[1].text);
        LOTFI_EXPECT_TEXT("if x is lowe then y is t", rules[2].text);
        LOTFI_EXPECT_TEXT("if x is any then y is t", rules[3].text);
        LOTFI_EXPECT(rules[4].weight == 0.5 && rules[4].text == "if x is low then y is t");
    }

    // The reader's settings become explicit: missing disjunction is the kind's default; Centroid 100 is midpoint(100).
    LOTFI_EXPECT(document.value().disjunction == lotfi::snorm::maximum);
    LOTFI_EXPECT(document.value().outputs[0].scheme == lotfi::integration::midpoint(100));
    LOTFI_EXPECT(document.value().outputs[0].default_value != document.value().outputs[0].default_value);

    // Other problems are not hidden: the whole text is refused with the reader's error.
    const auto refused = lotfi::read_document("Engine: e\nInputVariable: x\n  range: 1 0\n");
    LOTFI_EXPECT(!refused.has_value() && refused.error().line == 3);
    const auto operators = lotfi::read_document(lotfi_test::replaced(text, "  conjunction: Minimum\n", "") + "  rule: if x is low and x is low then y is t\n");
    LOTFI_EXPECT(!operators.has_value());
    LOTFI_EXPECT_CONTAINS("has no conjunction", operators.error().message);
}

LOTFI_TEST(document_reads_settings_as_the_reader_derives_them)
{
    const std::string text = "engine: probe\n"
                             "inputvariable: a\n  RANGE: 0 10\n  Lock-Range: TRUE\n  # lotfi: out-of-range Allow\n  term: t triangle 0 5 10 1\n"
                             "OutputVariable: s\n  range: 0 10\n  accumulation: none\n  defuzzifier: WeightedAverage TakagiSugeno\n  term: k Constant 3\n"
                             "  term: l Linear 2 1\n"
                             "InputVariable: b\n  range: -1 1\n  lock-range: false\n  # lotfi: out-of-range Throw\n  term: u Ramp -1 1 0.5\n"
                             "RuleBlock: first\n  enabled: true\n  rule: if a is t then s is k\n"
                             "RuleBlock: off\n  enabled: false\n  rule: if a is t then s is l\n";
    const auto document = lotfi::read_document(text);
    LOTFI_EXPECT(document.has_value());
    if (!document)
    {
        return;
    }

    const lotfi::model_document& model = document.value();
    LOTFI_EXPECT(model.inputs.size() == 2 && model.outputs.size() == 1 && model.rules.size() == 1);
    LOTFI_EXPECT(model.inputs[0].policy == lotfi::out_of_range_policy::allow);
    LOTFI_EXPECT(model.inputs[1].policy == lotfi::out_of_range_policy::reject);
    LOTFI_EXPECT(model.inputs[0].terms[0].parameters.size() == 3); // a height of 1 is not kept
    LOTFI_EXPECT(model.inputs[1].terms[0].parameters.size() == 3);
    LOTFI_EXPECT(model.outputs[0].terms[1].parameters.size() == 3); // Linear: two coefficients and the constant 0
    LOTFI_EXPECT(model.outputs[0].aggregation == lotfi::snorm::unbounded_sum);
    LOTFI_EXPECT(model.conjunction == lotfi::tnorm::algebraic_product);
    LOTFI_EXPECT(lotfi::infer_kind(model) == lotfi::system_kind::sugeno);
    const std::string written = lotfi::write_fll(model);
    LOTFI_EXPECT_CONTAINS("InputVariable: a\n  enabled: true\n  range: 0 10\n  lock-range: false\n  term: t Triangle 0 5 10\n", written);
    LOTFI_EXPECT_CONTAINS("  lock-range: false\n  # lotfi: out-of-range Throw\n  term: u Ramp -1 1 0.5\n", written);
    LOTFI_EXPECT_CONTAINS("  aggregation: UnboundedSum\n  defuzzifier: WeightedAverage\n  default: nan\n", written);
    LOTFI_EXPECT_CONTAINS("RuleBlock: sugeno\n  enabled: true\n  conjunction: AlgebraicProduct\n  disjunction: AlgebraicSum\n  implication: AlgebraicProduct\n", written);

    lotfi::fll_write_options windows;
    windows.indent = "\t";
    windows.new_line = "\r\n";
    LOTFI_EXPECT_CONTAINS("InputVariable: a\r\n\tenabled: true\r\n", lotfi::write_fll(model, windows));
}

LOTFI_TEST(document_lists_what_saving_would_drop)
{
    const std::string text = "# A hand-written model\n"
                             "Engine: probe\n  description: shows what is lost\n"
                             "InputVariable: a\n  range: 0 1 # unit interval\n  # lotfi: out-of-range Throw\n  term: t Triangle 0 0.5 1\n"
                             "#\n"
                             "OutputVariable: y\n  range: 0 1\n  aggregation: Maximum\n  defuzzifier: Centroid\n  term: k Triangle 0 0.5 1\n"
                             "RuleBlock: main\n  implication: Minimum\n  rule: if a is t then y is k // the only rule\n"
                             "RuleBlock: spare\n  enabled: FALSE\n  rule: if a is t then y is k\n  rule: if a is t then y is k\n"
                             "RuleBlock: empty\n  enabled: false\n";
    const std::vector<lotfi::unsaved_content> found = lotfi::find_unsaved_content(text);
    LOTFI_EXPECT(found.size() == 5);
    if (found.size() == 5)
    {
        LOTFI_EXPECT(found[0].line == 1 && found[0].kind == lotfi::unsaved_kind::comment && found[0].text == "A hand-written model");
        LOTFI_EXPECT(found[1].line == 3 && found[1].kind == lotfi::unsaved_kind::description && found[1].text == "shows what is lost");
        LOTFI_EXPECT(found[2].line == 5 && found[2].kind == lotfi::unsaved_kind::comment && found[2].text == "unit interval");
        LOTFI_EXPECT(found[3].line == 16 && found[3].kind == lotfi::unsaved_kind::comment && found[3].text == "the only rule");
        LOTFI_EXPECT(found[4].line == 17 && found[4].kind == lotfi::unsaved_kind::disabled_rule_block && found[4].text == "spare" && found[4].rules == 2);
    }

    // A file written by the writer has nothing to lose.
    const auto document = lotfi::read_document(text);
    LOTFI_EXPECT(document.has_value());
    if (document)
    {
        LOTFI_EXPECT(lotfi::find_unsaved_content(lotfi::write_fll(document.value())).empty());
    }
}

LOTFI_TEST(document_reader_reports_an_empty_rule_at_the_end_of_its_line)
{
    // Regression: for 'rule:' without text the reader took the offset of an empty view (a null pointer) from the line.
    const std::string text = "InputVariable: x\n  range: 0 1\n  term: up Ramp 0 1\n"
                             "OutputVariable: y\n  range: 0 1\n  defuzzifier: WeightedAverage\n  term: c Constant 1\n"
                             "RuleBlock: r\n  rule:\n  rule:   # nothing\n";
    const auto read = lotfi::read_fll(text);
    LOTFI_EXPECT(!read.has_value());
    LOTFI_EXPECT(read.error().line == 9 && read.error().column == 8);
    LOTFI_EXPECT_CONTAINS("Rule 1, column 8: the rule is empty", read.error().message);
    const auto later = lotfi::read_fll(lotfi_test::replaced(text, "  rule:\n", "  rule: if x is up then y is c\n"));
    LOTFI_EXPECT(!later.has_value() && later.error().line == 10 && later.error().column == 8);
}

LOTFI_TEST(document_reader_rejects_ranges_too_wide_to_compute_with)
{
    // Regression: the C# variable builders refuse a range whose width times 64 overflows (WideRangeTests); the C++
    // reader accepted it and then evaluated such models differently.
    const std::string text = "InputVariable: x\n  range: 0 1\n  term: up Ramp 0 1\n"
                             "OutputVariable: y\n  range: -1e306 2e306\n  aggregation: Maximum\n  defuzzifier: Centroid\n  term: g Gaussian 0 1\n"
                             "RuleBlock: r\n  implication: Minimum\n  rule: if x is up then y is g\n";
    const auto refused = lotfi::read_fll(text);
    LOTFI_EXPECT(!refused.has_value());
    LOTFI_EXPECT(refused.error().line == 4);
    LOTFI_EXPECT_TEXT("Output 'y': the range [-1e+306, 2e+306] is too wide to compute with; its width must stay below about 1e306.", refused.error().message);

    const std::string wide_but_computable = lotfi_test::replaced(lotfi_test::replaced(text, "-1e306 2e306", "-1e300 1e300"), "Gaussian 0 1", "Triangle -1e300 0 1e300");
    LOTFI_EXPECT(lotfi::read_fll(wide_but_computable).has_value());
    const auto input = lotfi::read_fll(lotfi_test::replaced(wide_but_computable, "range: 0 1\n", "range: -1e307 1e307\n"));
    LOTFI_EXPECT(!input.has_value() && input.error().line == 1);
    LOTFI_EXPECT_CONTAINS("Input 'x': the range [-1e+307, 1e+307] is too wide", input.error().message);
}
