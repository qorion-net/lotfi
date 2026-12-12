using System;
using System.Globalization;
using System.Threading;
using Lotfi.IO;
using NUnit.Framework;
using UnityEngine;

namespace Lotfi.Unity.Tests
{
    /// <summary>
    /// Numbers are read, written and shown the same way whatever the current culture: Polish uses a decimal comma, and
    /// a culture-sensitive parse or format would change models and results.
    /// </summary>
    public sealed class CultureTests
    {
        private static readonly string[] Cultures = { "pl-PL", "de-DE", "fr-FR", "ar-SA", "en-US" };

        private CultureInfo _culture;
        private CultureInfo _uiCulture;

        [SetUp]
        public void Remember()
        {
            _culture = Thread.CurrentThread.CurrentCulture;
            _uiCulture = Thread.CurrentThread.CurrentUICulture;
            TestContext.WriteLine($"Current culture of the test thread: {_culture.Name} (decimal separator '{_culture.NumberFormat.NumberDecimalSeparator}')");
        }

        [TearDown]
        public void Restore()
        {
            Thread.CurrentThread.CurrentCulture = _culture;
            Thread.CurrentThread.CurrentUICulture = _uiCulture;
        }

        [Test]
        public void ResultsAndWrittenModelsDoNotDependOnTheCulture()
        {
            var reference = Run(CultureInfo.InvariantCulture);
            foreach (var name in Cultures)
            {
                var culture = CultureInfo.GetCultureInfo(name);
                var run = Run(culture);
                Assert.That(run.Fll, Is.EqualTo(reference.Fll), name);
                Assert.That(run.Fis, Is.EqualTo(reference.Fis), name);
                Assert.That(run.Error, Is.EqualTo(reference.Error), name);
                Assert.That(run.Bits, Is.EqualTo(reference.Bits), name);
            }

            Assert.That(reference.Fll, Does.Contain("term: poor Gaussian 0 1.5"));
            Assert.That(reference.Fis, Does.Contain("[1.5 0]"));
            Assert.That(reference.Error, Is.EqualTo(TestModels.TipperTypoMessage));
        }

        [Test]
        public void UnityFacingTextIsInvariant()
        {
            Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("pl-PL");

            Assert.That(new FuzzyBrainInput("food", 7.5f).ToString(), Is.EqualTo("food = 7.5"));
            var curve = AnimationCurve.Linear(0f, 0f, 1f, 1f);
            var exception = Assert.Throws<ArgumentException>(() => FuzzyCurves.ToDiscrete(curve, 1.5f, 0.5f));
            Assert.That(exception.Message, Does.Contain("[1.5, 0.5]"));
        }

        private static (string Fll, string Fis, string Error, long[] Bits) Run(CultureInfo culture)
        {
            Thread.CurrentThread.CurrentCulture = culture;
            Thread.CurrentThread.CurrentUICulture = culture;

            var asWritten = FllFormat.Read(TestModels.TipperFll);
            var exact = FllFormat.Read(TestModels.TipperFll, new FllReadOptions { Integration = Integration.Auto });
            var matlab = FisFormat.Read(TestModels.TipperFis);
            var fll = FllFormat.Write(asWritten);
            var fis = FisFormat.Write(matlab);
            var reread = new[] { FllFormat.Read(fll), FisFormat.Read(fis), FllFormat.Read(FllFormat.Write(exact)) };

            var originals = new[] { asWritten, matlab, exact };
            var bits = new long[originals.Length * 2 * 11 * 11];
            var n = 0;
            for (var s = 0; s < originals.Length; s++)
            {
                for (var i = 0; i <= 10; i++)
                {
                    for (var j = 0; j <= 10; j++)
                    {
                        var input = new[] { 0.95 * i + 0.25, 0.9 * j + 0.5 };
                        var value = originals[s].Evaluate(input)[0];
                        var again = reread[s].Evaluate(input)[0];
                        Assert.That(BitConverter.DoubleToInt64Bits(again), Is.EqualTo(BitConverter.DoubleToInt64Bits(value)), $"{culture.Name}: a written and re-read model must evaluate identically");
                        bits[n++] = BitConverter.DoubleToInt64Bits(value);
                        bits[n++] = BitConverter.DoubleToInt64Bits(again);
                    }
                }
            }

            FuzzySystemAsset.TryCompile(TestModels.TipperFllWithTypo, FuzzyModelFormat.Fll, FuzzyIntegrationMode.AsWritten, out _, out var error, out _);
            return (fll, fis, error, bits);
        }
    }
}
