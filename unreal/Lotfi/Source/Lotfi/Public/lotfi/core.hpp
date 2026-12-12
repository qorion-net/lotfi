// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi
//
// core.hpp - shared vocabulary of the C++ runtime: results and errors, inference kinds, T-norms, S-norms, hedges,
// defuzzifiers, integration schemes, and locale-independent number parsing and formatting.
#ifndef LOTFI_CORE_HPP
#define LOTFI_CORE_HPP

// The runtime reproduces the C# reference bit for bit and relies on IEEE 754 semantics: NaN tests (a NaN input makes
// every output NaN), signed zeros, and no reassociation or contraction. Fast-math modes (MSVC /fp:fast, which Unreal
// Engine uses by default; GCC/Clang -ffast-math or -ffinite-math-only) silently change results, so they are refused.
// Compile with /fp:precise (Unreal: 'FPSemantics = FPSemanticsMode.Precise;' in the module's Build.cs) or, to accept
// results that differ from the reference, define LOTFI_ALLOW_FAST_MATH.
#if !defined(LOTFI_ALLOW_FAST_MATH)
#if (defined(_MSC_VER) && defined(_M_FP_FAST)) || defined(__FAST_MATH__)
#error "Lotfi needs precise floating-point math: compile with /fp:precise or without -ffast-math (Unreal: 'FPSemantics = FPSemanticsMode.Precise;' in the module's Build.cs), or define LOTFI_ALLOW_FAST_MATH to accept results that differ from the reference."
#endif
#if defined(__FINITE_MATH_ONLY__)
#if __FINITE_MATH_ONLY__
#error "Lotfi needs NaN and infinity support: compile without -ffinite-math-only, or define LOTFI_ALLOW_FAST_MATH to accept results that differ from the reference."
#endif
#endif
#endif

#include <cmath>
#include <cstddef>
#include <cstdint>
#include <cstdio>
#include <cstring>
#include <limits>
#include <optional>
#include <string>
#include <string_view>
#include <utility>

namespace lotfi
{
/// Why a model could not be read or compiled.
struct error_info
{
    /// Human-readable description. Rule errors span several lines: the message, the offending source line and a
    /// caret marker under the offending token.
    std::string message;

    /// 1-based line in the source text, or 0 when the problem is not tied to a line.
    int line = 0;

    /// 1-based column (in Unicode code points) in that line, or 0 when unknown.
    int column = 0;

    /// The message prefixed with its position, e.g. <c>line 12, column 9: unknown term 'hott' ...</c>.
    [[nodiscard]] std::string to_string() const
    {
        if (line <= 0)
        {
            return message;
        }

        std::string text = "line " + std::to_string(line);
        if (column > 0)
        {
            text += ", column " + std::to_string(column);
        }

        return text + ": " + message;
    }
};

/// Either a value or an <see cref="error_info"/>; the runtime reports problems through results, never exceptions.
template <class T>
class result
{
public:
    /// A successful result.
    result(T success) : value_(std::move(success)) // NOLINT(google-explicit-constructor): implicit by design
    {
    }

    /// A failed result.
    result(error_info failure) : error_(std::move(failure)) // NOLINT(google-explicit-constructor): implicit by design
    {
    }

    /// Whether the result holds a value.
    [[nodiscard]] bool has_value() const noexcept
    {
        return value_.has_value();
    }

    /// Whether the result holds a value.
    explicit operator bool() const noexcept
    {
        return value_.has_value();
    }

    /// The value; only valid when <c>has_value()</c> is true.
    [[nodiscard]] T& value() & noexcept
    {
        return *value_;
    }

    /// The value; only valid when <c>has_value()</c> is true.
    [[nodiscard]] const T& value() const& noexcept
    {
        return *value_;
    }

    /// The value, moved out; only valid when <c>has_value()</c> is true.
    [[nodiscard]] T&& value() && noexcept
    {
        return std::move(*value_);
    }

    /// The error; meaningful only when <c>has_value()</c> is false.
    [[nodiscard]] const error_info& error() const noexcept
    {
        return error_;
    }

private:
    std::optional<T> value_;
    error_info error_;
};

/// The inference method of a fuzzy system.
enum class system_kind : unsigned char
{
    /// Fuzzy consequents: implication, aggregation and an integral defuzzifier.
    mamdani,

    /// Takagi-Sugeno: constant or linear consequents combined by a weighted average or sum.
    sugeno,

