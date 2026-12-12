// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi
//
// Locale-independent number parsing and formatting, operators and hedges.

#include <clocale>
#include <cmath>
#include <cstdint>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <random>
#include <string>

#include <lotfi/lotfi.hpp>

#include "framework.hpp"

namespace
{
std::uint64_t bits_of(double value)
{
    std::uint64_t bits = 0;
    std::memcpy(&bits, &value, sizeof bits);
    return bits;
}

double from_bits(std::uint64_t bits)
{
    double value = 0.0;
    std::memcpy(&value, &bits, sizeof value);
    return value;
}

/// The C library's correctly rounded conversion (the tests run in the "C" locale).
double strtod_c(const std::string& text)
{
    return std::strtod(text.c_str(), nullptr);
}

bool parses_like_strtod(const std::string& text)
{
    double value = 0.0;
    if (!lotfi::detail::parse_double(text, value))
    {
        return false;
    }

    return bits_of(value) == bits_of(strtod_c(text));
}

/// Restores the "C" locale on scope exit.
struct locale_guard
{
    ~locale_guard()
    {
        std::setlocale(LC_ALL, "C");
    }
};
} // namespace

LOTFI_TEST(parse_double_accepts_the_number_grammar)
{
    const char* valid[] = {"0",     "-0",       "+1",       "1.5",    ".5",         "5.",           "1e5",           "1E+5",   "2.5e-3",
                           "007",   "0.000123", "123456789", "1e308",  "1.7976931348623157e308", "4.9406564584124654e-324", "2.2250738585072011e-308",
                           "0.1",   "0.2",      "0.3",      "1e-400", "9007199254740993",       "9007199254740992.5",      "123456789012345678901234567890",
                           "0.150", "8.000",    "-5.000",   "1e23",   "8.98846567431158e307",   "1e-320"};
    for (const char* text : valid)
    {
        if (!parses_like_strtod(text))
        {
            ::lotfi_test::report_failure(__FILE__, __LINE__, std::string("parse_double differs from strtod for '") + text + "'");
        }
    }

    double value = 0.0;
    LOTFI_EXPECT(lotfi::detail::parse_double("1e400", value) && std::isinf(value) && value > 0);
    LOTFI_EXPECT(lotfi::detail::parse_double("-1e400", value) && std::isinf(value) && value < 0);
    LOTFI_EXPECT(lotfi::detail::parse_double("inf", value) && std::isinf(value) && value > 0);
    LOTFI_EXPECT(lotfi::detail::parse_double("-inf", value) && std::isinf(value) && value < 0);
    LOTFI_EXPECT(lotfi::detail::parse_double("+INF", value) && std::isinf(value) && value > 0);
    LOTFI_EXPECT(lotfi::detail::parse_double("Infinity", value) && std::isinf(value));
    LOTFI_EXPECT(lotfi::detail::parse_double("nan", value) && std::isnan(value));
    LOTFI_EXPECT(lotfi::detail::parse_double("NaN", value) && std::isnan(value));
    LOTFI_EXPECT(lotfi::detail::parse_double("-0", value) && value == 0.0 && std::signbit(value));

    const char* invalid[] = {"", "+", "-", ".", "e5", "1e", "1e+", "1.2.3", " 1", "1 ", "0x10", "1,5", "1.5f", "--1", "infinite", "nanx", "1e5.5"};
    for (const char* text : invalid)
    {
        if (lotfi::detail::parse_double(text, value))
        {
            ::lotfi_test::report_failure(__FILE__, __LINE__, std::string("parse_double accepted '") + text + "'");
        }
    }

    LOTFI_EXPECT(!lotfi::parse_number("abc").has_value());
    LOTFI_EXPECT_EQ(0.25, *lotfi::parse_number("0.25"));
}

