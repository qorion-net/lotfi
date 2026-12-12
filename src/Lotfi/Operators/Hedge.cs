using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Lotfi.Internal;

namespace Lotfi;

/// <summary>
/// A linguistic hedge that modifies a membership degree inside a proposition, e.g. <c>service is very good</c>.
/// Several hedges apply right to left: <c>not very hot</c> is <c>not(very(hot))</c>. The built-in hedges follow the
/// FuzzyLite 6 definitions.
/// </summary>
/// <remarks>Hedge names are reserved words of the rule language. Implementations must be thread-safe.</remarks>
public abstract class Hedge
{
    /// <summary>Creates a hedge with the given name.</summary>
    /// <param name="name">The word used in rules; letters, digits and <c>_</c>, not a keyword.</param>
    protected Hedge(string name)
    {
        if (!Identifier.IsValid(name) || Identifier.IsKeyword(name))
        {
            throw new ArgumentException($"'{name}' is not a valid hedge name: use letters, digits and '_', starting with a letter or '_', and not a keyword (if, then, is, and, or, with).", nameof(name));
        }

        Name = name;
    }

    /// <summary>The word that denotes the hedge in rules (FuzzyLite name for built-in hedges).</summary>
    public string Name { get; }

    /// <summary><c>1 − x</c>.</summary>
    public static Hedge Not { get; } = new NotHedge();

    /// <summary><c>x²</c>.</summary>
    public static Hedge Very { get; } = new VeryHedge();

    /// <summary><c>√x</c>.</summary>
    public static Hedge Somewhat { get; } = new SomewhatHedge();

    /// <summary><c>2x²</c> if <c>x ≤ 0.5</c>, otherwise <c>1 − 2(1 − x)²</c>.</summary>
    public static Hedge Extremely { get; } = new ExtremelyHedge();

    /// <summary><c>√(x / 2)</c> if <c>x ≤ 0.5</c>, otherwise <c>1 − √((1 − x) / 2)</c>.</summary>
    public static Hedge Seldom { get; } = new SeldomHedge();

    internal static IReadOnlyList<Hedge> BuiltIn { get; } = [Not, Very, Somewhat, Extremely, Seldom];

    /// <summary>Applies the hedge to a membership degree.</summary>
    /// <param name="degree">The degree to modify, normally in [0, 1].</param>
    /// <returns>The modified degree.</returns>
    public abstract double Apply(double degree);

    /// <summary>Creates a custom hedge from a function; register it with <see cref="FuzzySystemBuilder.Hedge(Hedge)"/>.</summary>
    /// <param name="name">The word used in rules; letters, digits and <c>_</c>, not a keyword or built-in hedge.</param>
    /// <param name="function">The degree transformation; it must be pure and thread-safe.</param>
    /// <returns>The hedge.</returns>
    public static Hedge Create(string name, Func<double, double> function) => new FunctionHedge(name, Guard.NotNull(function));

    /// <summary>Finds a built-in hedge by name (<c>not</c>, <c>very</c>, <c>somewhat</c>, <c>extremely</c>, <c>seldom</c>).</summary>
    /// <param name="name">The hedge name (ordinal, case-sensitive).</param>
    /// <param name="hedge">The matching hedge.</param>
    /// <returns><c>true</c> when a built-in hedge has that name.</returns>
    public static bool TryFromName(string name, [NotNullWhen(true)] out Hedge? hedge)
    {
        foreach (var candidate in BuiltIn)
        {
            if (string.Equals(candidate.Name, name, StringComparison.Ordinal))
            {
                hedge = candidate;
                return true;
            }
        }

        hedge = null;
        return false;
    }

    /// <summary>Returns <see cref="Name"/>.</summary>
    /// <returns>The hedge name.</returns>
    public override string ToString() => Name;

    private sealed class NotHedge() : Hedge("not")
    {
        public override double Apply(double degree) => 1.0 - degree;
    }

    private sealed class VeryHedge() : Hedge("very")
    {
        public override double Apply(double degree) => degree * degree;
    }

    private sealed class SomewhatHedge() : Hedge("somewhat")
    {
        public override double Apply(double degree) => Math.Sqrt(degree);
    }

    private sealed class ExtremelyHedge() : Hedge("extremely")
    {
        public override double Apply(double degree) =>
            degree <= 0.5 ? 2.0 * degree * degree : 1.0 - (2.0 * (1.0 - degree) * (1.0 - degree));
    }

    private sealed class SeldomHedge() : Hedge("seldom")
    {
        public override double Apply(double degree) =>
            degree <= 0.5 ? Math.Sqrt(0.5 * degree) : 1.0 - Math.Sqrt(0.5 * (1.0 - degree));
    }

    private sealed class FunctionHedge(string name, Func<double, double> function) : Hedge(name)
    {
        public override double Apply(double degree) => function(degree);
    }
}
