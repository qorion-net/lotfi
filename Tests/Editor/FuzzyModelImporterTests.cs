using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Lotfi.Unity.Tests;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace Lotfi.Unity.Editor.Tests
{
    /// <summary>Imports real files through the AssetDatabase, as dropping them into the project does.</summary>
    public sealed class FuzzyModelImporterTests
    {
        private const string Folder = "Assets/LotfiImporterTests";

        [SetUp]
        public void CreateFolder()
        {
            if (!AssetDatabase.IsValidFolder(Folder))
            {
                AssetDatabase.CreateFolder("Assets", "LotfiImporterTests");
            }
        }

        [TearDown]
        public void DeleteFolder() => AssetDatabase.DeleteAsset(Folder);

        [Test]
        public void AnFllFileImportsAsAFuzzySystemAsset()
        {
            var asset = Import("tipper.fll", TestModels.TipperFll);

            Assert.That(AssetDatabase.GetMainAssetTypeAtPath(Folder + "/tipper.fll"), Is.EqualTo(typeof(FuzzySystemAsset)));
            Assert.That(AssetImporter.GetAtPath(Folder + "/tipper.fll"), Is.InstanceOf<FuzzyModelImporter>());
            Assert.That(asset.name, Is.EqualTo("tipper"));
            Assert.That(asset.Format, Is.EqualTo(FuzzyModelFormat.Fll));
            Assert.That(asset.IntegrationMode, Is.EqualTo(FuzzyIntegrationMode.AsWritten));
            Assert.That(asset.Source, Is.EqualTo(TestModels.TipperFll));
            TestModels.AssertClose(TestModels.TipperFllAsWritten, asset.System.Evaluate(3.0, 8.0)[0]);
        }

        [Test]
        public void AFisFileImportsAsAFuzzySystemAsset()
        {
            var asset = Import("tipper.fis", TestModels.TipperFis);

            Assert.That(asset.Format, Is.EqualTo(FuzzyModelFormat.Fis));
            TestModels.AssertClose(TestModels.TipperFisAsWritten, asset.System.Evaluate(3.0, 8.0)[0]);
        }

        [Test]
        public void UpperCaseExtensionsImportToo()
        {
            var asset = Import("TIPPER.FIS", TestModels.TipperFis);

            Assert.That(asset, Is.Not.Null);
            Assert.That(asset.Format, Is.EqualTo(FuzzyModelFormat.Fis));
            Assert.That(asset.IsValid, Is.True, asset.Error);
        }

        [Test]
        public void TheIntegrationModeSettingReimportsTheModel()
        {
            var path = Folder + "/tipper.fis";
            Import("tipper.fis", TestModels.TipperFis);
            var importer = (FuzzyModelImporter)AssetImporter.GetAtPath(path);
            Assert.That(importer.IntegrationMode, Is.EqualTo(FuzzyIntegrationMode.AsWritten));

            importer.IntegrationMode = FuzzyIntegrationMode.Auto;
            importer.SaveAndReimport();

            var asset = AssetDatabase.LoadAssetAtPath<FuzzySystemAsset>(path);
            Assert.That(asset.IntegrationMode, Is.EqualTo(FuzzyIntegrationMode.Auto));
            TestModels.AssertClose(TestModels.TipperExact, asset.System.Evaluate(3.0, 8.0)[0]);
            Assert.That(File.ReadAllText(path + ".meta"), Does.Contain("integrationMode: 1"));
        }

        [Test]
        public void EditingTheFileUpdatesTheAsset()
        {
            var path = Folder + "/tipper.fll";
            var before = Import("tipper.fll", TestModels.TipperFll).System;

            File.WriteAllText(path, TestModels.TipperFll.Replace("Centroid 100", "Centroid 100\n  # lotfi: integration Exact"));
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);

            var after = AssetDatabase.LoadAssetAtPath<FuzzySystemAsset>(path);
            Assert.That(after.System, Is.Not.SameAs(before));
            TestModels.AssertClose(TestModels.TipperExact, after.System.Evaluate(3.0, 8.0)[0]);
        }

        [Test]
        public void ByteOrderMarksWindowsLineEndingsAndUnicodeNamesImport()
        {
            var polish = TestModels.TipperFll
                .Replace("service", "obsługa")
                .Replace("food", "jedzenie")
                .Replace("delicious", "wyśmienite")
                .Replace("\n", "\r\n");
            var path = Folder + "/napiwek.fll";
            File.WriteAllText(path, polish, new UTF8Encoding(true));
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);

            var asset = AssetDatabase.LoadAssetAtPath<FuzzySystemAsset>(path);
            Assert.That(asset.IsValid, Is.True, asset.Error);
            Assert.That(asset.System.Inputs[0].Name, Is.EqualTo("obsługa"));
            Assert.That(asset.System.Inputs[1].Terms[1].Name, Is.EqualTo("wyśmienite"));
            TestModels.AssertClose(TestModels.TipperFllAsWritten, asset.System.Evaluate(3.0, 8.0)[0]);
        }

        [Test]
        public void AnFllErrorIsAnImportErrorWithItsLine()
        {
            var path = Folder + "/broken.fll";
            LogAssert.Expect(LogType.Error, $"Lotfi could not compile the fuzzy model '{path}': {TestModels.TipperTypoMessage}");

            var asset = Import("broken.fll", TestModels.TipperFllWithTypo);

            Assert.That(asset, Is.Not.Null, "an invalid model is still imported, so that it can be inspected and fixed");
            Assert.That(asset.IsValid, Is.False);
            Assert.That(asset.ErrorLine, Is.EqualTo(TestModels.TipperTypoLine));
            Assert.That(asset.Error, Is.EqualTo(TestModels.TipperTypoMessage));
        }

        [Test]
        public void AFisErrorIsAnImportErrorWithItsLine()
        {
            var path = Folder + "/broken.fis";
            LogAssert.Expect(LogType.Error, $"Lotfi could not compile the fuzzy model '{path}': {TestModels.TipperFisBadRuleMessage}");

            var asset = Import("broken.fis", TestModels.TipperFisWithBadRule);

            Assert.That(asset.ErrorLine, Is.EqualTo(40));
        }

        [Test]
        public void AnEmptyFileIsAnImportError()
        {
            LogAssert.Expect(LogType.Error, new Regex(@"could not compile the fuzzy model '.*empty\.fll': The model is empty\.$"));

            var asset = Import("empty.fll", string.Empty);

            Assert.That(asset.IsValid, Is.False);
        }

        [Test]
        public void AModelInsideAPackageImports()
        {
            // The importer reads "Packages/<name>/…" through Path.GetFullPath, which Unity resolves to the package's folder.
            var package = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(FuzzyModelImporter).Assembly);
            if (package == null || (package.source != UnityEditor.PackageManager.PackageSource.Local && package.source != UnityEditor.PackageManager.PackageSource.Embedded))
            {
                Assert.Ignore("The package is read-only in this project (installed from git, a tarball or a registry).");
            }

            var path = $"Packages/{package.name}/Tests/Editor/LotfiImporterTest.fll";
            try
            {
                File.WriteAllText(Path.Combine(package.resolvedPath, "Tests", "Editor", "LotfiImporterTest.fll"), TestModels.TipperFll);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);

                var asset = AssetDatabase.LoadAssetAtPath<FuzzySystemAsset>(path);
                Assert.That(asset, Is.Not.Null);
                Assert.That(asset.Source, Is.EqualTo(TestModels.TipperFll));
                Assert.That(asset.IsValid, Is.True, asset.Error);
            }
            finally
            {
                AssetDatabase.DeleteAsset(path);
            }
        }

        [Test]
        public void AnImportedModelLoadsFromResources()
        {
            AssetDatabase.CreateFolder(Folder, "Resources");
            File.WriteAllText(Folder + "/Resources/lotfi-test-brain.fll", TestModels.TipperFll);
            AssetDatabase.ImportAsset(Folder + "/Resources/lotfi-test-brain.fll", ImportAssetOptions.ForceSynchronousImport);

            var asset = Resources.Load<FuzzySystemAsset>("lotfi-test-brain");

            Assert.That(asset, Is.Not.Null);
            Assert.That(asset.IsValid, Is.True);
        }

        private static FuzzySystemAsset Import(string fileName, string text)
        {
            var path = Folder + "/" + fileName;
            File.WriteAllText(path, text);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            return AssetDatabase.LoadAssetAtPath<FuzzySystemAsset>(path);
        }
    }
}
