using System.Linq;
using Lotfi.Unity.Editor.ModelEditor;
using Lotfi.Unity.Tests;
using NUnit.Framework;

namespace Lotfi.Unity.Editor.Tests.ModelEditor
{
    /// <summary>
    /// The edit operations: renames that carry the rules along, new terms in the widest gap, type changes that keep a
    /// term where it was, drag handles that keep a term valid, and Linear consequents that follow the inputs.
    /// </summary>
    public sealed class EditTests
    {
        [Test]
        public void RenamingAVariableRewritesTheRulesThatUseIt()
        {
            var document = ModelReader.FromFll(TestModels.TipperFll);
            var service = document.inputs[0];

            ModelEdits.RenameVariable(document, service.id, "staff");

            Assert.That(document.rules.Select(r => r.text), Is.EqualTo(new[]
            {
                "if staff is poor or food is rancid then tip is cheap",
                "if staff is good then tip is average",
                "if staff is excellent or food is delicious then tip is generous",
            }));
            Assert.That(ModelValidator.Validate(document).IsValid, Is.True);
        }

        [Test]
        public void ANameThatIsAPrefixOfAnotherIsRenamedAlone()
        {
            var document = ModelReader.FromFll(TestModels.TipperFll);
            ModelEdits.RenameVariable(document, document.inputs[1].id, "service_food");
            Assume.That(document.rules[0].text, Is.EqualTo("if service is poor or service_food is rancid then tip is cheap"));

            ModelEdits.RenameVariable(document, document.inputs[0].id, "s");

            Assert.That(document.rules[0].text, Is.EqualTo("if s is poor or service_food is rancid then tip is cheap"));
            Assert.That(ModelValidator.Validate(document).IsValid, Is.True);
        }

        [Test]
        public void TypingThroughAnInvalidNameDoesNotBreakTheRules()
        {
            var document = ModelReader.FromFll(TestModels.TipperFll);
            var service = document.inputs[0];

            ModelEdits.RenameVariable(document, service.id, "staff ");
            ModelEdits.RenameVariable(document, service.id, "staff q");
            Assert.That(document.rules[1].text, Is.EqualTo("if staff is good then tip is average"), "'staff' was valid on the way");
            Assert.That(ModelValidator.Validate(document).Problems.Single().Target, Is.EqualTo(Target.Variable(service.id, Field.Name)), "only the name is a problem");

            ModelEdits.RenameVariable(document, service.id, "staff_quality");

            Assert.That(document.rules[1].text, Is.EqualTo("if staff_quality is good then tip is average"));
            Assert.That(ModelValidator.Validate(document).IsValid, Is.True);
        }

        [Test]
        public void TwoVariablesCanSwapNames()
        {
            var document = ModelReader.FromFll(TestModels.TipperFll);
            var (service, food) = (document.inputs[0], document.inputs[1]);

            ModelEdits.RenameVariable(document, service.id, "food");
            Assert.That(ModelValidator.Validate(document).Problems.Single().Target, Is.EqualTo(Target.Variable(service.id, Field.Name)));
            ModelEdits.RenameVariable(document, food.id, "service");
            Assert.That(ModelValidator.Validate(document).IsValid, Is.False, "the rules still use the old names, which are now swapped");
            ModelEdits.RenameVariable(document, service.id, "tmp");
            ModelEdits.RenameVariable(document, service.id, "food");

            Assert.That(document.rules[0].text, Is.EqualTo("if food is poor or service is rancid then tip is cheap"));
            Assert.That(ModelValidator.Validate(document).IsValid, Is.True);
        }

        [Test]
        public void RenamingATermRewritesItsUsesIncludingHedgedAndNegatedOnes()
        {
            var document = ModelReader.FromFll(EditorTestModels.FeaturesFll);
            var speed = document.inputs[1];
            var slow = speed.terms[0];

            ModelEdits.RenameTerm(document, slow.id, "crawling");

            Assert.That(document.rules[0].text, Is.EqualTo("if obsługa is kiepska or speed is not very crawling and free is on then tip is cheap"), "the canonical text the library gives, renamed");
            Assert.That(ModelValidator.Validate(document).IsValid, Is.True);
        }

        [Test]
        public void RenamingATermLeavesTheSameNameOfOtherVariablesAlone()
        {
            var document = ModelReader.FromFll(TestModels.TipperFll.Replace("good Gaussian", "cheap Gaussian").Replace("service is good", "service is cheap"));
            var cheapService = document.inputs[0].terms[1];

            ModelEdits.RenameTerm(document, cheapService.id, "fine");

            Assert.That(document.rules[1].text, Is.EqualTo("if service is fine then tip is average"));
            Assert.That(document.rules[0].text, Is.EqualTo("if service is poor or food is rancid then tip is cheap"));
        }

