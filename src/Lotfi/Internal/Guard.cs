using System;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace Lotfi.Internal;

/// <summary>Argument validation helpers shared by all public entry points.</summary>
internal static class Guard
{
    public static T NotNull<T>([NotNull] T? value, [CallerArgumentExpression(nameof(value))] string? paramName = null)
        where T : class
    {
#if NET8_0_OR_GREATER
        ArgumentNullException.ThrowIfNull(value, paramName);
        return value;
#else
        return value ?? throw new ArgumentNullException(paramName);
#endif
    }

    public static double Finite(double value, [CallerArgumentExpression(nameof(value))] string? paramName = null)
    {
        if (!double.IsFinite(value))
        {
            throw new ArgumentOutOfRangeException(paramName, value, $"'{paramName}' must be a finite number, but was {Format.Number(value)}.");
        }

        return value;
    }

    public static double Height(double value, [CallerArgumentExpression(nameof(value))] string? paramName = null)
    {
        if (!double.IsFinite(value) || value < 0)
        {
            throw new ArgumentOutOfRangeException(paramName, value, $"The height must be a finite, non-negative number, but was {Format.Number(value)}.");
        }

        return value;
    }

    public static void Range(double min, double max, string minName, string maxName)
    {
        if (!double.IsFinite(min))
        {
            throw new ArgumentOutOfRangeException(minName, min, $"'{minName}' must be a finite number, but was {Format.Number(min)}.");
        }

        if (!double.IsFinite(max))
        {
            throw new ArgumentOutOfRangeException(maxName, max, $"'{maxName}' must be a finite number, but was {Format.Number(max)}.");
        }

        if (!(min < max))
        {
            throw new ArgumentException($"'{minName}' must be less than '{maxName}', but got [{Format.Number(min)}, {Format.Number(max)}].", minName);
        }
    }

    public static int AtLeast(int value, int minimum, [CallerArgumentExpression(nameof(value))] string? paramName = null)
    {
        if (value < minimum)
        {
            throw new ArgumentOutOfRangeException(paramName, value, $"'{paramName}' must be at least {minimum}, but was {value}.");
        }

        return value;
    }
}
