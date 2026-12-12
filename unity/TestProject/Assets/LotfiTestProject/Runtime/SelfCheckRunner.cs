using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using Lotfi.TestProject.Conformance;
using Lotfi.Unity;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Lotfi.TestProject
{
    /// <summary>
    /// The self-check shared by the Editor test and the player builds: replays the selected golden suites through the
    /// engine, replays <c>lotfi-unity-npc-brain</c> again through the brain imported into the sample's Resources folder,
    /// records every decision of the running NPC Brain demo for 30 simulated seconds, and writes a <see cref="ResultFile"/>.
    /// Load the demo scene and advance time by <see cref="FrameSeconds"/> per frame (<c>Time.captureDeltaTime</c>), so
    /// that every runtime takes the same simulation steps.
    /// </summary>
    public sealed class SelfCheckRunner : MonoBehaviour
    {
        /// <summary>Time per frame: six simulation steps of 1/60 s.</summary>
        public const float FrameSeconds = 0.1f;

        /// <summary>The decisions recorded: the first one when the run starts, then 30 s of steps.</summary>
        public const int Evaluations = 1801;

        private const string NpcSuite = "lotfi-unity-npc-brain";
        private const int FrameLimit = 3000;

        private readonly List<string> _problems = new List<string>();
        private readonly Dictionary<long, double[]> _decisions = new Dictionary<long, double[]>();
        private readonly Stopwatch _clock = new Stopwatch();
        private string _outputPath;
        private string _conformanceRoot;
        private bool _quitWhenDone;
        private FuzzyBrain _brain;
        private int _frames;
        private int _flee;
        private int _cautious;
        private int _attack;

        /// <summary>The results, complete once <see cref="Finished"/>.</summary>
        public ResultFile Result { get; } = new ResultFile();

        /// <summary>Whether the check has finished and written its file.</summary>
        public bool Finished { get; private set; }

        /// <summary>Whether everything passed.</summary>
        public bool Passed { get; private set; }

        /// <summary>The problems found (empty when <see cref="Passed"/>).</summary>
        public IReadOnlyList<string> Problems => _problems;

        /// <summary>Starts a self-check on a new GameObject that survives scene loads.</summary>
        /// <param name="outputPath">The result file to write.</param>
        /// <param name="conformanceRoot">The conformance folder (golden files, models, deviation list).</param>
        /// <param name="quitWhenDone">Quit the application with exit code 0 (passed) or 1 when done.</param>
        /// <returns>The runner.</returns>
        public static SelfCheckRunner Launch(string outputPath, string conformanceRoot, bool quitWhenDone)
        {
            var go = new GameObject("Lotfi self-check");
            DontDestroyOnLoad(go);
            var runner = go.AddComponent<SelfCheckRunner>();
            runner._outputPath = outputPath;
            runner._conformanceRoot = conformanceRoot;
            runner._quitWhenDone = quitWhenDone;
            return runner;
        }

        private void Awake()
        {
            _clock.Start();
            Application.logMessageReceived += OnLog;
        }

        private void OnDestroy()
        {
            Application.logMessageReceived -= OnLog;
            if (_brain != null)
            {
                _brain.Evaluated -= OnEvaluated;
            }
        }

        private void Start()
        {
            Result.Header("runtime", $"{Application.platform} {(Application.isEditor ? "Editor" : "Player")} Unity {Application.unityVersion}");
            Result.Header("scripting", ScriptingBackend());
            Result.Header("culture", Thread.CurrentThread.CurrentCulture.Name);
            Result.Header("conformance", _conformanceRoot);
            try
            {
                var folder = new ConformanceFolder(_conformanceRoot);
                var npcSuite = ReplayConformance(folder);
                CheckImportedBrain(folder, npcSuite);
            }
#pragma warning disable CA1031 // Whatever fails is reported in the result file and fails the check.
            catch (Exception exception)
#pragma warning restore CA1031
            {
                _problems.Add("conformance: " + exception);
            }
        }

        private void Update()
        {
            if (Finished)
            {
                return;
            }

            _frames++;
            if (_brain == null)
            {
                _brain = DemoBrain.Find();
                if (_brain != null)
                {
                    _brain.Evaluated += OnEvaluated;
                }
            }

            if (_decisions.ContainsKey(Evaluations) || _frames > FrameLimit)
            {
                Finish();
            }
        }

        private SuiteResult ReplayConformance(ConformanceFolder folder)
        {
            SuiteResult npcSuite = null;
            var suites = folder.SelectedSuiteNames();
            var values = 0;
            var maxRelative = 0.0;
            foreach (var name in suites)
            {
                var result = folder.Replay(name);
                Result.Suite(result);
                values += result.Compared;
                maxRelative = Math.Max(maxRelative, result.MaxDelta / result.Suite.Tolerance);
                if (!result.Passed)
                {
                    _problems.Add(result.Summary());
                }

                if (name == NpcSuite)
                {
                    npcSuite = result;
                }
            }

            Result.Line("conformance", suites.Count.ToString(CultureInfo.InvariantCulture), values.ToString(CultureInfo.InvariantCulture), maxRelative.ToString("R", CultureInfo.InvariantCulture));
            if (npcSuite == null)
            {
                _problems.Add($"the suite {NpcSuite} was not replayed");
            }

            return npcSuite;
        }

        /// <summary>The brain the demo loads from Resources must give the same bits as the model read from text.</summary>
        private void CheckImportedBrain(ConformanceFolder folder, SuiteResult fromText)
        {
            var asset = Resources.Load<FuzzySystemAsset>(ProjectPaths.BrainResource);
            if (asset == null)
            {
                _problems.Add($"Resources.Load<FuzzySystemAsset>(\"{ProjectPaths.BrainResource}\") found nothing");
                return;
            }

            if (!asset.TryGetSystem(out var system))
            {
                _problems.Add($"the imported brain does not compile: {asset.Error}");
                return;
            }

            var fromAsset = GoldenReplay.Replay(folder.Suite(NpcSuite), system);
            var different = 0;
            for (var c = 0; fromText != null && c < fromText.Actual.Count; c++)
            {
                for (var o = 0; o < fromText.Actual[c].Length; o++)
                {
                    if (BitConverter.DoubleToInt64Bits(fromText.Actual[c][o]) != BitConverter.DoubleToInt64Bits(fromAsset.Actual[c][o]))
                    {
                        different++;
                    }
                }
            }

            Result.Line("asset", asset.name, asset.IntegrationMode.ToString(), fromAsset.Compared.ToString(CultureInfo.InvariantCulture), different.ToString(CultureInfo.InvariantCulture));
            if (!fromAsset.Passed || different > 0)
            {
                _problems.Add($"the imported brain differs from the model text in {different} values; {fromAsset.Summary()}");
            }
        }

        private void OnEvaluated(FuzzyBrain brain)
        {
            var index = brain.EvaluationCount;
            if (index > Evaluations || _decisions.ContainsKey(index))
            {
                return;
            }

            var inputs = brain.InputValues;
            var outputs = brain.OutputValues;
            var aggression = outputs[brain.FindOutput("aggression")];
            _decisions.Add(index, new[]
            {
                inputs[brain.FindInput("health")], inputs[brain.FindInput("distance")], inputs[brain.FindInput("threat")],
                aggression, outputs[brain.FindOutput("urgency")],
            });
            switch (DemoBrain.Behaviour(aggression))
            {
                case "flee":
                    _flee++;
                    break;
                case "attack":
                    _attack++;
                    break;
                default:
                    _cautious++;
                    break;
            }
        }

        private void OnLog(string message, string stackTrace, LogType type)
        {
            if (type != LogType.Log)
            {
                Result.Line("log", type.ToString(), message);
                _problems.Add($"{type} logged: {message}");
            }
        }

        private void Finish()
        {
            Finished = true;
            var indices = new List<long>(_decisions.Keys);
            indices.Sort();
            foreach (var index in indices)
            {
                var d = _decisions[index];
                Result.Line("npc", index.ToString(CultureInfo.InvariantCulture), ResultFile.Bits(d[0]), ResultFile.Bits(d[1]), ResultFile.Bits(d[2]), ResultFile.Bits(d[3]), ResultFile.Bits(d[4]));
            }

            Result.Line("npcstates", _flee.ToString(CultureInfo.InvariantCulture), _cautious.ToString(CultureInfo.InvariantCulture), _attack.ToString(CultureInfo.InvariantCulture));
            if (!_decisions.ContainsKey(Evaluations))
            {
                _problems.Add($"the demo made {indices.Count} recorded decisions in {_frames} frames, not {Evaluations}");
            }

            if (_flee == 0 || _cautious == 0 || _attack == 0)
            {
                _problems.Add($"the NPC did not show every behaviour: flee {_flee}, cautious {_cautious}, attack {_attack}");
            }

            Passed = _problems.Count == 0;
            foreach (var problem in _problems)
            {
                Result.Line("problem", problem);
            }

            Result.Header("seconds", (_clock.ElapsedMilliseconds / 1000.0).ToString("0.0", CultureInfo.InvariantCulture));
            Result.Line("result", Passed ? "PASS" : "FAIL", _problems.Count.ToString(CultureInfo.InvariantCulture));
            try
            {
                if (!string.IsNullOrEmpty(_outputPath))
                {
                    Result.Save(_outputPath);
                }
            }
#pragma warning disable CA1031 // A file that cannot be written fails the check.
            catch (Exception exception)
#pragma warning restore CA1031
            {
                Passed = false;
                Debug.LogException(exception);
            }

            Debug.Log($"[Lotfi self-check] {(Passed ? "PASS" : "FAIL")}: {_problems.Count} problem(s), {_decisions.Count} decisions (flee {_flee}, cautious {_cautious}, attack {_attack}), {_clock.ElapsedMilliseconds} ms; {_outputPath}");
            if (_quitWhenDone)
            {
                Application.Quit(Passed ? 0 : 1);
            }
        }

        private static string ScriptingBackend()
        {
#if ENABLE_IL2CPP
            return "IL2CPP";
#else
            return "Mono";
#endif
        }
    }
}
