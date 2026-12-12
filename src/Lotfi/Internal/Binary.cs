using System;

namespace Lotfi.Internal;

/// <summary>
/// Exact power-of-two helpers (<c>ldexp</c>/<c>ilogb</c> of C), implemented on the bit pattern so that every target
/// framework, netstandard2.1 included, computes identical results.
/// </summary>
internal static class Binary
{
    /// <summary><c>2ⁿ</c> for <c>−1022 ≤ n ≤ 1023</c> (the normal powers of two).</summary>
    public static double Pow2(int n) => BitConverter.Int64BitsToDouble((long)(n + 1023) << 52);

    /// <summary>The binary exponent <c>⌊log₂ x⌋</c> of a positive finite <paramref name="x"/>, subnormals included.</summary>
    public static int ILogB(double x)
    {
        var bits = BitConverter.DoubleToInt64Bits(x) & long.MaxValue;
        var biased = (int)(bits >> 52);
        if (biased != 0)
        {
            return biased - 1023;
        }

        // A subnormal is m·2⁻¹⁰⁷⁴ with 0 < m < 2⁵²: its exponent is the index of the top bit of m, minus 1074.
        var top = 0;
        while ((bits >> (top + 1)) != 0)
        {
            top++;
        }

        return top - 1074;
    }

    /// <summary><c>x·2ⁿ</c> by multiplications with exact powers of two; exact whenever the result is normal.</summary>
    public static double ScaleB(double x, int n)
    {
        while (n > 1023)
        {
            x *= Pow2(1023);
            n -= 1023;
        }

        while (n < -1022)
        {
            x *= Pow2(-1022);
            n += 1022;
        }

        return x * Pow2(n);
    }
}
