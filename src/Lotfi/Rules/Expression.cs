using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Lotfi.Engine;
using Lotfi.Internal;

namespace Lotfi;

/// <summary>
/// An immutable rule antecedent: a <see cref="Proposition"/>, or an <see cref="AndExpression"/> /
/// <see cref="OrExpression"/> of two expressions. Combine expressions with <c>&amp;</c> and <c>|</c>.
/// </summary>
/// <remarks>
/// <para>
/// <c>a &amp; b &amp; c</c> is <c>(a &amp; b) &amp; c</c>, evaluated as <c>and(and(a, b), c)</c>: a chain combined
/// left to right needs no parentheses and may have any length. Parentheses are needed where an operand is an
/// <c>or</c> inside an <c>and</c>, or a chain of the same connective on the right (<c>a &amp; (b &amp; c)</c>); they may
/// be nested at most <see cref="MaxNesting"/> levels deep, in rule text as in typed expressions.
/// </para>
/// <para>
/// Lotfi walks long chains without recursion, but a recursive walk over <see cref="AndExpression.Left"/> descends once
/// per operand of a chain; tools that inspect very long rules should iterate along the left operands instead.
/// </para>
/// </remarks>
public abstract class Expression
{
    /// <summary>
    /// The deepest parenthesis nesting a rule may have: rule text with more nested parentheses is a
    /// <see cref="RuleSyntaxException"/>, and combining typed expressions whose canonical text would need more is a
    /// <see cref="FuzzyDefinitionException"/>.
    /// </summary>
    public const int MaxNesting = 64;

    private protected const int OrPrecedence = 1;
    private protected const int AndPrecedence = 2;
    private protected const int PropositionPrecedence = 3;

    private protected Expression(int nesting)
    {
        Nesting = nesting;
    }

    /// <summary>The parenthesis nesting of the canonical text (0 for a proposition or a plain chain).</summary>
    internal int Nesting { get; }

    /// <summary>Binding strength: <c>or</c> 1, <c>and</c> 2, proposition 3.</summary>
    private protected abstract int Precedence { get; }

    /// <summary>Conjunction of two expressions (evaluated with the system's <c>and</c> T-norm).</summary>
    /// <param name="left">The left operand.</param>
    /// <param name="right">The right operand.</param>
    /// <returns><c>left and right</c>.</returns>
    /// <exception cref="FuzzyDefinitionException">The result would nest parentheses more than <see cref="MaxNesting"/> levels deep.</exception>
    public static AndExpression operator &(Expression left, Expression right) => new(left, right);

    /// <summary>Disjunction of two expressions (evaluated with the system's <c>or</c> S-norm).</summary>
    /// <param name="left">The left operand.</param>
    /// <param name="right">The right operand.</param>
    /// <returns><c>left or right</c>.</returns>
    /// <exception cref="FuzzyDefinitionException">The result would nest parentheses more than <see cref="MaxNesting"/> levels deep.</exception>
    public static OrExpression operator |(Expression left, Expression right) => new(left, right);

    /// <summary>The expression in rule-language syntax with minimal parentheses, e.g. <c>(a is x or b is y) and c is z</c>.</summary>
    /// <returns>The canonical text.</returns>
    public override string ToString()
    {
        var text = new StringBuilder();
        Write(text);
        return text.ToString();
    }

    /// <summary>Appends the canonical text.</summary>
    internal void Write(StringBuilder text) => WriteGroup(text, this, 0, rightOperand: false);

    /// <summary>The propositions of the expression, left to right (an explicit stack: no recursion).</summary>
    internal IEnumerable<Proposition> Propositions()
    {
        var pending = new Stack<Expression>();
        pending.Push(this);
        while (pending.Count > 0)
        {
            var expression = pending.Pop();
            if (expression is Proposition proposition)
            {
                yield return proposition;
                continue;
            }

            var (left, right) = Operands(expression);
            pending.Push(right);
            pending.Push(left);
        }
    }

