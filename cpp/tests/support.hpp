// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi
//
// support.hpp - shared helpers and models for the C++ tests.
#ifndef LOTFI_TESTS_SUPPORT_HPP
#define LOTFI_TESTS_SUPPORT_HPP

#include <fstream>
#include <optional>
#include <sstream>
#include <string>
#include <utility>

#include <lotfi/lotfi.hpp>

#include "framework.hpp"

namespace lotfi_test
{
/// Reads a whole file (binary); returns false when it cannot be opened.
inline bool read_file(const std::string& path, std::string& text)
{
    std::ifstream stream(path, std::ios::binary);
    if (!stream)
    {
        return false;
    }

    std::ostringstream buffer;
    buffer << stream.rdbuf();
    text = buffer.str();
    return true;
}

/// The text with the first occurrence of <paramref name="from"/> replaced (a failure is recorded when it is missing).
inline std::string replaced(std::string text, const std::string& from, const std::string& to)
{
    const std::size_t at = text.find(from);
    if (at == std::string::npos)
    {
        report_failure(__FILE__, __LINE__, "test setup: '" + from + "' not found");
        return text;
    }

    return text.replace(at, from.size(), to);
}

/// Loads a model and records a failure (with the reader's message) when it does not load.
inline std::optional<lotfi::fuzzy_system> load(const std::string& text, const lotfi::fll_read_options& options = {})
{
    auto loaded = lotfi::read_fll(text, options);
    if (!loaded)
    {
        report_failure(__FILE__, __LINE__, "the model did not load: " + loaded.error().to_string());
        return std::nullopt;
    }

    return std::move(loaded).value();
}

/// The quick-start tipper of SPEC section 2.1 as a .fll model.
inline std::string tipper_fll(const std::string& defuzzifier = "Centroid")
{
    return "Engine: tipper\n"
           "InputVariable: service\n"
           "  range: 0 10\n"
           "  term: poor Gaussian 0 1.5\n"
           "  term: good Gaussian 5 1.5\n"
           "  term: excellent Gaussian 10 1.5\n"
           "InputVariable: food\n"
           "  range: 0 10\n"
           "  term: rancid Trapezoid 0 0 1 3\n"
           "  term: delicious Trapezoid 7 9 10 10\n"
           "OutputVariable: tip\n"
           "  range: 0 30\n"
           "  aggregation: Maximum\n"
           "  defuzzifier: "
        + defuzzifier
        + "\n"
          "  default: nan\n"
          "  term: cheap Triangle 0 5 10\n"
          "  term: average Triangle 10 15 20\n"
          "  term: generous Triangle 20 25 30\n"
          "RuleBlock: rules\n"
          "  conjunction: Minimum\n"
          "  disjunction: Maximum\n"
          "  implication: Minimum\n"
          "  activation: General\n"
          "  rule: if service is poor or food is rancid then tip is cheap\n"
          "  rule: if service is good then tip is average\n"
          "  rule: if service is excellent or food is delicious then tip is generous\n";
}
} // namespace lotfi_test

#endif // LOTFI_TESTS_SUPPORT_HPP
