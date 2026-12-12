using System.Collections.Generic;
using System.Text;
using Lotfi.Internal;

namespace Lotfi.IO;

/// <summary>
/// Turns MATLAB names (any quoted text) into identifiers of the rule language: characters other than letters, digits
/// and '_' become '_', a leading digit gets a '_' prefix, reserved words get a '_' suffix, duplicates a numeric suffix.
/// </summary>
internal static class FisNames
{
    /// <summary>The identifier for <paramref name="original"/>, ignoring collisions with other names.</summary>
    public static string Sanitize(string original)
    {
        var text = new StringBuilder(original.Length + 2);
        for (var i = 0; i < original.Length; i += Identifier.Width(original, i))
        {
            if (Identifier.IsPart(original, i))
            {
                text.Append(original, i, Identifier.Width(original, i));
            }
            else
            {
                text.Append('_');
            }
        }

        if (text.Length == 0)
        {
            return "unnamed";
        }

        var name = text.ToString();
        if (!Identifier.IsStart(name, 0))
        {
            name = "_" + name;
        }

        return Identifier.Problem(name) is null ? name : name + "_";
    }

    /// <summary>The identifier for <paramref name="original"/> that is not yet in <paramref name="taken"/> (which receives it).</summary>
    public static string Unique(string original, HashSet<string> taken)
    {
        var name = Sanitize(original);
        var candidate = name;
        for (var k = 2; !taken.Add(candidate); k++)
        {
            candidate = $"{name}_{ModelText.Integer(k)}";
        }

        return candidate;
    }

    /// <summary>
    /// The name to write for a variable or term: its display name when that reads back as the same identifier (so the
    /// original survives a round trip), otherwise its name.
    /// </summary>
    public static string ForWriting(string name, string displayName) =>
        displayName != name && Sanitize(displayName) == name && displayName.IndexOfAny(['\r', '\n']) < 0 ? displayName : name;
}
