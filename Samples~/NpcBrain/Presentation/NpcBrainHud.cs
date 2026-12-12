using System;
using System.Collections.Generic;
using System.Globalization;
using Lotfi.Unity;
using Unity.Profiling;
using UnityEngine;

namespace Lotfi.Samples.NpcBrain
{
    /// <summary>
    /// What the brain computes, live, as a figure: a white panel on the right with each input's membership plot (the
    /// current value marked on it, every term's degree in the legend), the aggregated <c>aggression</c> set with its exact
    /// centroid, the rules behind it that fire, and <c>urgency</c>; and in the scene, labels on both actors and the names
    /// of the distance zones around the opponent. Lines are drawn on the CPU (<see cref="HudPlot"/>), text with IMGUI;
    /// nothing is scaled after rasterising, so both stay sharp. A plot is drawn again only when what it shows changed, and
    /// the texts of numbers only when the numbers did. It reads <see cref="FuzzyBrain.ExplainLastEvaluation"/>, which
    /// allocates once per evaluation; the brain's decisions themselves do not.
    /// </summary>
    /// <remarks>The layout is the Unreal demo's (<c>unreal/LotfiDemo</c>), in pixels of a 1280 × 720 frame.</remarks>
    internal sealed class NpcBrainHud
    {
        private const string DistanceInput = FuzzyDecisionMaker.DistanceInput;
        private const string AggressionOutput = FuzzyDecisionMaker.AggressionOutput;
        private const string UrgencyOutput = FuzzyDecisionMaker.UrgencyOutput;
        private const float Top = 20f;
        private const float AggressionTop = 338f;
        private const int RingSegments = 64;

        // Profiler markers of the panel's own work, for the Profiler window and the test project's performance probe.
        private static readonly ProfilerMarker DrawMarker = new ProfilerMarker("NpcBrainHud.Draw");
        private static readonly ProfilerMarker RasterizeMarker = new ProfilerMarker("NpcBrainHud.Rasterize");

        /// <summary>The directions tried for the zone names, in radians from straight away from the NPC.</summary>
        private static readonly float[] ZoneTurns = { 0f, 0.4f, -0.4f, 0.8f, -0.8f, 1.2f, -1.2f, 1.6f, -1.6f, 2f, -2f, 2.4f, -2.4f, 2.8f, -2.8f, Mathf.PI };

        private readonly List<Vector2> _points = new List<Vector2>();
        private readonly List<Vector2> _mapped = new List<Vector2>();
        private readonly List<Vector2> _run = new List<Vector2>();
        private readonly List<(int Rule, double Activation)> _firing = new List<(int, double)>();
        private readonly List<Rect> _occupied = new List<Rect>();
        private readonly List<Vector2> _screenPaths = new List<Vector2>();
        private readonly List<Vector2> _screenRings = new List<Vector2>();
        private readonly List<NumberText> _numbers = new List<NumberText>();
        private readonly Vector2[] _candidates = new Vector2[8];
        private readonly int[] _crossings = new int[8];
        private readonly int[] _zoneCosts = new int[ZoneTurns.Length];
        private Rect[,] _zoneRects = new Rect[0, 0];
        private bool[,] _zoneFits = new bool[0, 0];
        private Vector2[] _zoneSizes = Array.Empty<Vector2>();
        private float[] _legend = Array.Empty<float>();
        private double[] _shownInputs = Array.Empty<double>();
        private double[] _shownOutput = Array.Empty<double>();
        private static Texture2D _white;
        private readonly List<LabelSize> _sizes = new List<LabelSize>();
        private int _number;
        private int _label;
        private bool _nearScreen;
        private NumberText _centroid = new NumberText();
        private NumberText _npcLabel = new NumberText();
        private int _npcPlace = -1;
        private int _opponentPlace = -1;
        private int _zoneTurn = -1;
        private readonly GUIContent _content = new GUIContent();
        private HudPlot[] _inputPlots = Array.Empty<HudPlot>();
        private HudPlot _outputPlot;
        private FuzzySystem _system;
        private RuleLine[] _rules = Array.Empty<RuleLine>();
        private double[] _distanceBoundaries = Array.Empty<double>();
        private int _aggression;
        private int _urgency;
        private int _distance;
        private float _scale;
        private int _screenWidth;
        private int _screenHeight;
        private bool[] _layersValid = Array.Empty<bool>();
        private float _ruleRowHeight = NpcBrainPalette.RuleRowHeight;
        private float _ruleTextHeight;
        private int _ruleSlots = NpcBrainPalette.RuleSlots;
        private GUIStyle _text;
        private GUIStyle _soft;
        private GUIStyle _title;

        /// <summary>The boundaries between the adjacent terms of an input: where one term's degree falls below the next one's.</summary>
        /// <param name="variable">The input, for example <c>distance</c>.</param>
        /// <returns>One value per pair of adjacent terms that cross inside the range.</returns>
        public static double[] TermBoundaries(InputVariable variable)
        {
            var boundaries = new List<double>();
            for (var t = 0; t + 1 < variable.Terms.Count; t++)
            {
                var current = variable.Terms[t].Function;
                var next = variable.Terms[t + 1].Function;
                var xs = new List<double> { variable.Min, variable.Max };
                foreach (var function in new[] { current, next })
                {
                    if (function is Lotfi.Membership.Linear || function is Lotfi.Membership.Constant)
                    {
                        continue;
                    }

                    foreach (var x in function.ToPiecewiseLinear(variable.Min, variable.Max, 512).X)
                    {
                        if (x >= variable.Min && x <= variable.Max)
                        {
                            xs.Add(x);
                        }
                    }
                }

                xs.Sort();
                for (var i = 0; i + 1 < xs.Count; i++)
                {
                    // Between consecutive breakpoints both terms are linear, so the crossing is exact.
                    var lead0 = current.Evaluate(xs[i]) - next.Evaluate(xs[i]);
                    var lead1 = current.Evaluate(xs[i + 1]) - next.Evaluate(xs[i + 1]);
                    if (lead0 > 0 && lead1 <= 0)
                    {
                        boundaries.Add(xs[i] + ((xs[i + 1] - xs[i]) * lead0 / (lead0 - lead1)));
                        break;
                    }
                }
            }

            return boundaries.ToArray();
        }

