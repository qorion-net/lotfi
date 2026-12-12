using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Lotfi.Internal;

namespace Lotfi;

/// <summary>
/// A triangular norm: the fuzzy <c>and</c> used for conjunction and implication. The built-in norms follow the
/// FuzzyLite 6 definitions; derive from this class to provide your own operator.
/// </summary>
/// <remarks>Implementations must be stateless (or immutable) and thread-safe.</remarks>
public abstract class TNorm
{
    /// <summary>Creates a T-norm with the given name.</summary>
    /// <param name="name">The operator name; built-in operators use the FuzzyLite class name.</param>
    protected TNorm(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("A T-norm needs a non-empty name.", nameof(name));
        }

        Name = name;
    }

    /// <summary>The operator name; for built-in operators the FuzzyLite class name (used by <c>.fll</c>).</summary>
    public string Name { get; }

    /// <summary><c>min(a, b)</c>.</summary>
    public static TNorm Minimum { get; } = new MinimumNorm();

    /// <summary><c>a · b</c>.</summary>
    public static TNorm AlgebraicProduct { get; } = new AlgebraicProductNorm();

    /// <summary><c>max(0, a + b − 1)</c> (Łukasiewicz).</summary>
    public static TNorm BoundedDifference { get; } = new BoundedDifferenceNorm();

    /// <summary><c>min(a, b)</c> if <c>max(a, b) = 1</c>, otherwise 0.</summary>
    public static TNorm DrasticProduct { get; } = new DrasticProductNorm();

    /// <summary><c>a·b / (2 − (a + b − a·b))</c>.</summary>
    public static TNorm EinsteinProduct { get; } = new EinsteinProductNorm();

    /// <summary><c>a·b / (a + b − a·b)</c>, and 0 when <c>a + b = 0</c>.</summary>
    public static TNorm HamacherProduct { get; } = new HamacherProductNorm();

    /// <summary><c>min(a, b)</c> if <c>a + b &gt; 1</c>, otherwise 0.</summary>
    public static TNorm NilpotentMinimum { get; } = new NilpotentMinimumNorm();

    internal static IReadOnlyList<TNorm> BuiltIn { get; } =
        [Minimum, AlgebraicProduct, BoundedDifference, DrasticProduct, EinsteinProduct, HamacherProduct, NilpotentMinimum];

    /// <summary>Computes the norm of two membership degrees.</summary>
    /// <param name="a">The first degree, normally in [0, 1].</param>
    /// <param name="b">The second degree, normally in [0, 1].</param>
    /// <returns>The combined degree.</returns>
    public abstract double Compute(double a, double b);

    /// <summary>Finds a built-in T-norm by its FuzzyLite class name (ordinal, case-sensitive).</summary>
    /// <param name="name">For example <c>"Minimum"</c> or <c>"AlgebraicProduct"</c>.</param>
    /// <param name="norm">The matching operator.</param>
    /// <returns><c>true</c> when a built-in operator has that name.</returns>
    public static bool TryFromName(string name, [NotNullWhen(true)] out TNorm? norm)
    {
        foreach (var candidate in BuiltIn)
        {
            if (string.Equals(candidate.Name, name, StringComparison.Ordinal))
            {
                norm = candidate;
                return true;
            }
        }

        norm = null;
        return false;
    }

    /// <summary>Returns <see cref="Name"/>.</summary>
    /// <returns>The operator name.</returns>
    public override string ToString() => Name;

    private sealed class MinimumNorm() : TNorm("Minimum")
    {
        public override double Compute(double a, double b) => Math.Min(a, b);
    }

    private sealed class AlgebraicProductNorm() : TNorm("AlgebraicProduct")
    {
        public override double Compute(double a, double b) => a * b;
    }

    private sealed class BoundedDifferenceNorm() : TNorm("BoundedDifference")
    {
        public override double Compute(double a, double b) => Math.Max(0.0, a + b - 1.0);
    }

    private sealed class DrasticProductNorm() : TNorm("DrasticProduct")
    {
        public override double Compute(double a, double b) => Math.Max(a, b) == 1.0 ? Math.Min(a, b) : 0.0;
    }

    private sealed class EinsteinProductNorm() : TNorm("EinsteinProduct")
    {
        public override double Compute(double a, double b) => a * b / (2.0 - (a + b - (a * b)));
    }

    private sealed class HamacherProductNorm() : TNorm("HamacherProduct")
    {
        public override double Compute(double a, double b) => a + b != 0.0 ? a * b / (a + b - (a * b)) : 0.0;
    }

    private sealed class NilpotentMinimumNorm() : TNorm("NilpotentMinimum")
    {
        public override double Compute(double a, double b) => a + b > 1.0 ? Math.Min(a, b) : 0.0;
    }
}
