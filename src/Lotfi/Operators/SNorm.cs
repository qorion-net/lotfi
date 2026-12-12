using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace Lotfi;

/// <summary>
/// A triangular conorm: the fuzzy <c>or</c> used for disjunction and aggregation. The built-in conorms follow the
/// FuzzyLite 6 definitions; derive from this class to provide your own operator.
/// </summary>
/// <remarks>Implementations must be stateless (or immutable) and thread-safe.</remarks>
public abstract class SNorm
{
    /// <summary>Creates an S-norm with the given name.</summary>
    /// <param name="name">The operator name; built-in operators use the FuzzyLite class name.</param>
    protected SNorm(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("An S-norm needs a non-empty name.", nameof(name));
        }

        Name = name;
    }

    /// <summary>The operator name; for built-in operators the FuzzyLite class name (used by <c>.fll</c>).</summary>
    public string Name { get; }

    /// <summary><c>max(a, b)</c>.</summary>
    public static SNorm Maximum { get; } = new MaximumNorm();

    /// <summary><c>a + b − a·b</c> (probabilistic or).</summary>
    public static SNorm AlgebraicSum { get; } = new AlgebraicSumNorm();

    /// <summary><c>min(1, a + b)</c>.</summary>
    public static SNorm BoundedSum { get; } = new BoundedSumNorm();

    /// <summary><c>max(a, b)</c> if <c>min(a, b) = 0</c>, otherwise 1.</summary>
    public static SNorm DrasticSum { get; } = new DrasticSumNorm();

    /// <summary><c>(a + b) / (1 + a·b)</c>.</summary>
    public static SNorm EinsteinSum { get; } = new EinsteinSumNorm();

    /// <summary><c>(a + b − 2·a·b) / (1 − a·b)</c>, and 1 when <c>a·b = 1</c>.</summary>
    public static SNorm HamacherSum { get; } = new HamacherSumNorm();

    /// <summary><c>max(a, b)</c> if <c>a + b &lt; 1</c>, otherwise 1.</summary>
    public static SNorm NilpotentMaximum { get; } = new NilpotentMaximumNorm();

    /// <summary><c>(a + b) / max(1, a + b)</c>.</summary>
    public static SNorm NormalizedSum { get; } = new NormalizedSumNorm();

    /// <summary><c>a + b</c> (not bounded to 1).</summary>
    public static SNorm UnboundedSum { get; } = new UnboundedSumNorm();

    internal static IReadOnlyList<SNorm> BuiltIn { get; } =
        [Maximum, AlgebraicSum, BoundedSum, DrasticSum, EinsteinSum, HamacherSum, NilpotentMaximum, NormalizedSum, UnboundedSum];

    /// <summary>Computes the conorm of two membership degrees.</summary>
    /// <param name="a">The first degree, normally in [0, 1].</param>
    /// <param name="b">The second degree, normally in [0, 1].</param>
    /// <returns>The combined degree.</returns>
    public abstract double Compute(double a, double b);

    /// <summary>Finds a built-in S-norm by its FuzzyLite class name (ordinal, case-sensitive).</summary>
    /// <param name="name">For example <c>"Maximum"</c> or <c>"AlgebraicSum"</c>.</param>
    /// <param name="norm">The matching operator.</param>
    /// <returns><c>true</c> when a built-in operator has that name.</returns>
    public static bool TryFromName(string name, [NotNullWhen(true)] out SNorm? norm)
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

    private sealed class MaximumNorm() : SNorm("Maximum")
    {
        public override double Compute(double a, double b) => Math.Max(a, b);
    }

    private sealed class AlgebraicSumNorm() : SNorm("AlgebraicSum")
    {
        public override double Compute(double a, double b) => a + b - (a * b);
    }

    private sealed class BoundedSumNorm() : SNorm("BoundedSum")
    {
        public override double Compute(double a, double b) => Math.Min(1.0, a + b);
    }

    private sealed class DrasticSumNorm() : SNorm("DrasticSum")
    {
        public override double Compute(double a, double b) => Math.Min(a, b) == 0.0 ? Math.Max(a, b) : 1.0;
    }

    private sealed class EinsteinSumNorm() : SNorm("EinsteinSum")
    {
        public override double Compute(double a, double b) => (a + b) / (1.0 + (a * b));
    }

    private sealed class HamacherSumNorm() : SNorm("HamacherSum")
    {
        public override double Compute(double a, double b) => a * b != 1.0 ? (a + b - (2.0 * a * b)) / (1.0 - (a * b)) : 1.0;
    }

    private sealed class NilpotentMaximumNorm() : SNorm("NilpotentMaximum")
    {
        public override double Compute(double a, double b) => a + b < 1.0 ? Math.Max(a, b) : 1.0;
    }

    private sealed class NormalizedSumNorm() : SNorm("NormalizedSum")
    {
        public override double Compute(double a, double b) => (a + b) / Math.Max(1.0, a + b);
    }

    private sealed class UnboundedSumNorm() : SNorm("UnboundedSum")
    {
        public override double Compute(double a, double b) => a + b;
    }
}
