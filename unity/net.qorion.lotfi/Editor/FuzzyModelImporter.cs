using System;
using System.IO;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace Lotfi.Unity.Editor
{
    /// <summary>
    /// Imports <c>.fll</c> (FuzzyLite) and <c>.fis</c> (MATLAB) files as <see cref="FuzzySystemAsset"/>s. A model that
    /// does not compile is still imported, and the problem is reported with its line number in the Console and on the
    /// asset.
    /// </summary>
    [ScriptedImporter(1, new[] { "fll", "fis" })]
    [HelpURL("https://github.com/qorion-net/lotfi/blob/main/unity/net.qorion.lotfi/Documentation~/index.md#importing-fll-and-fis-files")]
    public sealed class FuzzyModelImporter : ScriptedImporter
    {
        [SerializeField]
        [Tooltip("As Written reproduces the source tool's sampling (unless the file has a 'lotfi: integration' directive); Auto and Exact defuzzify piecewise-linear outputs exactly.")]
        private FuzzyIntegrationMode integrationMode = FuzzyIntegrationMode.AsWritten;

        /// <summary>How the imported model's Mamdani outputs are defuzzified. Call <see cref="AssetImporter.SaveAndReimport"/> to apply a change.</summary>
        public FuzzyIntegrationMode IntegrationMode
        {
            get => integrationMode;
            set
            {
                if (integrationMode == value)
                {
                    return;
                }

                integrationMode = value;

                // SaveAndReimport writes the settings only of a dirty importer; without this a change made from a script
                // would be silently dropped.
                EditorUtility.SetDirty(this);
            }
        }

        /// <inheritdoc />
        public override void OnImportAsset(AssetImportContext ctx)
        {
            if (ctx == null)
            {
                throw new ArgumentNullException(nameof(ctx));
            }

            var path = ctx.assetPath;
            var format = string.Equals(Path.GetExtension(path), ".fis", StringComparison.OrdinalIgnoreCase)
                ? FuzzyModelFormat.Fis
                : FuzzyModelFormat.Fll;
            // Path.GetFullPath resolves "Packages/<name>/..." to the package's real folder, as the Unity manual describes.
            var asset = FuzzySystemAsset.Create(File.ReadAllText(Path.GetFullPath(path)), format, integrationMode);
            asset.name = Path.GetFileNameWithoutExtension(path);
            ctx.AddObjectToAsset("model", asset);
            ctx.SetMainObject(asset);
            if (!asset.IsValid)
            {
                // Errors tied to a line start with "Line <n>:".
                ctx.LogImportError($"Lotfi could not compile the fuzzy model '{path}': {asset.Error}", asset);
            }
        }
    }
}
