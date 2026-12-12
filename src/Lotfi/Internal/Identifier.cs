using System;

namespace Lotfi.Internal;

/// <summary>The identifier grammar and reserved words of the rule language.</summary>
internal static class Identifier
{
    private static readonly string[] Keywords = ["if", "then", "is", "and", "or", "with"];

    public static bool IsKeyword(string text)
    {
        foreach (var keyword in Keywords)
        {
            if (string.Equals(keyword, text, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether a code point (possibly a surrogate pair) starting at <paramref name="index"/> may start an identifier.</summary>
    public static bool IsStart(string text, int index) => text[index] == '_' || char.IsLetter(text, index);

    /// <summary>Whether a code point (possibly a surrogate pair) starting at <paramref name="index"/> may continue an identifier.</summary>
    public static bool IsPart(string text, int index) => text[index] == '_' || char.IsLetterOrDigit(text, index);

    /// <summary>Number of UTF-16 code units of the code point at <paramref name="index"/>.</summary>
    public static int Width(string text, int index) =>
        char.IsHighSurrogate(text[index]) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]) ? 2 : 1;

    public static bool IsValid(string? text)
    {
        if (string.IsNullOrEmpty(text) || !IsStart(text, 0))
        {
            return false;
        }

        for (var i = Width(text, 0); i < text.Length; i += Width(text, i))
        {
            if (!IsPart(text, i))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Returns <c>null</c> when <paramref name="name"/> is a valid, non-reserved name; otherwise the reason.</summary>
    public static string? Problem(string? name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return "a name must not be empty";
        }

        if (!IsValid(name))
        {
            return $"'{name}' is not a valid name (use letters, digits and '_', starting with a letter or '_')";
        }

        if (IsKeyword(name))
        {
            return $"'{name}' is a reserved keyword of the rule language";
        }

        foreach (var hedge in Hedge.BuiltIn)
        {
            if (string.Equals(hedge.Name, name, StringComparison.Ordinal))
            {
                return $"'{name}' is reserved for the built-in hedge '{hedge.Name}'";
            }
        }

        return null;
    }
}
