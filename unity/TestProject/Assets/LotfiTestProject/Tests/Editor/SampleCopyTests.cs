using System.IO;
using NUnit.Framework;

namespace Lotfi.TestProject.Editor.Tests
{
    /// <summary>The imported NPC Brain sample is a current copy of the package's <c>Samples~/NpcBrain</c>.</summary>
    public sealed class SampleCopyTests
    {
        [Test]
        public void TheImportedSampleMatchesThePackage()
        {
            var source = Path.Combine(ProjectPaths.PackageFolder, "Samples~", "NpcBrain");
            var copy = Path.GetFullPath(ProjectPaths.SampleFolder);
            Assert.That(Directory.Exists(copy), Is.True, $"The NPC Brain sample is not imported; run -executeMethod {typeof(SampleSetup).FullName}.{nameof(SampleSetup.ImportNpcBrain)}.");

            var files = Directory.GetFiles(source, "*", SearchOption.AllDirectories);
            foreach (var file in files)
            {
                var relative = Path.GetRelativePath(source, file);
                var imported = Path.Combine(copy, relative);
                Assert.That(File.Exists(imported), Is.True, $"{relative} is missing from the imported sample; import it again.");
                Assert.That(File.ReadAllBytes(imported), Is.EqualTo(File.ReadAllBytes(file)), $"{relative} differs from the package; import the sample again.");
            }

            var extra = Directory.GetFiles(copy, "*", SearchOption.AllDirectories).Length - files.Length;
            Assert.That(extra, Is.Zero, "the imported sample has files the package does not");
            Assert.That(File.Exists(ProjectPaths.ScenePath), Is.True);
        }
    }
}
