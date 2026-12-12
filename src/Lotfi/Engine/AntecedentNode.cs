using System;

namespace Lotfi.Engine;

/// <summary>
/// A compiled antecedent: evaluates against the fuzzified (variable, term) slots without allocating. A chain
/// <c>a and b and c</c> is one n-ary node folded left to right, so the tree depth is bounded by the parenthesis nesting
/// (<see cref="Expression.MaxNesting"/>), not by the length of a rule.
/// </summary>
internal abstract class AntecedentNode
{
    public abstract double Evaluate(ReadOnlySpan<double> memberships);
}

/// <summary><c>variable is hedges… term</c>, reading the term's degree from its fuzzification slot.</summary>
internal sealed class PropositionNode(int slot, Hedge[] hedges) : AntecedentNode
{
    public override double Evaluate(ReadOnlySpan<double> memberships)
    {
        var degree = memberships[slot];
        for (var i = hedges.Length - 1; i >= 0; i--)
        {
            degree = hedges[i].Apply(degree);
        }

        return degree;
    }
}

/// <summary><c>and(…and(and(o₀, o₁), o₂)…, oₙ₋₁)</c>: the conjunction folded left to right.</summary>
internal sealed class AndNode(AntecedentNode[] operands, TNorm conjunction) : AntecedentNode
{
    public override double Evaluate(ReadOnlySpan<double> memberships)
    {
        var degree = operands[0].Evaluate(memberships);
        for (var i = 1; i < operands.Length; i++)
        {
            degree = conjunction.Compute(degree, operands[i].Evaluate(memberships));
        }

        return degree;
    }
}

/// <summary><c>or(…or(or(o₀, o₁), o₂)…, oₙ₋₁)</c>: the disjunction folded left to right.</summary>
internal sealed class OrNode(AntecedentNode[] operands, SNorm disjunction) : AntecedentNode
{
    public override double Evaluate(ReadOnlySpan<double> memberships)
    {
        var degree = operands[0].Evaluate(memberships);
        for (var i = 1; i < operands.Length; i++)
        {
            degree = disjunction.Compute(degree, operands[i].Evaluate(memberships));
        }

        return degree;
    }
}