    /// Monotonic consequents inverted at the rule activation, combined by a weighted average or sum.
    tsukamoto,
};

/// Triangular norms (fuzzy <c>and</c>, also used for implication), as defined by FuzzyLite 6.
enum class tnorm : unsigned char
{
    /// <c>min(a, b)</c>.
    minimum,
    /// <c>a * b</c>.
    algebraic_product,
    /// <c>max(0, a + b - 1)</c> (Lukasiewicz).
    bounded_difference,
    /// <c>min(a, b)</c> if <c>max(a, b) = 1</c>, otherwise 0.
    drastic_product,
    /// <c>a b / (2 - (a + b - a b))</c>.
    einstein_product,
    /// <c>a b / (a + b - a b)</c>, and 0 when <c>a + b = 0</c>.
    hamacher_product,
    /// <c>min(a, b)</c> if <c>a + b &gt; 1</c>, otherwise 0.
    nilpotent_minimum,
};

/// Triangular conorms (fuzzy <c>or</c>, also used for aggregation), as defined by FuzzyLite 6.
enum class snorm : unsigned char
{
    /// <c>max(a, b)</c>.
    maximum,
    /// <c>a + b - a b</c> (probabilistic or).
    algebraic_sum,
    /// <c>min(1, a + b)</c>.
    bounded_sum,
    /// <c>max(a, b)</c> if <c>min(a, b) = 0</c>, otherwise 1.
    drastic_sum,
    /// <c>(a + b) / (1 + a b)</c>.
    einstein_sum,
    /// <c>(a + b - 2 a b) / (1 - a b)</c>, and 1 when <c>a b = 1</c>.
    hamacher_sum,
    /// <c>max(a, b)</c> if <c>a + b &lt; 1</c>, otherwise 1.
    nilpotent_maximum,
    /// <c>(a + b) / max(1, a + b)</c>.
    normalized_sum,
    /// <c>a + b</c> (not bounded to 1).
    unbounded_sum,
};

/// Linguistic hedges, as defined by FuzzyLite 6. Several hedges apply right to left: <c>not very hot</c> is
/// <c>not(very(hot))</c>.
enum class hedge : unsigned char
{
    /// <c>not</c>: <c>1 - x</c>.
    not_,
    /// <c>very</c>: <c>x^2</c>.
    very,
    /// <c>somewhat</c>: <c>sqrt(x)</c>.
    somewhat,
    /// <c>extremely</c>: <c>2x^2</c> if <c>x &lt;= 0.5</c>, otherwise <c>1 - 2(1 - x)^2</c>.
    extremely,
    /// <c>seldom</c>: <c>sqrt(x / 2)</c> if <c>x &lt;= 0.5</c>, otherwise <c>1 - sqrt((1 - x) / 2)</c>.
    seldom,
};

/// Defuzzification methods. The first five are integral (Mamdani); the last two are weighted (Sugeno, Tsukamoto).
enum class defuzzifier_kind : unsigned char
{
    /// The x-coordinate of the centre of area.
    centroid,
    /// The x-coordinate that splits the area into two equal halves.
    bisector,
    /// The mean of the points where the set reaches its maximum.
    mean_of_maxima,
    /// The smallest point where the set reaches its maximum.
    smallest_of_maxima,
    /// The largest point where the set reaches its maximum.
    largest_of_maxima,
    /// <c>sum(w z) / sum(w)</c> over the fired consequents.
    weighted_average,
    /// <c>sum(w z)</c> over the fired consequents.
    weighted_sum,
};

/// Whether a defuzzifier is weighted (Sugeno, Tsukamoto) rather than integral (Mamdani).
[[nodiscard]] constexpr bool is_weighted(defuzzifier_kind kind) noexcept
{
    return kind == defuzzifier_kind::weighted_average || kind == defuzzifier_kind::weighted_sum;
}

/// How an integral defuzzifier represents and integrates the aggregated output set.
enum class integration_kind : unsigned char
{
    /// Exact when the output is exactly integrable. Otherwise every output term that is not piecewise-linear is
    /// replaced, when the system is compiled, by a deterministic adaptive interpolant (SPEC section 2.4: 64 uniform
    /// segments plus the term's characteristic points, bisected until the chord is within 2^-18 of the term's largest
    /// seed value at the quarter points, at most 4096 segments), and operators without an exact form fall back to
    /// <c>midpoint(1024)</c> sampling.
    automatic,

    /// Analytic integration of piecewise-linear sets; compiling fails unless the output is exactly integrable.
    exact,

    /// FuzzyLite-compatible sampling at <c>x_i = min + (i + 0.5) dx</c>, <c>dx = (max - min) / n</c>.
    midpoint,
};

/// An integration scheme: a kind and, for sampling, the number of samples.
struct integration
{
    /// The smallest number of samples of <c>midpoint</c>.
    static constexpr int min_resolution = 2;

    /// The largest number of samples of <c>midpoint</c>: the sampled pipeline tabulates every used term at that many
    /// points when the system is compiled.
    static constexpr int max_resolution = 1000000;

    /// The scheme.
    integration_kind kind = integration_kind::automatic;