LOTFI_TEST(parse_double_is_correctly_rounded_on_random_inputs)
{
    std::mt19937_64 random(20241128);
    char buffer[64];
    int mismatches = 0;
    for (int i = 0; i < 200000 && mismatches < 10; ++i)
    {
        // Random finite doubles over the whole exponent range, printed with 1 to 17 significant digits.
        std::uint64_t bits = random();
        bits &= ~(std::uint64_t{0x7FF} << 52);
        bits |= (random() % 2046) << 52;
        const double value = from_bits(bits);
        const int precision = 1 + static_cast<int>(random() % 17);
        std::snprintf(buffer, sizeof buffer, "%.*e", precision - 1, value);
        if (!parses_like_strtod(buffer))
        {
            ::lotfi_test::report_failure(__FILE__, __LINE__, std::string("parse_double differs from strtod for '") + buffer + "'");
            ++mismatches;
        }
    }

    // Long decimal expansions (beyond the 19-digit fast path) and values just above a shortest representation.
    for (int i = 0; i < 20000 && mismatches < 10; ++i)
    {
        const double value = from_bits((random() % 0x7FE0000000000000ull) + 1);
        std::snprintf(buffer, sizeof buffer, "%.40e", value);
        std::string text = buffer;
        if (!parses_like_strtod(text))
        {
            ::lotfi_test::report_failure(__FILE__, __LINE__, "parse_double differs from strtod for '" + text + "'");
            ++mismatches;
        }

        std::snprintf(buffer, sizeof buffer, "%.17f", value / 1e300);
        text = std::string(buffer) + "000000000000000000000000000001";
        if (!parses_like_strtod(text))
        {
            ::lotfi_test::report_failure(__FILE__, __LINE__, "parse_double differs from strtod for '" + text + "'");
            ++mismatches;
        }
    }

    // Exact ties between neighbouring doubles round to even; anything beyond the tie rounds away.
    const char* ties[] = {"9007199254740993",
                          "9007199254740995",
                          "1.00000000000000011102230246251565404236316680908203125",
                          "1.00000000000000011102230246251565404236316680908203124",
                          "1.00000000000000011102230246251565404236316680908203126",
                          "2.4703282292062327208828439643411068618252990130716238221279284125033775363510437593264991818081799618989828234772285886546332835517796989819938739800539093906315035659515570226392290858392449105184435931802849936536152500319370457678249219365623669863658480757001585769269903706311928279558551332927834338409351978015531246597263579574622766465272827220056374006485499977096599470454020828166226237857393450736339007967761930577506740176324673600968951340535537458516661134223766678604162159680461914467291840300530057530849048765391711386591646239524912623653881879636239373280423891018672348497668235089863388587925628302755995657524455507255189313690836254779186948667994968324049705821028513185451396213837722826145437693412532098591327667236328125e-324",
                          "2.4703282292062327208828439643411068618252990130716238221279284125033775363510437593264991818081799618989828234772285886546332835517796989819938739800539093906315035659515570226392290858392449105184435931802849936536152500319370457678249219365623669863658480757001585769269903706311928279558551332927834338409351978015531246597263579574622766465272827220056374006485499977096599470454020828166226237857393450736339007967761930577506740176324673600968951340535537458516661134223766678604162159680461914467291840300530057530849048765391711386591646239524912623653881879636239373280423891018672348497668235089863388587925628302755995657524455507255189313690836254779186948667994968324049705821028513185451396213837722826145437693412532098591327667236328126e-324",
                          "1.7976931348623158079e308",
                          "1.7976931348623157e308"};
    for (const char* text : ties)
    {
        if (!parses_like_strtod(text))
        {
            ::lotfi_test::report_failure(__FILE__, __LINE__, std::string("parse_double differs from strtod for '") + text + "'");
        }
    }

    // Subnormals.
    for (int i = 0; i < 20000 && mismatches < 10; ++i)
    {
        const double value = from_bits(random() % (std::uint64_t{1} << 52));
        std::snprintf(buffer, sizeof buffer, "%.*e", static_cast<int>(random() % 20), value);
        if (!parses_like_strtod(buffer))
        {
            ::lotfi_test::report_failure(__FILE__, __LINE__, std::string("parse_double differs from strtod for '") + buffer + "'");
            ++mismatches;
        }
    }
}

