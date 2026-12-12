using System;
using System.Collections.Generic;
using Lotfi.Unity;
using UnityEngine;

namespace Lotfi.Samples.NpcBrain
{
    /// <summary>
    /// The NPC Brain demo: builds an arena from primitives, runs <see cref="NpcBrainSimulation"/> with the NPC's
    /// decisions made by a <see cref="FuzzyBrain"/> evaluating <c>npc-brain.fll</c>, and shows what the brain computes in
    /// a panel on the right. Put it on an empty GameObject in an empty scene and press Play; no input is needed.
    /// </summary>
    /// <remarks>
    /// Select the NPC in the Hierarchy during Play Mode to see the brain's live view in the Inspector. With the legacy
    /// Input Manager enabled, Space pauses, R restarts with the next seed, H hides the panel and the labels and 1/2/3 set
    /// the speed.
    /// </remarks>
    [AddComponentMenu("Lotfi/Samples/NPC Brain Demo")]
    [DisallowMultipleComponent]
    [HelpURL("https://github.com/qorion-net/lotfi/blob/main/unity/net.qorion.lotfi/Samples~/NpcBrain/README.md")]
    public sealed class NpcBrainDemo : MonoBehaviour
    {
        /// <summary>The name of the brain in the sample's <c>Resources</c> folder (<c>npc-brain.fll</c>).</summary>
        public const string BrainResource = "npc-brain";

        [SerializeField]
        [Tooltip("The NPC's brain. Leave empty to use npc-brain.fll from the sample's Resources folder.")]
        private FuzzySystemAsset brain = null;

        [SerializeField]
        [Tooltip("The seed of the run: the same seed replays the same fight.")]
        private int seed = 3;

        [SerializeField]
        [Range(0.25f, 3f)]
        [Tooltip("Simulation speed relative to real time.")]
        private float playbackSpeed = 1f;

        [SerializeField]
        [Tooltip("Optional material copied for every object (its main colour is replaced). Leave empty to use the render pipeline's default material.")]
        private Material material = null;

        [SerializeField]
        [Tooltip("Show the panel with the brain's inputs, output sets and firing rules, and the labels in the scene.")]
        private bool showOverlay = true;

        private readonly NpcBrainSettings _settings = new NpcBrainSettings();
        private readonly List<Vector3> _paths = new List<Vector3>();
        private NpcBrainSimulation _simulation;
        private FuzzyBrain _brain;
        private FuzzyBrainDecisionMaker _decisions;
        private ArenaView _arena;
        private NpcBrainHud _hud;
        private bool _paused;
        private string _problem;
        private GUIStyle _problemStyle;

        /// <summary>The running simulation (<c>null</c> before <c>Start</c> or when the brain is missing).</summary>
        public NpcBrainSimulation Simulation => _simulation;

        /// <summary>The brain component on the NPC (<c>null</c> before <c>Start</c> or when the brain is missing).</summary>
        public FuzzyBrain Brain => _brain;

        /// <summary>The seed of the current run.</summary>
        public int Seed => seed;

        /// <summary>Whether the simulation is paused (the panel keeps showing the last decision).</summary>
        public bool Paused
        {
            get => _paused;
            set => _paused = value;
        }

        /// <summary>Simulation speed relative to real time (0.25–3).</summary>
        public float PlaybackSpeed
        {
            get => playbackSpeed;
            set => playbackSpeed = Mathf.Clamp(value, 0.25f, 3f);
        }

        /// <summary>Starts a new run with the given seed.</summary>
        /// <param name="newSeed">The seed.</param>
        public void Restart(int newSeed)
        {
            seed = newSeed;
            if (_decisions == null)
            {
                return;
            }

            _simulation = new NpcBrainSimulation(_decisions, seed, _settings);
            _arena.ClearTrail();
            _arena.Sync(_simulation, 0f);
        }

        private void Start()
        {
            useGUILayout = false;
            var model = brain != null ? brain : Resources.Load<FuzzySystemAsset>(BrainResource);
            if (model == null)
            {
                Fail($"No brain: assign one to the demo, or keep {BrainResource}.fll in a Resources folder of the sample.");
                return;
            }

            if (!model.IsValid)
            {
                Fail($"The brain '{model.name}' does not compile: {model.Error}");
                return;
            }

            _arena = new ArenaView(material);
            _brain = _arena.Npc.gameObject.AddComponent<FuzzyBrain>();
            _brain.UpdateMode = FuzzyBrainUpdateMode.Manual;
            _brain.Model = model;
            try
            {
                _decisions = new FuzzyBrainDecisionMaker(_brain);
            }
            catch (ArgumentException exception)
            {
                Fail(exception.Message);
                return;
            }

            var distance = _brain.System.Inputs.IndexOf(FuzzyDecisionMaker.DistanceInput);
            _arena.SetRings(NpcBrainHud.TermBoundaries(_brain.System.Inputs[distance]));
            _hud = new NpcBrainHud();
            Restart(seed);
        }

        private void Update()
        {
            if (_simulation == null)
            {
                return;
            }

#if ENABLE_LEGACY_INPUT_MANAGER
            HandleKeys();
#endif
            var delta = _paused ? 0f : Time.deltaTime * playbackSpeed;
            _simulation.Advance(delta);
            _arena.Sync(_simulation, delta);
            _arena.FrameCamera(showOverlay ? NpcBrainPalette.PanelFraction : 0f);
        }

        private void OnGUI()
        {
            // Everything here is drawn with GUI (not GUILayout) and has no controls: only repaints matter.
            if (Event.current.type != EventType.Repaint)
            {
                return;
            }

            if (_problem != null)
            {
                if (_problemStyle == null)
                {
                    _problemStyle = new GUIStyle(GUI.skin.label)
                    {
                        wordWrap = true,
                        fontSize = Mathf.RoundToInt(NpcBrainPalette.TextSize * Mathf.Max(1f, Screen.height / NpcBrainPalette.ReferenceHeight)),
                        normal = { textColor = NpcBrainPalette.Ink },
                    };
                }

                var previous = GUI.color;
                GUI.color = NpcBrainPalette.Panel;
                var box = new Rect(20f, 20f, Mathf.Min(720f, Screen.width - 40f), 120f);
                GUI.DrawTexture(box, Texture2D.whiteTexture);
                GUI.color = previous;
                GUI.Label(new Rect(box.x + 16f, box.y + 12f, box.width - 32f, box.height - 24f), _problem, _problemStyle);
                return;
            }

            if (_simulation != null && showOverlay)
            {
                _arena.CollectPaths(_paths);
                _hud.Draw(_simulation, _brain, _arena.Camera, _paths);
            }
        }

        private void OnDestroy()
        {
            _hud?.Release();
            _arena?.Release();
        }

#if ENABLE_LEGACY_INPUT_MANAGER
        private void HandleKeys()
        {
            if (Input.GetKeyDown(KeyCode.Space))
            {
                _paused = !_paused;
            }

            if (Input.GetKeyDown(KeyCode.R))
            {
                Restart(seed + 1);
            }

            if (Input.GetKeyDown(KeyCode.H))
            {
                showOverlay = !showOverlay;
            }

            if (Input.GetKeyDown(KeyCode.Alpha1))
            {
                playbackSpeed = 0.5f;
            }

            if (Input.GetKeyDown(KeyCode.Alpha2))
            {
                playbackSpeed = 1f;
            }

            if (Input.GetKeyDown(KeyCode.Alpha3))
            {
                playbackSpeed = 2f;
            }
        }
#endif

        private void Fail(string problem)
        {
            _problem = problem;
            Debug.LogError(problem, this);
        }
    }
}