        [Test]
        public void ANewTermGoesIntoTheWidestGapAsATriangle()
        {
            var document = ModelReader.FromFll(TestModels.TipperFll);
            var tip = document.outputs[0];

            var term = ModelEdits.AddTerm(document, tip.id);

            // Peaks at 5, 15 and 25 and the ends 0 and 30: the widest gaps are 10 wide, the first one is [5, 15].
            Assert.That((term.name, term.type), Is.EqualTo(("term4", "Triangle")));
            Assert.That(term.parameters, Is.EqualTo(new[] { 5.0, 10, 15 }));
            Assert.That(tip.terms.Last(), Is.SameAs(term));
            Assert.That(ModelValidator.Validate(document).IsValid, Is.True);
        }

        [Test]
        public void ANewTermOfAnEmptyVariableSpansTheRange()
        {
            var document = ModelReader.FromFll(TestModels.TipperFll);
            var input = ModelEdits.AddVariable(document, input: true);
            ModelEdits.SetRange(document, input.id, -2, 3);

            var first = ModelEdits.AddTerm(document, input.id);
            var second = ModelEdits.AddTerm(document, input.id);

            Assert.That(first.parameters, Is.EqualTo(new[] { -2.0, 0.5, 3 }));
            Assert.That(second.parameters, Is.EqualTo(new[] { -2.0, -0.75, 0.5 }));
            Assert.That(second.name, Is.EqualTo("term2"));
        }

        [Test]
        public void ANewTermKeepsTheKindOfAWeightedOutput()
        {
            var sugeno = ModelReader.FromFll(TestModels.SugenoFll);
            var tsukamoto = ModelReader.FromFll(EditorTestModels.TsukamotoFll);

            Assert.That(ModelEdits.AddTerm(sugeno, sugeno.outputs[0].id).type, Is.EqualTo("Constant"));
            Assert.That(ModelEdits.AddTerm(tsukamoto, tsukamoto.outputs[0].id).type, Is.EqualTo("Ramp"));
            Assert.That(ModelValidator.Validate(sugeno).IsValid, Is.True);
            Assert.That(ModelValidator.Validate(tsukamoto).IsValid, Is.True);
        }

        [Test]
        public void ChangingATermsTypeKeepsItWhereItWas()
        {
            var document = ModelReader.FromFll(TestModels.TipperFll);
            var cheap = document.outputs[0].terms[0];

            ModelEdits.SetTermType(document, cheap.id, "Trapezoid");
            Assert.That(cheap.parameters, Is.EqualTo(new[] { 0.0, 2.5, 7.5, 10 }));

            ModelEdits.SetTermType(document, cheap.id, "Gaussian");
            Assert.That(cheap.parameters[0], Is.EqualTo(5.0));
        }

        [Test]
        public void EveryTypeAnInputTermCanTakeGivesAValidModel()
        {
            foreach (var type in TermCatalog.Types.Where(t => !TermCatalog.IsSugeno(t.Name)))
            {
                var document = ModelReader.FromFll(TestModels.TipperFll);
                var term = document.inputs[1].terms[0];

                ModelEdits.SetTermType(document, term.id, type.Name);

                Assert.That(ModelRoundTrip.Describe(ModelValidator.Validate(document)), Is.Empty, type.Name);
            }
        }

        [Test]
        public void EveryChoiceTheEditorOffersIsOneTheLibraryAccepts()
        {
            // The editor lists the names itself (the library keeps its tables internal); each must read back as chosen.
            foreach (var norm in TermCatalog.TNorms)
            {
                Assert.That(TNorm.TryFromName(norm, out _), Is.True, norm);
                var document = ModelReader.FromFll(TestModels.TipperFll);
                ModelEdits.SetConjunction(document, norm);
                ModelEdits.SetImplication(document, norm);
                Assert.That(ModelValidator.Validate(document).System?.Conjunction.Name, Is.EqualTo(norm));
            }

            foreach (var norm in TermCatalog.SNorms)
            {
                Assert.That(SNorm.TryFromName(norm, out _), Is.True, norm);
                var document = ModelReader.FromFll(TestModels.TipperFll);
                ModelEdits.SetDisjunction(document, norm);
                ModelEdits.SetAggregation(document, norm);
                Assert.That(ModelValidator.Validate(document).System?.Outputs[0].Aggregation.Name, Is.EqualTo(norm));
            }

            foreach (var defuzzifier in TermCatalog.Defuzzifiers)
            {
                var document = ModelReader.FromFll(TermCatalog.IsWeightedDefuzzifier(defuzzifier) ? TestModels.SugenoFll : TestModels.TipperFll);
                ModelEdits.SetDefuzzifier(document, document.outputs[0].id, defuzzifier);
                Assert.That(ModelValidator.Validate(document).System?.Outputs[0].Defuzzifier.Name, Is.EqualTo(defuzzifier));
            }
        }