LOTFI_TEST(format_number_round_trips_and_uses_fuzzylite_spelling)
{
    LOTFI_EXPECT_TEXT("0.1", lotfi::detail::format_number(0.1));
    LOTFI_EXPECT_TEXT("-2.5", lotfi::detail::format_number(-2.5));
    LOTFI_EXPECT_TEXT("10", lotfi::detail::format_number(10.0));
    LOTFI_EXPECT_TEXT("nan", lotfi::detail::format_number(lotfi::detail::nan()));
    LOTFI_EXPECT_TEXT("inf", lotfi::detail::format_number(lotfi::detail::infinity()));
    LOTFI_EXPECT_TEXT("-inf", lotfi::detail::format_number(-lotfi::detail::infinity()));
    std::mt19937_64 random(7);
    for (int i = 0; i < 2000; ++i)
    {
        const double value = from_bits(random() & 0x7FEFFFFFFFFFFFFFull);
        double back = 0.0;
        LOTFI_EXPECT(lotfi::detail::parse_double(lotfi::detail::format_number(value), back) && back == value);
    }
}

LOTFI_TEST(numbers_do_not_depend_on_the_c_locale)
{
    locale_guard restore;
    const char* names[] = {"pl_PL.UTF-8", "pl_PL.utf8", "de_DE.UTF-8", "Polish_Poland.1250"};
    const char* active = nullptr;
    for (const char* name : names)
    {
        if (std::setlocale(LC_ALL, name) != nullptr)
        {
            active = name;
            break;
        }
    }

    if (active == nullptr)
    {
        std::printf("    note: no decimal-comma locale is installed; the locale check ran in the C locale only\n");
    }
    else
    {
        char buffer[32];
        std::snprintf(buffer, sizeof buffer, "%.1f", 0.5);
        std::printf("    locale %s formats 0.5 as \"%s\"\n", active, buffer);
    }

    double value = 0.0;
    LOTFI_EXPECT(lotfi::detail::parse_double("0.5", value) && value == 0.5);
    LOTFI_EXPECT(!lotfi::detail::parse_double("0,5", value));
    LOTFI_EXPECT_TEXT("0.25", lotfi::detail::format_number(0.25));
    LOTFI_EXPECT_TEXT("-1.5e+300", lotfi::detail::format_number(-1.5e300));

    const auto loaded = lotfi::read_fll("InputVariable: x\n range: 0.000 1.000\n term: low Ramp 1.000 0.000\n term: high Ramp 0.000 1.000\n"
                                        "OutputVariable: y\n range: 0.000 10.000\n aggregation: Maximum\n defuzzifier: MeanOfMaximum\n default: 0.5\n"
                                        " term: a Trapezoid 0.000 2.000 3.000 5.000\n term: b Triangle 4.000 7.000 10.000\n"
                                        "RuleBlock: r\n conjunction: Minimum\n disjunction: Maximum\n implication: Minimum\n"
                                        " rule: if x is low then y is a\n rule: if x is high then y is b with 0.5\n",
                                        {lotfi::integration::automatic()});
    LOTFI_EXPECT(loaded.has_value());
    if (loaded)
    {
        LOTFI_EXPECT_NEAR(2.5, loaded.value().evaluate({0.25})[0], 1e-12);
    }
}

