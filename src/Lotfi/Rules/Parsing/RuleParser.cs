using System;
using System.Collections.Generic;
using System.Globalization;
using Lotfi.Internal;

namespace Lotfi.Rules.Parsing;

/// <summary>
/// Recursive-descent parser for
/// <code>
/// rule        := 'if' or_expr 'then' consequent ('and' consequent)* ('with' number)?
/// or_expr     := and_expr ('or' and_expr)*
/// and_expr    := primary ('and' primary)*
/// primary     := '(' or_expr ')' | identifier 'is' identifier+      (the last identifier is the term, the others hedges)
/// consequent  := identifier 'is' identifier
/// </code>
/// Keywords are case-insensitive; <c>#</c> and <c>//</c> start comments. Parentheses may be nested at most
/// <see cref="Expression.MaxNesting"/> levels deep, which bounds the recursion; chains are parsed by loops.
/// </summary>
internal sealed class RuleParser
{
    private readonly RuleSource _source;
    private readonly List<Token> _tokens;
    private int _position;
    private int _nesting;

    private RuleParser(RuleSource source, List<Token> tokens)
    {
        _source = source;
        _tokens = tokens;
    }

    /// <summary>Parses one rule per non-blank, non-comment line.</summary>
    public static List<RuleSyntax> ParseBlock(string text, int firstNumber)
    {
        var lines = SplitLines(text);
        var rules = new List<RuleSyntax>();
        for (var i = 0; i < lines.Length; i++)
        {
            if (RuleSource.StripComment(lines[i]).Trim().Length == 0)
            {
                continue;
            }

            var source = new RuleSource(firstNumber + rules.Count, lines, i + 1, i + 1);
            rules.Add(new RuleParser(source, Tokenize(source, lines, i + 1, i + 1)).ParseRule(single: false));
        }

        return rules;
    }

    /// <summary>Parses text that must contain exactly one rule (it may span several lines).</summary>
    public static RuleSyntax ParseSingle(string text, int number)
    {
        var lines = SplitLines(text);
        var source = new RuleSource(number, lines, 1, lines.Length);
        var tokens = Tokenize(source, lines, 1, lines.Length);
        if (tokens.Count == 1)
        {
            throw source.Error(tokens[0], "the rule is empty: expected 'if <antecedent> then <consequent>'.");
        }

        return new RuleParser(source, tokens).ParseRule(single: true);
    }

    private static string[] SplitLines(string text) => text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');

    private static List<Token> Tokenize(RuleSource source, string[] lines, int firstLine, int lastLine)
    {
        var tokens = new List<Token>();
        var endLine = firstLine;
        var endColumn = 1;
        for (var lineNumber = firstLine; lineNumber <= lastLine; lineNumber++)
        {
            var line = RuleSource.StripComment(lines[lineNumber - 1]);
            var i = 0;
            while (i < line.Length)
            {
                var c = line[i];
                if (char.IsWhiteSpace(c))
                {
                    i++;
                    continue;
                }

                var start = i;
                if (c == '(' || c == ')')
                {
                    tokens.Add(new Token(c == '(' ? TokenKind.LeftParenthesis : TokenKind.RightParenthesis, c.ToString(), lineNumber, start + 1));
                    i++;
                }
                else if (Identifier.IsStart(line, i))
                {
                    i += Identifier.Width(line, i);
                    while (i < line.Length && Identifier.IsPart(line, i))
                    {
                        i += Identifier.Width(line, i);
                    }

                    var word = line.Substring(start, i - start);
                    tokens.Add(new Token(KeywordKind(word), word, lineNumber, start + 1));
                }
                else if (char.IsDigit(c) || (c == '.' && i + 1 < line.Length && char.IsDigit(line[i + 1])))
                {
                    i = ScanNumber(line, i);
                    tokens.Add(new Token(TokenKind.Number, line.Substring(start, i - start), lineNumber, start + 1));
                }
                else
                {
                    var unexpected = new Token(TokenKind.Identifier, line.Substring(i, Identifier.Width(line, i)), lineNumber, start + 1);
                    throw source.Error(unexpected, $"unexpected character '{unexpected.Text}'.");
                }

                endLine = lineNumber;
                endColumn = i + 1;
            }
        }

        tokens.Add(new Token(TokenKind.End, string.Empty, endLine, endColumn));
        return tokens;
    }

    private static TokenKind KeywordKind(string word)
    {
        static bool Is(string word, string keyword) => string.Equals(word, keyword, StringComparison.OrdinalIgnoreCase);

        if (Is(word, "if"))
        {
            return TokenKind.If;
        }

        if (Is(word, "then"))
        {
            return TokenKind.Then;
        }

        if (Is(word, "is"))
        {
            return TokenKind.Is;
        }

        if (Is(word, "and"))
        {
            return TokenKind.And;
        }

        if (Is(word, "or"))
        {
            return TokenKind.Or;
        }

        return Is(word, "with") ? TokenKind.With : TokenKind.Identifier;
    }