    /// The number of samples of <c>midpoint</c> (from <c>min_resolution</c> to <c>max_resolution</c>; compiling a
    /// system fails otherwise); 1024 for <c>automatic</c> (the resolution of its <c>midpoint</c> fallback for operators
    /// without an exact form; its adaptive interpolants do not use it); 0 for <c>exact</c>.
    int resolution = 1024;

    /// Whether <paramref name="samples"/> is an integer from <c>min_resolution</c> to <c>max_resolution</c>.
    [[nodiscard]] static constexpr bool is_valid_resolution(double samples) noexcept
    {
        return samples >= min_resolution && samples <= max_resolution && static_cast<double>(static_cast<int>(samples)) == samples;
    }

    /// Exact when possible, otherwise a fine approximation (the default of the C# library).
    [[nodiscard]] static constexpr integration automatic() noexcept
    {
        return {integration_kind::automatic, 1024};
    }

    /// Analytic integration only.
    [[nodiscard]] static constexpr integration exact() noexcept
    {
        return {integration_kind::exact, 0};
    }

    /// FuzzyLite-compatible midpoint sampling with <paramref name="samples"/> samples, from <c>min_resolution</c> (2) to
    /// <c>max_resolution</c> (1 000 000); compiling a system with any other number fails.
    [[nodiscard]] static constexpr integration midpoint(int samples) noexcept
    {
        return {integration_kind::midpoint, samples};
    }

    /// Value equality.
    friend constexpr bool operator==(const integration& left, const integration& right) noexcept
    {
        return left.kind == right.kind && left.resolution == right.resolution;
    }

    /// Value inequality.
    friend constexpr bool operator!=(const integration& left, const integration& right) noexcept
    {
        return !(left == right);
    }
};

/// What an input variable does with a value outside its range.
enum class out_of_range_policy : unsigned char
{
    /// Clamp the value to the range (FuzzyLite <c>lock-range: true</c>).
    clamp,

    /// Use the value as is; membership functions are evaluated outside the range (<c>lock-range: false</c>).
    allow,

    /// Refuse the evaluation: <c>fuzzy_system::evaluate</c> returns false and every output is NaN (the C#
    /// <c>OutOfRangePolicy.Throw</c>, written to <c>.fll</c> as the directive <c># lotfi: out-of-range Throw</c>).
    reject,
};

namespace detail
{
/// Quiet NaN.
[[nodiscard]] constexpr double nan() noexcept
{
    return std::numeric_limits<double>::quiet_NaN();
}

/// Positive infinity.
[[nodiscard]] constexpr double infinity() noexcept
{
    return std::numeric_limits<double>::infinity();
}

/// Whether <paramref name="value"/> is NaN.
[[nodiscard]] inline bool is_nan(double value) noexcept
{
    return std::isnan(value);
}

/// Whether <paramref name="value"/> is neither infinite nor NaN.
[[nodiscard]] inline bool is_finite(double value) noexcept
{
    return std::isfinite(value);
}

/// The larger value with the exact semantics of .NET <c>Math.Max</c>: NaN propagates and <c>+0</c> beats <c>-0</c>.
[[nodiscard]] inline double max_of(double first, double second) noexcept
{
    if (first != second)
    {
        if (!is_nan(first))
        {
            return second < first ? first : second;
        }

        return first;
    }

    return std::signbit(second) ? first : second;
}

/// The smaller value with the exact semantics of .NET <c>Math.Min</c>: NaN propagates and <c>-0</c> beats <c>+0</c>.
[[nodiscard]] inline double min_of(double first, double second) noexcept
{
    if (first != second)
    {
        if (!is_nan(first))
        {
            return first < second ? first : second;
        }

        return first;
    }

    return std::signbit(first) ? first : second;
}

/// The IEEE 754 bit pattern of a double.
[[nodiscard]] inline std::uint64_t bits_of(double value) noexcept
{
    std::uint64_t bits = 0;
    std::memcpy(&bits, &value, sizeof bits);
    return bits;
}

/// The double with the given IEEE 754 bit pattern.
[[nodiscard]] inline double double_from_bits(std::uint64_t bits) noexcept
{
    double value = 0.0;
    std::memcpy(&value, &bits, sizeof value);
    return value;
}

/// <c>2^n</c> for <c>-1022 &lt;= n &lt;= 1023</c> (the normal powers of two), built from the bit pattern (the C#
/// <c>Binary.Pow2</c>).
[[nodiscard]] inline double pow2(int n) noexcept
{
    return double_from_bits(static_cast<std::uint64_t>(n + 1023) << 52U);
}

/// The binary exponent <c>floor(log2 x)</c> of a positive finite <paramref name="x"/>, subnormals included (the C#
/// <c>Binary.ILogB</c>).
[[nodiscard]] inline int binary_exponent(double x) noexcept
{
    const std::uint64_t bits = bits_of(x) & 0x7FFFFFFFFFFFFFFFULL;
    const int biased = static_cast<int>(bits >> 52U);
    if (biased != 0)
    {
        return biased - 1023;
    }

    // A subnormal is m 2^-1074 with 0 < m < 2^52: its exponent is the index of the top bit of m, minus 1074.
    int top = 0;
    while ((bits >> static_cast<unsigned>(top + 1)) != 0)
    {
        ++top;
    }

    return top - 1074;
}

/// <c>x 2^n</c> by multiplications with exact powers of two; exact whenever the result is normal (the C#
/// <c>Binary.ScaleB</c>, step for step, so both runtimes round identically).
[[nodiscard]] inline double scale_binary(double x, int n) noexcept
{
    while (n > 1023)
    {
        x *= pow2(1023);
        n -= 1023;
    }

    while (n < -1022)
    {
        x *= pow2(-1022);
        n += 1022;
    }

    return x * pow2(n);
}

/// ASCII-only lower-case conversion (locale-independent).
[[nodiscard]] constexpr char ascii_lower(char c) noexcept
{
    return c >= 'A' && c <= 'Z' ? static_cast<char>(c - 'A' + 'a') : c;
}

/// Case-insensitive ASCII comparison (locale-independent).
[[nodiscard]] constexpr bool equals_ascii_ignore_case(std::string_view text, std::string_view expected) noexcept
{
    if (text.size() != expected.size())
    {
        return false;
    }

    for (std::size_t i = 0; i < text.size(); ++i)
    {
        if (ascii_lower(text[i]) != ascii_lower(expected[i]))
        {
            return false;
        }
    }

    return true;
}

/// Whether <paramref name="c"/> is an ASCII decimal digit (locale-independent).
[[nodiscard]] constexpr bool is_ascii_digit(char c) noexcept
{
    return c >= '0' && c <= '9';
}

/// Arbitrary-precision decimal mantissa used by the correctly rounded slow path of <c>parse_double</c>
/// (the "simple decimal conversion" algorithm: binary shifts on a decimal digit string).
struct decimal_digits
{
    /// Enough digits for the exact decimal expansion of any double.
    static constexpr int capacity = 800;