        /// <summary>Draws the panel and the labels in the scene; call from <c>OnGUI</c> during repaint.</summary>
        /// <param name="simulation">The running simulation.</param>
        /// <param name="brain">The brain that makes the NPC's decisions.</param>
        /// <param name="camera">The camera, for the labels in the scene.</param>
        /// <param name="paths">The actors' paths on the ground as pairs of points, which the labels keep off where they can.</param>
        public void Draw(NpcBrainSimulation simulation, FuzzyBrain brain, Camera camera, IReadOnlyList<Vector3> paths)
        {
            if (Event.current.type != EventType.Repaint)
            {
                return;
            }

            using var scope = DrawMarker.Auto();
            var system = brain.System;
            var explanation = brain.ExplainLastEvaluation();
            var panelLeft = Mathf.Round(Screen.width * (1f - NpcBrainPalette.PanelFraction));
            Box(new Rect(panelLeft, 0f, Screen.width - panelLeft, Screen.height), NpcBrainPalette.Panel);
            if (system == null || explanation == null)
            {
                return;
            }

            Prepare(system);
            _number = 0;
            _label = 0;
            var left = panelLeft + P(NpcBrainPalette.Margin);
            var right = Screen.width - P(NpcBrainPalette.Margin);
            for (var i = 0; i < system.Inputs.Count && i < 3; i++)
            {
                DrawInput(i, explanation.Inputs[i], left, right, P(Top + (i * NpcBrainPalette.InputBlockHeight)));
            }

            DrawAggression(explanation, explanation.Outputs[_aggression], left, right, P(AggressionTop));
            DrawRules(explanation, left, right, P(AggressionTop + 193f));
            var urgency = explanation.Outputs[_urgency];
            var bottom = Screen.height - P(38f);
            Label(_title, urgency.Variable.Name, left, bottom);
            Label(_title, Text(urgency.Value, "0.00"), right, bottom, TextAnchor.MiddleRight);
            DrawSceneLabels(simulation, camera, panelLeft, paths);
        }

        /// <summary>Destroys the plot textures.</summary>
        public void Release()
        {
            _outputPlot?.Release();
            foreach (var plot in _inputPlots)
            {
                plot.Release();
            }
        }

        private static string Number(double value, string format) =>
            double.IsNaN(value) ? "NaN" : value.ToString(format, CultureInfo.InvariantCulture);

        /// <summary>
        /// <see cref="Number"/>, kept from the previous frame while the number stays the same: the labels are drawn in the
        /// same order every frame, so each takes the next of a list of cached texts.
        /// </summary>
        private string Text(double value, string format)
        {
            if (_number == _numbers.Count)
            {
                _numbers.Add(new NumberText());
            }

            var cached = _numbers[_number++];
            if (!cached.Holds(value, format))
            {
                cached.Set(value, format, Number(value, format));
            }

            return cached.Value;
        }

        private static void Box(Rect rect, Color color)
        {
            var previous = GUI.color;
            GUI.color = color;
            var x0 = Mathf.Round(rect.xMin);
            var y0 = Mathf.Round(rect.yMin);
            if (_white == null)
            {
                _white = Texture2D.whiteTexture;
            }

            GUI.DrawTexture(new Rect(x0, y0, Mathf.Round(rect.xMax) - x0, Mathf.Round(rect.yMax) - y0), _white);
            GUI.color = previous;
        }

        /// <summary>Reference pixels (of a 1280 × 720 frame) to screen pixels.</summary>
        private float P(float value) => value * _scale;

        private static Color Series(int index) => NpcBrainPalette.Series[index % NpcBrainPalette.Series.Length];

        /// <summary>Binds to a system and to the screen size: styles, rule texts, and the plots' cached layers.</summary>
        private void Prepare(FuzzySystem system)
        {
            var scale = Mathf.Max(0.5f, Screen.height / NpcBrainPalette.ReferenceHeight);
            if (ReferenceEquals(system, _system) && Mathf.Approximately(scale, _scale) && Screen.width == _screenWidth && Screen.height == _screenHeight && _text != null)
            {
                return;
            }

            _scale = scale;
            _screenWidth = Screen.width;
            _screenHeight = Screen.height;
            var label = new GUIStyle(GUI.skin.label)
            {
                padding = new RectOffset(0, 0, 0, 0),
                margin = new RectOffset(0, 0, 0, 0),
                wordWrap = false,
                clipping = TextClipping.Overflow,
                alignment = TextAnchor.UpperLeft,
                richText = false,
            };
            _text = new GUIStyle(label) { fontSize = Mathf.RoundToInt(P(NpcBrainPalette.TextSize)), normal = { textColor = NpcBrainPalette.Ink } };
            _soft = new GUIStyle(_text) { normal = { textColor = NpcBrainPalette.Soft } };
            _title = new GUIStyle(label) { fontSize = Mathf.RoundToInt(P(NpcBrainPalette.TitleSize)), normal = { textColor = NpcBrainPalette.Ink } };

            if (!ReferenceEquals(system, _system))
            {
                _system = system;
                Release();
                _inputPlots = new HudPlot[system.Inputs.Count];
                for (var i = 0; i < _inputPlots.Length; i++)
                {
                    _inputPlots[i] = new HudPlot();
                }

                _outputPlot = new HudPlot();
                _aggression = Math.Max(0, system.Outputs.IndexOf(AggressionOutput));
                _urgency = Math.Max(0, system.Outputs.IndexOf(UrgencyOutput));
                _distance = system.Inputs.IndexOf(DistanceInput);
                _distanceBoundaries = _distance >= 0 ? TermBoundaries(system.Inputs[_distance]) : Array.Empty<double>();
            }

            _layersValid = new bool[_inputPlots.Length + 1];
            _shownInputs = new double[_inputPlots.Length];
            _shownOutput = new double[system.Inputs.Count + 1];
            BindRules(system);
        }