    /// <summary>
    /// Compiles the expression into an evaluation tree in which every chain is one n-ary node folded left to right, so
    /// the tree is no deeper than about twice the parenthesis nesting.
    /// </summary>
    internal AntecedentNode Compile(Func<Proposition, AntecedentNode> compileProposition, TNorm conjunction, SNorm disjunction)
    {
        if (this is Proposition proposition)
        {
            return compileProposition(proposition);
        }

        var operands = Chain(this);
        var nodes = new AntecedentNode[operands.Count];
        for (var i = 0; i < nodes.Length; i++)
        {
            nodes[i] = operands[i].Compile(compileProposition, conjunction, disjunction);
        }

        return Precedence == AndPrecedence ? new AndNode(nodes, conjunction) : new OrNode(nodes, disjunction);
    }

    /// <summary>
    /// The nesting of <c>left op right</c>: the left operand needs parentheses when it binds more loosely (an
    /// <c>or</c> inside an <c>and</c>), the right operand also when it is a chain of the same connective.
    /// </summary>
    private protected static int NestingOf(int precedence, Expression left, Expression right, string connective)
    {
        Guard.NotNull(left);
        Guard.NotNull(right);
        var nesting = Math.Max(
            left.Nesting + (left.Precedence < precedence ? 1 : 0),
            right.Nesting + (right.Precedence <= precedence ? 1 : 0));
        if (nesting > MaxNesting)
        {
            throw new FuzzyDefinitionException(
                $"Combining these expressions with '{connective}' would nest parentheses {nesting} levels deep, but at most {MaxNesting} levels are allowed. " +
                $"Chains combined left to right (e = e {(precedence == AndPrecedence ? "&" : "|")} next) need no parentheses.");
        }

        return nesting;
    }

    private static (Expression Left, Expression Right) Operands(Expression expression) => expression switch
    {
        AndExpression and => (and.Left, and.Right),
        OrExpression or => (or.Left, or.Right),
        _ => throw new InvalidOperationException("Unknown expression type."),
    };

    /// <summary>
    /// The operands of the chain rooted at a binary expression, left to right: the left spine of expressions with the
    /// same connective is flattened iteratively; every operand returned is a proposition, an expression with the other
    /// connective, or (on the right) a parenthesised chain.
    /// </summary>
    private static List<Expression> Chain(Expression root)
    {
        var operands = new List<Expression>();
        var current = root;
        while (current.Precedence == root.Precedence)
        {
            var (left, right) = Operands(current);
            operands.Add(right);
            current = left;
        }

        operands.Add(current);
        operands.Reverse();
        return operands;
    }

    /// <summary>Writes one chain, iterating over its operands; recursion only enters nested groups.</summary>
    private static void WriteGroup(StringBuilder text, Expression expression, int parentPrecedence, bool rightOperand)
    {
        if (expression is Proposition proposition)
        {
            proposition.WriteProposition(text);
            return;
        }

        var precedence = expression.Precedence;
        var parenthesise = precedence < parentPrecedence || (precedence == parentPrecedence && rightOperand);
        if (parenthesise)
        {
            text.Append('(');
        }

        var keyword = precedence == AndPrecedence ? " and " : " or ";
        var operands = Chain(expression);
        WriteGroup(text, operands[0], precedence, rightOperand: false);
        for (var i = 1; i < operands.Count; i++)
        {
            text.Append(keyword);
            WriteGroup(text, operands[i], precedence, rightOperand: true);
        }

        if (parenthesise)
        {
            text.Append(')');
        }
    }
}

/// <summary>A proposition <c>variable is [hedges] term</c>; hedges apply right to left.</summary>
public sealed class Proposition : Expression
{
    private readonly Hedge[] _hedges;

    /// <summary>Creates <c>variable is term</c>.</summary>
    /// <param name="variableName">The input variable name.</param>
    /// <param name="termName">The term name.</param>
    public Proposition(string variableName, string termName)
        : this(variableName, termName, [])
    {
    }

    /// <summary>Creates <c>variable is hedges… term</c>.</summary>
    /// <param name="variableName">The input variable name.</param>
    /// <param name="termName">The term name.</param>
    /// <param name="hedges">The hedges in reading order (outermost first): <c>[not, very]</c> means <c>not very term</c>.</param>
    public Proposition(string variableName, string termName, IEnumerable<Hedge> hedges)
        : base(0)
    {
        VariableName = Guard.NotNull(variableName);
        TermName = Guard.NotNull(termName);
        _hedges = Guard.NotNull(hedges).ToArray();
        if (Array.IndexOf(_hedges, null) >= 0)
        {
            throw new ArgumentException("Hedges must not be null.", nameof(hedges));
        }

        Hedges = Array.AsReadOnly(_hedges);
    }

