using System.Linq;
using Lotfi.Unity.Editor.ModelEditor;
using Lotfi.Unity.Tests;
using NUnit.Framework;

namespace Lotfi.Unity.Editor.Tests.ModelEditor
{
    /// <summary>
    /// Validation: every problem is found by the library, shown at the item and field that caused it, in the message a
    /// user gets when the same model is loaded from a file; independent problems are all reported; a model with a
    /// problem is never valid and has nothing to save.
    /// </summary>
    public sealed class ValidationTests
    {
        [Test]
        public void AValidModelHasTheTextToSave()
        {
            var result = ModelValidator.Validate(ModelReader.FromFll(TestModels.TipperFll));

            Assert.That(result.IsValid, Is.True);
            Assert.That(result.System, Is.Not.Null);
            Assert.That(result.Text, Is.Not.Null);
            Assert.That(result.RuleIds.Count, Is.EqualTo(3));
        }

        [Test]
        public void ABrokenRuleIsReportedAtTheRuleInTheParsersWords()
        {
            var document = ModelReader.FromFll(TestModels.TipperFll);
            var rule = document.rules[2];
            ModelEdits.SetRuleText(document, rule.id, "if service is excelent or food is delicious then tip is generous");

            var result = ModelValidator.Validate(document);

            var problem = result.Problems.Single();
            Assert.That(problem.Target, Is.EqualTo(Target.Rule(rule.id)));
            Assert.That(problem.Message, Is.EqualTo(LibraryMessage(TestModels.TipperFll.Replace("service is excellent or", "service is excelent or"))));
            Assert.That(problem.Message, Does.StartWith("Rule 3, column 15: unknown term 'excelent' for variable 'service'. Did you mean 'excellent'?"));
            Assert.That(problem.Column, Is.EqualTo(15));
            Assert.That(result.IsValid, Is.False);
            Assert.That(result.Text, Is.Null, "nothing to save");
            Assert.That(result.System, Is.Null);
        }

        [Test]
        public void EveryBrokenRuleIsReportedWithItsOwnNumber()
        {
            var document = ModelReader.FromFll(TestModels.TipperFll);
            ModelEdits.SetRuleText(document, document.rules[0].id, "if service is pour then tip is cheap");
            ModelEdits.SetRuleText(document, document.rules[2].id, "if food is delicious then tip");

            var problems = ModelValidator.Validate(document).Problems;

            Assert.That(problems.Select(p => p.Target), Is.EqualTo(new[] { Target.Rule(document.rules[0].id), Target.Rule(document.rules[2].id) }));
            Assert.That(problems[0].Summary, Does.StartWith("Rule 1, column 15: unknown term 'pour'"));
            Assert.That(problems[1].Summary, Is.EqualTo("Rule 3, column 30: expected 'is' after 'tip', but found the end of the rule."));
        }

        [Test]
        public void AnEmptyRuleIsAProblem()
        {
            var document = ModelReader.FromFll(TestModels.TipperFll);
            var rule = ModelEdits.AddRule(document);

            var problem = ModelValidator.Validate(document).Problems.Single();

            Assert.That(problem.Target, Is.EqualTo(Target.Rule(rule.id)));
            Assert.That(problem.Summary, Does.Contain("the rule is empty"));
        }

        [Test]
        public void TheProblemOfAWeightedRuleIsInItsText()
        {
            var document = ModelReader.FromFll(EditorTestModels.TsukamotoFll);
            var rule = document.rules[1];
            ModelEdits.SetRuleText(document, rule.id, "if pressure is low then valve");
            Assert.That(rule.weight, Is.EqualTo(0.8));

            var problem = ModelValidator.Validate(document).Problems.Single();

            Assert.That(problem.Target, Is.EqualTo(Target.Rule(rule.id)));
            Assert.That(problem.Message, Does.Not.Contain("with"), "the weight is not part of the text the user edits");
            Assert.That(problem.Summary, Is.EqualTo("Rule 2, column 30: expected 'is' after 'valve', but found the end of the rule."));
        }

