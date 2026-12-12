using System;
using System.Globalization;
using System.IO;
using System.Text;
using Lotfi.TestProject.Conformance;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Lotfi.TestProject.Editor
{
    /// <summary>
    /// Builds Windows x64 players of the NPC Brain demo with the self-check (see <see cref="PlayerBootstrap"/>):
    /// <code>
    /// Unity -batchmode -quit -projectPath unity/TestProject -logFile build.log
    ///   -executeMethod Lotfi.TestProject.Editor.PlayerBuilds.BuildMono -lotfiBuildOut &lt;folder&gt;
    /// Unity … -executeMethod Lotfi.TestProject.Editor.PlayerBuilds.BuildIl2Cpp -lotfiBuildOut &lt;folder&gt;
    /// </code>
    /// The IL2CPP build strips managed code at level High. The golden files that the self-check replays are copied into
    /// the player's StreamingAssets after the build, so they never enter the project. The project's settings are restored
    /// afterwards.
    /// </summary>
    public static class PlayerBuilds
    {
        private const string ExecutableName = "LotfiTestProject.exe";

        /// <summary>Mono, the project's stripping level for Mono.</summary>
        public static void BuildMono() => Build(ScriptingImplementation.Mono2x, null);

        /// <summary>IL2CPP with managed stripping level High.</summary>
        public static void BuildIl2Cpp() => Build(ScriptingImplementation.IL2CPP, ManagedStrippingLevel.High);

        private static void Build(ScriptingImplementation backend, ManagedStrippingLevel? stripping)
        {
            var output = PlayerBootstrap.Argument("-lotfiBuildOut") ?? throw new ArgumentException("Pass the output folder with -lotfiBuildOut <folder>.");
            output = Path.GetFullPath(output);
            var target = NamedBuildTarget.Standalone;
            var previousBackend = PlayerSettings.GetScriptingBackend(target);
            var previousStripping = PlayerSettings.GetManagedStrippingLevel(target);
            try
            {
                PlayerSettings.SetScriptingBackend(target, backend);
                if (stripping.HasValue)
                {
                    PlayerSettings.SetManagedStrippingLevel(target, stripping.Value);
                }

                var effectiveStripping = PlayerSettings.GetManagedStrippingLevel(target);
                if (Directory.Exists(output))
                {
                    Directory.Delete(output, true);
                }

                var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { ProjectPaths.ScenePath },
                    locationPathName = Path.Combine(output, ExecutableName),
                    target = BuildTarget.StandaloneWindows64,
                    options = BuildOptions.None,
                });

                var summary = Describe(report, backend, effectiveStripping);
                Debug.Log(summary);
                if (report.summary.result != BuildResult.Succeeded)
                {
                    throw new InvalidOperationException($"The {backend} build failed: {report.summary.result}, {report.summary.totalErrors} error(s).");
                }

                var dataFolder = Path.Combine(output, Path.GetFileNameWithoutExtension(ExecutableName) + "_Data");
                var copied = CopyConformance(Path.Combine(dataFolder, "StreamingAssets", ProjectPaths.PlayerConformanceFolder));
                File.WriteAllText(
                    Path.Combine(output, "build-info.txt"),
                    summary + "\n" + copied + "\n" + Sizes(output),
                    new UTF8Encoding(false));
            }
            finally
            {
                PlayerSettings.SetScriptingBackend(target, previousBackend);
                PlayerSettings.SetManagedStrippingLevel(target, previousStripping);
            }
        }

        private static string Describe(BuildReport report, ScriptingImplementation backend, ManagedStrippingLevel stripping)
        {
            var text = new StringBuilder();
            text.AppendLine(string.Format(
                CultureInfo.InvariantCulture,
                "[PlayerBuilds] {0}, stripping {1}: {2} in {3:0} s, {4} error(s), {5} warning(s), reported size {6:0.0} MB",
                backend,
                stripping,
                report.summary.result,
                report.summary.totalTime.TotalSeconds,
                report.summary.totalErrors,
                report.summary.totalWarnings,
                report.summary.totalSize / (1024.0 * 1024.0)));
            foreach (var step in report.steps)
            {
                foreach (var message in step.messages)
                {
                    if (message.type != LogType.Log)
                    {
                        text.AppendLine($"[PlayerBuilds]   {message.type} in '{step.name}': {message.content}");
                    }
                }
            }

            return text.ToString().TrimEnd();
        }

        /// <summary>Copies the selected golden files, their models and the deviation list, keeping their paths relative to the repository.</summary>
        private static string CopyConformance(string destination)
        {
            var source = new ConformanceFolder(ProjectPaths.RepositoryConformanceRoot);
            var repository = Path.GetDirectoryName(source.Root);
            var suites = source.SelectedSuiteNames();
            var files = 0;

            void Copy(string file)
            {
                var relative = Path.GetRelativePath(repository, file);
                var target = Path.Combine(destination, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                File.Copy(file, target, true);
                files++;
            }

            Copy(source.DeviationsPath);
            foreach (var name in suites)
            {
                Copy(source.GoldenPath(name));
                var model = source.ModelFullPath(source.Suite(name).ModelPath);
                if (!File.Exists(Path.Combine(destination, Path.GetRelativePath(repository, model))))
                {
                    Copy(model);
                }
            }

            return $"[PlayerBuilds] copied {files} conformance files ({suites.Count} suites) into {destination}";
        }

        private static string Sizes(string output)
        {
            var text = new StringBuilder();
            long total = 0;
            foreach (var file in Directory.GetFiles(output, "*", SearchOption.AllDirectories))
            {
                // IL2CPP leaves its intermediate files next to the player; they are not shipped.
                if (file.Contains("_BackUpThisFolder_ButDontShipItWithYourGame") || file.Contains("_BurstDebugInformation_DoNotShip"))
                {
                    continue;
                }

                var length = new FileInfo(file).Length;
                total += length;
                var name = Path.GetFileName(file);
                if (name == ExecutableName || name == "GameAssembly.dll" || name == "UnityPlayer.dll" || name == "Lotfi.dll" || name == "Lotfi.Unity.dll" || name == "global-metadata.dat")
                {
                    text.AppendLine(string.Format(CultureInfo.InvariantCulture, "[PlayerBuilds]   {0}: {1:0.000} MB", Path.GetRelativePath(output, file), length / (1024.0 * 1024.0)));
                }
            }

            text.Insert(0, string.Format(CultureInfo.InvariantCulture, "[PlayerBuilds] player size {0:0.0} MB (without IL2CPP's do-not-ship folders)\n", total / (1024.0 * 1024.0)));
            return text.ToString().TrimEnd();
        }
    }
}
