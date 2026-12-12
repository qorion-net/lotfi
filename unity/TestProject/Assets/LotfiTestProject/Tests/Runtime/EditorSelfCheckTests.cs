#if UNITY_EDITOR
using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Lotfi.TestProject.Tests
{
    /// <summary>
    /// Runs the players' self-check in the Editor, so that the result files of the Editor, the Mono player and the IL2CPP
    /// player can be compared value by value. Pass <c>-lotfiSelfCheck &lt;file&gt;</c> to the Editor to choose the file;
    /// by default it goes to <c>Temp/lotfi-selfcheck-editor.txt</c>.
    /// </summary>
    public sealed class EditorSelfCheckTests
    {
        [UnityTest]
        public IEnumerator TheSelfCheckPassesInTheEditor()
        {
            var output = PlayerBootstrap.Argument(PlayerBootstrap.SelfCheckFlag) ?? Path.GetFullPath(Path.Combine("Temp", "lotfi-selfcheck-editor.txt"));
            Time.captureDeltaTime = SelfCheckRunner.FrameSeconds;
            var runner = SelfCheckRunner.Launch(output, ProjectPaths.RepositoryConformanceRoot, quitWhenDone: false);
            try
            {
                yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ProjectPaths.ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
                for (var frame = 0; !runner.Finished && frame < 5000; frame++)
                {
                    yield return null;
                }

                Assert.That(runner.Finished, Is.True, "the self-check did not finish");
                TestContext.WriteLine($"result file: {output}");
                Assert.That(runner.Problems, Is.Empty);
                Assert.That(runner.Passed, Is.True);
            }
            finally
            {
                Time.captureDeltaTime = 0f;
                Object.Destroy(runner.gameObject);
            }
        }
    }
}
#endif
