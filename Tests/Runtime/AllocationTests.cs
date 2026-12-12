using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace Lotfi.Unity.Tests
{
    /// <summary>
    /// The documented allocation-free paths, measured by Unity's GC.Alloc recorder on the main thread after a warm-up:
    /// exact, sampled (FuzzyLite midpoint, MATLAB Riemann) and Sugeno pipelines.
    /// </summary>
    public sealed class AllocationTests
    {
        private readonly List<UnityEngine.Object> _objects = new List<UnityEngine.Object>();

        public static IEnumerable<TestCaseData> Models()
        {
            yield return new TestCaseData(TestModels.TipperFll, FuzzyModelFormat.Fll, FuzzyIntegrationMode.Auto).SetName("Exact");
            yield return new TestCaseData(TestModels.TipperFll, FuzzyModelFormat.Fll, FuzzyIntegrationMode.AsWritten).SetName("Midpoint");
            yield return new TestCaseData(TestModels.TipperFis, FuzzyModelFormat.Fis, FuzzyIntegrationMode.AsWritten).SetName("Riemann");
            yield return new TestCaseData(TestModels.SugenoFll, FuzzyModelFormat.Fll, FuzzyIntegrationMode.AsWritten).SetName("Sugeno");
        }

        [TearDown]
        public void Clean()
        {
            foreach (var target in _objects)
            {
                UnityEngine.Object.DestroyImmediate(target);
            }

            _objects.Clear();
        }

        [TestCaseSource(nameof(Models))]
        public void FuzzyBrainEvaluateDoesNotAllocate(string text, FuzzyModelFormat format, FuzzyIntegrationMode mode)
        {
            var brain = CreateBrain(text, format, mode);
            var first = brain.FindInput(brain.GetInputName(0));
            var output = brain.FindOutput(brain.GetOutputName(0));
            var value = 0f;
            brain.Evaluated += _ => value += 1f;

            void Step()
            {
                brain.SetInput(first, 2.75f + value * 0.001f);
                brain.Evaluate();
                value += brain.GetOutput(output) * 0f;
            }

            Step();
            Step();
            Assert.That(Step, Is.Not.AllocatingGCMemory());
            Assert.That(brain.EvaluationCount, Is.EqualTo(3));
        }

        [Test]
        public void NameBasedAccessDoesNotAllocate()
        {
            var brain = CreateBrain(TestModels.TipperFll, FuzzyModelFormat.Fll, FuzzyIntegrationMode.Auto);

            void Step()
            {
                brain.SetInput("service", 3f);
                brain.SetInput("food", 8.0);
                brain.Evaluate();
                _ = brain.GetOutput("tip");
                _ = brain.GetInput("food");
                _ = brain.TryGetOutput("tip", out _);
            }

            Step();
            Assert.That(Step, Is.Not.AllocatingGCMemory());
        }

        [TestCaseSource(nameof(Models))]
        public void SpanEvaluationDoesNotAllocate(string text, FuzzyModelFormat format, FuzzyIntegrationMode mode)
        {
            var system = Compile(text, format, mode);
            var workspace = system.CreateWorkspace();
            var inputs = new double[system.Inputs.Count];
            var outputs = new double[system.Outputs.Count];
            var floatInputs = new float[system.Inputs.Count];
            var floatOutputs = new float[system.Outputs.Count];
            for (var i = 0; i < inputs.Length; i++)
            {
                inputs[i] = floatInputs[i] = (float)(0.3 * system.Inputs[i].Min + 0.7 * system.Inputs[i].Max);
            }

            void WithWorkspace() => system.Evaluate(inputs, outputs, workspace);
            void WithPool() => system.Evaluate(inputs, outputs);
            void FloatWithWorkspace() => system.Evaluate(floatInputs, floatOutputs, workspace);
            void FloatWithPool() => system.Evaluate(floatInputs, floatOutputs);

            foreach (Action warmUp in new Action[] { WithWorkspace, WithPool, FloatWithWorkspace, FloatWithPool })
            {
                warmUp();
            }

            Assert.That(WithWorkspace, Is.Not.AllocatingGCMemory());
            Assert.That(WithPool, Is.Not.AllocatingGCMemory());
            Assert.That(FloatWithWorkspace, Is.Not.AllocatingGCMemory());
            Assert.That(FloatWithPool, Is.Not.AllocatingGCMemory());
            Assert.That(floatOutputs[0], Is.EqualTo((float)outputs[0]));
        }

        [Test]
        public void SamplingForDrawingDoesNotAllocate()
        {
            var system = Compile(TestModels.TipperFll, FuzzyModelFormat.Fll, FuzzyIntegrationMode.Auto);
            var aggregated = system.Explain(new[] { 3.0, 8.0 }).Outputs[0].AggregatedSet;
            var term = system.Inputs[0].Terms[1].Function;
            var degrees = new float[128];

            void Sample()
            {
                FuzzyPlot.Sample(term, 0, 10, degrees);
                FuzzyPlot.Sample(aggregated, 0, 30, degrees);
            }

            Sample();
            Assert.That(Sample, Is.Not.AllocatingGCMemory());
        }

        private FuzzySystem Compile(string text, FuzzyModelFormat format, FuzzyIntegrationMode mode)
        {
            Assert.That(FuzzySystemAsset.TryCompile(text, format, mode, out var system, out var error, out _), Is.True, error);
            return system;
        }

        private FuzzyBrain CreateBrain(string text, FuzzyModelFormat format, FuzzyIntegrationMode mode)
        {
            var asset = FuzzySystemAsset.Create(text, format, mode);
            var go = new GameObject("Brain");
            _objects.Add(go);
            _objects.Add(asset);
            var brain = go.AddComponent<FuzzyBrain>();
            brain.UpdateMode = FuzzyBrainUpdateMode.Manual;
            brain.Model = asset;
            Assert.That(brain.IsReady, Is.True, asset.Error);
            return brain;
        }
    }
}
