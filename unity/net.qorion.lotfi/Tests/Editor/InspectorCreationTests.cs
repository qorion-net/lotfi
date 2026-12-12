using Lotfi.Unity.Tests;
using NUnit.Framework;
using UnityEngine;

namespace Lotfi.Unity.Editor.Tests
{
    /// <summary>The package's custom editors are registered for its types and initialise without errors.</summary>
    public sealed class InspectorCreationTests
    {
        [Test]
        public void TheAssetAndTheBrainGetTheirCustomEditors()
        {
            var asset = FuzzySystemAsset.Create(TestModels.TipperFll, FuzzyModelFormat.Fll);
            var go = new GameObject("Brain");
            try
            {
                var brain = go.AddComponent<FuzzyBrain>();
                brain.Model = asset;

                var assetEditor = UnityEditor.Editor.CreateEditor(asset);
                var brainEditor = UnityEditor.Editor.CreateEditor(brain);
                try
                {
                    Assert.That(assetEditor.GetType().Name, Is.EqualTo("FuzzySystemAssetEditor"));
                    Assert.That(brainEditor.GetType().Name, Is.EqualTo("FuzzyBrainEditor"));
                    Assert.That(brainEditor.RequiresConstantRepaint(), Is.False, "the live view repaints only in Play Mode");
                    Assert.That(brainEditor.serializedObject.FindProperty("initialInputs"), Is.Not.Null);
                    Assert.That(assetEditor.serializedObject.FindProperty("source").stringValue, Is.EqualTo(TestModels.TipperFll));
                }
                finally
                {
                    Object.DestroyImmediate(assetEditor);
                    Object.DestroyImmediate(brainEditor);
                }
            }
            finally
            {
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(asset);
            }
        }
    }
}