        [Test]
        public void TheHeightIsWrittenOnlyWhenItIsNotOne()
        {
            var document = ModelReader.FromFll(TestModels.TipperFll);
            var cheap = document.outputs[0].terms[0];

            ModelEdits.SetHeight(document, cheap.id, 0.5);
            Assert.That(cheap.parameters, Is.EqualTo(new[] { 0.0, 5, 10, 0.5 }));
            Assert.That(TermCatalog.Height(cheap, 2), Is.EqualTo(0.5));

            ModelEdits.SetHeight(document, cheap.id, 1);
            Assert.That(cheap.parameters, Is.EqualTo(new[] { 0.0, 5, 10 }));
        }

        [Test]
        public void DraggingAVertexStopsAtItsNeighbours()
        {
            var document = ModelReader.FromFll(TestModels.TipperFll);
            var cheap = document.outputs[0].terms[0];

            ModelEdits.DragHandle(document, cheap.id, 1, 12.3456, snapToGrid: false);
            Assert.That(cheap.parameters, Is.EqualTo(new[] { 0.0, 10, 10 }), "b ≤ c");

            ModelEdits.DragHandle(document, cheap.id, 1, 4.56789, snapToGrid: false);
            Assert.That(cheap.parameters, Is.EqualTo(new[] { 0.0, 4.57, 10 }), "a short decimal finer than 1/1000 of the range");

            ModelEdits.DragHandle(document, cheap.id, 0, -7, snapToGrid: false);
            Assert.That(cheap.parameters[0], Is.EqualTo(0.0), "kept in the range");

            ModelEdits.DragHandle(document, cheap.id, 2, 7.4, snapToGrid: true);
            Assert.That(cheap.parameters[2], Is.EqualTo(7.5), "Ctrl snaps to 1/100 of the range (0.3)");
            Assert.That(ModelValidator.Validate(document).IsValid, Is.True);
        }

        [Test]
        public void DraggingKeepsRampsAndWidthsValid()
        {
            var document = ModelReader.FromFll(EditorTestModels.FeaturesFll);
            var tip = document.outputs[0];
            var generous = tip.terms[2];
            var calm = document.outputs[1].terms[0];

            ModelEdits.DragHandle(document, generous.id, 1, 25, snapToGrid: false);
            Assert.That(generous.parameters[1], Is.GreaterThan(0), "a Gaussian keeps a positive width");
            ModelEdits.DragHandle(document, generous.id, 1, 21, snapToGrid: false);
            Assert.That(generous.parameters[1], Is.EqualTo(4.0), "the width follows the distance from the centre");

            ModelEdits.DragHandle(document, calm.id, 0, 0, snapToGrid: false);
            Assert.That(calm.parameters[0], Is.GreaterThan(calm.parameters[1]), "a falling ramp stays falling");
            Assert.That(ModelValidator.Validate(document).IsValid, Is.True);
        }

        [Test]
        public void TheHandlesOfATermAreItsBreakpoints()
        {
            var document = ModelReader.FromFll(EditorTestModels.FeaturesFll);

            var kiepska = TermCatalog.Handles(document.inputs[0].terms[0], 3);
            var dobra = TermCatalog.Handles(document.inputs[0].terms[1], 3);
            var slow = TermCatalog.Handles(document.inputs[1].terms[0], 3);

            Assert.That(kiepska.Select(h => (h.Parameter, h.X, h.Y)), Is.EqualTo(new[] { (1, 0.0, 1.0), (2, 5.0, 0.0) }), "no handle at −∞");
            Assert.That(dobra.Select(h => (h.Parameter, h.IsWidth)), Is.EqualTo(new[] { (0, false), (1, true) }));
            Assert.That(dobra[0].Y, Is.EqualTo(0.8), "at the height");
            Assert.That(slow, Is.Empty, "a Discrete term is edited through its fields");
        }

