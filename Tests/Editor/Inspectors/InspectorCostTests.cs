using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.UIElements.TestFramework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Lotfi.Unity.Editor.Tests
{
    /// <summary>
    /// What the inspectors cost per pass, on the NPC Brain sample's model: the time and managed allocations of
    /// <c>OnInspectorGUI</c> per IMGUI event type, for repaints and for a sweep of the mouse across the inspector, in an
    /// off-screen editor panel. The numbers are written to the test output.
    /// </summary>
    public sealed class InspectorCostTests
    {
        private const string Folder = "Assets/LotfiInspectorCostTests";
        private const int Passes = 100;
        private const int Moves = 200;

        private readonly List<Object> _objects = new List<Object>();
        private EditorPanelSimulator _panel;

        [TearDown]
        public void Clean()
        {
            LogAssert.ignoreFailingMessages = false;
            _panel?.Dispose();
            _panel = null;
            foreach (var target in _objects)
            {
                if (target != null)
                {
                    Object.DestroyImmediate(target);
                }
            }

            _objects.Clear();
            if (AssetDatabase.IsValidFolder(Folder))
            {
                AssetDatabase.DeleteAsset(Folder);
            }
        }

        [Test]
        public void TheAssetInspector()
        {
            Assert.That(Measure(ImportSample()), Is.EqualTo(Passes));
        }

        [UnityTest]
        public IEnumerator TheBrainInspectorInPlayMode()
        {
            yield return new EnterPlayMode();
            try
            {
                var brain = new GameObject("Brain").AddComponent<FuzzyBrain>();
                _objects.Add(brain.gameObject);
                brain.UpdateMode = FuzzyBrainUpdateMode.Manual;
                brain.Model = Track(FuzzySystemAsset.Create(File.ReadAllText(SamplePath), FuzzyModelFormat.Fll));
                brain.SetInput("health", 62f);
                brain.SetInput("distance", 5f);
                brain.SetInput("threat", 40f);
                brain.Evaluate();
                Assert.That(Measure(brain, (editor, repaint) =>
                {
                    // The live view asks for repaints only while what it painted is out of date.
                    repaint();
                    Assert.That(editor.RequiresConstantRepaint(), Is.False, "nothing changed since the last repaint");
                    brain.Evaluate();
                    Assert.That(editor.RequiresConstantRepaint(), Is.True, "the brain evaluated again");
                    repaint();
                    Assert.That(editor.RequiresConstantRepaint(), Is.False, "repainted");
                    brain.SetInput("distance", 6f);
                    Assert.That(editor.RequiresConstantRepaint(), Is.True, "an input changed");
                }), Is.EqualTo(Passes));
            }
            finally
            {
                Clean();
            }

            yield return new ExitPlayMode();
        }

        private static string SamplePath =>
            Path.Combine(UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(InspectorCostTests).Assembly).resolvedPath, "Samples~", "NpcBrain", "Resources", "npc-brain.fll");

        private Object ImportSample()
        {
            AssetDatabase.CreateFolder("Assets", "LotfiInspectorCostTests");
            var path = Folder + "/npc-brain.fll";
            File.WriteAllText(path, File.ReadAllText(SamplePath));
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            return AssetDatabase.LoadAssetAtPath<FuzzySystemAsset>(path);
        }

        /// <summary>Measures and writes the costs; returns the number of repaint passes of the repaint phase.</summary>
        private int Measure(Object target, Action<UnityEditor.Editor, Action> check = null)
        {
            _panel = new EditorPanelSimulator { needsRendering = true, panelSize = new Vector2(420f, 2400f) };
            var editor = Track(UnityEditor.Editor.CreateEditor(target));
            var cost = new Cost();
            var recorder = UnityEngine.Profiling.Recorder.Get("GC.Alloc");
            recorder.FilterToCurrentThread();
            recorder.enabled = false;
            var container = new IMGUIContainer(() =>
            {
                var type = Event.current.type;
                var bytes = GC.GetAllocatedBytesForCurrentThread();
                recorder.enabled = true;
                var clock = Stopwatch.StartNew();
                try
                {
                    editor.OnInspectorGUI();
                }
                finally
                {
                    clock.Stop();
                    recorder.enabled = false;
                    cost.Add(type, clock.Elapsed.TotalMilliseconds, GC.GetAllocatedBytesForCurrentThread() - bytes, recorder.sampleBlockCount);
                }
            });

            // Sliders register cursor rectangles, which logs an error in a panel without a GUIView (as in InspectorDrawingTests).
            LogAssert.ignoreFailingMessages = true;
            _panel.rootVisualElement.Add(container);
            for (var i = 0; i < 5; i++)
            {
                container.MarkDirtyRepaint();
                _panel.FrameUpdate();
            }

            cost.Reset();
            for (var i = 0; i < Passes; i++)
            {
                container.MarkDirtyRepaint();
                _panel.FrameUpdate();
            }

            TestContext.WriteLine($"{target.GetType().Name} inspector, {Passes} repaints ({container.layout.height:0} px tall):");
            cost.Write();
            var repaints = cost.RepaintPasses;
            cost.Reset();
            var bounds = container.worldBound;
            for (var i = 0; i < Moves; i++)
            {
                var position = new Vector2(bounds.xMin + 10f + ((bounds.width - 20f) * (i % 20) / 19f), bounds.yMin + 10f + ((Math.Min(bounds.height, 1200f) - 20f) * i / (Moves - 1)));
                using (var move = PointerMoveEvent.GetPooled(new Event { type = EventType.MouseMove, mousePosition = position, delta = new Vector2(3f, 3f) }))
                {
                    _panel.rootVisualElement.panel.visualTree.SendEvent(move);
                }

                _panel.FrameUpdate();
            }

            TestContext.WriteLine($"{Moves} mouse moves over it:");
            cost.Write();
            check?.Invoke(editor, () =>
            {
                container.MarkDirtyRepaint();
                _panel.FrameUpdate();
            });
            container.RemoveFromHierarchy();
            return repaints;
        }

        private T Track<T>(T target)
            where T : Object
        {
            _objects.Add(target);
            return target;
        }

        /// <summary>Time, bytes and GC.Alloc calls per IMGUI event type.</summary>
        private sealed class Cost
        {
            private readonly Dictionary<EventType, (int Calls, double Ms, long Bytes, long Allocations)> _byType = new Dictionary<EventType, (int, double, long, long)>();

            public int RepaintPasses { get; private set; }

            public void Add(EventType type, double ms, long bytes, int allocations)
            {
                _byType.TryGetValue(type, out var sum);
                _byType[type] = (sum.Calls + 1, sum.Ms + ms, sum.Bytes + bytes, sum.Allocations + allocations);
                if (type == EventType.Repaint)
                {
                    RepaintPasses++;
                }
            }

            public void Reset()
            {
                _byType.Clear();
                RepaintPasses = 0;
            }

            public void Write()
            {
                foreach (var pair in _byType.OrderBy(p => p.Key.ToString(), StringComparer.Ordinal))
                {
                    var (calls, ms, bytes, allocations) = pair.Value;
                    TestContext.WriteLine($"  {pair.Key,-10} {calls,5} calls  {ms / calls,8:0.000} ms per call  {bytes / calls,8} B per call  {allocations / calls,5} GC.Alloc per call  ({ms:0.0} ms in all)");
                }
            }
        }
    }
}
