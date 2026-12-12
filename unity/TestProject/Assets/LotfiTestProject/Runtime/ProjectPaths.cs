using System.IO;
using UnityEngine;

namespace Lotfi.TestProject
{
    /// <summary>Where the test project finds the NPC Brain sample and the conformance files.</summary>
    public static class ProjectPaths
    {
        /// <summary>The package under test.</summary>
        public const string PackageName = "net.qorion.lotfi";

        /// <summary>The display name of the sample in <c>package.json</c>.</summary>
        public const string SampleDisplayName = "NPC Brain";

        /// <summary>The demo scene of the sample.</summary>
        public const string SceneFileName = "NpcBrainDemo.unity";

        /// <summary>The brain in the sample's Resources folder.</summary>
        public const string BrainResource = "npc-brain";

        /// <summary>The folder in StreamingAssets that a player build gets the conformance files in.</summary>
        public const string PlayerConformanceFolder = "LotfiConformance";

        /// <summary>The conformance folder of a player: <c>StreamingAssets/LotfiConformance/conformance</c>.</summary>
        public static string PlayerConformanceRoot => Path.Combine(Application.streamingAssetsPath, PlayerConformanceFolder, "conformance");

#if UNITY_EDITOR
        /// <summary>The package folder on disk (for the <c>file:</c> dependency, the repository's <c>unity/net.qorion.lotfi</c>).</summary>
        public static string PackageFolder
        {
            get
            {
                var package = UnityEditor.PackageManager.PackageInfo.FindForAssetPath("Packages/" + PackageName + "/package.json");
                return package != null ? package.resolvedPath : throw new DirectoryNotFoundException($"The package {PackageName} is not installed.");
            }
        }

        /// <summary>The repository's <c>conformance</c> folder, two levels above the package.</summary>
        public static string RepositoryConformanceRoot => Path.GetFullPath(Path.Combine(PackageFolder, "..", "..", "conformance"));

        /// <summary>The NPC Brain sample as the Package Manager knows it.</summary>
        public static UnityEditor.PackageManager.UI.Sample NpcBrainSample
        {
            get
            {
                var package = UnityEditor.PackageManager.PackageInfo.FindForAssetPath("Packages/" + PackageName + "/package.json");
                foreach (var sample in UnityEditor.PackageManager.UI.Sample.FindByPackage(PackageName, package?.version))
                {
                    if (sample.displayName == SampleDisplayName)
                    {
                        return sample;
                    }
                }

                throw new FileNotFoundException($"The package {PackageName} has no sample named '{SampleDisplayName}'.");
            }
        }

        /// <summary>The project-relative folder the sample is imported into (<c>Assets/Samples/&lt;package&gt;/&lt;version&gt;/NPC Brain</c>).</summary>
        public static string SampleFolder
        {
            get
            {
                var project = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                return Path.GetRelativePath(project, NpcBrainSample.importPath).Replace('\\', '/');
            }
        }

        /// <summary>The project-relative path of the imported demo scene.</summary>
        public static string ScenePath => SampleFolder + "/" + SceneFileName;
#endif
    }
}
