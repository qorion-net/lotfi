using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Lotfi.Rules.Parsing;

internal enum TokenKind
{
    Identifier,
    If,
    Then,
    Is,
    And,
    Or,
    With,
    LeftParenthesis,
    RightParenthesis,
    Number,
    End,
}

/// <summary>A token of the rule language with its 1-based position in the source text.</summary>
internal readonly struct Token(TokenKind kind, string text, int line, int column)
{
    public TokenKind Kind { get; } = kind;

    public string Text { get; } = text;

    public int Line { get; } = line;

    public int Column { get; } = column;

    public string Describe() => Kind == TokenKind.End ? "the end of the rule" : $"'{Text}'";
}

/// <summary>Where a rule came from: its number in the system and the lines of the text it was written in.</summary>
internal sealed class RuleSource
{
    private readonly string[] _lines;

    public RuleSource(int number, string[] lines, int firstLine, int lastLine)
    {
        Number = number;
        _lines = lines;
        Text = string.Join(" ", Enumerable.Range(firstLine, lastLine - firstLine + 1).Select(l => StripComment(lines[l - 1]).Trim()).Where(s => s.Length > 0));
    }

    /// <summary>The 1-based number of the rule within its system.</summary>
    public int Number { get; }

    /// <summary>The rule text without comments.</summary>
    public string Text { get; }

    public static string StripComment(string line)
    {
        var hash = line.IndexOf('#');
        var slashes = line.IndexOf("//", StringComparison.Ordinal);
        var cut = hash < 0 ? slashes : slashes < 0 ? hash : Math.Min(hash, slashes);
        return cut < 0 ? line : line.Substring(0, cut);
    }

    /// <summary>Builds an exception that shows the offending line with a caret under <paramref name="at"/>.</summary>
    public RuleSyntaxException Error(Token at, string message, string? suggestion = null)
    {
        var line = _lines[at.Line - 1].Replace('\t', ' ');
        var width = at.Kind == TokenKind.End ? 1 : Math.Max(1, at.Text.Length);
        var full = new StringBuilder()
            .Append("Rule ").Append(Number).Append(", column ").Append(at.Column).Append(": ").Append(message)
            .Append(suggestion is null ? string.Empty : $" Did you mean '{suggestion}'?")
            .AppendLine()
            .Append("    ").Append(line.TrimEnd()).AppendLine()
            .Append("    ").Append(' ', at.Column - 1).Append('^', width)
            .ToString();
        return new RuleSyntaxException(full, Text, at.Line, at.Column, suggestion);
    }
}

internal abstract class SyntaxNode;

internal sealed class PropositionSyntax(Token variable, Token[] hedges, Token term) : SyntaxNode
{
    public Token Variable { get; } = variable;

    public Token[] Hedges { get; } = hedges;

    public Token Term { get; } = term;
}

/// <summary>
/// A chain <c>o₀ and o₁ and …</c> (or <c>or</c>) of two or more operands, to be folded left to right. Its operands
/// are propositions, chains of the other connective, or parenthesised chains, so the depth of the syntax tree is
/// bounded by the parenthesis nesting.
/// </summary>
internal sealed class ChainSyntax(bool isAnd, SyntaxNode[] operands) : SyntaxNode
{
    public bool IsAnd { get; } = isAnd;

    public SyntaxNode[] Operands { get; } = operands;

    /// <summary>Every node of the tree rooted at <paramref name="root"/>, depth first, using an explicit stack.</summary>
    public static IEnumerable<SyntaxNode> Walk(SyntaxNode root)
    {
        var pending = new Stack<SyntaxNode>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            var node = pending.Pop();
            yield return node;
            if (node is ChainSyntax chain)
            {
                for (var i = chain.Operands.Length - 1; i >= 0; i--)
                {
                    pending.Push(chain.Operands[i]);
                }
            }
        }
    }
}

internal sealed class ConsequentSyntax(Token variable, Token term)
{
    public Token Variable { get; } = variable;

    public Token Term { get; } = term;
}

/// <summary>A parsed but not yet resolved rule; names are checked by <see cref="FuzzySystemBuilder.Build"/>.</summary>
internal sealed class RuleSyntax(RuleSource source, SyntaxNode antecedent, ConsequentSyntax[] consequents, double weight)
{
    public RuleSource Source { get; } = source;

    public SyntaxNode Antecedent { get; } = antecedent;

    public ConsequentSyntax[] Consequents { get; } = consequents;

    public double Weight { get; } = weight;
}