        /// <summary>
        /// The rules that conclude aggression as "antecedent → term", in a form that fits the panel, the same for all:
        /// whole, else without "is", else wrapped onto two lines; never cut off.
        /// </summary>
        private void BindRules(FuzzySystem system)
        {
            var width = (Screen.width * NpcBrainPalette.PanelFraction) - (2f * P(NpcBrainPalette.Margin));
            var indices = new List<int>();
            var antecedents = new List<string>();
            var consequents = new List<string>();
            for (var r = 0; r < system.Rules.Count; r++)
            {
                var rule = system.Rules[r];
                if (rule.Consequents.Count == 0 || rule.Consequents[0].VariableName != AggressionOutput)
                {
                    continue;
                }

                var text = rule.Text;
                var then = text.IndexOf(" then ", StringComparison.Ordinal);
                indices.Add(r);
                antecedents.Add(text.StartsWith("if ", StringComparison.Ordinal) && then > 3 ? text.Substring(3, then - 3) : text);
                consequents.Add(rule.Consequents[0].TermName);
            }

            var shorten = false;
            for (var i = 0; i < indices.Count && !shorten; i++)
            {
                shorten = Measure(_text, $"{antecedents[i]} → {consequents[i]}") > width;
            }

            var terms = system.Outputs[AggressionOutput].Terms;
            var twoLines = false;
            _rules = new RuleLine[system.Rules.Count];
            for (var i = 0; i < indices.Count; i++)
            {
                var antecedent = shorten ? antecedents[i].Replace(" is ", " ") : antecedents[i];
                var line = $"{antecedent} → {consequents[i]}";
                string second = null;
                if (Measure(_text, line) > width)
                {
                    var cut = line.LastIndexOf(" and ", (line.Length / 2) + 8, StringComparison.Ordinal);
                    cut = cut > 0 ? cut : line.LastIndexOf(' ', line.Length / 2);
                    second = line.Substring(cut + 1);
                    line = line.Substring(0, cut);
                    twoLines = true;
                }

                _rules[indices[i]] = new RuleLine(line, second, Math.Max(0, terms.IndexOf(consequents[i])));
            }

            // Wrapped rules (on a narrow screen) take a taller row each; the rows that fit above urgency are kept.
            _ruleTextHeight = twoLines ? NpcBrainPalette.RowHeight : 0f;
            _ruleRowHeight = NpcBrainPalette.RuleRowHeight + _ruleTextHeight;
            var room = NpcBrainPalette.ReferenceHeight - 38f - 24f - (AggressionTop + 193f - 11f);
            _ruleSlots = Mathf.Clamp(Mathf.FloorToInt(room / _ruleRowHeight), 1, NpcBrainPalette.RuleSlots);
        }

        /// <summary>The width of a text drawn in a frame (measured through the cache of <see cref="Size"/>).</summary>
        private float TextWidth(GUIStyle style, string text) => Size(style, text).x;

        /// <summary>The width of a text, measured now.</summary>
        private float Measure(GUIStyle style, string text)
        {
            _content.text = text;
            return style.CalcSize(_content).x;
        }

        /// <summary>A line of text, vertically centred on <paramref name="centerY"/>, left, right or centre aligned to x.</summary>
        private void Label(GUIStyle style, string text, float x, float centerY, TextAnchor anchor = TextAnchor.MiddleLeft)
        {

            var size = Size(style, text);
            _content.text = text;
            var left = anchor == TextAnchor.MiddleRight ? x - size.x : anchor == TextAnchor.MiddleCenter ? x - (0.5f * size.x) : x;
            GUI.Label(new Rect(Mathf.Round(left), Mathf.Round(centerY - (0.5f * size.y)), Mathf.Ceil(size.x) + 1f, Mathf.Ceil(size.y)), _content, style);
        }

        /// <summary>
        /// The size of a label's text, measured again only when the text or the style changed since the previous frame (the
        /// labels are drawn in the same order every frame, and the cached texts of unchanged numbers are the same strings).
        /// </summary>
        private Vector2 Size(GUIStyle style, string text)
        {
            if (_label == _sizes.Count)
            {
                _sizes.Add(new LabelSize());
            }

            var slot = _sizes[_label++];
            if (!ReferenceEquals(slot.Style, style) || !ReferenceEquals(slot.Text, text))
            {
                _content.text = text;
                slot.Size = style.CalcSize(_content);
                slot.Style = style;
                slot.Text = text;
            }

            return slot.Size;
        }

