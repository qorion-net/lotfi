using System;

namespace Lotfi;

/// <summary>The defuzzification methods supported by Lotfi.</summary>
public enum DefuzzifierKind
{
    /// <summary>The x-coordinate of the centre of area.</summary>
    Centroid = 0,

    /// <summary>The x-coordinate that splits the area into two equal halves.</summary>
    Bisector,

    /// <summary>The mean of the points where the set reaches its maximum.</summary>
    MeanOfMaxima,

    /// <summary>The smallest point where the set reaches its maximum.</summary>
    SmallestOfMaxima,

    /// <summary>The largest point where the set reaches its maximum.</summary>
    LargestOfMaxima,

    /// <summary><c>Σ wᵢzᵢ / Σ wᵢ</c> over the fired rules (Sugeno, Tsukamoto).</summary>
    WeightedAverage,

    /// <summary><c>Σ wᵢzᵢ</c> over the fired rules (Sugeno, Tsukamoto).</summary>
    WeightedSum,
}

/// <summary>
/// Turns an output's fuzzy result into a crisp number. Integral defuzzifiers (centroid, bisector, maxima) serve
/// Mamdani systems and carry an <see cref="Lotfi.Integration"/>; weighted defuzzifiers serve Sugeno and Tsukamoto systems.
/// </summary>
public abstract class Defuzzifier : IEquatable<Defuzzifier>
{
    private protected Defuzzifier(DefuzzifierKind kind, Integration? integration)
    {
        Kind = kind;
        Integration = integration;
    }

    /// <summary>The method.</summary>
    public DefuzzifierKind Kind { get; }

    /// <summary>The integration of an integral defuzzifier; <c>null</c> for weighted defuzzifiers.</summary>
    public Integration? Integration { get; }

    /// <summary>Whether this is <see cref="WeightedAverage"/> or <see cref="WeightedSum"/>.</summary>
    public bool IsWeighted => Integration is null;

    /// <summary>The FuzzyLite class name (<c>Centroid</c>, <c>Bisector</c>, <c>MeanOfMaximum</c>, <c>SmallestOfMaximum</c>, <c>LargestOfMaximum</c>, <c>WeightedAverage</c>, <c>WeightedSum</c>).</summary>
    public string Name => Kind switch
    {
        DefuzzifierKind.MeanOfMaxima => "MeanOfMaximum",
        DefuzzifierKind.SmallestOfMaxima => "SmallestOfMaximum",
        DefuzzifierKind.LargestOfMaxima => "LargestOfMaximum",
        _ => Kind.ToString(),
    };

    /// <summary>Weighted average <c>Σ wᵢzᵢ / Σ wᵢ</c> of the rule outputs (Sugeno, Tsukamoto).</summary>
    public static Defuzzifier WeightedAverage { get; } = new BuiltInDefuzzifier(DefuzzifierKind.WeightedAverage, null);

    /// <summary>Weighted sum <c>Σ wᵢzᵢ</c> of the rule outputs (Sugeno, Tsukamoto).</summary>
    public static Defuzzifier WeightedSum { get; } = new BuiltInDefuzzifier(DefuzzifierKind.WeightedSum, null);

    /// <summary>Centre of area of the aggregated set.</summary>
    /// <param name="integration">How the set is integrated; <c>null</c> means <see cref="Integration.Auto"/>.</param>
    /// <returns>The defuzzifier.</returns>
    public static Defuzzifier Centroid(Integration? integration = null) => Integral(DefuzzifierKind.Centroid, integration);

    /// <summary>The point that divides the area of the aggregated set into two equal halves.</summary>
    /// <param name="integration">How the set is integrated; <c>null</c> means <see cref="Integration.Auto"/>.</param>
    /// <returns>The defuzzifier.</returns>
    public static Defuzzifier Bisector(Integration? integration = null) => Integral(DefuzzifierKind.Bisector, integration);

    /// <summary>The mean of the maxima (length-weighted over plateaus).</summary>
    /// <param name="integration">How the set is represented; <c>null</c> means <see cref="Integration.Auto"/>.</param>
    /// <returns>The defuzzifier.</returns>
    /// <remarks>
    /// Exact integration takes the maxima over the essential supremum: zero-width spikes and point values at jumps do
    /// not count (see <see cref="PiecewiseLinear.MaximaMean"/>). Like every maxima defuzzifier it is inherently
    /// discontinuous in the activations: plateaus within a relative 1e-12 of each other count as one maximum, and
    /// lowering one of them by more moves the result to the others.
    /// </remarks>
    public static Defuzzifier MeanOfMaxima(Integration? integration = null) => Integral(DefuzzifierKind.MeanOfMaxima, integration);

    /// <summary>The smallest point of maximum membership.</summary>
    /// <param name="integration">How the set is represented; <c>null</c> means <see cref="Integration.Auto"/>.</param>
    /// <returns>The defuzzifier.</returns>
    /// <remarks>Over the essential supremum, and discontinuous in the activations (see <see cref="MeanOfMaxima"/>).</remarks>
    public static Defuzzifier SmallestOfMaxima(Integration? integration = null) => Integral(DefuzzifierKind.SmallestOfMaxima, integration);

    /// <summary>The largest point of maximum membership.</summary>
    /// <param name="integration">How the set is represented; <c>null</c> means <see cref="Integration.Auto"/>.</param>
    /// <returns>The defuzzifier.</returns>
    /// <remarks>Over the essential supremum, and discontinuous in the activations (see <see cref="MeanOfMaxima"/>).</remarks>
    public static Defuzzifier LargestOfMaxima(Integration? integration = null) => Integral(DefuzzifierKind.LargestOfMaxima, integration);

    /// <summary>Two defuzzifiers are equal when they have the same kind and integration.</summary>
    /// <param name="other">The other defuzzifier.</param>
    /// <returns><c>true</c> when equal.</returns>
    public bool Equals(Defuzzifier? other) => other is not null && other.Kind == Kind && Equals(other.Integration, Integration);

    /// <inheritdoc />
    public override bool Equals(object? obj) => Equals(obj as Defuzzifier);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Kind, Integration);

    /// <summary>For example <c>Centroid (Auto)</c> or <c>WeightedAverage</c>.</summary>
    /// <returns>A readable description.</returns>
    public override string ToString() => Integration is null ? Name : $"{Name} ({Integration})";

    private static BuiltInDefuzzifier Integral(DefuzzifierKind kind, Integration? integration) =>
        new(kind, integration ?? Lotfi.Integration.Auto);

    private sealed class BuiltInDefuzzifier(DefuzzifierKind kind, Integration? integration) : Defuzzifier(kind, integration);
}