    /// Digit values 0..9, most significant first.
    unsigned char digits[capacity] = {};

    /// Number of digits in use.
    int count = 0;

    /// Position of the decimal point: the value is <c>0.d0 d1 d2 ... * 10^point</c>.
    int point = 0;

    /// Whether non-zero digits were dropped beyond the capacity.
    bool truncated = false;
};

inline void trim_trailing_zeros(decimal_digits& number) noexcept
{
    while (number.count > 0 && number.digits[number.count - 1] == 0)
    {
        --number.count;
    }

    if (number.count == 0)
    {
        number.point = 0;
    }
}

/// Divides the number by <c>2^shift</c> (<c>shift &lt;= 60</c>).
inline void decimal_right_shift(decimal_digits& number, unsigned shift) noexcept
{
    int read = 0;
    int write = 0;
    std::uint64_t accumulator = 0;
    for (; (accumulator >> shift) == 0; ++read)
    {
        if (read >= number.count)
        {
            if (accumulator == 0)
            {
                number.count = 0;
                return;
            }

            while ((accumulator >> shift) == 0)
            {
                accumulator *= 10;
                ++read;
            }

            break;
        }

        accumulator = accumulator * 10 + static_cast<std::uint64_t>(number.digits[read]);
    }

    number.point -= read - 1;
    const std::uint64_t mask = (std::uint64_t{1} << shift) - 1;
    for (; read < number.count; ++read)
    {
        const auto digit = static_cast<unsigned char>(accumulator >> shift);
        accumulator &= mask;
        number.digits[write++] = digit;
        accumulator = accumulator * 10 + static_cast<std::uint64_t>(number.digits[read]);
    }

    while (accumulator > 0)
    {
        const auto digit = static_cast<unsigned char>(accumulator >> shift);
        accumulator &= mask;
        if (write < decimal_digits::capacity)
        {
            number.digits[write++] = digit;
        }
        else if (digit > 0)
        {
            number.truncated = true;
        }

        accumulator *= 10;
    }

    number.count = write;
    trim_trailing_zeros(number);
}

/// Multiplies the number by <c>2^shift</c> (<c>shift &lt;= 60</c>).
inline void decimal_left_shift(decimal_digits& number, unsigned shift) noexcept
{
    constexpr int room = decimal_digits::capacity + 20;
    unsigned char product[room];
    int write = room;
    std::uint64_t carry = 0;
    for (int read = number.count - 1; read >= 0; --read)
    {
        const std::uint64_t value = (static_cast<std::uint64_t>(number.digits[read]) << shift) + carry;
        carry = value / 10;
        product[--write] = static_cast<unsigned char>(value % 10);
    }

    while (carry > 0)
    {
        product[--write] = static_cast<unsigned char>(carry % 10);
        carry /= 10;
    }

    const int produced = room - write;
    number.point += produced - number.count;
    const int kept = produced < decimal_digits::capacity ? produced : decimal_digits::capacity;
    for (int i = 0; i < kept; ++i)
    {
        number.digits[i] = product[write + i];
    }

    for (int i = kept; i < produced; ++i)
    {
        if (product[write + i] != 0)
        {
            number.truncated = true;
        }
    }

    number.count = kept;
    trim_trailing_zeros(number);
}

/// Multiplies the number by <c>2^shift</c> (negative: divides).
inline void decimal_shift(decimal_digits& number, int shift) noexcept
{
    constexpr int max_shift = 60;
    if (number.count == 0)
    {
        return;
    }

    if (shift > 0)
    {
        for (; shift > max_shift; shift -= max_shift)
        {
            decimal_left_shift(number, max_shift);
        }

        decimal_left_shift(number, static_cast<unsigned>(shift));
    }
    else if (shift < 0)
    {
        for (; shift < -max_shift; shift += max_shift)
        {
            decimal_right_shift(number, max_shift);
        }

        decimal_right_shift(number, static_cast<unsigned>(-shift));
    }
}

/// Whether rounding the number to <paramref name="digits"/> integer digits rounds up (ties to even).
[[nodiscard]] inline bool decimal_rounds_up(const decimal_digits& number, int digits) noexcept
{
    if (digits < 0 || digits >= number.count)
    {
        return false;
    }

    if (number.digits[digits] == 5 && digits + 1 == number.count)
    {
        if (number.truncated)
        {
            return true;
        }

        return digits > 0 && number.digits[digits - 1] % 2 == 1;
    }

    return number.digits[digits] >= 5;
}

/// The number rounded to an integer (ties to even); the number must be below <c>2^64</c>.
[[nodiscard]] inline std::uint64_t decimal_rounded_integer(const decimal_digits& number) noexcept
{
    if (number.point > 20)
    {
        return ~std::uint64_t{0};
    }

    std::uint64_t integer = 0;
    int i = 0;
    for (; i < number.point && i < number.count; ++i)
    {
        integer = integer * 10 + static_cast<std::uint64_t>(number.digits[i]);
    }

    for (; i < number.point; ++i)
    {
        integer *= 10;
    }

    if (decimal_rounds_up(number, number.point))
    {
        ++integer;
    }

    return integer;
}

/// The correctly rounded double nearest to the decimal number (consumes <paramref name="number"/>).
[[nodiscard]] inline double decimal_to_double(decimal_digits& number, bool negative) noexcept
{
    constexpr int mantissa_bits = 52;
    constexpr int exponent_bits = 11;
    constexpr int bias = -1023;
    constexpr int max_biased = (1 << exponent_bits) - 1;
    constexpr int powers[] = {1, 3, 6, 9, 13, 16, 19, 23, 26};

    std::uint64_t mantissa = 0;
    int exponent = bias;
    bool overflow = false;
    if (number.count != 0 && number.point > 310)
    {
        overflow = true;
    }
    else if (number.count != 0 && number.point >= -330)
    {
        exponent = 0;
        while (number.point > 0)
        {
            const int step = number.point >= 9 ? 27 : powers[number.point];
            decimal_shift(number, -step);
            exponent += step;
        }

        while (number.point < 0 || (number.point == 0 && number.digits[0] < 5))
        {
            const int step = -number.point >= 9 ? 27 : powers[-number.point];
            decimal_shift(number, step);
            exponent -= step;
        }

        // The number is in [0.5, 1); doubles are normalised to [1, 2).
        --exponent;
        if (exponent < bias + 1)
        {
            const int step = bias + 1 - exponent;
            decimal_shift(number, -step);
            exponent += step;
        }

        if (exponent - bias >= max_biased)
        {
            overflow = true;
        }
        else
        {
            decimal_shift(number, 1 + mantissa_bits);
            mantissa = decimal_rounded_integer(number);
            if (mantissa == (std::uint64_t{2} << mantissa_bits))
            {
                mantissa >>= 1;
                ++exponent;
                if (exponent - bias >= max_biased)
                {
                    overflow = true;
                }
            }

            if ((mantissa & (std::uint64_t{1} << mantissa_bits)) == 0)
            {
                exponent = bias;
            }
        }
    }

    if (overflow)
    {
        return negative ? -infinity() : infinity();
    }

    std::uint64_t bits = mantissa & ((std::uint64_t{1} << mantissa_bits) - 1);
    bits |= static_cast<std::uint64_t>(static_cast<unsigned>(exponent - bias) & static_cast<unsigned>(max_biased)) << mantissa_bits;
    if (negative)
    {
        bits |= std::uint64_t{1} << 63;
    }

    double value = 0.0;
    std::memcpy(&value, &bits, sizeof value);
    return value;
}

/// Parses a whole string as a decimal floating-point number, independently of the C locale and correctly rounded.
/// Accepts <c>[+-]digits[.digits][(e|E)[+-]digits]</c> (digits may also start after the point) and, ignoring case,
/// <c>[+-]inf</c>, <c>[+-]infinity</c> and <c>nan</c>. Returns false (leaving <paramref name="value"/> unchanged) for
/// anything else, including surrounding whitespace.
[[nodiscard]] inline bool parse_double(std::string_view text, double& value) noexcept
{
    std::size_t i = 0;
    bool negative = false;
    if (i < text.size() && (text[i] == '+' || text[i] == '-'))
    {
        negative = text[i] == '-';
        ++i;
    }

    const std::string_view rest = text.substr(i);
    if (equals_ascii_ignore_case(rest, "inf") || equals_ascii_ignore_case(rest, "infinity"))
    {
        value = negative ? -infinity() : infinity();
        return true;
    }

    if (equals_ascii_ignore_case(rest, "nan"))
    {
        value = nan();
        return true;
    }

    decimal_digits number;
    bool digits_seen = false;
    bool point_seen = false;
    for (; i < text.size(); ++i)
    {
        const char c = text[i];
        if (c == '.')
        {
            if (point_seen)
            {
                return false;
            }

            point_seen = true;
            number.point = number.count;
            continue;
        }

        if (!is_ascii_digit(c))
        {
            break;
        }

        digits_seen = true;
        if (c == '0' && number.count == 0)
        {
            --number.point;
            continue;
        }

        if (number.count < decimal_digits::capacity)
        {
            number.digits[number.count++] = static_cast<unsigned char>(c - '0');
        }
        else if (c != '0')
        {
            number.truncated = true;
        }
    }

    if (!digits_seen)
    {
        return false;
    }

    if (!point_seen)
    {
        number.point = number.count;
    }

    if (i < text.size() && (text[i] == 'e' || text[i] == 'E'))
    {
        ++i;
        bool negative_exponent = false;
        if (i < text.size() && (text[i] == '+' || text[i] == '-'))
        {
            negative_exponent = text[i] == '-';
            ++i;
        }

        if (i >= text.size() || !is_ascii_digit(text[i]))
        {
            return false;
        }

        int exponent = 0;
        for (; i < text.size() && is_ascii_digit(text[i]); ++i)
        {
            if (exponent < 100000)
            {
                exponent = exponent * 10 + (text[i] - '0');
            }
        }

        number.point += negative_exponent ? -exponent : exponent;
    }

    if (i != text.size())
    {
        return false;
    }

    trim_trailing_zeros(number);
    if (number.count == 0)
    {
        value = negative ? -0.0 : 0.0;
        return true;
    }

    // Clinger's fast path: an exact integer mantissa times an exact power of ten rounds once, correctly.
    if (!number.truncated && number.count <= 19)
    {
        std::uint64_t mantissa = 0;
        for (int d = 0; d < number.count; ++d)
        {
            mantissa = mantissa * 10 + static_cast<std::uint64_t>(number.digits[d]);
        }

        const int power = number.point - number.count;
        if (mantissa <= (std::uint64_t{1} << 53) && power >= -22 && power <= 22)
        {
            constexpr double exact_powers[] = {1e0,  1e1,  1e2,  1e3,  1e4,  1e5,  1e6,  1e7,  1e8,  1e9,  1e10, 1e11,
                                               1e12, 1e13, 1e14, 1e15, 1e16, 1e17, 1e18, 1e19, 1e20, 1e21, 1e22};
            const auto significand = static_cast<double>(mantissa);
            const double magnitude = power >= 0 ? significand * exact_powers[power] : significand / exact_powers[-power];
            value = negative ? -magnitude : magnitude;
            return true;
        }
    }

    value = decimal_to_double(number, negative);
    return true;
}

/// Formats a number for messages: the shortest of 15-17 significant digits that reads back exactly, with a '.'
/// decimal separator whatever the C locale; infinities and NaN use FuzzyLite spelling (<c>inf</c>, <c>-inf</c>,
/// <c>nan</c>).
[[nodiscard]] inline std::string format_number(double value)
{
    if (is_nan(value))
    {
        return "nan";
    }

    if (std::isinf(value))
    {
        return value > 0 ? "inf" : "-inf";
    }

    std::string text;
    for (int precision = 15; precision <= 17; ++precision)
    {
        char buffer[64];
        const int written = std::snprintf(buffer, sizeof buffer, "%.*g", precision, value);
        text.clear();
        for (int k = 0; k < written && k < static_cast<int>(sizeof buffer); ++k)
        {
            const char c = buffer[k];
            if (is_ascii_digit(c) || c == '-' || c == '+' || c == 'e' || c == 'E')
            {
                text += c;
            }
            else if (text.empty() || text.back() != '.')
            {
                // The locale's decimal separator (possibly several bytes) becomes '.'.
                text += '.';
            }
        }

        double parsed = 0.0;
        if (parse_double(text, parsed) && parsed == value)
        {
            break;
        }
    }

    return text;
}
} // namespace detail

/// Parses a decimal number independently of the C locale (correctly rounded). Accepts <c>nan</c>, <c>inf</c> and
/// <c>-inf</c> (any case); returns nothing for invalid text.
[[nodiscard]] inline std::optional<double> parse_number(std::string_view text) noexcept
{
    double value = 0.0;
    if (!detail::parse_double(text, value))
    {
        return std::nullopt;
    }

    return value;
}

/// Computes a T-norm of two membership degrees.
[[nodiscard]] inline double compute(tnorm norm, double a, double b) noexcept
{
    switch (norm)
    {
    case tnorm::minimum:
        return detail::min_of(a, b);
    case tnorm::algebraic_product:
        return a * b;
    case tnorm::bounded_difference:
        return detail::max_of(0.0, a + b - 1.0);
    case tnorm::drastic_product:
        return detail::max_of(a, b) == 1.0 ? detail::min_of(a, b) : 0.0;
    case tnorm::einstein_product:
        return a * b / (2.0 - (a + b - (a * b)));
    case tnorm::hamacher_product:
        return a + b != 0.0 ? a * b / (a + b - (a * b)) : 0.0;
    case tnorm::nilpotent_minimum:
        return a + b > 1.0 ? detail::min_of(a, b) : 0.0;
    }

    return detail::nan();
}

/// Computes an S-norm of two membership degrees.
[[nodiscard]] inline double compute(snorm norm, double a, double b) noexcept
{
    switch (norm)
    {
    case snorm::maximum:
        return detail::max_of(a, b);
    case snorm::algebraic_sum:
        return a + b - (a * b);
    case snorm::bounded_sum:
        return detail::min_of(1.0, a + b);
    case snorm::drastic_sum:
        return detail::min_of(a, b) == 0.0 ? detail::max_of(a, b) : 1.0;
    case snorm::einstein_sum:
        return (a + b) / (1.0 + (a * b));
    case snorm::hamacher_sum:
        return a * b != 1.0 ? (a + b - (2.0 * a * b)) / (1.0 - (a * b)) : 1.0;
    case snorm::nilpotent_maximum:
        return a + b < 1.0 ? detail::max_of(a, b) : 1.0;
    case snorm::normalized_sum:
        return (a + b) / detail::max_of(1.0, a + b);
    case snorm::unbounded_sum:
        return a + b;
    }

    return detail::nan();
}

/// Applies a hedge to a membership degree.
[[nodiscard]] inline double apply(hedge modifier, double degree) noexcept
{
    switch (modifier)
    {
    case hedge::not_:
        return 1.0 - degree;
    case hedge::very:
        return degree * degree;
    case hedge::somewhat:
        return std::sqrt(degree);
    case hedge::extremely:
        return degree <= 0.5 ? 2.0 * degree * degree : 1.0 - (2.0 * (1.0 - degree) * (1.0 - degree));
    case hedge::seldom:
        return degree <= 0.5 ? std::sqrt(0.5 * degree) : 1.0 - std::sqrt(0.5 * (1.0 - degree));
    }

    return detail::nan();
}

/// The FuzzyLite class name of a T-norm (e.g. <c>AlgebraicProduct</c>).
[[nodiscard]] constexpr std::string_view name_of(tnorm norm) noexcept
{
    switch (norm)
    {
    case tnorm::minimum:
        return "Minimum";
    case tnorm::algebraic_product:
        return "AlgebraicProduct";
    case tnorm::bounded_difference:
        return "BoundedDifference";
    case tnorm::drastic_product:
        return "DrasticProduct";
    case tnorm::einstein_product:
        return "EinsteinProduct";
    case tnorm::hamacher_product:
        return "HamacherProduct";
    case tnorm::nilpotent_minimum:
        return "NilpotentMinimum";
    }

    return {};
}

/// The FuzzyLite class name of an S-norm (e.g. <c>AlgebraicSum</c>).
[[nodiscard]] constexpr std::string_view name_of(snorm norm) noexcept
{
    switch (norm)
    {
    case snorm::maximum:
        return "Maximum";
    case snorm::algebraic_sum:
        return "AlgebraicSum";
    case snorm::bounded_sum:
        return "BoundedSum";
    case snorm::drastic_sum:
        return "DrasticSum";
    case snorm::einstein_sum:
        return "EinsteinSum";
    case snorm::hamacher_sum:
        return "HamacherSum";
    case snorm::nilpotent_maximum:
        return "NilpotentMaximum";
    case snorm::normalized_sum:
        return "NormalizedSum";
    case snorm::unbounded_sum:
        return "UnboundedSum";
    }

    return {};
}

/// The rule-language word of a hedge (e.g. <c>very</c>).
[[nodiscard]] constexpr std::string_view name_of(hedge modifier) noexcept
{
    switch (modifier)
    {
    case hedge::not_:
        return "not";
    case hedge::very:
        return "very";
    case hedge::somewhat:
        return "somewhat";
    case hedge::extremely:
        return "extremely";
    case hedge::seldom:
        return "seldom";
    }

    return {};
}

/// The FuzzyLite class name of a defuzzifier (e.g. <c>MeanOfMaximum</c>).
[[nodiscard]] constexpr std::string_view name_of(defuzzifier_kind kind) noexcept
{
    switch (kind)
    {
    case defuzzifier_kind::centroid:
        return "Centroid";
    case defuzzifier_kind::bisector:
        return "Bisector";
    case defuzzifier_kind::mean_of_maxima:
        return "MeanOfMaximum";
    case defuzzifier_kind::smallest_of_maxima:
        return "SmallestOfMaximum";
    case defuzzifier_kind::largest_of_maxima:
        return "LargestOfMaximum";
    case defuzzifier_kind::weighted_average:
        return "WeightedAverage";
    case defuzzifier_kind::weighted_sum:
        return "WeightedSum";
    }

    return {};
}

/// The name of an inference method (<c>Mamdani</c>, <c>Sugeno</c>, <c>Tsukamoto</c>).
[[nodiscard]] constexpr std::string_view name_of(system_kind kind) noexcept
{
    switch (kind)
    {
    case system_kind::mamdani:
        return "Mamdani";
    case system_kind::sugeno:
        return "Sugeno";
    case system_kind::tsukamoto:
        return "Tsukamoto";
    }

    return {};
}

/// Finds a T-norm by its FuzzyLite class name (case-sensitive).
[[nodiscard]] constexpr std::optional<tnorm> tnorm_from_name(std::string_view text) noexcept
{
    constexpr tnorm all[] = {tnorm::minimum,          tnorm::algebraic_product, tnorm::bounded_difference, tnorm::drastic_product,
                             tnorm::einstein_product, tnorm::hamacher_product,  tnorm::nilpotent_minimum};
    for (const tnorm candidate : all)
    {
        if (name_of(candidate) == text)
        {
            return candidate;
        }
    }

    return std::nullopt;
}

/// Finds an S-norm by its FuzzyLite class name (case-sensitive).
[[nodiscard]] constexpr std::optional<snorm> snorm_from_name(std::string_view text) noexcept
{
    constexpr snorm all[] = {snorm::maximum,     snorm::algebraic_sum,     snorm::bounded_sum,    snorm::drastic_sum,  snorm::einstein_sum,
                             snorm::hamacher_sum, snorm::nilpotent_maximum, snorm::normalized_sum, snorm::unbounded_sum};
    for (const snorm candidate : all)
    {
        if (name_of(candidate) == text)
        {
            return candidate;
        }
    }

    return std::nullopt;
}

/// Finds a built-in hedge by its rule-language word (case-sensitive).
[[nodiscard]] constexpr std::optional<hedge> hedge_from_name(std::string_view text) noexcept
{
    constexpr hedge all[] = {hedge::not_, hedge::very, hedge::somewhat, hedge::extremely, hedge::seldom};
    for (const hedge candidate : all)
    {
        if (name_of(candidate) == text)
        {
            return candidate;
        }
    }

    return std::nullopt;
}

/// Finds a defuzzifier by its FuzzyLite class name (case-sensitive).
[[nodiscard]] constexpr std::optional<defuzzifier_kind> defuzzifier_from_name(std::string_view text) noexcept
{
    constexpr defuzzifier_kind all[] = {defuzzifier_kind::centroid,          defuzzifier_kind::bisector,
                                        defuzzifier_kind::mean_of_maxima,    defuzzifier_kind::smallest_of_maxima,
                                        defuzzifier_kind::largest_of_maxima, defuzzifier_kind::weighted_average,
                                        defuzzifier_kind::weighted_sum};
    for (const defuzzifier_kind candidate : all)
    {
        if (name_of(candidate) == text)
        {
            return candidate;
        }
    }

    return std::nullopt;
}
} // namespace lotfi

#endif // LOTFI_CORE_HPP
