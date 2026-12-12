using UnityEditor;
using UnityEditor.AssetImporters;

namespace Lotfi.Unity.Editor
{
    /// <summary>
    /// The import settings of a <c>.fll</c> or <c>.fis</c> file. The imported <see cref="FuzzySystemAsset"/> is shown
    /// below them by <see cref="FuzzySystemAssetEditor"/>.
    /// </summary>
    [CustomEditor(typeof(FuzzyModelImporter))]
    internal sealed class FuzzyModelImporterEditor : ScriptedImporterEditor
    {
        private SerializedProperty _integrationMode;

        /// <summary>Shows the imported model's inspector (plots, rules, "try it") below the import settings.</summary>
        public override bool showImportedObject => true;

        /// <inheritdoc />
        public override void OnEnable()
        {
            base.OnEnable();
            _integrationMode = serializedObject.FindProperty("integrationMode");
        }

        /// <inheritdoc />
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            EditorGUILayout.PropertyField(_integrationMode);
            serializedObject.ApplyModifiedProperties();
            ApplyRevertGUI();
        }
    }
}
