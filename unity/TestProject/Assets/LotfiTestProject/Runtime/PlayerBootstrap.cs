using System;
using UnityEngine;

namespace Lotfi.TestProject
{
    /// <summary>
    /// Command-line modes of the test project's player builds (the first scene is the NPC Brain demo). Without a flag the
    /// player just runs the demo.
    /// </summary>
    /// <remarks>
    /// <c>Player.exe -batchmode -nographics -logFile player.log -lotfiSelfCheck result.txt</c> replays the golden files
    /// in <c>StreamingAssets/LotfiConformance</c>, records 30 simulated seconds of the demo, writes the result file and
    /// exits with 0 when everything passed, otherwise 1.
    /// </remarks>
    public static class PlayerBootstrap
    {
        /// <summary>Runs the self-check and writes its result to the path that follows.</summary>
        public const string SelfCheckFlag = "-lotfiSelfCheck";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Bootstrap()
        {
            // In the Editor the tests start the self-check; the command line there belongs to the Editor.
            if (Application.isEditor)
            {
                return;
            }

            var output = Argument(SelfCheckFlag);
            if (output != null)
            {
                Time.captureDeltaTime = SelfCheckRunner.FrameSeconds;
                SelfCheckRunner.Launch(output, ProjectPaths.PlayerConformanceRoot, quitWhenDone: true);
            }
        }

        /// <summary>The command-line argument that follows <paramref name="flag"/>.</summary>
        /// <param name="flag">The flag, for example <c>-lotfiSelfCheck</c>.</param>
        /// <returns>The value, or <c>null</c> when the flag is absent or has no value.</returns>
        public static string Argument(string flag)
        {
            var args = Environment.GetCommandLineArgs();
            for (var i = 0; i + 1 < args.Length; i++)
            {
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                {
                    return args[i + 1];
                }
            }

            return null;
        }
    }
}