LOTFI_TEST(tnorms_and_snorms_follow_fuzzylite_and_the_axioms)
{
    using lotfi::compute;
    using lotfi::snorm;
    using lotfi::tnorm;
    LOTFI_EXPECT_EQ(0.2, compute(tnorm::minimum, 0.2, 0.7));
    LOTFI_EXPECT_NEAR(0.14, compute(tnorm::algebraic_product, 0.2, 0.7), 1e-15);
    LOTFI_EXPECT_NEAR(0.0, compute(tnorm::bounded_difference, 0.2, 0.7), 1e-15);
    LOTFI_EXPECT_NEAR(0.4, compute(tnorm::bounded_difference, 0.6, 0.8), 1e-15);
    LOTFI_EXPECT_EQ(0.0, compute(tnorm::drastic_product, 0.2, 0.7));
    LOTFI_EXPECT_EQ(0.2, compute(tnorm::drastic_product, 0.2, 1.0));
    LOTFI_EXPECT_NEAR(0.14 / (2.0 - (0.9 - 0.14)), compute(tnorm::einstein_product, 0.2, 0.7), 1e-15);
    LOTFI_EXPECT_NEAR(0.14 / (0.9 - 0.14), compute(tnorm::hamacher_product, 0.2, 0.7), 1e-15);
    LOTFI_EXPECT_EQ(0.0, compute(tnorm::hamacher_product, 0.0, 0.0));
    LOTFI_EXPECT_EQ(0.0, compute(tnorm::nilpotent_minimum, 0.2, 0.7));
    LOTFI_EXPECT_EQ(0.6, compute(tnorm::nilpotent_minimum, 0.6, 0.7));
    LOTFI_EXPECT_EQ(0.7, compute(snorm::maximum, 0.2, 0.7));
    LOTFI_EXPECT_NEAR(0.76, compute(snorm::algebraic_sum, 0.2, 0.7), 1e-15);
    LOTFI_EXPECT_EQ(1.0, compute(snorm::bounded_sum, 0.6, 0.7));
    LOTFI_EXPECT_EQ(1.0, compute(snorm::drastic_sum, 0.2, 0.7));
    LOTFI_EXPECT_EQ(0.7, compute(snorm::drastic_sum, 0.0, 0.7));
    LOTFI_EXPECT_NEAR(0.9 / 1.14, compute(snorm::einstein_sum, 0.2, 0.7), 1e-15);
    LOTFI_EXPECT_NEAR((0.9 - 0.28) / 0.86, compute(snorm::hamacher_sum, 0.2, 0.7), 1e-15);
    LOTFI_EXPECT_EQ(1.0, compute(snorm::hamacher_sum, 1.0, 1.0));
    LOTFI_EXPECT_EQ(0.4, compute(snorm::nilpotent_maximum, 0.2, 0.4));
    LOTFI_EXPECT_EQ(1.0, compute(snorm::nilpotent_maximum, 0.6, 0.7));
    LOTFI_EXPECT_NEAR(1.3 / 1.3, compute(snorm::normalized_sum, 0.6, 0.7), 1e-15);
    LOTFI_EXPECT_NEAR(1.3, compute(snorm::unbounded_sum, 0.6, 0.7), 1e-15);

    std::mt19937_64 random(3);
    std::uniform_real_distribution<double> unit(0.0, 1.0);
    for (int i = 0; i <= static_cast<int>(tnorm::nilpotent_minimum); ++i)
    {
        const auto norm = static_cast<tnorm>(i);
        for (int k = 0; k < 2000; ++k)
        {
            const double a = unit(random);
            const double b = unit(random);
            const double c = unit(random);
            LOTFI_EXPECT_NEAR(compute(norm, a, b), compute(norm, b, a), 1e-15);
            LOTFI_EXPECT_NEAR(a, compute(norm, a, 1.0), 1e-15);
            LOTFI_EXPECT_NEAR(0.0, compute(norm, a, 0.0), 1e-15);
            LOTFI_EXPECT_NEAR(compute(norm, compute(norm, a, b), c), compute(norm, a, compute(norm, b, c)), 1e-12);
            if (b <= c)
            {
                LOTFI_EXPECT(compute(norm, a, b) <= compute(norm, a, c) + 1e-14);
            }
        }
    }

    // HamacherSum's FuzzyLite form (a + b - 2ab) / (1 - ab) cancels as ab -> 1, and EinsteinSum rounds near 1, so the
    // S-norm axioms hold up to rounding of order 1e-14 (the C# tests use the same 1e-12 bound).
    for (int i = 0; i <= static_cast<int>(snorm::normalized_sum); ++i)
    {
        const auto norm = static_cast<snorm>(i);
        for (int k = 0; k < 2000; ++k)
        {
            const double a = unit(random);
            const double b = unit(random);
            const double c = unit(random);
            LOTFI_EXPECT_NEAR(compute(norm, a, b), compute(norm, b, a), 1e-15);
            LOTFI_EXPECT_NEAR(a, compute(norm, a, 0.0), 1e-15);
            LOTFI_EXPECT_NEAR(1.0, compute(norm, a, 1.0), 1e-12);
            if (b <= c)
            {
                LOTFI_EXPECT(compute(norm, a, b) <= compute(norm, a, c) + 1e-12);
            }
        }
    }

    LOTFI_EXPECT(lotfi::tnorm_from_name("EinsteinProduct") == tnorm::einstein_product);
    LOTFI_EXPECT(!lotfi::tnorm_from_name("einsteinproduct"));
    LOTFI_EXPECT(lotfi::snorm_from_name("NormalizedSum") == snorm::normalized_sum);
    LOTFI_EXPECT(lotfi::name_of(snorm::unbounded_sum) == "UnboundedSum");
    LOTFI_EXPECT(lotfi::defuzzifier_from_name("MeanOfMaximum") == lotfi::defuzzifier_kind::mean_of_maxima);
    LOTFI_EXPECT(std::isnan(lotfi::detail::max_of(lotfi::detail::nan(), 1.0)));
    LOTFI_EXPECT(std::isnan(lotfi::detail::max_of(1.0, lotfi::detail::nan())));
    LOTFI_EXPECT(std::isnan(lotfi::detail::min_of(1.0, lotfi::detail::nan())));
    LOTFI_EXPECT(!std::signbit(lotfi::detail::max_of(-0.0, 0.0)));
    LOTFI_EXPECT(std::signbit(lotfi::detail::min_of(0.0, -0.0)));
}