        /// <summary>One input: title and value, membership plot with the value marked on it, and the legend with every degree.</summary>
        private void DrawInput(int index, InputExplanation input, float left, float right, float top)
        {
            var variable = input.Variable;
            var plot = new PlotArea(left + P(22f), right - P(NpcBrainPalette.LegendWidth + 24f), top + P(32f), top + P(32f + NpcBrainPalette.InputPlotHeight), variable.Min, variable.Max);
            var origin = new Vector2(Mathf.Round(left - P(4f)), Mathf.Round(top + P(22f)));
            var canvas = _inputPlots[index];
            var swatchLeft = right - P(NpcBrainPalette.LegendWidth);
            RasterizeMarker.Begin();
            var rebuild = canvas.Resize(Mathf.CeilToInt(right - origin.x) + 4, Mathf.CeilToInt(P(70f))) || !_layersValid[index];
            if (rebuild)
            {
                canvas.Clear(NpcBrainPalette.Panel);
                DrawAxes(canvas, plot, origin, new[] { variable.Min, variable.Max });
                for (var t = 0; t < variable.Terms.Count; t++)
                {
                    StrokeFunction(canvas, plot, origin, variable.Terms[t].Function, Series(t));
                    Swatch(canvas, origin, swatchLeft, LegendRow(plot, t), t);
                }

                canvas.SaveBase();
                _layersValid[index] = true;
            }

            // What moves is the value with its degrees, which follow from it: drawn again only when it changed.
            if (rebuild || !Same(_shownInputs[index], input.Value))
            {
                canvas.RestoreBase();
                var x = plot.X(input.Value) - origin.x;
                var half = 0.5f * P(NpcBrainPalette.LineWidth);
                canvas.Rect(x - half, plot.Top - half - origin.y, x + half, plot.Bottom - origin.y, NpcBrainPalette.Ink);
                for (var t = 0; t < variable.Terms.Count && t < input.Degrees.Count; t++)
                {
                    var degree = input.Degrees[t].Degree;
                    if (degree > 0)
                    {
                        canvas.Dot(new Vector2(x, plot.Y(degree) - origin.y), P(NpcBrainPalette.DotRadius), Series(t));
                    }
                }

                canvas.Apply();
                _shownInputs[index] = input.Value;
            }

            RasterizeMarker.End();
            GUI.DrawTexture(new Rect(origin.x, origin.y, canvas.Width, canvas.Height), canvas.Texture);

            var titleRow = top + P(13f);
            Label(_title, variable.Name, left, titleRow);
            Label(_title, Text(input.Value, "0.0"), plot.Right, titleRow, TextAnchor.MiddleRight);
            YLabels(plot);
            var tickRow = plot.Bottom + P(15f);
            Label(_soft, Text(variable.Min, "0"), plot.Left, tickRow, TextAnchor.MiddleCenter);
            Label(_soft, Text(variable.Max, "0"), plot.Right, tickRow, TextAnchor.MiddleCenter);
            var nameLeft = swatchLeft + P(NpcBrainPalette.SwatchLength + 6f);
            for (var t = 0; t < variable.Terms.Count; t++)
            {
                var row = LegendRow(plot, t);
                Label(_text, variable.Terms[t].Name, nameLeft, row);
                Label(_text, Text(t < input.Degrees.Count ? input.Degrees[t].Degree : 0.0, "0.00"), right, row, TextAnchor.MiddleRight);
            }
        }

        private float LegendRow(PlotArea plot, int term) => plot.Top + P(2f + (term * NpcBrainPalette.RowHeight));

        /// <summary>The aggregated aggression set over its terms, with a line and a label at the exact centroid.</summary>
        private void DrawAggression(Explanation explanation, OutputExplanation output, float left, float right, float top)
        {
            var variable = output.Variable;
            var plot = new PlotArea(left + P(22f), right - P(10f), top + P(59f), top + P(59f + NpcBrainPalette.OutputPlotHeight), variable.Min, variable.Max);
            var origin = new Vector2(Mathf.Round(left - P(4f)), Mathf.Round(top));
            var canvas = _outputPlot;
            var titleRow = top + P(13f);
            var legend = LegendLayout(variable, right);
            var middle = 0.5 * (variable.Min + variable.Max);
            var valid = _layersValid.Length - 1;
            RasterizeMarker.Begin();
            var rebuild = canvas.Resize(Mathf.CeilToInt(right - origin.x) + 4, Mathf.CeilToInt(P(162f))) || !_layersValid[valid];
            if (rebuild)
            {
                canvas.Clear(NpcBrainPalette.Panel);
                DrawAxes(canvas, plot, origin, new[] { variable.Min, middle, variable.Max });
                for (var t = 0; t < variable.Terms.Count; t++)
                {
                    Swatch(canvas, origin, legend[t], titleRow, t);
                }

                canvas.SaveBase();
                canvas.BeginOverlay();
                for (var t = 0; t < variable.Terms.Count; t++)
                {
                    StrokeFunction(canvas, plot, origin, variable.Terms[t].Function, Series(t));
                }

                canvas.EndOverlay();
                _layersValid[valid] = true;
            }

            // The set and its centroid follow from the inputs: drawn again only when one of them changed.
            var labelRow = top + P(36f);
            if (ShowOutput(explanation, output, rebuild))
            {
                canvas.RestoreBase();
                if (output.AggregatedSet != null)
                {
                    FuzzyPlot.GetOutline(output.AggregatedSet, _points);
                    Map(plot, origin, _points);
                    canvas.FillUnder(_mapped, plot.Bottom - origin.y, NpcBrainPalette.Fill);
                    canvas.DrawOverlay();
                    StrokeNonZero(canvas, _mapped, plot.Bottom - origin.y, P(NpcBrainPalette.SetWidth), NpcBrainPalette.Ink);
                }
                else
                {
                    canvas.DrawOverlay();
                }

                var x = plot.X(output.Value) - origin.x;
                var half = 0.5f * P(NpcBrainPalette.LineWidth);
                canvas.Rect(x - half, labelRow - P(11f) - origin.y, x + half, plot.Bottom - origin.y, NpcBrainPalette.Ink);
                canvas.Apply();
            }

            RasterizeMarker.End();
            GUI.DrawTexture(new Rect(origin.x, origin.y, canvas.Width, canvas.Height), canvas.Texture);

            Label(_title, variable.Name, left, titleRow);
            for (var t = 0; t < variable.Terms.Count; t++)
            {
                Label(_text, variable.Terms[t].Name, legend[t] + P(NpcBrainPalette.SwatchLength + 6f), titleRow);
            }

            if (!_centroid.Holds(output.Value, output.IsDefault ? "default" : "centroid"))
            {
                _centroid.Set(output.Value, output.IsDefault ? "default" : "centroid", $"{(output.IsDefault ? "default" : "centroid")} {Number(output.Value, "0.00")}");
            }

            var label = _centroid.Value;
            var screenX = plot.X(output.Value);
            if (screenX + P(8f) + TextWidth(_text, label) <= right)
            {
                Label(_text, label, screenX + P(8f), labelRow);
            }
            else
            {
                Label(_text, label, screenX - P(8f), labelRow, TextAnchor.MiddleRight);
            }

            var tickRow = plot.Bottom + P(17f);
            Label(_soft, Text(variable.Min, "0"), plot.X(variable.Min), tickRow, TextAnchor.MiddleCenter);
            Label(_soft, Text(middle, "0"), plot.X(middle), tickRow, TextAnchor.MiddleCenter);
            Label(_soft, Text(variable.Max, "0"), plot.X(variable.Max), tickRow, TextAnchor.MiddleCenter);
            YLabels(plot);
        }

