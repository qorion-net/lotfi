using System;
using System.Globalization;

namespace Lotfi.Unity.Editor.ModelEditor
{
    /// <summary>
    /// Numbers as the <c>.fll</c> format spells them, independent of the machine's culture: what the editor shows in its
    /// fields and writes into the text it validates. Mirrors the library's reader and writer (shortest round-trip form,
    /// <c>nan</c>, <c>inf</c>, <c>-inf</c>; a decimal point, never a comma).
    /// </summary>
    internal static class ModelNumber
    {
        private const NumberStyles Style = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent;

        /// <summary>The shortest invariant text that reads back as exactly <paramref name="value"/>.</summary>
        public static string Format(double value)
        {
            if (double.IsNaN(value))
            {
                return "nan";
            }

            if (double.IsInfinity(value))
            {
                return value > 0 ? "inf" : "-inf";
            }

            // "R" is the shortest round-trip form on .NET Core 3.0+, but Mono does not guarantee that it round-trips;
            // G17 always does. Same rule as the library's writer.
            var candidate = value.ToString("R", CultureInfo.InvariantCulture);
            return double.TryParse(candidate, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)
                && BitConverter.DoubleToInt64Bits(parsed) == BitConverter.DoubleToInt64Bits(value)
                ? candidate
                : value.ToString("G17", CultureInfo.InvariantCulture);
        }

        /// <summary>Parses a number written as the <c>.fll</c> reader accepts it: invariant decimal or scientific, or <c>nan</c>, <c>inf</c>, <c>-inf</c>, <c>infinity</c> in any case.</summary>
        public static bool TryParse(string text, out double value)
        {
            value = 0;
            if (text == null)
            {
                return false;
            }

            var trimmed = text.Trim();
            switch (trimmed.ToLowerInvariant())
            {
                case "nan":
                case "+nan":
                case "-nan":
                    value = double.NaN;
                    return true;
                case "inf":
                case "+inf":
                case "infinity":
                case "+infinity":
                    value = double.PositiveInfinity;
                    return true;
                case "-inf":
                case "-infinity":
                    value = double.NegativeInfinity;
                    return true;
            }

            return double.TryParse(trimmed, Style, CultureInfo.InvariantCulture, out value);
        }

        /// <summary>
        /// Rounds to a multiple of <paramref name="step"/> and removes the binary noise of that multiplication, so that
        /// snapped values are written as short decimals (0.3, not 0.30000000000000004).
        /// </summary>
        public static double Snap(double value, double step)
        {
            if (!(step > 0) || double.IsInfinity(value) || double.IsNaN(value))
            {
                return value;
            }

            return Clean(Math.Round(value / step) * step);
        }

        /// <summary>The value rounded to 12 significant digits: removes binary noise from computed values.</summary>
        public static double Clean(double value) =>
            double.IsNaN(value) || double.IsInfinity(value)
                ? value
                : double.Parse(value.ToString("G12", CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture);

        /// <summary>The power of ten at or below <paramref name="value"/>, e.g. 0.01 for 0.03: a step that gives short decimals.</summary>
        public static double DecimalStepBelow(double value) =>
            value > 0 && !double.IsInfinity(value) ? Clean(Math.Pow(10, Math.Floor(Math.Log10(value)))) : 0;
    }
}
