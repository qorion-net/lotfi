using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Lotfi.IO;

namespace Lotfi.TestProject.Conformance
{
    /// <summary>
    /// A conformance folder on disk: <c>golden/</c>, <c>models/</c> and <c>deviations.json</c>, plus the files that model
    /// paths reach outside it (<c>lotfi-unity-npc-brain</c> uses <c>../unity/…/npc-brain.fll</c>). In the Editor this is
    /// the repository's <c>conformance</c> folder; a player gets a copy in its StreamingAssets with the same layout.
    /// </summary>
    public sealed class ConformanceFolder
    {
        /// <summary>Opens a folder.</summary>
        /// <param name="root">The folder that holds <c>golden/</c>.</param>
        /// <exception cref="DirectoryNotFoundException">There is no <c>golden/</c> folder.</exception>
        public ConformanceFolder(string root)
        {
            Root = Path.GetFullPath(root);
            if (!Directory.Exists(Path.Combine(Root, "golden")))
            {
                throw new DirectoryNotFoundException($"No golden/ folder under '{Root}'.");
            }
        }

        /// <summary>The folder.</summary>
        public string Root { get; }

        /// <summary>Every suite, in ordinal order.</summary>
        /// <returns>The suite names.</returns>
        public List<string> SuiteNames()
        {
            var names = new List<string>();
            foreach (var file in Directory.GetFiles(Path.Combine(Root, "golden"), "*.json"))
            {
                names.Add(Path.GetFileNameWithoutExtension(file));
            }

            names.Sort(StringComparer.Ordinal);
            return names;
        }

        /// <summary>Reads a suite.</summary>
        /// <param name="name">The suite name.</param>
        /// <returns>The suite.</returns>
        public GoldenSuite Suite(string name) => GoldenSuite.Parse(name, File.ReadAllText(GoldenPath(name)));

        /// <summary>The path of a golden file.</summary>
        /// <param name="name">The suite name.</param>
        /// <returns>The path.</returns>
        public string GoldenPath(string name) => Path.Combine(Root, "golden", name + ".json");

        /// <summary>The path of a model, resolved against the folder (it may leave it).</summary>
        /// <param name="modelPath">The model path from a golden file.</param>
        /// <returns>The full path.</returns>
        public string ModelFullPath(string modelPath) => Path.GetFullPath(Path.Combine(Root, modelPath.Replace('/', Path.DirectorySeparatorChar)));

        /// <summary>The path of the deviation list.</summary>
        public string DeviationsPath => Path.Combine(Root, "deviations.json");

        /// <summary>
        /// The suites replayed here: every suite except those with entries in <c>deviations.json</c> (their exclusions
        /// depend on predicates computed by the .NET harness) and informational ones.
        /// </summary>
        /// <returns>The selected suite names, ordinal order.</returns>
        public List<string> SelectedSuiteNames()
        {
            var excluded = new HashSet<string>(StringComparer.Ordinal);
            var deviations = (Dictionary<string, object>)Json.Parse(File.ReadAllText(DeviationsPath));
            foreach (Dictionary<string, object> entry in (List<object>)deviations["deviations"])
            {
                excluded.Add((string)entry["suite"]);
            }

            var selected = new List<string>();
            foreach (var name in SuiteNames())
            {
                if (!excluded.Contains(name) && !Suite(name).Informational)
                {
                    selected.Add(name);
                }
            }

            return selected;
        }

        /// <summary>Replays a suite with its model read from this folder.</summary>
        /// <param name="name">The suite name.</param>
        /// <returns>The result.</returns>
        public SuiteResult Replay(string name)
        {
            var suite = Suite(name);
            return GoldenReplay.Replay(suite, GoldenReplay.LoadModel(suite, File.ReadAllText(ModelFullPath(suite.ModelPath))));
        }
    }

    /// <summary>Replays golden cases through the allocation-free span path of the engine.</summary>
    public static class GoldenReplay
    {
        /// <summary>Reads a suite's model with the suite's integration, like the .NET conformance tests.</summary>
        /// <param name="suite">The suite.</param>
        /// <param name="modelText">The model text.</param>
        /// <returns>The system.</returns>
        public static FuzzySystem LoadModel(GoldenSuite suite, string modelText)
        {
            var integration = suite.IntegrationOverride();
            FuzzySystem system;
            switch (suite.ModelFormat)
            {
                case "fll":
                    system = FllFormat.Read(modelText, new FllReadOptions { Integration = integration });
                    break;
                case "fis":
                    system = FisFormat.Read(modelText, new FisReadOptions { Integration = integration });
                    break;
                default:
                    throw new InvalidDataException($"{suite.Name}: unknown model format '{suite.ModelFormat}'.");
            }

            if (integration == null)
            {
                foreach (var pair in suite.PerOutputResolution)
                {
                    var actual = system.Outputs[pair.Key].Defuzzifier.Integration;
                    if (actual == null || actual.Kind != Lotfi.IntegrationKind.Midpoint || actual.Resolution != pair.Value)
                    {
                        throw new InvalidDataException($"{suite.Name}: output '{pair.Key}' should integrate with Midpoint({pair.Value}), but the model gives {actual}.");
                    }
                }
            }

            return system;
        }

