using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Lotfi.Unity.Editor.ModelEditor
{
    /// <summary>
    /// Finds what saving would not keep. The editor saves the text the library's writer produces, which holds the model
    /// and nothing else: free comments, <c>description</c> lines and disabled rule blocks of a hand-written file are not
    /// part of the model, and several rule blocks become one. Announcing them is the editor's job.
    /// </summary>
    internal static class ModelLosses
    {
        /// <summary>What saving <c>.fll</c> text with the library's writer drops or changes, as short phrases.</summary>
        public static List<string> ScanFll(string text)
        {
            var comments = 0;
            var descriptions = 0;
            var blocks = new List<(string Name, bool Enabled, int Rules)>();
            var inBlock = false;
            foreach (var raw in Lines(text))
            {
                var line = raw.Trim();
                var hash = line.IndexOf('#');
                if (hash >= 0)
                {
                    var comment = line.Substring(hash + 1).Trim();
                    if (comment.Length > 0 && !comment.StartsWith("lotfi:", StringComparison.OrdinalIgnoreCase))
                    {
                        comments++;
                    }

                    line = line.Substring(0, hash).TrimEnd();
                }

                var colon = line.IndexOf(':');
                if (colon <= 0)
                {
                    continue;
                }

                var key = line.Substring(0, colon).Trim();
                var value = line.Substring(colon + 1).Trim();
                if (Is(key, "RuleBlock"))
                {
                    blocks.Add((value, true, 0));
                    inBlock = true;
                }
                else if (Is(key, "Engine") || Is(key, "InputVariable") || Is(key, "OutputVariable"))
                {
                    inBlock = false;
                }
                else if (Is(key, "description") && value.Length > 0)
                {
                    descriptions++;
                }
                else if (inBlock && Is(key, "enabled") && Is(value, "false"))
                {
                    var block = blocks[blocks.Count - 1];
                    blocks[blocks.Count - 1] = (block.Name, false, block.Rules);
                }
                else if (inBlock && Is(key, "rule"))
                {
                    var block = blocks[blocks.Count - 1];
                    blocks[blocks.Count - 1] = (block.Name, block.Enabled, block.Rules + 1);
                }
            }

            var losses = new List<string>();
            if (comments > 0)
            {
                losses.Add(Count(comments, "comment", "comments"));
            }

            if (descriptions > 0)
            {
                losses.Add(Count(descriptions, "description line", "description lines"));
            }

            foreach (var block in blocks.Where(b => !b.Enabled))
            {
                losses.Add($"the disabled rule block '{block.Name}' ({Count(block.Rules, "rule", "rules")})");
            }

            var enabled = blocks.Count(b => b.Enabled);
            if (enabled > 1)
            {
                losses.Add($"the division into {enabled.ToString(CultureInfo.InvariantCulture)} rule blocks (their rules become one block)");
            }

            return losses;
        }

        /// <summary>What saving a MATLAB <c>.fis</c> model as <c>.fll</c> drops: comments and names that are not identifiers.</summary>
        public static List<string> ScanFis(string text, FuzzySystem system)
        {
            var losses = new List<string>();
            var comments = 0;
            foreach (var raw in Lines(text))
            {
                var line = raw.Trim();
                if ((line.StartsWith('%') || line.StartsWith('#') || line.StartsWith("//", StringComparison.Ordinal))
                    && line.TrimStart('%', '#', '/').Trim().Length > 0
                    && !line.TrimStart('%', '#', '/').Trim().StartsWith("lotfi:", StringComparison.OrdinalIgnoreCase))
                {
                    comments++;
                }
            }

            if (comments > 0)
            {
                losses.Add(Count(comments, "comment", "comments"));
            }

            var renamed = system.Inputs.Cast<Variable>().Concat(system.Outputs)
                .SelectMany(v => new[] { (v.DisplayName, v.Name) }.Concat(v.Terms.Select(t => (t.DisplayName, t.Name))))
                .Where(n => n.DisplayName != n.Name)
                .ToList();
            if (renamed.Count > 0)
            {
                var examples = string.Join(", ", renamed.Take(3).Select(n => $"'{n.DisplayName}' (now '{n.Name}')"));
                losses.Add($"{Count(renamed.Count, "original name", "original names")} that are not identifiers: {examples}{(renamed.Count > 3 ? ", …" : string.Empty)}");
            }

            return losses;
        }

        /// <summary>Comments typed into rules (<c>#</c> or <c>//</c>), which the written rule does not keep.</summary>
        public static List<string> ScanRules(ModelDocument document)
        {
            var numbers = document.rules.Select((r, i) => (r, i)).Where(x => RuleText.HasComment(x.r.text)).Select(x => (x.i + 1).ToString(CultureInfo.InvariantCulture)).ToList();
            return numbers.Count == 0
                ? new List<string>()
                : new List<string> { $"the comment in rule {string.Join(", ", numbers)}" };
        }

        private static string[] Lines(string text) =>
            (text ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');

        private static bool Is(string text, string keyword) => string.Equals(text, keyword, StringComparison.OrdinalIgnoreCase);

        private static string Count(int count, string one, string many) =>
            count == 1 ? $"1 {one}" : $"{count.ToString(CultureInfo.InvariantCulture)} {many}";
    }
}