LOTFI_TEST(hedges_follow_fuzzylite)
{
    using lotfi::apply;
    using lotfi::hedge;
    LOTFI_EXPECT_NEAR(0.4, apply(hedge::not_, 0.6), 1e-15);
    LOTFI_EXPECT_NEAR(0.36, apply(hedge::very, 0.6), 1e-15);
    LOTFI_EXPECT_NEAR(std::sqrt(0.6), apply(hedge::somewhat, 0.6), 1e-15);
    LOTFI_EXPECT_NEAR(2 * 0.3 * 0.3, apply(hedge::extremely, 0.3), 1e-15);
    LOTFI_EXPECT_NEAR(1 - (2 * 0.4 * 0.4), apply(hedge::extremely, 0.6), 1e-15);
    LOTFI_EXPECT_NEAR(std::sqrt(0.15), apply(hedge::seldom, 0.3), 1e-15);
    LOTFI_EXPECT_NEAR(1 - std::sqrt(0.2), apply(hedge::seldom, 0.6), 1e-15);
    LOTFI_EXPECT(lotfi::hedge_from_name("seldom") == hedge::seldom);
    LOTFI_EXPECT(lotfi::name_of(hedge::not_) == "not");
}

LOTFI_TEST(unicode_identifiers_match_the_csharp_grammar)
{
    using lotfi::detail::is_identifier;
    LOTFI_EXPECT(is_identifier("service"));
    LOTFI_EXPECT(is_identifier("_x1"));
    LOTFI_EXPECT(is_identifier("obs\xC5\x82uga"));              // obsługa
    LOTFI_EXPECT(is_identifier("wy\xC5\x9Bmienita"));           // wyśmienita
    LOTFI_EXPECT(is_identifier("\xCE\xB1\xCE\xB2"));            // Greek alpha beta
    LOTFI_EXPECT(is_identifier("\xE6\xB8\xA9\xE5\xBA\xA6"));    // CJK
    LOTFI_EXPECT(is_identifier("x\xD9\xA3"));                   // Arabic-Indic digit three continues an identifier
    LOTFI_EXPECT(!is_identifier("\xD9\xA3x"));                  // but cannot start one
    LOTFI_EXPECT(!is_identifier("1x"));
    LOTFI_EXPECT(!is_identifier("a-b"));
    LOTFI_EXPECT(!is_identifier("a\xE2\x86\x92" "b"));          // arrow
    LOTFI_EXPECT(!is_identifier("a\xC2\xA0" "b"));              // no-break space
    LOTFI_EXPECT(!is_identifier("\xC5"));                       // truncated UTF-8
    LOTFI_EXPECT(!is_identifier(""));
    LOTFI_EXPECT(lotfi::detail::is_white_space(0xA0));
    LOTFI_EXPECT(lotfi::detail::is_white_space(0x3000));
    LOTFI_EXPECT_EQ(std::size_t{7}, lotfi::detail::code_point_count("obs\xC5\x82uga"));
    LOTFI_EXPECT(lotfi::detail::is_letter(0x1D400));            // mathematical bold capital A (supplementary plane)
}
