using System;
using System.Collections.Generic;
using Lotfi.Internal;

namespace Lotfi;

/// <summary>
/// Typed construction of rules, with the same semantics as the rule language and no strings to parse:
/// <code>
/// using static Lotfi.RuleBuilder;
/// builder.Rule(When(Is("service", "poor") | Is("food", "rancid")).Then("tip", "cheap").WithWeight(0.8));
/// </code>
/// Instances are immutable; every call returns a new builder. Names are resolved by <see cref="FuzzySystemBuilder.Build"/>.
/// </summary>
public sealed class RuleBuilder
{
    private readonly Consequent[] _consequents;

    private RuleBuilder(Expression antecedent, Consequent[] consequents, double weight)
    {
        Antecedent = antecedent;
        _consequents = consequents;
        Consequents = Array.AsReadOnly(consequents);
        Weight = weight;
    }

    /// <summary>The antecedent.</summary>
    public Expression Antecedent { get; }

    /// <summary>The consequents added so far.</summary>
    public IReadOnlyList<Consequent> Consequents { get; }

    /// <summary>The weight in [0, 1] (default 1).</summary>
    public double Weight { get; }

    /// <summary>Starts a rule with the given antecedent.</summary>
    /// <param name="antecedent">The antecedent, built from <see cref="Is"/>, <c>&amp;</c>, <c>|</c> and hedges.</param>
    /// <returns>A builder awaiting its consequents.</returns>
    public static RuleBuilder When(Expression antecedent) => new(Guard.NotNull(antecedent), [], 1.0);

    /// <summary>The proposition <c>variable is term</c>; add hedges with <c>.Very()</c>, <c>.Not()</c>, <c>.With(hedge)</c>, ….</summary>
    /// <param name="variable">The input variable name.</param>
    /// <param name="term">The term name.</param>
    /// <returns>The proposition.</returns>
    public static Proposition Is(string variable, string term) => new(variable, term);

    /// <summary>Adds the consequent <c>variable is term</c>.</summary>
    /// <param name="variable">The output variable name.</param>
    /// <param name="term">The term name.</param>
    /// <returns>A builder with the additional consequent.</returns>
    public RuleBuilder Then(string variable, string term) =>
        new(Antecedent, [.. _consequents, new Consequent(variable, term)], Weight);

    /// <summary>Sets the rule weight, which multiplies the antecedent degree.</summary>
    /// <param name="weight">A weight in [0, 1]; −0 is stored as 0.</param>
    /// <returns>A builder with the weight.</returns>
    public RuleBuilder WithWeight(double weight)
    {
        if (!(weight >= 0 && weight <= 1))
        {
            throw new ArgumentOutOfRangeException(nameof(weight), weight, $"A rule weight must be in [0, 1], but was {Format.Number(weight)}.");
        }

        return new(Antecedent, _consequents, weight == 0 ? 0.0 : weight);
    }

    /// <summary>The rule in rule-language syntax.</summary>
    /// <returns>The canonical text.</returns>
    public override string ToString() => Rule.Render(Antecedent, _consequents, Weight);
}
