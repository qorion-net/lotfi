using System.Collections.Generic;
using Lotfi.TestProject.Conformance;
using NUnit.Framework;

namespace Lotfi.TestProject.Editor.Tests
{
    /// <summary>
    /// Replays the repository's golden files through Lotfi.dll as Unity's Mono runs it: every suite except those with
    /// entries in <c>conformance/deviations.json</c> and informational ones (the .NET conformance tests cover those).
    /// The players replay the same suites with the same code (<see cref="SelfCheckRunner"/>).
    /// </summary>
    public sealed class ConformanceTests
    {
        private static ConformanceFolder _folder;

        private static ConformanceFolder Folder => _folder ?? (_folder = new ConformanceFolder(ProjectPaths.RepositoryConformanceRoot));

        public static IEnumerable<string> Suites() => Folder.SelectedSuiteNames();

        [TestCaseSource(nameof(Suites))]
        public void GoldenSuite(string suite)
        {
            var result = Folder.Replay(suite);

            TestContext.WriteLine(result.Summary());
            Assert.That(result.Compared, Is.GreaterThan(0));
            Assert.That(result.Failures, Is.Zero, result.Summary());
        }

        [Test]
        public void TheSelectionCoversEveryReferenceToolAndTheUnityBrain()
        {
            var suites = Folder.SelectedSuiteNames();
            var all = Folder.SuiteNames();

            TestContext.WriteLine($"{suites.Count} of {all.Count} suites selected");
            Assert.That(suites, Has.Member("lotfi-unity-npc-brain"));
            Assert.That(suites, Has.Some.StartsWith("fl-"));
            Assert.That(suites, Has.Some.StartsWith("sk-"));
            Assert.That(suites, Has.Some.StartsWith("skctrl-"));
            Assert.That(suites, Has.Some.StartsWith("octave-"));
            Assert.That(suites, Has.Some.StartsWith("matlab-"));
            Assert.That(suites.Count, Is.GreaterThan(all.Count * 3 / 4));
        }
    }
}
