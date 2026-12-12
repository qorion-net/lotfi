// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi
//
// unicode.hpp - UTF-8 decoding and the identifier grammar of the rule language: an identifier starts with a letter or
// '_' and continues with letters, decimal digits or '_' (Unicode categories L* and Nd, like the C# implementation).
#ifndef LOTFI_UNICODE_HPP
#define LOTFI_UNICODE_HPP

#include <cstddef>
#include <cstdint>
#include <string_view>

#include "unicode_data.hpp"

namespace lotfi
{
namespace detail
{
/// One decoded code point and the number of bytes it occupies.
struct code_point
{
    /// The scalar value; U+FFFD for an invalid sequence.
    std::uint32_t value = 0;

    /// Bytes consumed (at least 1, so a scan always advances).
    std::size_t length = 1;
};

/// Decodes the UTF-8 sequence starting at <c>text[index]</c> (which must be in range). Invalid, overlong or truncated
/// sequences and encoded surrogates decode to U+FFFD with a length of one byte.
[[nodiscard]] inline code_point decode_utf8(std::string_view text, std::size_t index) noexcept
{
    constexpr std::uint32_t replacement = 0xFFFD;
    const auto lead = static_cast<unsigned char>(text[index]);
    if (lead < 0x80)
    {
        return {lead, 1};
    }

    std::size_t length = 0;
    std::uint32_t value = 0;
    std::uint32_t minimum = 0;
    if ((lead & 0xE0) == 0xC0)
    {
        length = 2;
        value = lead & 0x1Fu;
        minimum = 0x80;
    }
    else if ((lead & 0xF0) == 0xE0)
    {
        length = 3;
        value = lead & 0x0Fu;
        minimum = 0x800;
    }
    else if ((lead & 0xF8) == 0xF0)
    {
        length = 4;
        value = lead & 0x07u;
        minimum = 0x10000;
    }
    else
    {
        return {replacement, 1};
    }

    if (index + length > text.size())
    {
        return {replacement, 1};
    }

    for (std::size_t k = 1; k < length; ++k)
    {
        const auto next = static_cast<unsigned char>(text[index + k]);
        if ((next & 0xC0) != 0x80)
        {
            return {replacement, 1};
        }

        value = (value << 6) | (next & 0x3Fu);
    }

    if (value < minimum || value > 0x10FFFF || (value >= 0xD800 && value <= 0xDFFF))
    {
        return {replacement, 1};
    }

    return {value, length};
}

/// Whether <paramref name="value"/> lies in one of the inclusive <c>[first, last]</c> pairs of a sorted table.
template <std::size_t Size>
[[nodiscard]] bool in_ranges(const std::uint32_t (&ranges)[Size], std::uint32_t value) noexcept
{
    static_assert(Size % 2 == 0, "ranges are pairs");
    std::size_t low = 0;
    std::size_t high = Size / 2;
    while (low < high)
    {
        const std::size_t middle = low + (high - low) / 2;
        if (ranges[2 * middle + 1] < value)
        {
            low = middle + 1;
        }
        else
        {
            high = middle;
        }
    }

    return low < Size / 2 && ranges[2 * low] <= value;
}

/// Unicode letter (categories Lu, Ll, Lt, Lm, Lo), like .NET <c>char.IsLetter</c>.
[[nodiscard]] inline bool is_letter(std::uint32_t value) noexcept
{
    if (value < 0x80)
    {
        return (value >= 'a' && value <= 'z') || (value >= 'A' && value <= 'Z');
    }

    return in_ranges(letter_ranges, value);
}

/// Unicode decimal digit (category Nd), like .NET <c>char.IsDigit</c>.
[[nodiscard]] inline bool is_decimal_digit(std::uint32_t value) noexcept
{
    if (value < 0x80)
    {
        return value >= '0' && value <= '9';
    }

    return in_ranges(decimal_digit_ranges, value);
}

/// White space as defined by .NET <c>char.IsWhiteSpace</c>.
[[nodiscard]] constexpr bool is_white_space(std::uint32_t value) noexcept
{
    return (value >= 0x09 && value <= 0x0D) || value == 0x20 || value == 0x85 || value == 0xA0 || value == 0x1680
        || (value >= 0x2000 && value <= 0x200A) || value == 0x2028 || value == 0x2029 || value == 0x202F || value == 0x205F
        || value == 0x3000;
}

/// Whether a code point may start an identifier (a letter or '_').
[[nodiscard]] inline bool is_identifier_start(std::uint32_t value) noexcept
{
    return value == '_' || is_letter(value);
}

/// Whether a code point may continue an identifier (a letter, a decimal digit or '_').
[[nodiscard]] inline bool is_identifier_part(std::uint32_t value) noexcept
{
    return value == '_' || is_letter(value) || is_decimal_digit(value);
}

/// Whether the whole text is one identifier.
[[nodiscard]] inline bool is_identifier(std::string_view text) noexcept
{
    if (text.empty())
    {
        return false;
    }

    std::size_t index = 0;
    bool first = true;
    while (index < text.size())
    {
        const code_point decoded = decode_utf8(text, index);
        if (first ? !is_identifier_start(decoded.value) : !is_identifier_part(decoded.value))
        {
            return false;
        }

        first = false;
        index += decoded.length;
    }

    return true;
}

/// The number of code points in a UTF-8 text (invalid bytes count as one each).
[[nodiscard]] inline std::size_t code_point_count(std::string_view text) noexcept
{
    std::size_t count = 0;
    for (std::size_t index = 0; index < text.size(); index += decode_utf8(text, index).length)
    {
        ++count;
    }

    return count;
}
} // namespace detail
} // namespace lotfi

#endif // LOTFI_UNICODE_HPP
