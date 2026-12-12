using System;
using System.Collections.Generic;
using System.Linq;
using Lotfi.Internal;

namespace Lotfi.Rules.Parsing;

/// <summary>
/// Resolves the names in parsed and typed rules against the variables, terms and hedges of a system, producing
/// validated <see cref="Rule"/> objects. Errors in text rules point at the offending token. (Hedge objects of typed
/// rules are checked for name clashes when the hedge table is built.)
/// </summary>
internal sealed class RuleResolver(
    VariableCollection<InputVariable> inputs,
    VariableCollection<OutputVariable> outputs,
    IReadOnlyDictionary<string, Hedge> hedges)
{
    public Rule Resolve(RuleEntry entry, int number) =>
        entry.Syntax is { } syntax ? ResolveText(syntax) : ResolveTyped(entry.Typed!, number);

    private Rule ResolveText(RuleSyntax syntax)
    {
        var source = syntax.Source;
        var antecedent = Convert(syntax.Antecedent, source);
        var consequents = new Consequent[syntax.Consequents.Length];
        for (var i = 0; i < consequents.Length; i++)
        {
            var (variable, term) = (syntax.Consequents[i].Variable, syntax.Consequents[i].Term);
            if (!outputs.TryGet(variable.Text, out var output))
            {
                throw inputs.Contains(variable.Text)
                    ? source.Error(variable, $"'{variable.Text}' is an input variable; the 'then' part of a rule can only use output variables.")
                    : source.Error(variable, $"unknown output variable '{variable.Text}'.", Suggestions.Closest(variable.Text, outputs.Names));
            }

            if (!output.Terms.Contains(term.Text))
            {
                throw source.Error(term, $"unknown term '{term.Text}' for variable '{output.Name}'.", Suggestions.Closest(term.Text, output.Terms.Names));
            }

            consequents[i] = new Consequent(variable.Text, term.Text);
        }

        return new Rule(antecedent, consequents, syntax.Weight);
    }

    /// <summary>
    /// Converts a syntax tree; a chain is folded left to right in a loop, so the recursion only follows nested groups
    /// (bounded by the parser's nesting cap).
    /// </summary>
    private Expression Convert(SyntaxNode node, RuleSource source)
    {
        if (node is ChainSyntax chain)
        {
            var expression = Convert(chain.Operands[0], source);
            for (var i = 1; i < chain.Operands.Length; i++)
            {
                var right = Convert(chain.Operands[i], source);
                expression = chain.IsAnd ? new AndExpression(expression, right) : new OrExpression(expression, right);
            }

            return expression;
        }

        var proposition = (PropositionSyntax)node;
        var variable = proposition.Variable;
        if (!inputs.TryGet(variable.Text, out var input))
        {
            throw outputs.Contains(variable.Text)
                ? source.Error(variable, $"'{variable.Text}' is an output variable; the 'if' part of a rule can only use input variables.")
                : source.Error(variable, $"unknown input variable '{variable.Text}'.", Suggestions.Closest(variable.Text, inputs.Names));
        }

        var words = proposition.Hedges;
        var resolved = new Hedge[words.Length];
        for (var i = 0; i < words.Length; i++)
        {
            if (hedges.TryGetValue(words[i].Text, out var hedge))
            {
                resolved[i] = hedge;
                continue;
            }

            if (input.Terms.Contains(words[i].Text))
            {
                var next = i + 1 < words.Length ? words[i + 1] : proposition.Term;
                throw source.Error(next, $"unexpected '{next.Text}' after '{variable.Text} is {words[i].Text}'; expected 'and', 'or' or 'then'.");
            }

            throw source.Error(words[i], $"unknown hedge '{words[i].Text}'.", Suggestions.Closest(words[i].Text, hedges.Keys));
        }

        var term = proposition.Term;
        if (!input.Terms.Contains(term.Text))
        {
            if (hedges.ContainsKey(term.Text))
            {
                throw source.Error(term, $"expected a term of variable '{input.Name}' after hedge '{term.Text}'.");
            }

            throw source.Error(term, $"unknown term '{term.Text}' for variable '{input.Name}'.", Suggestions.Closest(term.Text, input.Terms.Names));
        }

        return new Proposition(variable.Text, term.Text, resolved);
    }

    private Rule ResolveTyped(RuleBuilder typed, int number)
    {
        // The label renders the whole rule, so it is only built for an error.
        string Label() => $"Rule {number} ('{typed}')";
        Validate(typed.Antecedent, Label);
        foreach (var consequent in typed.Consequents)
        {
            if (!outputs.TryGet(consequent.VariableName, out var output))
            {
                throw new FuzzyDefinitionException(inputs.Contains(consequent.VariableName)
                    ? $"{Label()}: '{consequent.VariableName}' is an input variable; consequents can only use output variables."
                    : $"{Label()}: unknown output variable '{consequent.VariableName}'.{Suggestions.Sentence(Suggestions.Closest(consequent.VariableName, outputs.Names))}");
            }

            if (!output.Terms.Contains(consequent.TermName))
            {
                throw new FuzzyDefinitionException($"{Label()}: unknown term '{consequent.TermName}' for variable '{output.Name}'.{Suggestions.Sentence(Suggestions.Closest(consequent.TermName, output.Terms.Names))}");
            }
        }

        return new Rule(typed.Antecedent, typed.Consequents.ToArray(), typed.Weight);
    }

    private void Validate(Expression expression, Func<string> label)
    {
        foreach (var proposition in expression.Propositions())
        {
            if (!inputs.TryGet(proposition.VariableName, out var input))
            {
                throw new FuzzyDefinitionException(outputs.Contains(proposition.VariableName)
                    ? $"{label()}: '{proposition.VariableName}' is an output variable; antecedents can only use input variables."
                    : $"{label()}: unknown input variable '{proposition.VariableName}'.{Suggestions.Sentence(Suggestions.Closest(proposition.VariableName, inputs.Names))}");
            }

            if (!input.Terms.Contains(proposition.TermName))
            {
                throw new FuzzyDefinitionException($"{label()}: unknown term '{proposition.TermName}' for variable '{input.Name}'.{Suggestions.Sentence(Suggestions.Closest(proposition.TermName, input.Terms.Names))}");
            }
        }
    }
}
