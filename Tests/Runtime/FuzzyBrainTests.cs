using System;
using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Lotfi.Unity.Tests
{
    public sealed class FuzzyBrainTests
    {
        private readonly List<UnityEngine.Object> _objects = new List<UnityEngine.Object>();

        [TearDown]
        public void Clean()
        {
            Time.captureDeltaTime = 0f;
            Time.timeScale = 1f;
            foreach (var target in _objects)
            {
                if (target != null)
                {
                    UnityEngine.Object.Destroy(target);
                }
            }

            _objects.Clear();
        }

        [UnityTest]
        public IEnumerator EveryFrameEvaluatesInUpdateWithTheInputsSetBefore()
        {
            var brain = CreateBrain(Tipper(FuzzyIntegrationMode.Auto), FuzzyBrainUpdateMode.EveryFrame);
            brain.SetInput("service", 3f);
            brain.SetInput("food", 8f);

            Assert.That(brain.EvaluationCount, Is.Zero);
            Assert.That(brain.GetOutput("tip"), Is.NaN);
            Assert.That(brain.ExplainLastEvaluation(), Is.Null);

            yield return null;

            Assert.That(brain.EvaluationCount, Is.GreaterThanOrEqualTo(1));
            var expected = brain.System.Evaluate(3.0, 8.0)[0];
            Assert.That(brain.OutputValues[0], Is.EqualTo(expected), "the component must give exactly the core's value");
            TestModels.AssertClose(TestModels.TipperExact, brain.OutputValues[0]);
            Assert.That(brain.GetOutput("tip"), Is.EqualTo((float)expected));
            Assert.That(brain.GetOutput(0), Is.EqualTo((float)expected));
            Assert.That(brain.TryGetOutput("tip", out var tip), Is.True);
            Assert.That(tip, Is.EqualTo((float)expected));
            Assert.That(brain.TryGetOutput("tips", out tip), Is.False);
            Assert.That(tip, Is.NaN);
        }

        [UnityTest]
        public IEnumerator ManualEvaluatesOnlyWhenAsked()
        {
            var brain = CreateBrain(Tipper(FuzzyIntegrationMode.Auto), FuzzyBrainUpdateMode.Manual);
            brain.SetInput(brain.FindInput("service"), 7.5);
            brain.SetInput(brain.FindInput("food"), 2.0);

            yield return null;
            yield return null;
            Assert.That(brain.EvaluationCount, Is.Zero);
            Assert.That(brain.OutputValues[0], Is.NaN);

            brain.Evaluate();
            Assert.That(brain.EvaluationCount, Is.EqualTo(1));
            TestModels.AssertClose(TestModels.TipperExactSecondCase, brain.OutputValues[0]);
            Assert.That(brain.InputValues.ToArray(), Is.EqualTo(new[] { 7.5, 2.0 }));
        }

        [UnityTest]
        public IEnumerator IntervalEvaluatesOncePerInterval()
        {
            // Quarter seconds are exact in float, so the timer has no rounding drift.
            Time.captureDeltaTime = 0.25f;
            var brain = CreateBrain(Tipper(FuzzyIntegrationMode.Auto), FuzzyBrainUpdateMode.Interval);
            brain.Interval = 1f;

            for (var frame = 0; frame < 10 && brain.EvaluationCount == 0; frame++)
            {
                yield return null;
            }

            Assert.That(brain.EvaluationCount, Is.EqualTo(1), "the first Update after enabling evaluates");
            for (var frame = 0; frame < 12; frame++)
            {
                yield return null;
            }

            Assert.That(brain.EvaluationCount, Is.EqualTo(4));
        }

        [UnityTest]
        public IEnumerator UnscaledIntervalKeepsEvaluatingWhileTimeIsPaused()
        {
            var scaled = CreateBrain(Tipper(FuzzyIntegrationMode.Auto), FuzzyBrainUpdateMode.Interval);
            var unscaled = CreateBrain(Tipper(FuzzyIntegrationMode.Auto), FuzzyBrainUpdateMode.Interval);
            scaled.Interval = unscaled.Interval = 0.001f;
            unscaled.UseUnscaledTime = true;
            yield return null;

            // The interval timer may still owe one evaluation for time that passed before the pause.
            Time.timeScale = 0f;
            yield return null;
            yield return null;
            var scaledCount = scaled.EvaluationCount;
            var unscaledCount = unscaled.EvaluationCount;

            // Batch-mode frames can be far shorter than the interval: wait for real time, not for a number of frames.
            var until = Time.realtimeSinceStartup + 0.1f;
            for (var frame = 0; frame < 5 || (Time.realtimeSinceStartup < until && frame < 10000); frame++)
            {
                yield return null;
            }

            Assert.That(scaled.EvaluationCount, Is.EqualTo(scaledCount));
            Assert.That(unscaled.EvaluationCount, Is.GreaterThan(unscaledCount));
        }

        [Test]
        public void IntervalIsKeptPositive()
        {
            var brain = CreateBrain(Tipper(FuzzyIntegrationMode.Auto), FuzzyBrainUpdateMode.Interval);
            brain.Interval = -3f;
            Assert.That(brain.Interval, Is.EqualTo(0.001f));
        }

        [Test]
        public void EventsFireAfterEachEvaluationInDocumentedOrder()
        {
            var brain = CreateBrain(Tipper(FuzzyIntegrationMode.Auto), FuzzyBrainUpdateMode.Manual);
            var calls = new List<string>();
            brain.Evaluated += b => calls.Add("event " + b.EvaluationCount);
            brain.OnEvaluated.AddListener(b => calls.Add("unity event " + b.EvaluationCount));

            brain.Evaluate();
            brain.Evaluate();

            Assert.That(calls, Is.EqualTo(new[] { "event 1", "unity event 1", "event 2", "unity event 2" }));
        }

        [Test]
        public void AMissingModelIsReportedOnceAndLeavesOutputsNaN()
        {
            var brain = CreateBrain(null, FuzzyBrainUpdateMode.Manual);

            Assert.That(brain.IsReady, Is.False);
            Assert.That(brain.System, Is.Null);
            Assert.That(brain.InputCount, Is.Zero);
            Assert.That(brain.OutputCount, Is.Zero);
            Assert.That(brain.FindInput("service"), Is.EqualTo(-1));
            Assert.That(brain.GetOutput("tip"), Is.NaN);
            Assert.That(brain.GetInput("service"), Is.NaN);
            Assert.That(brain.InputValues.Length, Is.Zero);
            Assert.DoesNotThrow(() => brain.SetInput("service", 1f));
            Assert.Throws<InvalidOperationException>(() => brain.GetInputName(0));

            LogAssert.Expect(LogType.Error, "The FuzzyBrain on 'Brain' has no model; assign an imported .fll or .fis file or a Fuzzy System asset.");
            brain.Evaluate();
            brain.Evaluate();
            LogAssert.NoUnexpectedReceived();
            Assert.That(brain.EvaluationCount, Is.Zero);
        }

        [Test]
        public void AnInvalidModelIsReportedOnceWithItsError()
        {
            var invalid = Track(FuzzySystemAsset.Create(TestModels.TipperFllWithTypo, FuzzyModelFormat.Fll));
            invalid.name = "broken";
            var brain = CreateBrain(invalid, FuzzyBrainUpdateMode.Manual);

            LogAssert.Expect(LogType.Error, "The FuzzyBrain on 'Brain' uses the fuzzy model 'broken', which does not compile: " + TestModels.TipperTypoMessage);
            brain.Evaluate();
            brain.Evaluate();
            LogAssert.NoUnexpectedReceived();

            // Assigning a model resets the report, so a later problem is reported again.
            brain.Model = Tipper(FuzzyIntegrationMode.Auto);
            brain.Evaluate();
            Assert.That(brain.EvaluationCount, Is.EqualTo(1));
            brain.Model = invalid;
            LogAssert.Expect(LogType.Error, new Regex("which does not compile"));
            brain.Evaluate();
        }

        [Test]
        public void UnknownNamesThrowAndListTheAvailableOnes()
        {
            var brain = CreateBrain(Tipper(FuzzyIntegrationMode.Auto), FuzzyBrainUpdateMode.Manual);

            var input = Assert.Throws<ArgumentException>(() => brain.SetInput("servce", 1f));
            Assert.That(input.Message, Does.Contain("no input named 'servce'").And.Contain("service, food"));
            Assert.That(input.ParamName, Is.EqualTo("inputName"));
            var output = Assert.Throws<ArgumentException>(() => brain.GetOutput("tips"));
            Assert.That(output.Message, Does.Contain("no output named 'tips'").And.Contain("tip"));
            Assert.That(brain.FindOutput("tips"), Is.EqualTo(-1));
        }

        [Test]
        public void InvalidIndicesThrowArgumentOutOfRange()
        {
            var brain = CreateBrain(Tipper(FuzzyIntegrationMode.Auto), FuzzyBrainUpdateMode.Manual);

            Assert.Throws<ArgumentOutOfRangeException>(() => brain.SetInput(2, 1f));
            Assert.Throws<ArgumentOutOfRangeException>(() => brain.SetInput(-1, 1.0));
            Assert.Throws<ArgumentOutOfRangeException>(() => brain.GetInputName(2));
            Assert.Throws<ArgumentOutOfRangeException>(() => brain.GetOutputName(1));
        }

        [Test]
        public void TheThrowPolicyRejectsAnOutOfRangeInputAtTheCaller()
        {
            var text = TestModels.TipperFll.Replace("InputVariable: food\n", "InputVariable: food\n  # lotfi: out-of-range Throw\n");
            var brain = CreateBrain(Track(FuzzySystemAsset.Create(text, FuzzyModelFormat.Fll)), FuzzyBrainUpdateMode.Manual);

            var exception = Assert.Throws<ArgumentOutOfRangeException>(() => brain.SetInput("food", 10.5f));
            Assert.That(exception.Message, Does.Contain("Input 'food' must be in [0, 10]"));
            Assert.DoesNotThrow(() => brain.SetInput("food", 10f));
            Assert.DoesNotThrow(() => brain.SetInput("service", 12f), "service keeps the Clamp policy");
            brain.Evaluate();
            Assert.That(brain.OutputValues[0], Is.EqualTo(brain.System.Evaluate(10.0, 10.0)[0]));
        }

        [Test]
        public void InitialInputsApplyUntilAScriptSetsThem()
        {
            var brain = CreateBrain(null, FuzzyBrainUpdateMode.Manual);
            JsonUtility.FromJsonOverwrite("{\"initialInputs\":[{\"name\":\"food\",\"value\":8.0},{\"name\":\"unknown\",\"value\":1.0}]}", brain);
            brain.Model = Tipper(FuzzyIntegrationMode.Auto);

            Assert.That(brain.InitialInputs.Count, Is.EqualTo(2));
            Assert.That(brain.InitialInputs[0], Is.EqualTo(new FuzzyBrainInput("food", 8f)));
            Assert.That(brain.GetInput("food"), Is.EqualTo(8f));
            Assert.That(brain.GetInput("service"), Is.EqualTo(5f), "inputs without a value start at the middle of their range");
        }

        [Test]
        public void ChangingTheModelKeepsInputsWhoseNamesMatch()
        {
            var brain = CreateBrain(Tipper(FuzzyIntegrationMode.Auto), FuzzyBrainUpdateMode.Manual);
            brain.SetInput("service", 3f);
            brain.SetInput("food", 8f);
            brain.Evaluate();

            var renamed = TestModels.TipperFll.Replace("food", "meal");
            brain.Model = Track(FuzzySystemAsset.Create(renamed, FuzzyModelFormat.Fll, FuzzyIntegrationMode.Auto));

            Assert.That(brain.GetInput("service"), Is.EqualTo(3f));
            Assert.That(brain.GetInput("meal"), Is.EqualTo(5f));
            Assert.That(brain.EvaluationCount, Is.Zero, "the count restarts with the new model");
            Assert.That(brain.OutputValues[0], Is.NaN);
        }

        [Test]
        public void ReplacingTheTextOfTheAssignedAssetRebinds()
        {
            var asset = Tipper(FuzzyIntegrationMode.Auto);
            var brain = CreateBrain(asset, FuzzyBrainUpdateMode.Manual);
            brain.SetInput("service", 3f);
            var before = brain.System;

            asset.SetSource(TestModels.TipperFis, FuzzyModelFormat.Fis, FuzzyIntegrationMode.AsWritten);
            brain.SetInput("food", 8f);
            brain.Evaluate();

            Assert.That(brain.System, Is.Not.SameAs(before));
            Assert.That(brain.GetInput("service"), Is.EqualTo(3f));
            TestModels.AssertClose(TestModels.TipperFisAsWritten, brain.OutputValues[0]);
        }

        [Test]
        public void ADestroyedModelUnbindsTheBrain()
        {
            var asset = Tipper(FuzzyIntegrationMode.Auto);
            var brain = CreateBrain(asset, FuzzyBrainUpdateMode.Manual);
            Assert.That(brain.IsReady, Is.True);

            UnityEngine.Object.DestroyImmediate(asset);

            Assert.That(brain.IsReady, Is.False);
            Assert.That(brain.OutputValues.Length, Is.Zero);
            LogAssert.Expect(LogType.Error, new Regex("has no model"));
            brain.Evaluate();
        }

        [Test]
        public void TheExplanationDescribesTheLatestEvaluation()
        {
            var brain = CreateBrain(Tipper(FuzzyIntegrationMode.Auto), FuzzyBrainUpdateMode.Manual);
            brain.SetInput("service", 3f);
            brain.SetInput("food", 8f);
            brain.Evaluate();
            brain.SetInput("service", 9f);

            var explanation = brain.ExplainLastEvaluation();
            var expected = brain.System.Explain(("service", 3.0), ("food", 8.0));

            Assert.That(explanation, Is.SameAs(brain.ExplainLastEvaluation()), "cached until the next evaluation");
            Assert.That(explanation.Inputs[0].Value, Is.EqualTo(3.0), "the inputs of the evaluation, not the ones set since");
            Assert.That(explanation.Outputs[0].Value, Is.EqualTo(brain.OutputValues[0]));
            Assert.That(explanation.ToString(), Is.EqualTo(expected.ToString()));

            brain.Evaluate();
            Assert.That(brain.ExplainLastEvaluation(), Is.Not.SameAs(explanation));
            Assert.That(brain.ExplainLastEvaluation().Inputs[0].Value, Is.EqualTo(9.0));
        }

        [Test]
        public void SpansAndNamesFollowTheDeclaredOrder()
        {
            var brain = CreateBrain(Tipper(FuzzyIntegrationMode.Auto), FuzzyBrainUpdateMode.Manual);

            Assert.That(brain.InputCount, Is.EqualTo(2));
            Assert.That(brain.OutputCount, Is.EqualTo(1));
            Assert.That(brain.GetInputName(0), Is.EqualTo("service"));
            Assert.That(brain.GetInputName(1), Is.EqualTo("food"));
            Assert.That(brain.GetOutputName(0), Is.EqualTo("tip"));
            Assert.That(brain.FindInput("food"), Is.EqualTo(1));
            Assert.That(brain.FindOutput("tip"), Is.Zero);
        }

        private FuzzySystemAsset Tipper(FuzzyIntegrationMode mode) =>
            Track(FuzzySystemAsset.Create(TestModels.TipperFll, FuzzyModelFormat.Fll, mode));

        private FuzzyBrain CreateBrain(FuzzySystemAsset model, FuzzyBrainUpdateMode mode)
        {
            var go = Track(new GameObject("Brain"));
            var brain = go.AddComponent<FuzzyBrain>();
            brain.UpdateMode = mode;
            brain.Model = model;
            return brain;
        }

        private T Track<T>(T target)
            where T : UnityEngine.Object
        {
            _objects.Add(target);
            return target;
        }
    }
}