        /// <summary>The firing rules behind aggression, strongest first: text, a bar of the activation in the term's colour, the value.</summary>
        private void DrawRules(Explanation explanation, float left, float right, float top)
        {
            _firing.Clear();
            for (var r = 0; r < explanation.Rules.Count && r < _rules.Length; r++)
            {
                var activation = explanation.Rules[r].Activation;
                if (_rules[r] != null && activation > NpcBrainPalette.FiringThreshold)
                {
                    _firing.Add((r, activation));
                }
            }

            _firing.Sort(FiringOrder.Instance);
            var barRight = right - P(49f);
            for (var slot = 0; slot < _firing.Count && slot < _ruleSlots; slot++)
            {
                var rule = _rules[_firing[slot].Rule];
                var activation = _firing[slot].Activation;
                var row = top + P(slot * _ruleRowHeight);
                Label(_text, rule.Line, left, row);
                if (rule.SecondLine != null)
                {
                    Label(_text, rule.SecondLine, left, row + P(NpcBrainPalette.RowHeight));
                }

                var barRow = row + P(20f + _ruleTextHeight);
                var barTop = barRow - (0.5f * P(NpcBrainPalette.BarHeight));
                Box(new Rect(left, barTop, barRight - left, P(NpcBrainPalette.BarHeight)), NpcBrainPalette.Grid);
                Box(new Rect(left, barTop, (barRight - left) * Mathf.Clamp01((float)activation), P(NpcBrainPalette.BarHeight)), Series(rule.Term));
                Label(_text, Text(activation, "0.00"), right, barRow, TextAnchor.MiddleRight);
            }
        }

        /// <summary>
        /// Labels on both actors, clear of each other, of both actors and, where possible, of their paths; then the names
        /// of the distance zones on the ground around the opponent.
        /// </summary>
        private void DrawSceneLabels(NpcBrainSimulation simulation, Camera camera, float sceneRight, IReadOnlyList<Vector3> paths)
        {
            if (camera == null)
            {
                return;
            }

            var alpha = simulation.InterpolationAlpha;
            var npc = simulation.Npc.InterpolatedPosition(alpha);
            var opponent = simulation.Opponent.InterpolatedPosition(alpha);
            _screenPaths.Clear();
            _screenRings.Clear();
            for (var i = 0; i + 1 < paths.Count; i += 2)
            {
                if (Project(camera, paths[i], out var a) && Project(camera, paths[i + 1], out var b))
                {
                    _screenPaths.Add(a);
                    _screenPaths.Add(b);
                }
            }

            // The zone names keep off the distance rings too.
            foreach (var radius in _distanceBoundaries)
            {
                for (var i = 0; i < RingSegments; i++)
                {
                    var a = i * 2f * Mathf.PI / RingSegments;
                    var b = (i + 1) * 2f * Mathf.PI / RingSegments;
                    if (Project(camera, new Vector3((float)(opponent.X + (radius * Mathf.Cos(a))), 0f, (float)(opponent.Y + (radius * Mathf.Sin(a)))), out var from)
                        && Project(camera, new Vector3((float)(opponent.X + (radius * Mathf.Cos(b))), 0f, (float)(opponent.Y + (radius * Mathf.Sin(b)))), out var to))
                    {
                        _screenRings.Add(from);
                        _screenRings.Add(to);
                    }
                }
            }

            _nearScreen = NearScreen(_screenPaths) && NearScreen(_screenRings);
            if (!Project(camera, new Vector3((float)npc.X, 0f, (float)npc.Y), out _) || !Project(camera, new Vector3((float)opponent.X, 0f, (float)opponent.Y), out _))
            {
                return;
            }


            var npcBody = Body(camera, npc);
            var opponentBody = Body(camera, opponent);
            _occupied.Clear();
            _occupied.Add(npcBody);
            _occupied.Add(opponentBody);
            if (!_npcLabel.Holds(simulation.Aggression, "npc"))
            {
                _npcLabel.Set(simulation.Aggression, "npc", $"NPC · {NpcBrainPalette.Describe(simulation.Aggression)} {Number(simulation.Aggression, "0.0")}");
            }

            var npcText = _npcLabel.Value;
            var npcRect = Place(npcText, camera, npc, npcBody, opponentBody.center.x, sceneRight, ref _npcPlace);
            _occupied.Add(npcRect);
            const string OpponentText = "opponent";
            var opponentRect = Place(OpponentText, camera, opponent, opponentBody, npcBody.center.x, sceneRight, ref _opponentPlace);
            _occupied.Add(opponentRect);
            GUI.Label(npcRect, npcText, _title);
            GUI.Label(opponentRect, OpponentText, _title);

            DrawZoneNames(camera, npc, opponent, sceneRight);
        }

