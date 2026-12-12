using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Lotfi.Unity.Tests;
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
    /// Draws the package's inspectors (layout and repaint passes of their IMGUI code) in an off-screen editor panel and
    /// checks that every branch runs without an exception: valid, invalid and imported models, Mamdani and Sugeno
    /// outputs, the brain in Edit Mode and its live view in Play Mode, and the import settings.
    /// </summary>
    public sealed class InspectorDrawingTests
    {
        private const string Folder = "Assets/LotfiInspectorTests";
        private const string NoGuiViewMessage = "EditorGUIUtility.AddCursorRect called outside an editor OnGUI";

        private readonly List<Object> _objects = new List<Object>();

        // Created on first use: the Play Mode test reloads the domain, so nothing it needs may be created before that.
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

        [TestCase(FuzzyModelFormat.Fll, FuzzyIntegrationMode.Auto)]
        [TestCase(FuzzyModelFormat.Fll, FuzzyIntegrationMode.AsWritten)]
        [TestCase(FuzzyModelFormat.Fis, FuzzyIntegrationMode.AsWritten)]
        public void TheAssetInspectorDrawsAMamdaniModel(FuzzyModelFormat format, FuzzyIntegrationMode mode)
        {
            var asset = Track(FuzzySystemAsset.Create(format == FuzzyModelFormat.Fis ? TestModels.TipperFis : TestModels.TipperFll, format, mode));

            Assert.That(Draw(asset), Is.GreaterThan(400f), "summary, three plotted inputs and outputs, rules");
        }

        [Test]
        public void TheAssetInspectorDrawsASugenoModel()
        {
            Assert.That(Draw(Track(FuzzySystemAsset.Create(TestModels.SugenoFll, FuzzyModelFormat.Fll))), Is.GreaterThan(200f));
        }

        [Test]
        public void TheAssetInspectorShowsACompileError()
        {
            var valid = Draw(Track(FuzzySystemAsset.Create(TestModels.TipperFll, FuzzyModelFormat.Fll)));
            var invalid = Draw(Track(FuzzySystemAsset.Create(TestModels.TipperFllWithTypo, FuzzyModelFormat.Fll)));

            Assert.That(invalid, Is.GreaterThan(0f).And.LessThan(valid), "the error replaces the plots");
        }

        [Test]
        public void TheInspectorsOfAnImportedFileDraw()
        {
            AssetDatabase.CreateFolder("Assets", "LotfiInspectorTests");
            var path = Folder + "/tipper.fll";
            File.WriteAllText(path, TestModels.TipperFll);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);

            Assert.That(Draw(AssetDatabase.LoadAssetAtPath<FuzzySystemAsset>(path)), Is.GreaterThan(400f));
            Assert.That(Draw(AssetImporter.GetAtPath(path)), Is.GreaterThan(0f));
        }

        [Test]
        public void TheBrainInspectorDrawsInEditMode()
        {
            var brain = CreateBrain(null);
            var empty = Draw(brain);

            brain.Model = Track(FuzzySystemAsset.Create(TestModels.TipperFllWithTypo, FuzzyModelFormat.Fll));
            var invalid = Draw(brain);

            brain.Model = Track(FuzzySystemAsset.Create(TestModels.TipperFll, FuzzyModelFormat.Fll));
            var valid = Draw(brain);

            Assert.That(empty, Is.GreaterThan(0f));
            Assert.That(invalid, Is.GreaterThan(0f));
            Assert.That(valid, Is.GreaterThan(empty), "a slider per input");
        }

        [UnityTest]
        public IEnumerator TheBrainInspectorShowsTheLiveViewInPlayMode()
        {
            yield return new EnterPlayMode();
            try
            {
                var brain = CreateBrain(Track(FuzzySystemAsset.Create(TestModels.TipperFll, FuzzyModelFormat.Fll)));
                brain.UpdateMode = FuzzyBrainUpdateMode.EveryFrame;
                brain.SetInput("service", 3f);
                brain.SetInput("food", 8f);
                Assert.That(Draw(brain), Is.GreaterThan(0f), "before the first evaluation");
                yield return null;
                Assert.That(brain.EvaluationCount, Is.GreaterThan(0));
                Assert.That(Draw(brain), Is.GreaterThan(400f), "inputs, rule activations and outputs");
            }
            finally
            {
                Clean();
            }

            yield return new ExitPlayMode();
        }

        private float Draw(Object target)
        {
            if (_panel == null)
            {
                _panel = new EditorPanelSimulator { needsRendering = true, panelSize = new Vector2(420f, 2400f) };
            }

            var editor = Track(UnityEditor.Editor.CreateEditor(target));
            var calls = 0;
            Exception failure = null;
            var container = new IMGUIContainer(() =>
            {
                calls++;
                try
                {
                    editor.OnInspectorGUI();
                }
                catch (ExitGUIException)
                {
                    throw;
                }
                catch (Exception exception)
                {
                    failure = failure ?? exception;
                }
            });

            // The panel has no GUIView, so IMGUI controls that register cursor rectangles (sliders) log an error about
            // it. Only that message is tolerated; anything else logged while drawing fails the test.
            var unexpected = new List<string>();
            void Collect(string message, string stackTrace, LogType type)
            {
                if (type != LogType.Log && !message.StartsWith(NoGuiViewMessage, StringComparison.Ordinal))
                {
                    unexpected.Add($"{type}: {message}");
                }
            }

            LogAssert.ignoreFailingMessages = true;
            Application.logMessageReceived += Collect;
            try
            {
                _panel.rootVisualElement.Add(container);
                _panel.FrameUpdate();
                _panel.FrameUpdate();
            }
            finally
            {
                Application.logMessageReceived -= Collect;
            }

            var height = container.layout.height;
            container.RemoveFromHierarchy();

            Assert.That(unexpected, Is.Empty);
            Assert.That(failure, Is.Null, failure?.ToString());
            Assert.That(calls, Is.GreaterThanOrEqualTo(2), "a layout and a repaint pass");
            return height;
        }

        private FuzzyBrain CreateBrain(FuzzySystemAsset model)
        {
            var brain = Track(new GameObject("Brain")).AddComponent<FuzzyBrain>();
            brain.UpdateMode = FuzzyBrainUpdateMode.Manual;
            brain.Model = model;
            return brain;
        }

        private T Track<T>(T target)
            where T : Object
        {
            _objects.Add(target);
            return target;
        }
    }
}
