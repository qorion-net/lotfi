using System;
using System.Collections.Generic;
using System.Text;
using Lotfi.Internal;

namespace Lotfi;

/// <summary>A consequent <c>variable is term</c> of a rule.</summary>
public sealed class Consequent
{
    /// <summary>Creates <c>variable is term</c>.</summary>
    /// <param name="variableName">The output variable name.</param>
    /// <param name="termName">The term name.</param>
    public Consequent(string variableName, string termName)
    {
        VariableName = Guard.NotNull(variableName);
        TermName = Guard.NotNull(termName);
    }

    /// <summary>The output variable name.</summary>
    public string VariableName { get; }

    /// <summary>The term name.</summary>
    public string TermName { get; }

    /// <summary>For example <c>tip is generous</c>.</summary>
    /// <returns>The consequent in rule-language syntax.</returns>
    public override string ToString() => $"{VariableName} is {TermName}";
}

/// <summary>
/// An immutable, validated rule of a <see cref="FuzzySystem"/>:
/// <c>if antecedent then consequent (and consequent)* [with weight]</c>.
/// </summary>
public sealed class Rule
{
    internal Rule(Expression antecedent, Consequent[] consequents, double weight)
    {
        Antecedent = antecedent;
        Consequents = Array.AsReadOnly(consequents);

        // −0 would render as "with -0", which the rule language cannot read back.
        Weight = weight == 0 ? 0.0 : weight;
        Text = Render(antecedent, consequents, Weight);
    }

    /// <summary>The antecedent expression tree.</summary>
    public Expression Antecedent { get; }

    /// <summary>The consequents (at least one).</summary>
    public IReadOnlyList<Consequent> Consequents { get; }

    /// <summary>The weight in [0, 1] that multiplies the antecedent degree.</summary>
    public double Weight { get; }

    /// <summary>The canonical text, which parses back to the same rule.</summary>
    public string Text { get; }

    /// <summary>Starts a typed rule; same as <see cref="RuleBuilder.When(Expression)"/>.</summary>
    /// <param name="antecedent">The antecedent, e.g. <c>RuleBuilder.Is("service", "poor")</c>.</param>
    /// <returns>A rule builder awaiting its consequents.</returns>
    public static RuleBuilder When(Expression antecedent) => RuleBuilder.When(antecedent);

    /// <summary>Returns <see cref="Text"/>.</summary>
    /// <returns>The canonical rule text.</returns>
    public override string ToString() => Text;

    internal static string Render(Expression antecedent, IReadOnlyList<Consequent> consequents, double weight)
    {
        var text = new StringBuilder("if ");
        antecedent.Write(text);
        text.Append(" then ");
        for (var i = 0; i < consequents.Count; i++)
        {
            if (i > 0)
            {
                text.Append(" and ");
            }

            text.Append(consequents[i].VariableName).Append(" is ").Append(consequents[i].TermName);
        }

        if (weight != 1.0)
        {
            text.Append(" with ").Append(Format.Number(weight));
        }

        return text.ToString();
    }
}