        /// <summary>
        /// Where an actor's label goes: above it if that is free, else above and to the side away from the other actor,
        /// beside it, below it, or higher above it. Of the free places it keeps the previous frame's while no other crosses
        /// fewer paths (so labels do not jump), and returns above the actor as soon as that is free and crosses none.
        /// </summary>
        private Rect Place(string text, Camera camera, SimVector position, Rect body, float otherX, float sceneRight, ref int previous)
        {
            _content.text = text;
            var size = _title.CalcSize(_content);
            var width = Mathf.Ceil(size.x) + 1f;
            var height = Mathf.Ceil(size.y);
            Project(camera, new Vector3((float)position.X, NpcBrainPalette.AgentHeight + NpcBrainPalette.LabelLift, (float)position.Y), out var anchor);
            var above = Mathf.Min(anchor.y, body.yMin - P(4f)) - height;
            var away = otherX >= body.center.x ? -1f : 1f;
            var side = P(12f);
            var centre = body.center.x - (0.5f * width);
            var candidates = _candidates;
            candidates[0] = new Vector2(centre, above);
            candidates[1] = new Vector2(away < 0f ? body.xMin + side - width : body.xMax - side, above);
            candidates[2] = new Vector2(away < 0f ? body.xMax - side : body.xMin + side - width, above);
            candidates[3] = new Vector2(away < 0f ? body.xMin - P(6f) - width : body.xMax + P(6f), body.yMin);
            candidates[4] = new Vector2(away < 0f ? body.xMax + P(6f) : body.xMin - P(6f) - width, body.yMin);
            candidates[5] = new Vector2(centre, body.yMax + P(4f));
            candidates[6] = new Vector2(centre, above - height);
            candidates[7] = new Vector2(centre, above - (2f * height));
            var crossings = _crossings;
            var chosen = -1;
            for (var i = 0; i < candidates.Length; i++)
            {
                var rect = new Rect(Mathf.Round(candidates[i].x), Mathf.Round(candidates[i].y), width, height);
                crossings[i] = InView(rect, sceneRight) && !Overlaps(rect, P(2f), P(2f)) ? Crossings(_screenPaths, rect) : int.MaxValue;
                if (crossings[i] < (chosen < 0 ? int.MaxValue : crossings[chosen]))
                {
                    chosen = i;
                }
            }

            if (chosen >= 0 && crossings[0] > 0 && previous >= 0 && previous < candidates.Length && crossings[previous] <= crossings[chosen])
            {
                chosen = previous;
            }

            previous = chosen;
            if (chosen >= 0)
            {
                return new Rect(Mathf.Round(candidates[chosen].x), Mathf.Round(candidates[chosen].y), width, height);
            }

            var fallback = new Rect(Mathf.Round(centre), Mathf.Round(above), width, height);
            fallback.x = Mathf.Clamp(fallback.x, P(8f), Mathf.Max(P(8f), sceneRight - P(8f) - width));
            fallback.y = Mathf.Clamp(fallback.y, P(8f), Screen.height - P(8f) - height);
            return fallback;
        }

        /// <summary>
        /// The distance terms' names in their zones around the opponent, along one direction: away from the NPC if they fit
        /// there clear of labels, actors and paths, else the direction closest to that where most of them fit.
        /// </summary>
        private void DrawZoneNames(Camera camera, SimVector npc, SimVector opponent, float sceneRight)
        {
            if (_distance < 0 || _distanceBoundaries.Length + 1 != _system.Inputs[_distance].Terms.Count)
            {
                return;
            }

            var terms = _system.Inputs[_distance].Terms;
            var away = new Vector2((float)(opponent.X - npc.X), (float)(opponent.Y - npc.Y));
            away = away.sqrMagnitude > 0.25f ? away.normalized : new Vector2(0f, -1f);
            // A direction's cost: first the names that do not fit there (out of view or on a label or an actor), which are
            // left out, then the paths they cross.
            const int Missing = 1000;
            if (_zoneRects.GetLength(1) != terms.Count)
            {
                _zoneRects = new Rect[ZoneTurns.Length, terms.Count];
                _zoneFits = new bool[ZoneTurns.Length, terms.Count];
                _zoneSizes = new Vector2[terms.Count];
            }

            var rects = _zoneRects;
            var fits = _zoneFits;
            var costs = _zoneCosts;
            Array.Clear(rects, 0, rects.Length);
            Array.Clear(fits, 0, fits.Length);
            Array.Clear(costs, 0, costs.Length);
            for (var t = 0; t < terms.Count; t++)
            {
                _content.text = terms[t].Name;
                _zoneSizes[t] = _soft.CalcSize(_content);
            }

            var chosen = 0;
            for (var d = 0; d < ZoneTurns.Length; d++)
            {
                var turn = ZoneTurns[d];
                var direction = new Vector2((away.x * Mathf.Cos(turn)) - (away.y * Mathf.Sin(turn)), (away.x * Mathf.Sin(turn)) + (away.y * Mathf.Cos(turn)));
                for (var t = 0; t < terms.Count; t++)
                {
                    // In the middle of the zone (just outside the last ring for the outermost), or a little in or out of
                    // it if that crosses fewer paths.
                    var inner = t == 0 ? 0.0 : _distanceBoundaries[t - 1];
                    var last = t == _distanceBoundaries.Length;
                    var middle = (float)(last ? inner + 1.4 : 0.5 * (inner + _distanceBoundaries[t]));
                    var shift = last ? 0.5f : (float)(0.25 * (_distanceBoundaries[t] - inner));
                    var size = _zoneSizes[t];
                    var fewest = Missing;
                    for (var k = 0; k < 3; k++)
                    {
                        var radius = k == 0 ? middle : k == 1 ? middle - shift : middle + shift;
                        var ground = new Vector3((float)opponent.X + (direction.x * radius), 0f, (float)opponent.Y + (direction.y * radius));
                        var visible = Project(camera, ground, out var at);
                        var rect = new Rect(Mathf.Round(at.x - (0.5f * size.x)), Mathf.Round(at.y - (0.5f * size.y)), Mathf.Ceil(size.x) + 1f, Mathf.Ceil(size.y));

                        // Clear of other labels by more than a word space, so that no name reads as part of another label.
                        if (!visible || !InView(rect, sceneRight) || Overlaps(rect, P(30f), P(10f)))
                        {
                            continue;
                        }

                        // Only fewer crossings than the best so far matter, so counting stops there.
                        var crossings = Crossings(_screenPaths, rect, fewest);
                        if (crossings < fewest)
                        {
                            crossings += Crossings(_screenRings, rect, fewest - crossings);
                        }

                        if (crossings < fewest)
                        {
                            fewest = crossings;
                            rects[d, t] = rect;
                            fits[d, t] = true;
                        }
                    }

                    costs[d] += fewest;
                }

                if (costs[d] < costs[chosen])
                {
                    chosen = d;
                }
            }

            // As for the actors' labels: the previous direction stays while no other costs less.
            if (costs[0] > 0 && _zoneTurn >= 0 && costs[_zoneTurn] <= costs[chosen])
            {
                chosen = _zoneTurn;
            }

            _zoneTurn = chosen;
            for (var t = 0; t < terms.Count; t++)
            {
                if (fits[chosen, t])
                {
                    GUI.Label(rects[chosen, t], terms[t].Name, _soft);
                }
            }
        }

