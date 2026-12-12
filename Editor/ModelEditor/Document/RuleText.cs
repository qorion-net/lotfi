using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Lotfi.Unity.Editor.ModelEditor
{
    /// <summary>
    /// Text operations on rules that may not parse yet: renaming a variable or a term, and moving a trailing
    /// <c>with &lt;weight&gt;</c> into the weight field. The tokens follow the library's rule language (identifiers of
    /// letters, digits and <c>_</c>, keywords in any case, <c>#</c> and <c>//</c> comments), so a rename touches exactly
    /// the words the parser would read as that variable or term, and nothing inside other names.
    /// </summary>
    internal static class RuleText
    {
        private enum Kind
        {
            Word,
            Is,
            Keyword,
            With,
            Number,
            Other,
        }

        /// <summary>Rewrites the propositions and consequents that name variable <paramref name="oldName"/>.</summary>
        public static string RenameVariable(string text, string oldName, string newName)
        {
            var tokens = Tokenize(text);
            var replacements = new List<Token>();
            for (var i = 0; i + 1 < tokens.Count; i++)
            {
                if (tokens[i].Kind == Kind.Word && tokens[i + 1].Kind == Kind.Is && tokens[i].Text == oldName)
                {
                    replacements.Add(tokens[i]);
                }
            }

            return Replace(text, replacements, newName);
        }

        /// <summary>Rewrites the uses of term <paramref name="oldName"/> of variable <paramref name="variable"/> (after its hedges).</summary>
        public static string RenameTerm(string text, string variable, string oldName, string newName)
        {
            var tokens = Tokenize(text);
            var replacements = new List<Token>();
            for (var i = 0; i + 1 < tokens.Count; i++)
            {
                if (tokens[i].Kind != Kind.Word || tokens[i + 1].Kind != Kind.Is)
                {
                    continue;
                }

                // As the parser reads it: after 'is' come hedges and the term; a word followed by 'is' starts the next
                // proposition. The last word of the run is the term.
                var term = -1;
                for (var j = i + 2; j < tokens.Count && tokens[j].Kind == Kind.Word; j++)
                {
                    if (term >= 0 && j + 1 < tokens.Count && tokens[j + 1].Kind == Kind.Is)
                    {
                        break;
                    }

                    term = j;
                }

                if (term >= 0 && tokens[i].Text == variable && tokens[term].Text == oldName)
                {
                    replacements.Add(tokens[term]);
                }
            }

            return Replace(text, replacements, newName);
        }

        /// <summary>Whether the rule names this variable (as the variable of a proposition or consequent).</summary>
        public static bool UsesVariable(string text, string name)
        {
            var tokens = Tokenize(text);
            for (var i = 0; i + 1 < tokens.Count; i++)
            {
                if (tokens[i].Kind == Kind.Word && tokens[i + 1].Kind == Kind.Is && tokens[i].Text == name)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Splits a trailing <c>with &lt;number&gt;</c> off a rule: <c>if a is b then c is d with 0.5</c> gives the text
        /// up to <c>d</c> and 0.5. Text without a valid weight in [0, 1] at its end is returned unchanged with
        /// <c>null</c>, so the parser reports what is wrong with it.
        /// </summary>
        public static string SplitWeight(string text, out double? weight)
        {
            weight = null;
            var tokens = Tokenize(text);
            var count = tokens.Count;
            if (count < 2 || tokens[count - 2].Kind != Kind.With || tokens[count - 1].Kind != Kind.Number || HasComment(text))
            {
                return text;
            }

            var number = tokens[count - 1];
            if (!double.TryParse(number.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) || !(value >= 0 && value <= 1))
            {
                return text;
            }

            weight = value == 0 ? 0.0 : value;
            return text.Substring(0, tokens[count - 2].Start).TrimEnd();
        }

        /// <summary>Whether the text contains a <c>#</c> or <c>//</c> comment, which a saved file does not keep.</summary>
        public static bool HasComment(string text) =>
            text.Contains('#') || text.Contains("//", StringComparison.Ordinal);

        /// <summary>A rule as one line: line breaks become spaces (the <c>.fll</c> format has one rule per line).</summary>
        public static string SingleLine(string text) =>
            (text ?? string.Empty).Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ').Trim();

        private static string Replace(string text, List<Token> tokens, string replacement)
        {
            if (tokens.Count == 0)
            {
                return text;
            }

            var result = new StringBuilder(text.Length + (tokens.Count * replacement.Length));
            var position = 0;
            foreach (var token in tokens)
            {
                result.Append(text, position, token.Start - position).Append(replacement);
                position = token.Start + token.Length;
            }

            return result.Append(text, position, text.Length - position).ToString();
        }

        private static List<Token> Tokenize(string text)
        {
            var tokens = new List<Token>();
            var end = text.Length;
            var hash = text.IndexOf('#');
            var slashes = text.IndexOf("//", StringComparison.Ordinal);
            if (hash >= 0)
            {
                end = hash;
            }

            if (slashes >= 0 && slashes < end)
            {
                end = slashes;
            }

            var i = 0;
            while (i < end)
            {
                var c = text[i];
                if (char.IsWhiteSpace(c))
                {
                    i++;
                    continue;
                }

                var start = i;
                if (IsIdentifierStart(text, i))
                {
                    i += Width(text, i);
                    while (i < end && IsIdentifierPart(text, i))
                    {
                        i += Width(text, i);
                    }

                    var word = text.Substring(start, i - start);
                    tokens.Add(new Token(KindOf(word), word, start));
                }
                else if (char.IsDigit(c) || (c == '.' && i + 1 < end && char.IsDigit(text[i + 1])))
                {
                    i = ScanNumber(text, i, end);
                    tokens.Add(new Token(Kind.Number, text.Substring(start, i - start), start));
                }
                else
                {
                    i += Width(text, i);
                    tokens.Add(new Token(Kind.Other, text.Substring(start, i - start), start));
                }
            }

            return tokens;
        }

        private static Kind KindOf(string word)
        {
            if (string.Equals(word, "is", StringComparison.OrdinalIgnoreCase))
            {
                return Kind.Is;
            }

            if (string.Equals(word, "with", StringComparison.OrdinalIgnoreCase))
            {
                return Kind.With;
            }

            return string.Equals(word, "if", StringComparison.OrdinalIgnoreCase)
                || string.Equals(word, "then", StringComparison.OrdinalIgnoreCase)
                || string.Equals(word, "and", StringComparison.OrdinalIgnoreCase)
                || string.Equals(word, "or", StringComparison.OrdinalIgnoreCase)
                ? Kind.Keyword
                : Kind.Word;
        }

        private static int ScanNumber(string text, int i, int end)
        {
            int Digits(int at)
            {
                while (at < end && char.IsDigit(text[at]))
                {
                    at++;
                }

                return at;
            }

            i = Digits(i);
            if (i < end && text[i] == '.')
            {
                i = Digits(i + 1);
            }

            if (i < end && (text[i] == 'e' || text[i] == 'E'))
            {
                var j = i + 1;
                if (j < end && (text[j] == '+' || text[j] == '-'))
                {
                    j++;
                }

                if (j < end && char.IsDigit(text[j]))
                {
                    i = Digits(j);
                }
            }

            return i;
        }

        // The identifier grammar of the library's rule language (Lotfi.Internal.Identifier).
        private static bool IsIdentifierStart(string text, int index) => text[index] == '_' || char.IsLetter(text, index);

        private static bool IsIdentifierPart(string text, int index) => text[index] == '_' || char.IsLetterOrDigit(text, index);

        private static int Width(string text, int index) =>
            char.IsHighSurrogate(text[index]) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]) ? 2 : 1;

        private readonly struct Token
        {
            public Token(Kind kind, string text, int start)
            {
                Kind = kind;
                Text = text;
                Start = start;
            }

            public Kind Kind { get; }

            public string Text { get; }

            public int Start { get; }

            public int Length => Text.Length;
        }
    }
}
