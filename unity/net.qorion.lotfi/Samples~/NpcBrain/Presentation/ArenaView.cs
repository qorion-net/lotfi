using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Lotfi.Samples.NpcBrain
{
    /// <summary>
    /// Builds the arena at run time (no assets, any render pipeline) and keeps it in sync with a
    /// <see cref="NpcBrainSimulation"/>: a light, matte studio floor, the NPC
    /// (series blue) and the opponent (series vermilion) as matte capsules with a nose that shows where they face and a
    /// short path behind them, rings around the opponent where the brain's distance terms hand over, a fixed camera and a
    /// soft light. Colours never change with the agents' state.
    /// </summary>
    internal sealed class ArenaView
    {
        private const int CircleSegments = 128;
        private const float TrailSpacing = 0.1f;
        private const float GroundLift = 0.012f;

        // The share of light a matte surface diffuses: the Built-in Standard shader keeps 1 - 0.2209 of it in gamma colour
        // space (its dielectric reflectance is a gamma value there), every other case 1 - 0.04.
        private const float StandardGammaDiffuse = 1f - 0.220916301f;
        private const float DielectricDiffuse = 1f - 0.04f;

        private static readonly string[] PipelineShaders = { "Universal Render Pipeline/Lit", "HDRP/Lit" };
        private static readonly string[] FallbackShaders = { "Universal Render Pipeline/Lit", "HDRP/Lit", "Standard", "Unlit/Color" };

        private readonly GameObject _root;
        private readonly Material _material;
        private readonly List<Material> _materials = new List<Material>();
        private readonly List<Mesh> _meshes = new List<Mesh>();
        private readonly Transform _opponent;
        private readonly Transform _rings;
        private readonly Trail _npcTrail;
        private readonly Trail _opponentTrail;
        private readonly bool _ownsCamera;
        private readonly CameraState _previousCamera;
        private readonly AmbientMode _previousAmbientMode;
        private readonly Color _previousAmbientLight;
        private readonly float _previousReflectionIntensity;
        private Material _template;

        /// <summary>Builds the scene at the world origin (the camera and the labels assume it is there).</summary>
        /// <param name="material">A material to copy for every object (its main colour is replaced), or <c>null</c> for the render pipeline's default.</param>
        public ArenaView(Material material)
        {
            _root = new GameObject("NPC Brain Demo (runtime)");
            _material = material;

            // The ground reaches far beyond the view, so no horizon shows.
            var ground = Primitive(PrimitiveType.Plane, "Ground", NpcBrainPalette.Ground, _root.transform);
            ground.localScale = new Vector3(60f, 1f, 60f);
            ground.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;


            Npc = Actor("NPC", NpcBrainPalette.Npc);
            _opponent = Actor("Opponent", NpcBrainPalette.Opponent);
            _npcTrail = new Trail(Line("NPC path", NpcBrainPalette.Npc, false, _root.transform));
            _opponentTrail = new Trail(Line("Opponent path", NpcBrainPalette.Opponent, false, _root.transform));
            _rings = new GameObject("Distance rings").transform;
            _rings.SetParent(_root.transform, false);

            Camera = Camera.main;
            _ownsCamera = Camera == null;
            if (_ownsCamera)
            {
                Camera = new GameObject("Camera", typeof(Camera), typeof(AudioListener)).GetComponent<Camera>();
                Camera.transform.SetParent(_root.transform, false);
                Camera.tag = "MainCamera";
            }
            else
            {
                _previousCamera = CameraState.Capture(Camera);
            }

            Camera.clearFlags = CameraClearFlags.SolidColor;
            Camera.backgroundColor = NpcBrainPalette.Background;
            Camera.fieldOfView = NpcBrainPalette.CameraFieldOfView;
            Camera.nearClipPlane = 1f;
            Camera.farClipPlane = 200f;

            _previousAmbientMode = RenderSettings.ambientMode;
            _previousAmbientLight = RenderSettings.ambientLight;
            _previousReflectionIntensity = RenderSettings.reflectionIntensity;
            SetUpLighting(Template(null));
        }

        /// <summary>The NPC's transform (the demo puts the <see cref="Lotfi.Unity.FuzzyBrain"/> on it).</summary>
        public Transform Npc { get; }

        /// <summary>The camera that shows the arena.</summary>
        public Camera Camera { get; }

        /// <summary>Draws a ring around the opponent at each radius (the boundaries between the brain's distance terms).</summary>
        /// <param name="radii">The radii in metres.</param>
        public void SetRings(IReadOnlyList<double> radii)
        {
            for (var i = _rings.childCount - 1; i >= 0; i--)
            {
                UnityObjects.Release(_rings.GetChild(i).gameObject);
            }

            foreach (var radius in radii)
            {
                var ring = Line("Distance ring", NpcBrainPalette.Rings, true, _rings);
                ring.useWorldSpace = false;
                ring.positionCount = CircleSegments;
                for (var i = 0; i < CircleSegments; i++)
                {
                    // Local x/y become world x/z: the line's transform is turned to lie on the ground.
                    var angle = i * 2f * Mathf.PI / CircleSegments;
                    ring.SetPosition(i, new Vector3(Mathf.Cos(angle) * (float)radius, Mathf.Sin(angle) * (float)radius, 0f));
                }
            }
        }

        /// <summary>The segments of both actors' paths on the ground, as pairs of points (for keeping labels off them).</summary>
        /// <param name="segments">Cleared, then receives the start and end of every segment.</param>
        public void CollectPaths(List<Vector3> segments)
        {
            segments.Clear();
            _npcTrail.Collect(segments);
            _opponentTrail.Collect(segments);
        }

        /// <summary>Clears the actors' paths, e.g. after a restart.</summary>
        public void ClearTrail()
        {
            _npcTrail.Clear();
            _opponentTrail.Clear();
        }

        /// <summary>Moves everything to match the simulation.</summary>
        /// <param name="simulation">The simulation.</param>
        /// <param name="deltaTime">The simulated time since the previous call.</param>
        public void Sync(NpcBrainSimulation simulation, float deltaTime)
        {
            var alpha = simulation.InterpolationAlpha;
            var npc = simulation.Npc.InterpolatedPosition(alpha);
            Npc.localPosition = new Vector3((float)npc.X, 0f, (float)npc.Y);
            Npc.localRotation = Facing(simulation.Npc.InterpolatedFacing(alpha));

            var opponent = simulation.Opponent.InterpolatedPosition(alpha);
            _opponent.localPosition = new Vector3((float)opponent.X, 0f, (float)opponent.Y);
            _opponent.localRotation = Facing(simulation.Opponent.InterpolatedFacing(alpha));
            _rings.localPosition = new Vector3((float)opponent.X, GroundLift, (float)opponent.Y);

            _npcTrail.Add(new Vector3((float)npc.X, 2f * GroundLift, (float)npc.Y), deltaTime);
            _opponentTrail.Add(new Vector3((float)opponent.X, 2f * GroundLift, (float)opponent.Y), deltaTime);
        }

        /// <summary>Points the camera at the arena's centre, in the part of the screen the panel on the right leaves free.</summary>
        /// <param name="panelFraction">The share of the screen width the panel covers (0 for none).</param>
        public void FrameCamera(float panelFraction)
        {
            var rotation = Quaternion.Euler(NpcBrainPalette.CameraPitch, 0f, 0f);
            Camera.rect = new Rect(0f, 0f, 1f - Mathf.Clamp(panelFraction, 0f, 0.6f), 1f);
            Camera.transform.SetPositionAndRotation(rotation * new Vector3(0f, 0f, -NpcBrainPalette.CameraDistance), rotation);
        }

        /// <summary>Destroys everything the view created and restores the scene's lighting and camera.</summary>
        public void Release()
        {
            RenderSettings.ambientMode = _previousAmbientMode;
            RenderSettings.ambientLight = _previousAmbientLight;
            RenderSettings.reflectionIntensity = _previousReflectionIntensity;
            if (!_ownsCamera && Camera != null)
            {
                _previousCamera.Restore(Camera);
            }

            foreach (var material in _materials)
            {
                UnityObjects.Release(material);
            }

            foreach (var mesh in _meshes)
            {
                UnityObjects.Release(mesh);
            }

            _materials.Clear();
            _meshes.Clear();
            UnityObjects.Release(_root);
        }

        private static Quaternion Facing(SimVector facing) =>
            Quaternion.LookRotation(new Vector3((float)facing.X, 0f, (float)facing.Y), Vector3.up);

        /// <summary>No highlights or reflections: the studio is matte (Built-in Standard and the scriptable pipelines' Lit).</summary>
        private static void Matte(Material material)
        {
            foreach (var property in new[] { "_Glossiness", "_Smoothness", "_Metallic", "_SpecularHighlights", "_GlossyReflections", "_EnvironmentReflections" })
            {
                if (material.HasProperty(property))
                {
                    material.SetFloat(property, 0f);
                }
            }

            material.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            material.EnableKeyword("_GLOSSYREFLECTIONS_OFF");
            material.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
        }

        /// <summary>
        /// A soft key light and a flat ambient light. On a lit surface facing up they add up to exactly what the material
        /// diffuses back as its colour, so the ground shows <see cref="NpcBrainPalette.Ground"/>; the ambient light alone
        /// gives <see cref="NpcBrainPalette.ShadeTone"/> of that and a shadow on the ground
        /// <see cref="NpcBrainPalette.ShadowTone"/>. Lighting is computed on gamma values in a gamma project and on linear
        /// values in a linear one, so the tones are converted for the project's colour space.
        /// </summary>
        private void SetUpLighting(Material template)
        {
            var linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
            var standardInGamma = !linear && template != null && template.shader != null && template.shader.name == "Standard";
            var full = 1f / (standardInGamma ? StandardGammaDiffuse : DielectricDiffuse);
            var shade = linear ? Mathf.GammaToLinearSpace(NpcBrainPalette.ShadeTone) : NpcBrainPalette.ShadeTone;
            var shadow = linear ? Mathf.GammaToLinearSpace(NpcBrainPalette.ShadowTone) : NpcBrainPalette.ShadowTone;
            var up = Mathf.Sin(NpcBrainPalette.SunElevation * Mathf.Deg2Rad);

            var sun = new GameObject("Light", typeof(Light)).GetComponent<Light>();
            sun.transform.SetParent(_root.transform, false);
            sun.transform.rotation = Quaternion.Euler(NpcBrainPalette.SunElevation, NpcBrainPalette.SunAzimuth, 0f);
            sun.type = LightType.Directional;
            sun.color = Color.white;
            var intensity = full * (1f - shade) / up;
            sun.intensity = linear && !GraphicsSettings.lightsUseLinearIntensity ? Mathf.LinearToGammaSpace(intensity) : intensity;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = Mathf.Clamp01((1f - shadow) / (1f - shade));

            var ambient = full * shade;
            ambient = linear ? Mathf.LinearToGammaSpace(ambient) : ambient;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(ambient, ambient, ambient);
            RenderSettings.reflectionIntensity = 0f;
        }

        /// <summary>An actor: a matte capsule standing on the ground with a nose on its front (+z), all in one colour.</summary>
        private Transform Actor(string name, Color color)
        {
            var actor = new GameObject(name).transform;
            actor.SetParent(_root.transform, false);
            var body = Primitive(PrimitiveType.Capsule, "Body", color, actor);
            body.localPosition = new Vector3(0f, 0.5f * NpcBrainPalette.AgentHeight, 0f);
            body.localScale = new Vector3(2f * NpcBrainPalette.AgentRadius, 0.5f * NpcBrainPalette.AgentHeight, 2f * NpcBrainPalette.AgentRadius);

            var nose = new GameObject("Nose", typeof(MeshFilter), typeof(MeshRenderer));
            nose.transform.SetParent(actor, false);
            var mesh = NoseMesh();
            _meshes.Add(mesh);
            nose.GetComponent<MeshFilter>().sharedMesh = mesh;
            var material = Copy(Template(null), color);
            if (material != null)
            {
                nose.GetComponent<MeshRenderer>().sharedMaterial = material;
            }

            return actor;
        }

        /// <summary>A flat wedge pointing along +z out of the body, flat-shaded (the back face is inside the body).</summary>
        private static Mesh NoseMesh()
        {
            var halfWidth = 0.5f * NpcBrainPalette.NoseWidth;
            var top = NpcBrainPalette.NoseHeight + (0.5f * NpcBrainPalette.NoseThickness);
            var bottom = NpcBrainPalette.NoseHeight - (0.5f * NpcBrainPalette.NoseThickness);
            var back = 0.75f * NpcBrainPalette.AgentRadius;
            var tip = NpcBrainPalette.AgentRadius + NpcBrainPalette.NoseLength;
            var leftTop = new Vector3(-halfWidth, top, back);
            var rightTop = new Vector3(halfWidth, top, back);
            var tipTop = new Vector3(0f, top, tip);
            var leftBottom = new Vector3(-halfWidth, bottom, back);
            var rightBottom = new Vector3(halfWidth, bottom, back);
            var tipBottom = new Vector3(0f, bottom, tip);

            // Every face has its own vertices, so the normals are flat; triangles are clockwise seen from outside.
            var vertices = new[]
            {
                leftTop, tipTop, rightTop,
                leftBottom, rightBottom, tipBottom,
                rightTop, tipTop, tipBottom, rightBottom,
                leftTop, leftBottom, tipBottom, tipTop,
            };
            var triangles = new[]
            {
                0, 1, 2,
                3, 4, 5,
                6, 8, 9, 6, 7, 8,
                10, 11, 12, 10, 12, 13,
            };
            var mesh = new Mesh { name = "Nose", hideFlags = HideFlags.HideAndDontSave, vertices = vertices, triangles = triangles };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// A flat line on the ground, lit like the ground, casting no shadow. A line aligned to its transform's z axis shows
        /// its front to a viewer looking along that axis, so the axis points down.
        /// </summary>
        private LineRenderer Line(string name, Color color, bool loop, Transform parent)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            var line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.loop = loop;
            line.alignment = LineAlignment.TransformZ;
            line.widthMultiplier = NpcBrainPalette.GroundLineWidth;
            line.numCornerVertices = 4;
            line.numCapVertices = 4;
            line.generateLightingData = true;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.positionCount = 0;
            var material = Copy(Template(null), color);
            if (material != null)
            {
                line.sharedMaterial = material;
            }

            return line;
        }

        /// <summary>Creates a primitive without a collider, with its own matte material in the given colour.</summary>
        private Transform Primitive(PrimitiveType type, string name, Color color, Transform parent)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            UnityObjects.Release(go.GetComponent<Collider>());
            var renderer = go.GetComponent<Renderer>();
            var material = Copy(Template(renderer.sharedMaterial), color);
            if (material != null)
            {
                renderer.sharedMaterial = material;
            }

            return go.transform;
        }

        /// <summary>A matte copy of a material in the given colour (<c>null</c> without a template).</summary>
        private Material Copy(Material template, Color color)
        {
            if (template == null)
            {
                return null;
            }

            var material = new Material(template) { color = color };
            Matte(material);
            _materials.Add(material);
            return material;
        }

        /// <summary>
        /// The material every object copies: the demo's material if set, otherwise a primitive's default one. In a player
        /// build with a scriptable render pipeline that default may be the Built-in Standard material, which renders pink,
        /// so the pipeline's Lit shader is used instead when it is available.
        /// </summary>
        private Material Template(Material primitiveDefault)
        {
            if (_template != null)
            {
                return _template;
            }

            if (_material != null)
            {
                return _template = _material;
            }

            if (primitiveDefault == null)
            {
                return null;
            }

            var usable = primitiveDefault.shader != null && primitiveDefault.shader.isSupported;
            if (usable && (GraphicsSettings.currentRenderPipeline == null || primitiveDefault.shader.name != "Standard"))
            {
                return _template = primitiveDefault;
            }

            foreach (var shaderName in GraphicsSettings.currentRenderPipeline == null ? FallbackShaders : PipelineShaders)
            {
                var shader = Shader.Find(shaderName);
                if (shader != null && shader.isSupported)
                {
                    var material = new Material(shader);
                    _materials.Add(material);
                    return _template = material;
                }
            }

            return _template = primitiveDefault;
        }

        /// <summary>The last <see cref="NpcBrainPalette.TrailSeconds"/> of an actor's path, as a flat line on the ground.</summary>
        private sealed class Trail
        {
            private readonly LineRenderer _line;
            private readonly Vector3[] _points = new Vector3[Mathf.Max(2, Mathf.RoundToInt(NpcBrainPalette.TrailSeconds / TrailSpacing) + 1)];
            private int _count;
            private float _timer;

            public Trail(LineRenderer line) => _line = line;

            public void Collect(List<Vector3> segments)
            {
                for (var i = 0; i + 1 < _count; i++)
                {
                    segments.Add(_points[i]);
                    segments.Add(_points[i + 1]);
                }
            }

            public void Clear()
            {
                _count = 0;
                _timer = 0f;
                _line.positionCount = 0;
            }

            public void Add(Vector3 position, float deltaTime)
            {
                _timer += deltaTime;
                if (_count > 1 && _timer < TrailSpacing)
                {
                    // The newest point follows the actor between samples, so the path ends at its feet.
                    _points[_count - 1] = position;
                    _line.SetPosition(_count - 1, position);
                    return;
                }

                _timer = 0f;
                if (_count == _points.Length)
                {
                    System.Array.Copy(_points, 1, _points, 0, _points.Length - 1);
                    _count--;
                }

                _points[_count++] = position;
                _line.positionCount = _count;
                _line.SetPositions(_points);
            }
        }

        /// <summary>The settings of a scene camera that the demo borrows, restored when the demo ends.</summary>
        private readonly struct CameraState
        {
            private readonly Vector3 _position;
            private readonly Quaternion _rotation;
            private readonly CameraClearFlags _clearFlags;
            private readonly Color _background;
            private readonly float _fieldOfView;
            private readonly float _near;
            private readonly float _far;
            private readonly Rect _rect;

            private CameraState(Camera camera)
            {
                _position = camera.transform.position;
                _rotation = camera.transform.rotation;
                _clearFlags = camera.clearFlags;
                _background = camera.backgroundColor;
                _fieldOfView = camera.fieldOfView;
                _near = camera.nearClipPlane;
                _far = camera.farClipPlane;
                _rect = camera.rect;
            }

            public static CameraState Capture(Camera camera) => new CameraState(camera);

            public void Restore(Camera camera)
            {
                camera.transform.SetPositionAndRotation(_position, _rotation);
                camera.clearFlags = _clearFlags;
                camera.backgroundColor = _background;
                camera.fieldOfView = _fieldOfView;
                camera.nearClipPlane = _near;
                camera.farClipPlane = _far;
                camera.rect = _rect;
            }
        }
    }
}
