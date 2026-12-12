using System;
using System.IO;
using System.Linq;
using Lotfi.Unity.Editor.ModelEditor;
using Lotfi.Unity.Tests;
using NUnit.Framework;

namespace Lotfi.Unity.Editor.Tests.ModelEditor
{
    /// <summary>
    /// The model editor's document: loading through the library, saving with the library's writer, round trips that
    /// must not change a model, numbers independent of the culture, and what saving announces it will drop.
    /// </summary>
    public sealed class DocumentTests
    {
        private static readonly (string Name, string Text, FuzzyModelFormat Format)[] Models =
        {
            ("tipper", TestModels.TipperFll, FuzzyModelFormat.Fll),
            ("tipper.fis", TestModels.TipperFis, FuzzyModelFormat.Fis),
            ("sugeno", TestModels.SugenoFll, FuzzyModelFormat.Fll),
            ("template", FuzzySystemAsset.TemplateSource, FuzzyModelFormat.Fll),
            ("tsukamoto", EditorTestModels.TsukamotoFll, FuzzyModelFormat.Fll),
            ("sugeno-linear", EditorTestModels.SugenoLinearFll, FuzzyModelFormat.Fll),
            ("features", EditorTestModels.FeaturesFll, FuzzyModelFormat.Fll),
        };

        public static string[] ModelNames => Models.Select(m => m.Name).ToArray();

        [TestCaseSource(nameof(ModelNames))]
        public void AnUnchangedModelIsSavedAsTheLibraryWritesIt(string name)
        {
            var model = Models.Single(m => m.Name == name);

            Assert.That(ModelRoundTrip.Check(model.Text, model.Format), Is.GreaterThan(0));
        }

        [TestCaseSource(nameof(ModelNames))]
        public void TheRoundTripDoesNotDependOnTheCulture(string name)
        {
            var model = Models.Single(m => m.Name == name);
            var invariant = ModelValidator.Validate(Load(model.Text, model.Format)).Text;
            string polish = null;

            ModelRoundTrip.InCulture("pl-PL", () =>
            {
                ModelRoundTrip.Check(model.Text, model.Format);
                polish = ModelValidator.Validate(Load(model.Text, model.Format)).Text;
            });

            Assert.That(polish, Is.EqualTo(invariant));
        }

        [Test]
        public void TheNpcBrainSampleRoundTrips()
        {
            var path = PackageFile("Samples~/NpcBrain/Resources/npc-brain.fll");
            if (path == null)
            {
                Assert.Ignore("The package's sample folder is not on disk.");
            }

            Assert.That(ModelRoundTrip.Check(File.ReadAllText(path), FuzzyModelFormat.Fll), Is.GreaterThan(0));
        }

        [Test]
        public void TheDocumentHoldsWhatTheFileSays()
        {
            var document = ModelReader.FromFll(EditorTestModels.FeaturesFll);

            Assert.That(document.name, Is.EqualTo("features"));
            Assert.That(document.inputs.Select(v => v.name), Is.EqualTo(new[] { "obsługa", "speed", "free" }));
            Assert.That(document.inputs.Select(v => v.outOfRange), Is.EqualTo(new[] { OutOfRangePolicy.Clamp, OutOfRangePolicy.Throw, OutOfRangePolicy.Allow }));
            var dobra = document.inputs[0].terms[1];
            Assert.That(dobra.type, Is.EqualTo("Gaussian"));
            Assert.That(dobra.parameters, Is.EqualTo(new[] { 5, 1.5, 0.8 }));
            Assert.That(document.inputs[0].terms[0].parameters, Is.EqualTo(new[] { double.NegativeInfinity, 0, 5 }));
            var tip = document.outputs[0];
            Assert.That((tip.lockRange, tip.aggregation, tip.defuzzifier, tip.integration, double.IsNaN(tip.defaultValue)), Is.EqualTo((true, "Maximum", "Centroid", IntegrationKind.Auto, true)));
            var urgency = document.outputs[1];
            Assert.That((urgency.aggregation, urgency.defuzzifier, urgency.integration, urgency.resolution, urgency.defaultValue), Is.EqualTo(("BoundedSum", "Bisector", IntegrationKind.Riemann, 101, 0.25)));
            Assert.That(document.outputs[2].integration, Is.EqualTo(IntegrationKind.Midpoint));
            Assert.That(document.outputs[2].resolution, Is.EqualTo(200));
            Assert.That(document.implication, Is.EqualTo("AlgebraicProduct"));
            Assert.That(document.rules.Select(r => (r.text, r.weight)), Is.EqualTo(new[]
            {
                ("if obsługa is kiepska or speed is not very slow and free is on then tip is cheap", 1.0),
                ("if obsługa is somewhat dobra then tip is average and urgency is calm", 0.75),
                ("if obsługa is extremely wyśmienita and speed is seldom fast then tip is generous and shout is loud", 1.0),
                ("if speed is speedy then urgency is alert and shout is quiet", 0.0),
            }));
        }

        [Test]
        public void EveryItemHasItsOwnId()
        {
            var document = ModelReader.FromFll(EditorTestModels.FeaturesFll);
            var ids = document.AllVariables().Select(v => v.id)
                .Concat(document.AllVariables().SelectMany(v => v.terms).Select(t => t.id))
                .Concat(document.rules.Select(r => r.id))
                .ToList();

            Assert.That(ids, Is.Unique);
            Assert.That(ids, Has.All.GreaterThan(0).And.All.LessThan(document.nextId));
        }

