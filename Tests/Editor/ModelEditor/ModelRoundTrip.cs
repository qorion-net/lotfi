using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using Lotfi.Unity.Editor.ModelEditor;
using NUnit.Framework;

namespace Lotfi.Unity.Editor.Tests.ModelEditor
{
    /// <summary>
    /// Checks that the model editor never changes a model it did not edit: a document loaded from a model and saved
    /// without changes is exactly the text the library writes for that model, reads back to a system that evaluates
    /// bit-identically on a grid of inputs, and saves again to the same bytes. Public so that the test project can run
    /// it over every model of the repository's <c>conformance/models</c>.
    /// </summary>
    public static class ModelRoundTrip
    {
        /// <summary>Loads, validates and saves the model, and asserts the round trip.</summary>
        /// <param name="text">The model text.</param>
        /// <param name="format">Whether the text is <c>.fll</c> or <c>.fis</c>.</param>
        /// <returns>The number of input combinations compared.</returns>
        public static int Check(string text, FuzzyModelFormat format)
        {
            var original = format == FuzzyModelFormat.Fis ? FuzzySystem.FromFis(text) : FuzzySystem.FromFll(text);
            var document = format == FuzzyModelFormat.Fis ? ModelReader.FromFis(text) : ModelReader.FromFll(text);

            var first = ModelValidator.Validate(document);
            Assert.That(first.Problems.Select(p => p.ToString()), Is.Empty, "a model the library reads has no problems in the editor");
            Assert.That(first.Text, Is.EqualTo(original.ToFll()), "an unchanged model is saved as exactly the text the library writes");
            Assert.That(DraftWriter.Write(document, new DraftPlan()).Text, Is.EqualTo(first.Text), "the document mirrors the writer line by line");

            var reread = FuzzySystem.FromFll(first.Text);
            var compared = AssertSameResults(original, reread);

            var second = ModelValidator.Validate(ModelReader.FromFll(first.Text));
            Assert.That(second.Text, Is.EqualTo(first.Text), "a second save is byte-identical");
            return compared;
        }

        /// <summary>Asserts that two systems give bit-identical outputs (NaN equal to NaN) on a grid over the input ranges.</summary>
        /// <returns>The number of input combinations compared.</returns>
        public static int AssertSameResults(FuzzySystem expected, FuzzySystem actual)
        {
            Assert.That(actual.Inputs.Count, Is.EqualTo(expected.Inputs.Count));
            Assert.That(actual.Outputs.Count, Is.EqualTo(expected.Outputs.Count));
            var n = expected.Inputs.Count;
            var perAxis = n == 0 ? 1 : Math.Max(3, (int)Math.Floor(Math.Pow(2048, 1.0 / n)));
            var grids = expected.Inputs.Select(v => Enumerable.Range(0, perAxis).Select(i => v.Min + ((v.Max - v.Min) * i / (perAxis - 1))).ToArray()).ToArray();
            var inputs = new double[n];
            var a = new double[expected.Outputs.Count];
            var b = new double[expected.Outputs.Count];
            var combinations = (int)Math.Pow(perAxis, n);
            for (var c = 0; c < combinations; c++)
            {
                var rest = c;
                for (var i = 0; i < n; i++)
                {
                    inputs[i] = grids[i][rest % perAxis];
                    rest /= perAxis;
                }

                expected.Evaluate(inputs, a);
                actual.Evaluate(inputs, b);
                for (var o = 0; o < a.Length; o++)
                {
                    if (!(double.IsNaN(a[o]) && double.IsNaN(b[o])) && BitConverter.DoubleToInt64Bits(a[o]) != BitConverter.DoubleToInt64Bits(b[o]))
                    {
                        Assert.Fail(FormattableString.Invariant($"output '{expected.Outputs[o].Name}' at ({string.Join(", ", inputs.Select(x => x.ToString("R", CultureInfo.InvariantCulture)))}): {a[o]:R} before, {b[o]:R} after"));
                    }
                }
            }

            return combinations;
        }

        /// <summary>Runs <paramref name="action"/> with the current culture set to <paramref name="name"/> (for example pl-PL, which writes a decimal comma).</summary>
        public static void InCulture(string name, Action action)
        {
            var thread = Thread.CurrentThread;
            var (culture, ui) = (thread.CurrentCulture, thread.CurrentUICulture);
            try
            {
                thread.CurrentCulture = thread.CurrentUICulture = CultureInfo.GetCultureInfo(name);
                action();
            }
            finally
            {
                thread.CurrentCulture = culture;
                thread.CurrentUICulture = ui;
            }
        }

        /// <summary>The problems of a validation as "target: message" lines, for readable assertion failures.</summary>
        internal static List<string> Describe(ValidationResult result) => result.Problems.Select(p => p.ToString()).ToList();
    }
}
