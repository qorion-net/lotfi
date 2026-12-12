// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi
//
// framework.hpp - a deliberately tiny test harness (registration, checks, summary) so the C++ tests need nothing but
// the standard library.
#ifndef LOTFI_TESTS_FRAMEWORK_HPP
#define LOTFI_TESTS_FRAMEWORK_HPP

#include <cmath>
#include <cstdio>
#include <string>
#include <string_view>
#include <vector>

namespace lotfi_test
{
/// A registered test.
struct test_case
{
    const char* name;
    void (*body)();
};

/// All registered tests, in registration order.
inline std::vector<test_case>& registry()
{
    static std::vector<test_case> tests;
    return tests;
}

/// Registers a test at static-initialisation time.
struct registrar
{
    registrar(const char* name, void (*body)())
    {
        registry().push_back({name, body});
    }
};

/// Failures recorded by the running test.
inline int& failures()
{
    static int count = 0;
    return count;
}

/// Options shared by the tests (set by main).
struct settings
{
    /// The conformance folder (holds models/ and golden/).
    std::string conformance_directory;
};

inline settings& options()
{
    static settings values;
    return values;
}

/// Records a failure with its source position.
inline void report_failure(const char* file, int line, const std::string& message)
{
    ++failures();
    std::fprintf(stderr, "    FAILED %s:%d: %s\n", file, line, message.c_str());
}

/// Formats a double with full precision for messages.
inline std::string show(double value)
{
    char buffer[64];
    std::snprintf(buffer, sizeof buffer, "%.17g", value);
    return buffer;
}

/// Whether two doubles agree within an absolute tolerance (NaN matches NaN only).
inline bool near(double expected, double actual, double tolerance)
{
    if (std::isnan(expected) || std::isnan(actual))
    {
        return std::isnan(expected) && std::isnan(actual);
    }

    if (std::isinf(expected) || std::isinf(actual))
    {
        return expected == actual;
    }

    return std::fabs(expected - actual) <= tolerance;
}
} // namespace lotfi_test

/// Defines and registers a test function.
#define LOTFI_TEST(name)                                                                                                                             \
    static void name();                                                                                                                               \
    static const ::lotfi_test::registrar name##_registrar(#name, &name);                                                                             \
    static void name()

/// Records a failure unless the condition holds.
#define LOTFI_EXPECT(condition)                                                                                                                      \
    do                                                                                                                                                \
    {                                                                                                                                                 \
        if (!(condition))                                                                                                                             \
        {                                                                                                                                             \
            ::lotfi_test::report_failure(__FILE__, __LINE__, "expected " #condition);                                                                 \
        }                                                                                                                                             \
    } while (false)

/// Records a failure unless |expected - actual| <= tolerance (NaN matches NaN).
#define LOTFI_EXPECT_NEAR(expected, actual, tolerance)                                                                                               \
    do                                                                                                                                                \
    {                                                                                                                                                 \
        const double lotfi_expected_value = (expected);                                                                                               \
        const double lotfi_actual_value = (actual);                                                                                                   \
        if (!::lotfi_test::near(lotfi_expected_value, lotfi_actual_value, (tolerance)))                                                              \
        {                                                                                                                                             \
            ::lotfi_test::report_failure(__FILE__, __LINE__,                                                                                          \
                                         std::string(#actual " = ") + ::lotfi_test::show(lotfi_actual_value) + ", expected "                          \
                                             + ::lotfi_test::show(lotfi_expected_value) + " +- " + ::lotfi_test::show(tolerance));                    \
        }                                                                                                                                             \
    } while (false)

/// Records a failure unless the two values compare equal with ==.
#define LOTFI_EXPECT_EQ(expected, actual)                                                                                                            \
    do                                                                                                                                                \
    {                                                                                                                                                 \
        if (!((expected) == (actual)))                                                                                                                \
        {                                                                                                                                             \
            ::lotfi_test::report_failure(__FILE__, __LINE__, "expected " #actual " == " #expected);                                                   \
        }                                                                                                                                             \
    } while (false)

/// Records a failure unless the string equals the expected text (both shown on failure).
#define LOTFI_EXPECT_TEXT(expected, actual)                                                                                                          \
    do                                                                                                                                                \
    {                                                                                                                                                 \
        const std::string lotfi_expected_text(expected);                                                                                              \
        const std::string lotfi_actual_text(actual);                                                                                                  \
        if (lotfi_expected_text != lotfi_actual_text)                                                                                                 \
        {                                                                                                                                             \
            ::lotfi_test::report_failure(__FILE__, __LINE__, "text mismatch\n      actual:   [" + lotfi_actual_text + "]\n      expected: ["       \
                                                                 + lotfi_expected_text + "]");                                                        \
        }                                                                                                                                             \
    } while (false)

/// Records a failure unless the text contains the fragment.
#define LOTFI_EXPECT_CONTAINS(fragment, actual)                                                                                                      \
    do                                                                                                                                                \
    {                                                                                                                                                 \
        const std::string lotfi_actual_text(actual);                                                                                                  \
        if (lotfi_actual_text.find(fragment) == std::string::npos)                                                                                    \
        {                                                                                                                                             \
            ::lotfi_test::report_failure(__FILE__, __LINE__, std::string("expected to find [") + (fragment) + "] in [" + lotfi_actual_text + "]");     \
        }                                                                                                                                             \
    } while (false)

#endif // LOTFI_TESTS_FRAMEWORK_HPP
