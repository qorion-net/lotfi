using System;
using System.Globalization;

namespace Lotfi.Internal;

/// <summary>Culture-invariant number formatting used in messages, rule text and reports.</summary>
internal static class Format
{
    /// <summary>Shortest round-trippable invariant representation; infinities and NaN use FuzzyLite spelling.</summary>
    public static string Number(double value)
    {
        if (double.IsNaN(value))
        {
            return "nan";
        }

        if (double.IsPositiveInfinity(value))
        {
            return "inf";
        }

        if (double.IsNegativeInfinity(value))
        {
            return "-inf";
        }

        return RoundTrip(value);
    }

    /// <summary>
    /// The <c>"R"</c> representation of a finite value when it parses back to the same bits — always on .NET Core 3.0
    /// and later, where it is the shortest round-trip form — otherwise <c>"G17"</c>, which always round-trips (some
    /// runtimes that consume the netstandard2.1 build, such as Mono or IL2CPP, do not guarantee it for <c>"R"</c>).
    /// </summary>
    public static string RoundTrip(double value) => Choose(value, value.ToString("R", CultureInfo.InvariantCulture));

    /// <summary>Keeps <paramref name="candidate"/> when it reads back as <paramref name="value"/>, else falls back to G17.</summary>
    internal static string Choose(double value, string candidate) =>
        double.TryParse(candidate, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)
            && BitConverter.DoubleToInt64Bits(parsed) == BitConverter.DoubleToInt64Bits(value)
            ? candidate
            : value.ToString("G17", CultureInfo.InvariantCulture);

    /// <summary>Compact invariant representation with up to six decimals, for human-readable reports.</summary>
    public static string Short(double value)
    {
        if (!double.IsFinite(value))
        {
            return Number(value);
        }

        return value.ToString("0.######", CultureInfo.InvariantCulture);
    }
}
