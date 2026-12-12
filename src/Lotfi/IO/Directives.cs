using System;
using System.Globalization;

namespace Lotfi.IO;

/// <summary>
/// Lotfi directives: comment lines such as <c># lotfi: integration Auto</c> (<c>.fll</c>) or
/// <c>% lotfi: default nan</c> (<c>.fis</c>) that record settings the format itself cannot store. Other tools see
/// ordinary comments; Lotfi reads them back so that a written system evaluates identically after reading.
/// </summary>
internal static class Directives
{
    public const string Integration = "integration";
    public const string OutOfRange = "out-of-range";
    public const string Default = "default";
    public const string ClampToRange = "clamp-to-range";

    private const string Prefix = "lotfi:";

    /// <summary>Recognises a directive in the text of a comment (without the comment marker).</summary>
    /// <param name="comment">The comment text.</param>
    /// <param name="words">The directive key followed by its arguments.</param>
    /// <returns><c>true</c> when the comment is a Lotfi directive.</returns>
    public static bool TryParse(string comment, out string[] words)
    {
        var body = comment.Trim();
        if (!body.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
        {
            words = [];
            return false;
        }

        words = ModelText.Words(body.Substring(Prefix.Length));
        return true;
    }

    /// <summary>The directive line text (without the comment marker), e.g. <c>lotfi: integration Riemann 101</c>.</summary>
    public static string Text(string key, string value) => $"{Prefix} {key} {value}";

    /// <summary>Parses <c>Auto</c>, <c>Exact</c>, <c>Midpoint n</c>, <c>Riemann n</c> or <c>Trapezoid n</c>.</summary>
    public static Lotfi.Integration ParseIntegration(string[] words, int line)
    {
        var usage = "expected 'integration Auto', 'integration Exact', or 'integration Midpoint|Riemann|Trapezoid <n>'";
        if (words.Length < 2)
        {
            throw ModelText.Error(line, $"incomplete Lotfi directive: {usage}.");
        }

        var kind = words[1];
        if (words.Length == 2)
        {
            if (string.Equals(kind, "Auto", StringComparison.OrdinalIgnoreCase))
            {
                return Lotfi.Integration.Auto;
            }

            if (string.Equals(kind, "Exact", StringComparison.OrdinalIgnoreCase))
            {
                return Lotfi.Integration.Exact;
            }
        }

        if (words.Length == 3 && int.TryParse(words[2], NumberStyles.None, CultureInfo.InvariantCulture, out var n))
        {
            try
            {
                if (string.Equals(kind, "Midpoint", StringComparison.OrdinalIgnoreCase))
                {
                    return Lotfi.Integration.Midpoint(n);
                }

                if (string.Equals(kind, "Riemann", StringComparison.OrdinalIgnoreCase))
                {
                    return Lotfi.Integration.Riemann(n);
                }

                if (string.Equals(kind, "Trapezoid", StringComparison.OrdinalIgnoreCase))
                {
                    return Lotfi.Integration.Trapezoid(n);
                }
            }
            catch (ArgumentOutOfRangeException exception)
            {
                throw ModelText.Error(line, $"invalid integration in Lotfi directive: {ModelText.Describe(exception)}", exception);
            }
        }

        throw ModelText.Error(line, $"invalid Lotfi directive '{string.Join(" ", words)}': {usage}.");
    }

    /// <summary>The directive value for an integration, e.g. <c>Auto</c> or <c>Riemann 101</c>.</summary>
    public static string FormatIntegration(Lotfi.Integration integration) =>
        integration.Kind is IntegrationKind.Auto or IntegrationKind.Exact
            ? integration.Kind.ToString()
            : $"{integration.Kind} {ModelText.Integer(integration.Resolution)}";

    /// <summary>Parses <c>Clamp</c>, <c>Allow</c> or <c>Throw</c>.</summary>
    public static OutOfRangePolicy ParsePolicy(string[] words, int line)
    {
        if (words.Length == 2)
        {
            foreach (var policy in new[] { OutOfRangePolicy.Clamp, OutOfRangePolicy.Allow, OutOfRangePolicy.Throw })
            {
                if (string.Equals(words[1], policy.ToString(), StringComparison.OrdinalIgnoreCase))
                {
                    return policy;
                }
            }
        }

        throw ModelText.Error(line, $"invalid Lotfi directive '{string.Join(" ", words)}': expected 'out-of-range Clamp', 'out-of-range Allow' or 'out-of-range Throw'.");
    }

    /// <summary>Parses a single number argument, e.g. <c>default nan</c>.</summary>
    public static double ParseNumber(string[] words, int line)
    {
        if (words.Length != 2 || !ModelText.TryParseNumber(words[1], out var value))
        {
            throw ModelText.Error(line, $"invalid Lotfi directive '{string.Join(" ", words)}': expected '{words[0]} <number>'.");
        }

        return value;
    }

    /// <summary>Parses a single <c>true</c>/<c>false</c> argument.</summary>
    public static bool ParseBoolean(string[] words, int line)
    {
        if (words.Length == 2 && ModelText.TryParseBoolean(words[1], out var value))
        {
            return value;
        }

        throw ModelText.Error(line, $"invalid Lotfi directive '{string.Join(" ", words)}': expected '{words[0]} true' or '{words[0]} false'.");
    }

    /// <summary>The error for a directive key that does not apply where it was found.</summary>
    public static FuzzyFormatException Unexpected(string[] words, int line, string where) =>
        words.Length == 0
            ? ModelText.Error(line, "empty Lotfi directive: expected 'lotfi: <setting> <value>'.")
            : ModelText.Error(line, $"the Lotfi directive '{words[0]}' is not valid {where}.");
}
