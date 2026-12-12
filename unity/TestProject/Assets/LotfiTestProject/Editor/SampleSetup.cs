using System;
using UnityEditor;
using UnityEditor.PackageManager.UI;
using UnityEngine;

namespace Lotfi.TestProject.Editor
{
    /// <summary>
    /// Imports the package's NPC Brain sample the way Package Manager › Samples › Import does: a copy of
    /// <c>Samples~/NpcBrain</c> (with its .meta files) in <c>Assets/Samples/Lotfi Fuzzy Logic/&lt;version&gt;/NPC Brain</c>.
    /// The copy is not committed; run this once after cloning, and again after changing the sample.
    /// </summary>
    public static class SampleSetup
    {
        /// <summary>Entry point for <c>-executeMethod Lotfi.TestProject.Editor.SampleSetup.ImportNpcBrain</c>.</summary>
        [MenuItem("Tools/Lotfi Test Project/Import NPC Brain Sample")]
        public static void ImportNpcBrain()
        {
            var sample = ProjectPaths.NpcBrainSample;
            if (!sample.Import(Sample.ImportOptions.OverridePreviousImports | Sample.ImportOptions.HideImportWindow))
            {
                throw new InvalidOperationException($"The Package Manager did not import the sample '{sample.displayName}'.");
            }

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            Debug.Log($"Imported the sample '{sample.displayName}' into {ProjectPaths.SampleFolder}.");
        }
    }
}