        private bool InView(Rect rect, float sceneRight) =>
            rect.xMin >= P(8f) && rect.xMax <= sceneRight - P(8f) && rect.yMin >= P(8f) && rect.yMax <= Screen.height - P(8f);

        /// <summary>Whether a label would come closer than the given clearance to another label or an actor.</summary>
        private bool Overlaps(Rect rect, float clearX, float clearY)
        {
            var clearance = Rect.MinMaxRect(rect.xMin - clearX, rect.yMin - clearY, rect.xMax + clearX, rect.yMax + clearY);
            foreach (var taken in _occupied)
            {
                if (taken.Overlaps(clearance))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>How many of the segments (pairs of points) run through the rectangle (with a small margin), counted up to <paramref name="limit"/>.</summary>
        private int Crossings(List<Vector2> segments, Rect rect, int limit = int.MaxValue)
        {
            var margin = P(5f);
            var area = Rect.MinMaxRect(rect.xMin - margin, rect.yMin - margin, rect.xMax + margin, rect.yMax + margin);
            var count = 0;
            for (var i = 0; i + 1 < segments.Count; i += 2)
            {
                var a = segments[i];
                var b = segments[i + 1];

                // A segment wholly more than two pixels beyond a side of the area cannot reach it (with coordinates near
                // the screen, rounding is far below that), so the exact test is left for the others.
                if (_nearScreen
                    && ((a.x < area.xMin - 2f && b.x < area.xMin - 2f) || (a.x > area.xMax + 2f && b.x > area.xMax + 2f)
                        || (a.y < area.yMin - 2f && b.y < area.yMin - 2f) || (a.y > area.yMax + 2f && b.y > area.yMax + 2f)))
                {
                    continue;
                }

                if (SegmentHitsRect(a, b, area) && ++count >= limit)
                {
                    return count;
                }
            }

            return count;
        }

        /// <summary>Whether all points lie within 16384 pixels of the screen's origin.</summary>
        private static bool NearScreen(List<Vector2> points)
        {
            const float Limit = 16384f;
            for (var i = 0; i < points.Count; i++)
            {
                var point = points[i];
                if (!(Mathf.Abs(point.x) < Limit && Mathf.Abs(point.y) < Limit))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Liang–Barsky: whether the segment from a to b has a part inside the rectangle.</summary>
        private static bool SegmentHitsRect(Vector2 a, Vector2 b, Rect rect)
        {
            var enter = 0f;
            var leave = 1f;
            var d = b - a;
            return Clip(-d.x, a.x - rect.xMin, ref enter, ref leave)
                && Clip(d.x, rect.xMax - a.x, ref enter, ref leave)
                && Clip(-d.y, a.y - rect.yMin, ref enter, ref leave)
                && Clip(d.y, rect.yMax - a.y, ref enter, ref leave);
        }

        private static bool Clip(float p, float q, ref float enter, ref float leave)
        {
            if (p == 0f)
            {
                return q >= 0f;
            }

            var t = q / p;
            if (p < 0f)
            {
                if (t > leave)
                {
                    return false;
                }

                enter = Mathf.Max(enter, t);
            }
            else
            {
                if (t < enter)
                {
                    return false;
                }

                leave = Mathf.Min(leave, t);
            }

            return true;
        }

        /// <summary>The screen rectangle an actor covers, from its feet to its head.</summary>
        private Rect Body(Camera camera, SimVector position)
        {
            var top = new Vector3((float)position.X, NpcBrainPalette.AgentHeight, (float)position.Y);
            Project(camera, top, out var head);
            Project(camera, new Vector3((float)position.X, 0f, (float)position.Y), out var feet);
            Project(camera, top + (camera.transform.right * (NpcBrainPalette.AgentRadius + NpcBrainPalette.NoseLength)), out var side);
            var halfWidth = Mathf.Abs(side.x - head.x);
            return Rect.MinMaxRect(head.x - halfWidth, head.y - P(6f), head.x + halfWidth, feet.y + P(8f));
        }

        private static bool Project(Camera camera, Vector3 world, out Vector2 gui)
        {
            var screen = camera.WorldToScreenPoint(world);
            gui = new Vector2(screen.x, Screen.height - screen.y);
            return screen.z > 0f;
        }

        /// <summary>Axes on the left and bottom, centred on the plot's edges, with outward ticks at degrees 0 and 1 and at the given x values.</summary>
        private void DrawAxes(HudPlot canvas, PlotArea plot, Vector2 origin, double[] xTicks)
        {
            var half = 0.5f * P(NpcBrainPalette.LineWidth);
            var tick = P(NpcBrainPalette.TickLength);
            var left = plot.Left - origin.x;
            var bottom = plot.Bottom - origin.y;
            var top = plot.Top - origin.y;
            canvas.Rect(left - half, top - half, left + half, bottom + half, NpcBrainPalette.Ink);
            canvas.Rect(left - half - tick, bottom - half, plot.Right - origin.x + half, bottom + half, NpcBrainPalette.Ink);
            canvas.Rect(left - half - tick, top - half, left, top + half, NpcBrainPalette.Ink);
            foreach (var value in xTicks)
            {
                var x = plot.X(value) - origin.x;
                canvas.Rect(x - half, bottom, x + half, bottom + half + tick, NpcBrainPalette.Ink);
            }
        }

        /// <summary>The y tick labels 1 and 0, left of the ticks.</summary>
        private void YLabels(PlotArea plot)
        {
            var right = plot.Left - P(9f);
            Label(_soft, "1", right, plot.Top, TextAnchor.MiddleRight);
            Label(_soft, "0", right, plot.Bottom, TextAnchor.MiddleRight);
        }

        /// <summary>A short thick line in a series' colour, the marker of a legend entry.</summary>
        private void Swatch(HudPlot canvas, Vector2 origin, float x, float y, int series)
        {
            var half = 0.5f * P(NpcBrainPalette.SwatchWidth);
            _run.Clear();
            _run.Add(new Vector2(x + half - origin.x, y - origin.y));
            _run.Add(new Vector2(x + P(NpcBrainPalette.SwatchLength) - half - origin.x, y - origin.y));
            canvas.Stroke(_run, P(NpcBrainPalette.SwatchWidth), Series(series));
        }

        /// <summary>The left edges of an output's legend entries, right-aligned as one row.</summary>
        private float[] LegendLayout(Variable variable, float right)
        {
            if (_legend.Length != variable.Terms.Count)
            {
                _legend = new float[variable.Terms.Count];
            }

            var lefts = _legend;
            var x = right;
            for (var t = variable.Terms.Count - 1; t >= 0; t--)
            {
                x -= TextWidth(_text, variable.Terms[t].Name) + P(NpcBrainPalette.SwatchLength + 6f);
                lefts[t] = x;
                x -= P(17f);
            }

            return lefts;
        }

        private void StrokeFunction(HudPlot canvas, PlotArea plot, Vector2 origin, MembershipFunction function, Color color)
        {
            if (FuzzyPlot.TryGetOutline(function, plot.Min, plot.Max, _points))
            {
                Map(plot, origin, _points);
                StrokeNonZero(canvas, _mapped, plot.Bottom - origin.y, P(NpcBrainPalette.LineWidth), color);
            }
        }

        /// <summary>Strokes a curve except where it lies on the x axis (degree 0), which the axis already shows.</summary>
        private void StrokeNonZero(HudPlot canvas, List<Vector2> points, float axisY, float width, Color color)
        {
            _run.Clear();
            for (var i = 0; i < points.Count; i++)
            {
                _run.Add(points[i]);
                var onAxis = i + 1 < points.Count && points[i].y >= axisY - 0.01f && points[i + 1].y >= axisY - 0.01f;
                if (onAxis || i + 1 == points.Count)
                {
                    if (_run.Count > 1)
                    {
                        canvas.Stroke(_run, width, color);
                    }

                    _run.Clear();
                }
            }
        }

        private void Map(PlotArea plot, Vector2 origin, List<Vector2> points)
        {
            _mapped.Clear();
            foreach (var point in points)
            {
                _mapped.Add(new Vector2(plot.X(point.x) - origin.x, plot.Y(point.y) - origin.y));
            }
        }

        /// <summary>A plot's data area in screen pixels: x maps [Min, Max] onto [Left, Right], degrees 0–1 onto [Bottom, Top].</summary>
        private readonly struct PlotArea
        {
            public PlotArea(float left, float right, float top, float bottom, double min, double max)
            {
                Left = Mathf.Round(left);
                Right = Mathf.Round(right);
                Top = Mathf.Round(top);
                Bottom = Mathf.Round(bottom);
                Min = min;
                Max = max;
            }

            public float Left { get; }

            public float Right { get; }

            public float Top { get; }

            public float Bottom { get; }

            public double Min { get; }

            public double Max { get; }

            public float X(double value) => Left + ((float)((Math.Min(Math.Max(value, Min), Max) - Min) / (Max - Min)) * (Right - Left));

            public float Y(double degree) => Bottom - ((float)degree * (Bottom - Top));
        }

        private static bool Same(double a, double b) => BitConverter.DoubleToInt64Bits(a) == BitConverter.DoubleToInt64Bits(b);

        /// <summary>Whether the output plot must be drawn again: after a rebuild, or when an input or the output changed.</summary>
        private bool ShowOutput(Explanation explanation, OutputExplanation output, bool rebuild)
        {
            var changed = rebuild || !Same(_shownOutput[0], output.Value);
            for (var i = 0; i < explanation.Inputs.Count && i + 1 < _shownOutput.Length; i++)
            {
                changed |= !Same(_shownOutput[i + 1], explanation.Inputs[i].Value);
            }

            if (!changed)
            {
                return false;
            }

            _shownOutput[0] = output.Value;
            for (var i = 0; i < explanation.Inputs.Count && i + 1 < _shownOutput.Length; i++)
            {
                _shownOutput[i + 1] = explanation.Inputs[i].Value;
            }

            return true;
        }

        /// <summary>The order of the firing rules: strongest first, then in the order of the rule base.</summary>
        private sealed class FiringOrder : IComparer<(int Rule, double Activation)>
        {
            public static readonly FiringOrder Instance = new FiringOrder();

            public int Compare((int Rule, double Activation) a, (int Rule, double Activation) b) =>
                b.Activation != a.Activation ? b.Activation.CompareTo(a.Activation) : a.Rule.CompareTo(b.Rule);
        }

        /// <summary>A label's measured text size, with what it was measured for.</summary>
        private sealed class LabelSize
        {
            public GUIStyle Style;
            public string Text;
            public Vector2 Size;
        }

        /// <summary>A text made from a number, kept while the number (bit for bit) and the kind of text stay the same.</summary>
        private sealed class NumberText
        {
            private long _bits;
            private string _kind;

            public string Value { get; private set; }

            public bool Holds(double value, string kind) =>
                Value != null && ReferenceEquals(kind, _kind) && BitConverter.DoubleToInt64Bits(value) == _bits;

            public void Set(double value, string kind, string text)
            {
                _bits = BitConverter.DoubleToInt64Bits(value);
                _kind = kind;
                Value = text;
            }
        }

        /// <summary>A rule that concludes aggression, as it is listed.</summary>
        private sealed class RuleLine
        {
            public RuleLine(string line, string secondLine, int term)
            {
                Line = line;
                SecondLine = secondLine;
                Term = term;
            }

            public string Line { get; }

            public string SecondLine { get; }

            public int Term { get; }
        }
    }
}
