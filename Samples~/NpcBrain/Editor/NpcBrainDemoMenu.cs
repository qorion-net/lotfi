using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Lotfi.Samples.NpcBrain.Editor
{
    /// <summary>Creates the NPC Brain demo scene from the menu, as an alternative to opening <c>NpcBrainDemo.unity</c>.</summary>
    internal static class NpcBrainDemoMenu
    {
        [MenuItem("Tools/Lotfi/Create NPC Brain Demo Scene")]
        private static void CreateScene()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorUtility.DisplayDialog("NPC Brain Demo", "Exit Play Mode first.", "OK");
                return;
            }

            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var demo = new GameObject("NPC Brain Demo", typeof(NpcBrainDemo));
            Selection.activeGameObject = demo;
            EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log("Created the NPC Brain demo scene. Press Play; save the scene to keep it.", demo);
        }
    }
}