        [Test]
        public void InvalidParametersAreReportedAtTheTermAndTheOtherProblemsToo()
        {
            var document = ModelReader.FromFll(TestModels.TipperFll);
            var cheap = document.outputs[0].terms[0];
            ModelEdits.SetParameter(document, cheap.id, 1, 12);
            ModelEdits.SetRuleText(document, document.rules[1].id, "if service is god then tip is average");

            var problems = ModelValidator.Validate(document).Problems;

            Assert.That(problems.Select(p => p.Target), Is.EqualTo(new[] { Target.Term(document.outputs[0].id, cheap.id, Field.Parameters), Target.Rule(document.rules[1].id) }));
            Assert.That(problems[0].Message, Is.EqualTo(LibraryMessage(TestModels.TipperFll.Replace("cheap Triangle 0 5 10", "cheap Triangle 0 12 10"))));
            Assert.That(problems[0].Message, Does.Contain("Triangle requires a ≤ b ≤ c"));
        }

        [Test]
        public void AnInvalidRangeIsReportedAtTheRange()
        {
            var document = ModelReader.FromFll(TestModels.TipperFll);
            var food = document.inputs[1];
            ModelEdits.SetRange(document, food.id, 10, 0);

            var problem = ModelValidator.Validate(document).Problems.Single();

            Assert.That(problem.Target, Is.EqualTo(Target.Variable(food.id, Field.Range)));
            Assert.That(problem.Message, Is.EqualTo("the range of input variable 'food' must be finite with min < max, but is [10, 0]."));
        }

        [Test]
        public void InvalidAndDuplicateNamesAreReportedAtTheNameInTheBuildersWords()
        {
            var document = ModelReader.FromFll(TestModels.TipperFll);
            var service = document.inputs[0];
            var food = document.inputs[1];
            var good = service.terms[1];
            ModelEdits.RenameVariable(document, service.id, "service quality");
            ModelEdits.RenameVariable(document, food.id, "tip");
            ModelEdits.RenameTerm(document, good.id, "poor");

            var problems = ModelValidator.Validate(document).Problems;

            // Each problem is at the item being renamed, and the rules, which still use the old names, are not affected.
            Assert.That(problems.Select(p => (p.Target, p.Message)), Is.EqualTo(new[]
            {
                (Target.Variable(service.id, Field.Name), "Input variable name is invalid: 'service quality' is not a valid name (use letters, digits and '_', starting with a letter or '_')."),
                (Target.Term(service.id, good.id, Field.Name), "Input 'service' already has a term named 'poor'."),
                (Target.Variable(food.id, Field.Name), "Input 'tip': a variable with this name already exists (names must be unique across inputs and outputs)."),
            }));
            Assert.That(document.rules[0].text, Is.EqualTo("if service is poor or food is rancid then tip is cheap"));
        }

        [TestCase("if")]
        [TestCase("very")]
        [TestCase("2fast")]
        [TestCase("")]
        public void ReservedAndMalformedTermNamesAreReported(string name)
        {
            var document = ModelReader.FromFll(TestModels.TipperFll);
            var cheap = document.outputs[0].terms[0];
            ModelEdits.RenameTerm(document, cheap.id, name);

            var problem = ModelValidator.Validate(document).Problems[0];

            Assert.That(problem.Target, Is.EqualTo(Target.Term(document.outputs[0].id, cheap.id, Field.Name)));
            Assert.That(problem.Message, Does.StartWith("Output 'tip': invalid term name: "));
        }

        [Test]
        public void RemovingATermThatRulesUseLeavesTheRulesWithTheParsersMessage()
        {
            var document = ModelReader.FromFll(TestModels.TipperFll);
            ModelEdits.RemoveTerm(document, document.inputs[1].terms[0].id);

            var problems = ModelValidator.Validate(document).Problems;

            Assert.That(document.rules, Has.Count.EqualTo(3), "nothing is deleted by cascade");
            Assert.That(problems.Select(p => p.Target), Is.EqualTo(new[] { Target.Rule(document.rules[0].id) }));
            Assert.That(problems[0].Summary, Is.EqualTo("Rule 1, column 31: unknown term 'rancid' for variable 'food'."));
        }

        [Test]
        public void RemovingAVariableThatRulesUseLeavesTheRulesWithTheParsersMessage()
        {
            var document = ModelReader.FromFll(TestModels.TipperFll);
            ModelEdits.RemoveVariable(document, document.inputs[1].id);

            var problems = ModelValidator.Validate(document).Problems;

            Assert.That(problems.Select(p => p.Target), Is.EqualTo(new[] { Target.Rule(document.rules[0].id), Target.Rule(document.rules[2].id) }));
            Assert.That(problems[0].Summary, Does.StartWith("Rule 1, column 23: unknown input variable 'food'."));
        }

