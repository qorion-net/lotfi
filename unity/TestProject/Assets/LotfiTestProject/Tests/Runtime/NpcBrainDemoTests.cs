#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Lotfi.Unity;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Lotfi.TestProject.Tests
{
    /// <summary>
    /// Plays the imported NPC Brain demo scene as a user would (Play on <c>NpcBrainDemo.unity</c>) for 30 simulated
    /// seconds at a fixed 30 frames per simulated second.
    /// </summary>
    public sealed class NpcBrainDemoTests
    {
        private const float Seconds = 30f;

        [UnityTest]
        public IEnumerator TheDemoRunsCleanlyAndTheNpcAttacksCirclesAndFlees()
        {
            var logs = new List<string>();
            void Collect(string message, string stackTrace, LogType type)
            {
                if (type != LogType.Log)
                {
                    logs.Add($"{type}: {message}");
                }
            }

            Application.logMessageReceived += Collect;
            Time.captureDeltaTime = 1f / 30f;
            FuzzyBrain brain = null;
            var behaviours = new Dictionary<string, int> { ["flee"] = 0, ["cautious"] = 0, ["attack"] = 0 };
            var decisions = 0;
            long firstCounted = 0;
            var mismatches = 0;
            var renders = 0;
            try
            {
                yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ProjectPaths.ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
                for (var frame = 0; brain == null && frame < 30; frame++)
                {
                    yield return null;
                    brain = DemoBrain.Find();
                }

                Assert.That(brain, Is.Not.Null, "the demo did not give the NPC a working FuzzyBrain");
                Assert.That(brain.UpdateMode, Is.EqualTo(FuzzyBrainUpdateMode.Manual), "the simulation drives the brain itself");

                // Every decision the component makes must be the core's: an independently compiled copy of the same model
                // must give the same bits for the same inputs.
                Assert.That(FuzzySystemAsset.TryCompile(brain.Model.Source, brain.Model.Format, brain.Model.IntegrationMode, out var reference, out var error, out _), Is.True, error);
                Assert.That(reference, Is.Not.SameAs(brain.System));
                var workspace = reference.CreateWorkspace();
                var inputs = new double[reference.Inputs.Count];
                var outputs = new double[reference.Outputs.Count];
                var aggression = brain.FindOutput("aggression");
                void Check(FuzzyBrain evaluated)
                {
                    evaluated.InputValues.CopyTo(inputs);
                    reference.Evaluate(inputs, outputs, workspace);
                    for (var o = 0; o < outputs.Length; o++)
                    {
                        if (BitConverter.DoubleToInt64Bits(outputs[o]) != BitConverter.DoubleToInt64Bits(evaluated.OutputValues[o]))
                        {
                            mismatches++;
                        }
                    }

                    behaviours[DemoBrain.Behaviour(evaluated.OutputValues[aggression])]++;
                    decisions++;
                }

                firstCounted = brain.EvaluationCount + 1;
                brain.Evaluated += Check;
                for (var frame = 0; DemoBrain.SimulatedSeconds(brain) < Seconds && frame < 2000; frame++)
                {
                    // Draw a frame of the game now and then, so that the overlay's OnGUI runs too (batch mode has no Game view).
                    if (frame % 15 == 0 && GameViewRenderer.CanRender)
                    {
                        UnityEngine.Object.DestroyImmediate(GameViewRenderer.Render(Screen.width, Screen.height));
                        renders++;
                    }

                    yield return null;
                }

                brain.Evaluated -= Check;
            }
            finally
            {
                Application.logMessageReceived -= Collect;
                Time.captureDeltaTime = 0f;
            }

            TestContext.WriteLine($"{decisions} decisions in {Seconds} s (evaluations {firstCounted} to {firstCounted + decisions - 1}): flee {behaviours["flee"]}, cautious {behaviours["cautious"]}, attack {behaviours["attack"]}; {renders} frames drawn with the overlay at {Screen.width}x{Screen.height}");
            if (!GameViewRenderer.CanRender)
            {
                TestContext.WriteLine("No graphics device (-nographics): the overlay was not drawn.");
            }
            Assert.That(logs, Is.Empty, "nothing may be logged but information");
            Assert.That(DemoBrain.SimulatedSeconds(brain), Is.GreaterThanOrEqualTo(Seconds));
            Assert.That(decisions, Is.EqualTo(brain.EvaluationCount - firstCounted + 1), "every decision was checked");
            Assert.That(firstCounted, Is.LessThan(10), "the check started within the first frames");
            Assert.That(mismatches, Is.Zero);
            Assert.That(behaviours["flee"], Is.GreaterThan(0));
            Assert.That(behaviours["cautious"], Is.GreaterThan(0));
            Assert.That(behaviours["attack"], Is.GreaterThan(0));
        }

        /// <summary>
        /// While nothing the panel shows changes (the demo paused), drawing it rasterises and uploads nothing and allocates the
        /// same every frame; once the demo runs again, the plots are drawn again.
        /// </summary>
        [UnityTest]
        public IEnumerator ThePanelDrawsItsPlotsAgainOnlyWhenTheyChange()
        {
            if (!GameViewRenderer.CanRender)
            {
                Assert.Ignore("No graphics device (-nographics): the panel cannot be drawn.");
            }

            Time.captureDeltaTime = 1f / 30f;
            var draws = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "NpcBrainHud.Draw", 4);
            var uploads = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "NpcBrainHud.Upload", 4);
            var allocations = UnityEngine.Profiling.Recorder.Get("GC.Alloc");
            allocations.FilterToCurrentThread();
            allocations.enabled = false;
            var counts = new List<int>();
            try
            {
                yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ProjectPaths.ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
                FuzzyBrain brain = null;
                for (var frame = 0; (brain == null || brain.EvaluationCount < 30) && frame < 120; frame++)
                {
                    yield return null;
                    brain = DemoBrain.Find();
                }

                Assert.That(brain, Is.Not.Null, "the demo did not give the NPC a working FuzzyBrain");
                var demo = FindDemo();
                var paused = demo.GetType().GetProperty("Paused");
                paused.SetValue(demo, true);
                var target = new RenderTexture(Screen.width, Screen.height, 24);
                try
                {
                    // Settle, then draw frames in which nothing changes.
                    for (var frame = 0; frame < 3; frame++)
                    {
                        GameViewRenderer.RenderInto(target);
                        yield return null;
                    }

                    long drawn = 0;
                    long uploaded = 0;
                    for (var frame = 0; frame < 10; frame++)
                    {
                        allocations.enabled = true;
                        GameViewRenderer.RenderInto(target);
                        allocations.enabled = false;
                        yield return null;
                        counts.Add(allocations.sampleBlockCount);
                        drawn += LastCount(draws);
                        uploaded += LastCount(uploads);
                    }

                    TestContext.WriteLine($"10 frames with the demo paused: the panel drawn {drawn} times, {uploaded} plot uploads; GC.Alloc calls while drawing a frame: {string.Join(", ", counts)}");
                    Assert.That(drawn, Is.GreaterThanOrEqualTo(10), "the panel was drawn");
                    Assert.That(uploaded, Is.Zero, "a plot was drawn again although nothing changed");
                    Assert.That(counts.Skip(1), Is.All.EqualTo(counts[0]), "the allocations of an unchanged frame grew or varied");

                    // Running again, the plots follow the brain.
                    paused.SetValue(demo, false);
                    uploaded = 0;
                    for (var frame = 0; frame < 5; frame++)
                    {
                        GameViewRenderer.RenderInto(target);
                        yield return null;
                        uploaded += LastCount(uploads);
                    }

                    Assert.That(uploaded, Is.GreaterThan(0), "the plots were not drawn again after a change");
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(target);
                }
            }
            finally
            {
                Time.captureDeltaTime = 0f;
                draws.Dispose();
                uploads.Dispose();
            }
        }

        private static MonoBehaviour FindDemo()
        {
            foreach (var behaviour in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
            {
                if (behaviour != null && behaviour.GetType().FullName == "Lotfi.Samples.NpcBrain.NpcBrainDemo")
                {
                    return behaviour;
                }
            }

            throw new InvalidOperationException("The demo scene has no NpcBrainDemo.");
        }

        private static long LastCount(ProfilerRecorder recorder) => recorder.Count == 0 ? 0 : recorder.GetSample(recorder.Count - 1).Count;
    }
}
#endif
