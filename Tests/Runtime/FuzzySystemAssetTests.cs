using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace Lotfi.Unity.Tests
{
    public sealed class FuzzySystemAssetTests
    {
        private readonly List<FuzzySystemAsset> _assets = new List<FuzzySystemAsset>();

        [TearDown]
        public void DestroyAssets()
        {
            foreach (var asset in _assets)
            {
                UnityEngine.Object.DestroyImmediate(asset);
            }

            _assets.Clear();
        }

        [Test]
        public void FllAsWrittenSamplesLikeFuzzyLite()
        {
            var system = Create(TestModels.TipperFll, FuzzyModelFormat.Fll, FuzzyIntegrationMode.AsWritten).System;

            Assert.That(system.Outputs[0].Defuzzifier.Integration, Is.EqualTo(Integration.Midpoint(100)));
            TestModels.AssertClose(TestModels.TipperFllAsWritten, system.Evaluate(3.0, 8.0)[0]);
        }

        [Test]
        public void FisAsWrittenSamplesLikeMatlab()
        {
            var system = Create(TestModels.TipperFis, FuzzyModelFormat.Fis, FuzzyIntegrationMode.AsWritten).System;

            Assert.That(system.Outputs[0].Defuzzifier.Integration, Is.EqualTo(Integration.Riemann(101)));
            TestModels.AssertClose(TestModels.TipperFisAsWritten, system.Evaluate(3.0, 8.0)[0]);
        }

        [TestCase(FuzzyModelFormat.Fll, FuzzyIntegrationMode.Auto)]
        [TestCase(FuzzyModelFormat.Fll, FuzzyIntegrationMode.Exact)]
        [TestCase(FuzzyModelFormat.Fis, FuzzyIntegrationMode.Auto)]
        [TestCase(FuzzyModelFormat.Fis, FuzzyIntegrationMode.Exact)]
        public void AutoAndExactGiveTheExactCentroid(FuzzyModelFormat format, FuzzyIntegrationMode mode)
        {
            var asset = Create(format == FuzzyModelFormat.Fis ? TestModels.TipperFis : TestModels.TipperFll, format, mode);

            Assert.That(asset.IsValid, Is.True, asset.Error);
            Assert.That(asset.Error, Is.Null);
            Assert.That(asset.ErrorLine, Is.Zero);
            TestModels.AssertClose(TestModels.TipperExact, asset.System.Evaluate(3.0, 8.0)[0]);
            TestModels.AssertClose(TestModels.TipperExactSecondCase, asset.System.Evaluate(7.5, 2.0)[0]);
        }

        [Test]
        public void ExactRefusesAnOutputThatCannotBeIntegratedExactly()
        {
            var smooth = TestModels.TipperFll.Replace("term: cheap Triangle 0 5 10", "term: cheap Gaussian 5 2");
            var asset = Create(smooth, FuzzyModelFormat.Fll, FuzzyIntegrationMode.Exact);

            Assert.That(asset.IsValid, Is.False);
            Assert.That(asset.Error, Does.Contain("cheap"));
            Assert.That(Create(smooth, FuzzyModelFormat.Fll, FuzzyIntegrationMode.Auto).IsValid, Is.True);
        }

        [Test]
        public void ACompileErrorIsReportedWithItsLineInsteadOfThrown()
        {
            var asset = Create(TestModels.TipperFllWithTypo, FuzzyModelFormat.Fll, FuzzyIntegrationMode.AsWritten);

            Assert.That(asset.IsValid, Is.False);
            Assert.That(asset.TryGetSystem(out var system), Is.False);
            Assert.That(system, Is.Null);
            Assert.That(asset.Error, Is.EqualTo(TestModels.TipperTypoMessage));
            Assert.That(asset.ErrorLine, Is.EqualTo(TestModels.TipperTypoLine));
            var exception = Assert.Throws<InvalidOperationException>(() => _ = asset.System);
            Assert.That(exception.Message, Does.Contain(TestModels.TipperTypoMessage));
        }

        [Test]
        public void AFisErrorIsReportedWithItsLine()
        {
            var asset = Create(TestModels.TipperFisWithBadRule, FuzzyModelFormat.Fis, FuzzyIntegrationMode.AsWritten);

            Assert.That(asset.Error, Is.EqualTo(TestModels.TipperFisBadRuleMessage));
            Assert.That(asset.ErrorLine, Is.EqualTo(40));
        }

        [TestCase("")]
        [TestCase("   \n\t\r\n")]
        [TestCase(null)]
        public void AnEmptyModelIsReported(string text)
        {
            var asset = Create(text, FuzzyModelFormat.Fll, FuzzyIntegrationMode.AsWritten);

            Assert.That(asset.IsValid, Is.False);
            Assert.That(asset.Error, Is.EqualTo("The model is empty."));
            Assert.That(asset.Source, Is.Not.Null);
        }

        [Test]
        public void TruncatedAndGarbledModelsNeverThrow()
        {
            // Every prefix of both models (cut at each line end and in the middle of each line) plus a few garbled texts:
            // reading must return an error or a system, never throw. Inputs are short and flat, so nothing can recurse deeply.
            var texts = new List<(string Text, FuzzyModelFormat Format)>();
            foreach (var (model, format) in new[] { (TestModels.TipperFll, FuzzyModelFormat.Fll), (TestModels.TipperFis, FuzzyModelFormat.Fis) })
            {
                for (var end = model.IndexOf('\n'); end >= 0; end = model.IndexOf('\n', end + 1))
                {
                    var start = model.LastIndexOf('\n', Math.Max(0, end - 1)) + 1;
                    texts.Add((model.Substring(0, end + 1), format));
                    texts.Add((model.Substring(0, start + ((end - start) / 2)), format));
                }
            }

            foreach (var format in new[] { FuzzyModelFormat.Fll, FuzzyModelFormat.Fis })
            {
                texts.Add(("\0\0\0", format));
                texts.Add(("Engine:", format));
                texts.Add(("[System]\nNumInputs=99999999999999999999\n", format));
                texts.Add((TestModels.TipperFll.Replace("10", "1e400"), format));
                texts.Add((TestModels.TipperFis.Replace("10", "NaN"), format));
                texts.Add((TestModels.TipperFll.Replace(" ", "\t"), format));
                texts.Add((TestModels.TipperFll.Replace("Centroid 100", "Centroid 2000000"), format));
            }

            var failures = 0;
            foreach (var (text, format) in texts)
            {
                var compiled = FuzzySystemAsset.TryCompile(text, format, FuzzyIntegrationMode.AsWritten, out var system, out var error, out var line);
                Assert.That(compiled, Is.EqualTo(system != null));
                if (!compiled)
                {
                    failures++;
                    Assert.That(error, Is.Not.Null.And.Not.Empty);
                    Assert.That(error, Does.Not.StartWith("Unexpected "), "an exception other than a format error escaped the reader: " + error);
                    Assert.That(line, Is.GreaterThanOrEqualTo(0));
                }
            }

            Assert.That(failures, Is.GreaterThan(texts.Count / 2));
        }

        [Test]
        public void TheCompiledSystemIsCachedUntilTheSourceChanges()
        {
            var asset = Create(TestModels.TipperFll, FuzzyModelFormat.Fll, FuzzyIntegrationMode.Auto);
            var first = asset.System;

            Assert.That(asset.System, Is.SameAs(first));

            asset.SetSource(TestModels.TipperFis, FuzzyModelFormat.Fis, FuzzyIntegrationMode.AsWritten);
            Assert.That(asset.System, Is.Not.SameAs(first));
            Assert.That(asset.Format, Is.EqualTo(FuzzyModelFormat.Fis));
            Assert.That(asset.IntegrationMode, Is.EqualTo(FuzzyIntegrationMode.AsWritten));
            TestModels.AssertClose(TestModels.TipperFisAsWritten, asset.System.Evaluate(3.0, 8.0)[0]);

            asset.SetSource(TestModels.TipperFllWithTypo, FuzzyModelFormat.Fll);
            Assert.That(asset.IsValid, Is.False);
            asset.SetSource(TestModels.TipperFll, FuzzyModelFormat.Fll, FuzzyIntegrationMode.Auto);
            Assert.That(asset.IsValid, Is.True);
            Assert.That(asset.Error, Is.Null);
        }

        [Test]
        public void ANewAssetStartsWithAWorkingTemplate()
        {
            var asset = ScriptableObject.CreateInstance<FuzzySystemAsset>();
            _assets.Add(asset);

            Assert.That(asset.Source, Is.EqualTo(FuzzySystemAsset.TemplateSource));
            Assert.That(asset.IsValid, Is.True, asset.Error);
            TestModels.AssertClose(TestModels.GuardAtFourAndAHalf, asset.System.Evaluate(4.5)[0]);
        }

        [Test]
        public void TryCompileReportsWithoutAnAsset()
        {
            Assert.That(FuzzySystemAsset.TryCompile(TestModels.SugenoFll, FuzzyModelFormat.Fll, FuzzyIntegrationMode.Exact, out var system, out var error, out var line), Is.True, error);
            Assert.That(system.Kind, Is.EqualTo(SystemKind.Sugeno));
            Assert.That(system.Evaluate(2.5)[0], Is.EqualTo(10.625));
            Assert.That(line, Is.Zero);

            Assert.That(FuzzySystemAsset.TryCompile(TestModels.TipperFll, FuzzyModelFormat.Fis, FuzzyIntegrationMode.AsWritten, out system, out error, out line), Is.False);
            Assert.That(system, Is.Null);
            Assert.That(error, Is.Not.Empty);
        }

        private FuzzySystemAsset Create(string text, FuzzyModelFormat format, FuzzyIntegrationMode mode)
        {
            var asset = FuzzySystemAsset.Create(text, format, mode);
            _assets.Add(asset);
            return asset;
        }
    }
}