    /// <summary>The input variable name.</summary>
    public string VariableName { get; }

    /// <summary>The term name.</summary>
    public string TermName { get; }

    /// <summary>The hedges in reading order (outermost first).</summary>
    public IReadOnlyList<Hedge> Hedges { get; }

    private protected override int Precedence => PropositionPrecedence;

    /// <summary>Wraps the proposition in a hedge: <c>Is("t", "hot").Very().With(h)</c> reads <c>t is h very hot</c>.</summary>
    /// <param name="hedge">The hedge to apply last.</param>
    /// <returns>The hedged proposition.</returns>
    public Proposition With(Hedge hedge) => new(VariableName, TermName, [Guard.NotNull(hedge), .. _hedges]);

    /// <summary>Applies <see cref="Hedge.Not"/> (outermost).</summary>
    /// <returns>The hedged proposition.</returns>
    public Proposition Not() => With(Hedge.Not);

    /// <summary>Applies <see cref="Hedge.Very"/> (outermost).</summary>
    /// <returns>The hedged proposition.</returns>
    public Proposition Very() => With(Hedge.Very);

    /// <summary>Applies <see cref="Hedge.Somewhat"/> (outermost).</summary>
    /// <returns>The hedged proposition.</returns>
    public Proposition Somewhat() => With(Hedge.Somewhat);

    /// <summary>Applies <see cref="Hedge.Extremely"/> (outermost).</summary>
    /// <returns>The hedged proposition.</returns>
    public Proposition Extremely() => With(Hedge.Extremely);

    /// <summary>Applies <see cref="Hedge.Seldom"/> (outermost).</summary>
    /// <returns>The hedged proposition.</returns>
    public Proposition Seldom() => With(Hedge.Seldom);

    /// <summary>The hedges as an array, for compilation (a copy).</summary>
    internal Hedge[] HedgeArray() => (Hedge[])_hedges.Clone();

    internal void WriteProposition(StringBuilder text)
    {
        text.Append(VariableName).Append(" is ");
        foreach (var hedge in _hedges)
        {
            text.Append(hedge.Name).Append(' ');
        }

        text.Append(TermName);
    }
}

/// <summary>The conjunction <c>left and right</c>.</summary>
public sealed class AndExpression : Expression
{
    /// <summary>Creates <c>left and right</c>.</summary>
    /// <param name="left">The left operand.</param>
    /// <param name="right">The right operand.</param>
    /// <exception cref="FuzzyDefinitionException">The result would nest parentheses more than <see cref="Expression.MaxNesting"/> levels deep.</exception>
    public AndExpression(Expression left, Expression right)
        : base(NestingOf(AndPrecedence, left, right, "and"))
    {
        Left = left;
        Right = right;
    }

    /// <summary>The left operand (for a chain <c>a and b and c</c>, the chain <c>a and b</c>).</summary>
    public Expression Left { get; }

    /// <summary>The right operand.</summary>
    public Expression Right { get; }

    private protected override int Precedence => AndPrecedence;
}

/// <summary>The disjunction <c>left or right</c>.</summary>
public sealed class OrExpression : Expression
{
    /// <summary>Creates <c>left or right</c>.</summary>
    /// <param name="left">The left operand.</param>
    /// <param name="right">The right operand.</param>
    /// <exception cref="FuzzyDefinitionException">The result would nest parentheses more than <see cref="Expression.MaxNesting"/> levels deep.</exception>
    public OrExpression(Expression left, Expression right)
        : base(NestingOf(OrPrecedence, left, right, "or"))
    {
        Left = left;
        Right = right;
    }

    /// <summary>The left operand (for a chain <c>a or b or c</c>, the chain <c>a or b</c>).</summary>
    public Expression Left { get; }

    /// <summary>The right operand.</summary>
    public Expression Right { get; }

    private protected override int Precedence => OrPrecedence;
}
