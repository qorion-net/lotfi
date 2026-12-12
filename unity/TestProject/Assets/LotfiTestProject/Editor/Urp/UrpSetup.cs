using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Lotfi.TestProject.Editor
{
    /// <summary>
    /// Switches a copy of the test project to the Universal Render Pipeline, to check that the NPC Brain demo renders
    /// there too. Compiled only when the URP package is installed; the committed project uses the Built-in pipeline.
    /// </summary>
    /// <remarks>
    /// In a copy of the project, add <c>"com.unity.render-pipelines.universal"</c> to <c>Packages/manifest.json</c>, then
    /// run <c>-executeMethod Lotfi.TestProject.Editor.UrpSetup.UseUrp -quit</c>, then the tests or the capture.
    /// </remarks>
    public static class UrpSetup
    {
        private const string Folder = "Assets/UrpSetup";

        /// <summary>Creates a URP asset with a default renderer, makes it the project's render pipeline and switches to linear colour space.</summary>
        public static void UseUrp()
        {
            if (!AssetDatabase.IsValidFolder(Folder))
            {
                AssetDatabase.CreateFolder("Assets", "UrpSetup");
            }

            var renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
            AssetDatabase.CreateAsset(renderer, Folder + "/UniversalRenderer.asset");
            var pipeline = UniversalRenderPipelineAsset.Create(renderer);
            AssetDatabase.CreateAsset(pipeline, Folder + "/UniversalRenderPipeline.asset");
            // The project's quality levels have no pipeline of their own, so the default applies to all of them.
            GraphicsSettings.defaultRenderPipeline = pipeline;

            // URP projects are linear; the committed project is gamma, so between them both colour spaces are covered.
            PlayerSettings.colorSpace = ColorSpace.Linear;
            AssetDatabase.SaveAssets();
            Debug.Log($"[UrpSetup] render pipeline: {GraphicsSettings.currentRenderPipeline?.GetType().Name} ({AssetDatabase.GetAssetPath(GraphicsSettings.defaultRenderPipeline)})");
        }
    }
}