        [Test]
        public void AWeightedDefuzzifierOnMamdaniTermsIsReportedAtTheTermThatDoesNotFit()
        {
            var document = ModelReader.FromFll(TestModels.TipperFll);
            var tip = document.outputs[0];
            ModelEdits.SetDefuzzifier(document, tip.id, "WeightedAverage");

            var problem = ModelValidator.Validate(document).Problems.Single();

            Assert.That(problem.Target, Is.EqualTo(Target.Term(tip.id, tip.terms[0].id, Field.Type)));
            Assert.That(problem.Message, Does.StartWith("term 'cheap' (Triangle) is not monotonic, but output variable 'tip' uses WeightedAverage"));
        }

        [Test]
        public void ASugenoTermOnAnInputIsReportedAtItsType()
        {
            var document = ModelReader.FromFll(TestModels.TipperFll);
            var poor = document.inputs[0].terms[0];
            ModelEdits.SetTermType(document, poor.id, "Constant");

            var problem = ModelValidator.Validate(document).Problems.Single();

            Assert.That(problem.Target, Is.EqualTo(Target.Term(document.inputs[0].id, poor.id, Field.Type)));
            Assert.That(problem.Message, Does.Contain("Takagi-Sugeno consequents and cannot describe input variable 'service'"));
        }

        [Test]
        public void AModelWithoutRulesReportsItOnTheRulesPage()
        {
            var document = ModelReader.FromFll(TestModels.TipperFll);
            foreach (var rule in document.rules.ToList())
            {
                ModelEdits.RemoveRule(document, rule.id);
            }

            var problem = ModelValidator.Validate(document).Problems.Single();

            Assert.That(problem.Target.Kind, Is.EqualTo(TargetKind.Rules));
            Assert.That(problem.Message, Does.Contain("The system has no rules"));
        }

        [TestCase("tipper # v2", "contains '#'")]
        [TestCase(" tipper", "leading or trailing whitespace")]
        public void AnEngineNameTheFormatCannotHoldIsReportedInSettings(string name, string reason)
        {
            var document = ModelReader.FromFll(TestModels.TipperFll);
            ModelEdits.SetName(document, name);

            var problem = ModelValidator.Validate(document).Problems.Single();

            Assert.That(problem.Target, Is.EqualTo(Target.Setting(Field.Name)));
            Assert.That(problem.Message, Does.Contain(reason));
        }

        [Test]
        public void ExactIntegrationOfASmoothOutputIsAModelProblemOfThatOutput()
        {
            var document = ModelReader.FromFll(EditorTestModels.FeaturesFll);
            ModelEdits.SetIntegration(document, IntegrationKind.Exact, 100);

            var problem = ModelValidator.Validate(document).Problems.Single();

            Assert.That(problem.Target, Is.EqualTo(Target.Variable(document.outputs[0].id)));
            Assert.That(problem.Message, Does.Contain("'generous' (Gaussian) is not piecewise-linear"));
        }

        [Test]
        public void AnUnknownOperatorEndsTheSearchWithTheLibrarysMessage()
        {
            var document = ModelReader.FromFll(TestModels.TipperFll);
            ModelEdits.SetConjunction(document, "Minimun");

            var problem = ModelValidator.Validate(document).Problems.Single();

            Assert.That(problem.Target, Is.EqualTo(Target.Setting(Field.Conjunction)));
            Assert.That(problem.Message, Does.StartWith("unknown T-norm 'Minimun' for 'conjunction'"));
        }

        [Test]
        public void FixingTheProblemMakesTheModelValidAgain()
        {
            var document = ModelReader.FromFll(TestModels.TipperFll);
            var original = ModelValidator.Validate(document).Text;
            var rule = document.rules[1];
            ModelEdits.SetRuleText(document, rule.id, "if service is god then tip is average");
            Assume.That(ModelValidator.Validate(document).IsValid, Is.False);

            ModelEdits.SetRuleText(document, rule.id, "if service is good then tip is average");

            Assert.That(ModelValidator.Validate(document).Text, Is.EqualTo(original));
        }

        /// <summary>The message of the error the library reports when reading <paramref name="text"/>, without its line prefix.</summary>
        private static string LibraryMessage(string text)
        {
            var exception = Assert.Throws<FuzzyFormatException>(() => FuzzySystem.FromFll(text));
            var prefix = $"Line {exception.Line}: ";
            return exception.Message.StartsWith(prefix, System.StringComparison.Ordinal) ? exception.Message.Substring(prefix.Length) : exception.Message;
        }
    }
}