        /// <summary>Evaluates every case and compares every value within the suite's tolerance.</summary>
        /// <param name="suite">The suite.</param>
        /// <param name="system">The system read from the suite's model.</param>
        /// <returns>The result, with every actual value.</returns>
        public static SuiteResult Replay(GoldenSuite suite, FuzzySystem system)
        {
            if (suite.Inputs.Count != system.Inputs.Count)
            {
                throw new InvalidDataException($"{suite.Name}: the suite has {suite.Inputs.Count} inputs, the model {system.Inputs.Count}.");
            }

            var inputMap = new int[suite.Inputs.Count];
            for (var i = 0; i < inputMap.Length; i++)
            {
                inputMap[i] = Require(system.Inputs.IndexOf(suite.Inputs[i]), suite.Inputs[i], suite);
            }

            var outputMap = new int[suite.Outputs.Count];
            for (var o = 0; o < outputMap.Length; o++)
            {
                outputMap[o] = Require(system.Outputs.IndexOf(suite.Outputs[o]), suite.Outputs[o], suite);
            }

            var workspace = system.CreateWorkspace();
            var inputs = new double[system.Inputs.Count];
            var outputs = new double[system.Outputs.Count];
            var result = new SuiteResult(suite);
            foreach (var golden in suite.Cases)
            {
                for (var i = 0; i < inputMap.Length; i++)
                {
                    inputs[inputMap[i]] = golden.In[i];
                }

                system.Evaluate(inputs, outputs, workspace);
                var actual = new double[outputMap.Length];
                for (var o = 0; o < outputMap.Length; o++)
                {
                    actual[o] = outputs[outputMap[o]];
                    result.Compare(golden, o, actual[o]);
                }

                result.Actual.Add(actual);
            }

            return result;
        }

        private static int Require(int index, string name, GoldenSuite suite) =>
            index >= 0 ? index : throw new InvalidDataException($"{suite.Name}: the model has no variable named '{name}'.");
    }

    /// <summary>The outcome of replaying one suite.</summary>
    public sealed class SuiteResult
    {
        /// <summary>Creates an empty result.</summary>
        /// <param name="suite">The suite.</param>
        public SuiteResult(GoldenSuite suite) => Suite = suite;

        /// <summary>The suite.</summary>
        public GoldenSuite Suite { get; }

        /// <summary>The actual outputs per case, in suite order.</summary>
        public List<double[]> Actual { get; } = new List<double[]>();

        /// <summary>The number of values compared.</summary>
        public int Compared { get; private set; }

        /// <summary>The number of values outside the tolerance.</summary>
        public int Failures { get; private set; }

        /// <summary>The largest |Δ| (0 when nothing was compared).</summary>
        public double MaxDelta { get; private set; }

        /// <summary>The worst value outside the tolerance, described, or <c>null</c>.</summary>
        public string WorstFailure { get; private set; }

        private double _worst = -1.0;

        /// <summary>Whether every value is within the tolerance.</summary>
        public bool Passed => Failures == 0;

        /// <summary>A one-line summary.</summary>
        /// <returns>The summary.</returns>
        public string Summary() => string.Format(
            CultureInfo.InvariantCulture,
            "{0}: {1} cases, {2} values, max |Δ| {3:0.0e+00} (tolerance {4:0.0e+00}{5}){6}",
            Suite.Name,
            Suite.Cases.Count,
            Compared,
            MaxDelta,
            Suite.Tolerance,
            Suite.RelativeTolerance ? " relative" : string.Empty,
            Passed ? string.Empty : "; " + Failures + " outside, worst " + WorstFailure);

        internal void Compare(GoldenCase golden, int output, double actual)
        {
            var expected = GoldenSuite.Expected(golden, output);
            var delta = GoldenSuite.Difference(expected, actual);
            Compared++;
            if (delta > MaxDelta)
            {
                MaxDelta = delta;
            }

            if (delta <= Suite.Bound(expected))
            {
                return;
            }

            Failures++;
            if (delta > _worst)
            {
                _worst = delta;
                WorstFailure = string.Format(
                    CultureInfo.InvariantCulture,
                    "case #{0} [{1}] ({2}) -> {3}: expected {4:R}, actual {5:R}",
                    golden.Index,
                    golden.Tag,
                    string.Join(", ", Array.ConvertAll(golden.In, v => v.ToString("R", CultureInfo.InvariantCulture))),
                    Suite.Outputs[output],
                    expected,
                    actual);
            }
        }
    }
}
