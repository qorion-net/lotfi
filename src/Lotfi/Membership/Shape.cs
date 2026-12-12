using System;
using System.Runtime.CompilerServices;
using Lotfi.Internal;

namespace Lotfi.Membership;

/// <summary>Formulas and validation shared by several membership functions (FuzzyLite 6 definitions).</summary>
internal static class Shape
{
    public static double Gauss(double x, double center, double sigma) =>
        Math.Exp(-((x - center) * (x - center)) / (2.0 * sigma * sigma));

    public static double Logistic(double x, double inflection, double slope) =>
        1.0 / (1.0 + Math.Exp(-slope * (x - inflection)));

    /// <summary>Adds a logistic's inflection and, for a non-zero slope, its shoulders <c>inflection ± 2/|slope|</c>.</summary>
    public static void AddLogisticPoints(System.Collections.Generic.List<double> points, double inflection, double slope)
    {
        points.Add(inflection);
        if (slope != 0)
        {
            var shoulder = 2.0 / Math.Abs(slope);
            points.Add(inflection - shoulder);
            points.Add(inflection + shoulder);
        }
    }

    /// <summary>Unit S-shaped spline rising from 0 at <paramref name="start"/> to 1 at <paramref name="end"/>.</summary>
    public static double S(double x, double start, double end)
    {
        if (x <= start)
        {
            return 0.0;
        }

        if (x <= 0.5 * (start + end))
        {
            var t = (x - start) / (end - start);
            return 2.0 * t * t;
        }

        if (x < end)
        {
            var t = (x - end) / (end - start);
            return 1.0 - (2.0 * t * t);
        }

        return 1.0;
    }

    /// <summary>Unit Z-shaped spline falling from 1 at <paramref name="start"/> to 0 at <paramref name="end"/>.</summary>
    public static double Z(double x, double start, double end)
    {
        if (x <= start)
        {
            return 1.0;
        }

        if (x < 0.5 * (start + end))
        {
            var t = (x - start) / (end - start);
            return 1.0 - (2.0 * t * t);
        }

        if (x < end)
        {
            var t = (x - end) / (end - start);
            return 2.0 * t * t;
        }

        return 0.0;
    }

    public static double Positive(double value, string shape, [CallerArgumentExpression(nameof(value))] string? paramName = null)
    {
        if (!double.IsFinite(value) || value <= 0)
        {
            throw new ArgumentOutOfRangeException(paramName, value, $"{shape} requires a finite, positive {paramName}, but got {Format.Number(value)}.");
        }

        return value;
    }

    public static double NonZero(double value, string shape, [CallerArgumentExpression(nameof(value))] string? paramName = null)
    {
        if (!double.IsFinite(value) || value == 0)
        {
            throw new ArgumentOutOfRangeException(paramName, value, $"{shape} requires a finite, non-zero {paramName}, but got {Format.Number(value)}.");
        }

        return value;
    }

    public static void Ordered(double start, double end, string shape, string startName, string endName)
    {
        if (!(start <= end))
        {
            throw new ArgumentException($"{shape} requires {startName} ≤ {endName}, but got {startName} = {Format.Number(start)}, {endName} = {Format.Number(end)}.", startName);
        }
    }
}
