using System;
using System.Collections.Generic;

namespace Lotfi.Internal;

/// <summary>"Did you mean …?" suggestions based on the optimal-string-alignment edit distance.</summary>
internal static class Suggestions
{
    /// <summary>Returns the closest candidate within a length-dependent distance, or <c>null</c>.</summary>
    public static string? Closest(string name, IEnumerable<string> candidates)
    {
        var threshold = Math.Max(1, name.Length / 3);
        string? best = null;
        var bestDistance = int.MaxValue;
        foreach (var candidate in candidates)
        {
            var distance = Distance(name, candidate);
            if (distance <= threshold && distance < bestDistance)
            {
                best = candidate;
                bestDistance = distance;
            }
        }

        return best;
    }

    /// <summary>Formats " Did you mean 'x'?" or an empty string.</summary>
    public static string Sentence(string? suggestion) => suggestion is null ? string.Empty : $" Did you mean '{suggestion}'?";

    /// <summary>Levenshtein distance that also counts an adjacent transposition as one edit.</summary>
    public static int Distance(string a, string b)
    {
        var rows = a.Length + 1;
        var columns = b.Length + 1;
        var d = new int[rows * columns];
        for (var i = 0; i < rows; i++)
        {
            d[i * columns] = i;
        }

        for (var j = 0; j < columns; j++)
        {
            d[j] = j;
        }

        for (var i = 1; i < rows; i++)
        {
            for (var j = 1; j < columns; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                var value = Math.Min(Math.Min(d[((i - 1) * columns) + j] + 1, d[(i * columns) + j - 1] + 1), d[((i - 1) * columns) + j - 1] + cost);
                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1])
                {
                    value = Math.Min(value, d[((i - 2) * columns) + j - 2] + 1);
                }

                d[(i * columns) + j] = value;
            }
        }

        return d[(rows * columns) - 1];
    }
}