    private static int ScanNumber(string line, int i)
    {
        static int Digits(string line, int i)
        {
            while (i < line.Length && char.IsDigit(line[i]))
            {
                i++;
            }

            return i;
        }

        i = Digits(line, i);
        if (i < line.Length && line[i] == '.')
        {
            i = Digits(line, i + 1);
        }

        if (i < line.Length && (line[i] == 'e' || line[i] == 'E'))
        {
            var j = i + 1;
            if (j < line.Length && (line[j] == '+' || line[j] == '-'))
            {
                j++;
            }

            if (j < line.Length && char.IsDigit(line[j]))
            {
                i = Digits(line, j);
            }
        }

        return i;
    }

    private Token Current => _tokens[_position];

    private RuleSyntax ParseRule(bool single)
    {
        if (Current.Kind != TokenKind.If)
        {
            throw _source.Error(Current, $"a rule must start with 'if', but found {Current.Describe()}.");
        }

        _position++;
        var antecedent = ParseOr();
        Expect(TokenKind.Then, "expected 'and', 'or' or 'then'");
        var consequents = new List<ConsequentSyntax>();
        do
        {
            var variable = ExpectIdentifier("expected an output variable name");
            Expect(TokenKind.Is, $"expected 'is' after '{variable.Text}'");
            var term = ExpectIdentifier($"expected a term name after '{variable.Text} is'");
            if (Current.Kind == TokenKind.Identifier)
            {
                throw _source.Error(term, $"hedges are not allowed in consequents, but found '{term.Text} {Current.Text}'.");
            }

            consequents.Add(new ConsequentSyntax(variable, term));
        }
        while (Accept(TokenKind.And));

        var weight = 1.0;
        if (Accept(TokenKind.With))
        {
            var number = Current;
            if (number.Kind != TokenKind.Number)
            {
                throw _source.Error(number, $"expected the rule weight (a number in [0, 1]) after 'with', but found {number.Describe()}.");
            }

            if (!double.TryParse(number.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out weight) || !(weight >= 0 && weight <= 1))
            {
                throw _source.Error(number, $"the rule weight must be a number in [0, 1], but is '{number.Text}'.");
            }

            _position++;
        }

        if (Current.Kind != TokenKind.End)
        {
            var message = single && Current.Kind == TokenKind.If
                ? "unexpected 'if': Rule() accepts exactly one rule; use Rules() for several, one per line."
                : $"expected 'and', 'with' or the end of the rule, but found {Current.Describe()}.";
            throw _source.Error(Current, message);
        }

        return new RuleSyntax(_source, antecedent, consequents.ToArray(), weight);
    }

    // Chains are collected by loops; only a parenthesis recurses, at most Expression.MaxNesting levels deep.
    private SyntaxNode ParseOr()
    {
        var first = ParseAnd();
        if (Current.Kind != TokenKind.Or)
        {
            return first;
        }

        var operands = new List<SyntaxNode> { first };
        while (Accept(TokenKind.Or))
        {
            operands.Add(ParseAnd());
        }

        return new ChainSyntax(isAnd: false, operands.ToArray());
    }

    private SyntaxNode ParseAnd()
    {
        var first = ParsePrimary();
        if (Current.Kind != TokenKind.And)
        {
            return first;
        }

        var operands = new List<SyntaxNode> { first };
        while (Accept(TokenKind.And))
        {
            operands.Add(ParsePrimary());
        }

        return new ChainSyntax(isAnd: true, operands.ToArray());
    }

    private SyntaxNode ParsePrimary()
    {
        if (Current.Kind == TokenKind.LeftParenthesis)
        {
            if (_nesting == Expression.MaxNesting)
            {
                throw _source.Error(Current, $"parentheses are nested more than {Expression.MaxNesting} levels deep.");
            }

            _position++;
            _nesting++;
            var inner = ParseOr();
            Expect(TokenKind.RightParenthesis, "expected ')'");
            _nesting--;
            return inner;
        }

        var variable = ExpectIdentifier("expected an input variable name or '('");
        Expect(TokenKind.Is, $"expected 'is' after '{variable.Text}'");
        // Hedges and the term; a word followed by 'is' starts the next proposition (a missing 'and'/'or').
        var words = new List<Token>();
        while (Current.Kind == TokenKind.Identifier && !(words.Count > 0 && _tokens[_position + 1].Kind == TokenKind.Is))
        {
            words.Add(Current);
            _position++;
        }

        if (words.Count == 0)
        {
            throw _source.Error(Current, $"expected a term name after '{variable.Text} is', but found {Current.Describe()}.");
        }

        var hedges = words.GetRange(0, words.Count - 1).ToArray();
        return new PropositionSyntax(variable, hedges, words[words.Count - 1]);
    }

    private bool Accept(TokenKind kind)
    {
        if (Current.Kind != kind)
        {
            return false;
        }

        _position++;
        return true;
    }

    private void Expect(TokenKind kind, string message)
    {
        if (!Accept(kind))
        {
            throw _source.Error(Current, $"{message}, but found {Current.Describe()}.");
        }
    }

    private Token ExpectIdentifier(string message)
    {
        var token = Current;
        if (token.Kind != TokenKind.Identifier)
        {
            throw _source.Error(token, $"{message}, but found {token.Describe()}.");
        }

        _position++;
        return token;
    }
}