        [Test]
        public void TheContentKeyChangesWithTheContentOnly()
        {
            var document = ModelReader.FromFll(TestModels.TipperFll);
            var key = document.ContentKey();

            document.nextId += 10;
            document.rules[0].id = 999;
            Assert.That(document.ContentKey(), Is.EqualTo(key), "ids are not content");

            ModelEdits.SetParameter(document, document.inputs[0].terms[0].id, 1, 1.25);
            Assert.That(document.ContentKey(), Is.Not.EqualTo(key));

            ModelEdits.SetParameter(document, document.inputs[0].terms[0].id, 1, 1.5);
            Assert.That(document.ContentKey(), Is.EqualTo(key), "back to the saved state");
        }

        [Test]
        public void ANewModelIsTheMinimalValidModel()
        {
            var text = ModelEdits.NewModelText("guard");
            var system = FuzzySystem.FromFll(text);

            Assert.That(system.Name, Is.EqualTo("guard"));
            Assert.That(system.Inputs.Select(v => v.Terms.Count), Is.EqualTo(new[] { 2 }));
            Assert.That(system.Outputs.Select(v => v.Terms.Count), Is.EqualTo(new[] { 2 }));
            Assert.That(system.Rules.Count, Is.EqualTo(1));
            Assert.That(ModelValidator.Validate(ModelReader.FromFll(text)).Text, Is.EqualTo(text));
            Assert.That(text, Does.Not.Contain("\r"));
            Assert.That(ModelEdits.NewModelText("guard", "\r\n"), Is.EqualTo(text.Replace("\n", "\r\n")));
        }

        [TestCase("my #1 model")]
        [TestCase(" padded ")]
        public void ANewModelLeavesOutANameTheFormatCannotHold(string name)
        {
            Assert.That(FuzzySystem.FromFll(ModelEdits.NewModelText(name)).Name, Is.Empty);
        }

        [Test]
        public void TheLineEndingOfTheFileIsKept()
        {
            var document = ModelReader.FromFll(TestModels.TipperFll.Replace("\n", "\r\n"));

            var text = ModelValidator.Validate(document, "\r\n").Text;

            Assert.That(text, Is.EqualTo(FuzzySystem.FromFll(TestModels.TipperFll).ToFll(new IO.FllWriteOptions { NewLine = "\r\n" })));
        }

        [Test]
        public void SavingAnnouncesTheCommentsDescriptionsAndRuleBlocksItDrops()
        {
            const string text =
                "# A hand-written model.\n" +
                "Engine: commented\n" +
                "description: an engine description\n" +
                "InputVariable: x # the input\n" +
                "  description: x in metres\n" +
                "  range: 0 1\n" +
                "  # lotfi: out-of-range Allow\n" +
                "  term: a Triangle 0 0 1\n" +
                "OutputVariable: y\n" +
                "  description:\n" +
                "  range: 0 1\n" +
                "  defuzzifier: Centroid 100\n" +
                "  aggregation: Maximum\n" +
                "  term: b Triangle 0 1 1\n" +
                "RuleBlock: main\n" +
                "  implication: Minimum\n" +
                "  rule: if x is a then y is b\n" +
                "RuleBlock: extra\n" +
                "  implication: Minimum\n" +
                "  rule: if x is a then y is b with 0.5\n" +
                "RuleBlock: old\n" +
                "  enabled: false\n" +
                "  rule: if x is a then y is b\n" +
                "  rule: if x is a then y is b\n";

            Assert.That(ModelLosses.ScanFll(text), Is.EqualTo(new[]
            {
                "2 comments",
                "2 description lines",
                "the disabled rule block 'old' (2 rules)",
                "the division into 2 rule blocks (their rules become one block)",
            }));
            Assert.That(ModelLosses.ScanFll(TestModels.TipperFll), Is.Empty);
            Assert.That(ModelLosses.ScanFll(FuzzySystem.FromFll(EditorTestModels.FeaturesFll).ToFll()), Is.Empty, "Lotfi directives are kept");
        }

        [Test]
        public void SavingAFisModelAsFllAnnouncesItsCommentsAndOriginalNames()
        {
            var text = "% A MATLAB model\n" + TestModels.TipperFis.Replace("Name='service'", "Name='service quality'");

            var losses = ModelLosses.ScanFis(text, FuzzySystem.FromFis(text));

            Assert.That(losses, Has.Count.EqualTo(2));
            Assert.That(losses[0], Is.EqualTo("1 comment"));
            Assert.That(losses[1], Does.Contain("'service quality' (now 'service_quality')"));
        }

        [Test]
        public void ACommentTypedIntoARuleIsAnnounced()
        {
            var document = ModelReader.FromFll(TestModels.TipperFll);
            ModelEdits.SetRuleText(document, document.rules[1].id, "if service is good then tip is average # usual");

            Assert.That(ModelLosses.ScanRules(document), Is.EqualTo(new[] { "the comment in rule 2" }));
        }

        private static ModelDocument Load(string text, FuzzyModelFormat format) =>
            format == FuzzyModelFormat.Fis ? ModelReader.FromFis(text) : ModelReader.FromFll(text);

        /// <summary>A file of this package on disk, or <c>null</c> when the package folder cannot be found.</summary>
        internal static string PackageFile(string relativePath)
        {
            var root = TestPaths.PackageRoot;
            if (root == null)
            {
                return null;
            }

            var path = Path.Combine(root, relativePath);
            return File.Exists(path) ? path : null;
        }
    }
}
