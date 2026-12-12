using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace Lotfi.TestProject.Conformance
{
    /// <summary>
    /// The self-check result file: tab-separated lines that compare across runtimes. Every computed value is written as
    /// the hexadecimal bits of its double, so two files agree exactly when the numbers are bit-identical.
    /// </summary>
    /// <remarks>
    /// <code>
    /// # key value                         header (runtime, culture, …), not compared
    /// suite name cases values failures maxdelta tolerance
    /// v suite case output bits             one per golden value
    /// npc evaluation health distance threat aggression urgency   (bits)
    /// npcstates flee cautious attack
    /// log type message                     a warning or error logged during the run
    /// result PASS|FAIL reason
    /// </code>
    /// </remarks>
    public sealed class ResultFile
    {
        private readonly StringBuilder _text = new StringBuilder();

        /// <summary>The bits of a double as 16 hexadecimal digits.</summary>
        /// <param name="value">The value.</param>
        /// <returns>The digits.</returns>
        public static string Bits(double value) => BitConverter.DoubleToInt64Bits(value).ToString("X16", CultureInfo.InvariantCulture);

        /// <summary>Adds a header line.</summary>
        /// <param name="key">The key.</param>
        /// <param name="value">The value.</param>
        public void Header(string key, string value) => Line("#", key, value);

        /// <summary>Adds a replayed suite and all its values.</summary>
        /// <param name="result">The replay.</param>
        public void Suite(SuiteResult result)
        {
            Line(
                "suite",
                result.Suite.Name,
                result.Suite.Cases.Count.ToString(CultureInfo.InvariantCulture),
                result.Compared.ToString(CultureInfo.InvariantCulture),
                result.Failures.ToString(CultureInfo.InvariantCulture),
                result.MaxDelta.ToString("R", CultureInfo.InvariantCulture),
                result.Suite.Tolerance.ToString("R", CultureInfo.InvariantCulture));
            for (var c = 0; c < result.Actual.Count; c++)
            {
                for (var o = 0; o < result.Actual[c].Length; o++)
                {
                    Line("v", result.Suite.Name, c.ToString(CultureInfo.InvariantCulture), o.ToString(CultureInfo.InvariantCulture), Bits(result.Actual[c][o]));
                }
            }
        }

        /// <summary>Adds a line of fields.</summary>
        /// <param name="fields">The fields; tabs and line breaks inside them become spaces.</param>
        public void Line(params string[] fields)
        {
            for (var i = 0; i < fields.Length; i++)
            {
                if (i > 0)
                {
                    _text.Append('\t');
                }

                _text.Append((fields[i] ?? string.Empty).Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' '));
            }

            _text.Append('\n');
        }

        /// <summary>Writes the file (UTF-8, LF).</summary>
        /// <param name="path">The path; its folder is created.</param>
        public void Save(string path)
        {
            var folder = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(folder))
            {
                Directory.CreateDirectory(folder);
            }

            File.WriteAllText(path, _text.ToString(), new UTF8Encoding(false));
        }

        /// <inheritdoc />
        public override string ToString() => _text.ToString();
    }
}
