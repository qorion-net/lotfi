using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Lotfi.Unity;
using Lotfi.Unity.Editor.Tests.ModelEditor;
using NUnit.Framework;

namespace Lotfi.TestProject.Editor.Tests
{
    /// <summary>
    /// The model editor's round trip over every model of the repository's <c>conformance/models</c>, through Unity's Mono:
    /// loaded into the editor's document and saved without changes, each is exactly the text the library writes, reads
    /// back to a system that evaluates bit-identically on a grid of inputs, and saves again to the same bytes.
    /// </summary>
    public sealed class ModelEditorRoundTripTests
    {
        private static string Models => Path.Combine(ProjectPaths.RepositoryConformanceRoot, "models");

        public static IEnumerable<string> ModelFiles() =>
            Directory.EnumerateFiles(Models, "*.*", SearchOption.AllDirectories)
                .Where(path => path.EndsWith(".fll", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".fis", StringComparison.OrdinalIgnoreCase))
                .Select(path => Path.GetRelativePath(Models, path).Replace('\\', '/'))
                .OrderBy(path => path, StringComparer.Ordinal);

        [TestCaseSource(nameof(ModelFiles))]
        public void RoundTrips(string model)
        {
            var format = model.EndsWith(".fis", StringComparison.OrdinalIgnoreCase) ? FuzzyModelFormat.Fis : FuzzyModelFormat.Fll;

            var compared = ModelRoundTrip.Check(File.ReadAllText(Path.Combine(Models, model)), format);

            TestContext.WriteLine($"{compared} input combinations compared");
        }

        [Test]
        public void EveryFllModelOfTheRepositoryIsCovered()
        {
            Assert.That(ModelFiles().Count(m => m.EndsWith(".fll", StringComparison.Ordinal)), Is.GreaterThanOrEqualTo(49));
        }
    }
}