        [Test]
        public void LinearCoefficientsFollowTheInputs()
        {
            var document = ModelReader.FromFll(EditorTestModels.SugenoLinearFll);
            var before = ModelValidator.Validate(document).System;
            var a = document.outputs[0].terms[0];
            Assert.That(a.parameters, Is.EqualTo(new[] { 2, -1.5, 5 }));

            var extra = ModelEdits.AddVariable(document, input: true);
            Assert.That(a.parameters, Is.EqualTo(new[] { 2, -1.5, 0, 5 }), "a zero coefficient for the new input, before the constant");
            var after = ModelValidator.Validate(document).System;
            Assert.That(after, Is.Not.Null);
            Assert.That(after.Evaluate(4, -2, 0.7)[0], Is.EqualTo(before.Evaluate(4, -2)[0]), "the new input changes nothing");

            ModelEdits.MoveVariable(document, extra.id, 0);
            Assert.That(a.parameters, Is.EqualTo(new[] { 0, 2, -1.5, 5 }));
            ModelEdits.RemoveVariable(document, document.inputs[1].id);
            Assert.That(a.parameters, Is.EqualTo(new[] { 0, -1.5, 5 }));
        }

        [Test]
        public void ANewOutputTakesTheDefuzzificationOfTheFirst()
        {
            var document = ModelReader.FromFll(EditorTestModels.FeaturesFll);

            var output = ModelEdits.AddVariable(document, input: false);

            Assert.That(output.name, Is.EqualTo("output"));
            Assert.That((output.aggregation, output.defuzzifier, output.integration), Is.EqualTo(("Maximum", "Centroid", IntegrationKind.Auto)));
            Assert.That(ModelEdits.AddVariable(document, input: false).name, Is.EqualTo("output2"));
            Assert.That(ModelValidator.Validate(document).IsValid, Is.True, "outputs without terms or rules are valid");
        }

        [Test]
        public void ATrailingWeightInTheTextMovesIntoTheWeight()
        {
            var document = ModelReader.FromFll(TestModels.TipperFll);
            var rule = document.rules[0];

            ModelEdits.SetRuleText(document, rule.id, "if service is poor then tip is cheap with 0.25");

            Assert.That((rule.text, rule.weight), Is.EqualTo(("if service is poor then tip is cheap", 0.25)));
            Assert.That(ModelValidator.Validate(document).System.Rules[0].Weight, Is.EqualTo(0.25));
        }

        [TestCase(1.5, 1.0)]
        [TestCase(-0.5, 0.0)]
        [TestCase(0.3, 0.3)]
        public void AWeightStaysInItsRange(double typed, double expected)
        {
            var document = ModelReader.FromFll(TestModels.TipperFll);

            ModelEdits.SetRuleWeight(document, document.rules[0].id, typed);

            Assert.That(document.rules[0].weight, Is.EqualTo(expected));
            Assert.That(ModelValidator.Validate(document).IsValid, Is.True);
        }

        [Test]
        public void RulesMoveAndTheirNumbersFollow()
        {
            var document = ModelReader.FromFll(TestModels.TipperFll);
            var last = document.rules[2];
            ModelEdits.SetRuleText(document, last.id, "if food is tasty then tip is generous");

            ModelEdits.MoveRule(document, last.id, 0);

            Assert.That(document.rules[0], Is.SameAs(last));
            Assert.That(ModelValidator.Validate(document).Problems.Single().Summary, Does.StartWith("Rule 1,"));
        }

        [Test]
        public void SettingsApplyToEveryOutput()
        {
            var document = ModelReader.FromFll(EditorTestModels.FeaturesFll);
            Assert.That(ModelEdits.CommonAggregation(document), Is.Null, "the outputs differ");
            Assert.That(ModelEdits.TryGetCommonIntegration(document, out _, out _), Is.False);

            ModelEdits.SetAggregation(document, "AlgebraicSum");
            ModelEdits.SetIntegration(document, IntegrationKind.Trapezoid, 1);

            Assert.That(ModelEdits.CommonAggregation(document), Is.EqualTo("AlgebraicSum"));
            Assert.That(ModelEdits.TryGetCommonIntegration(document, out var kind, out var resolution), Is.True);
            Assert.That((kind, resolution), Is.EqualTo((IntegrationKind.Trapezoid, 2)), "the resolution is kept within the library's limits");
            var system = ModelValidator.Validate(document).System;
            Assert.That(system.Outputs.Select(o => o.Defuzzifier.Integration.ToString()), Has.All.EqualTo("Trapezoid(2)"));
        }

        [Test]
        public void DiscretePointsCanBeAddedAndRemoved()
        {
            var document = ModelReader.FromFll(EditorTestModels.FeaturesFll);
            var slow = document.inputs[1].terms[0];

            ModelEdits.AddDiscretePoint(document, slow.id);
            Assert.That(slow.parameters, Is.EqualTo(new[] { -1, 1, 0, 0.25, 1, 0, 1, 0 }));
            ModelEdits.RemoveDiscretePoint(document, slow.id, 1);
            Assert.That(slow.parameters, Is.EqualTo(new[] { -1.0, 1, 1, 0, 1, 0 }));
            Assert.That(ModelValidator.Validate(document).IsValid, Is.True);
        }
    }
}
