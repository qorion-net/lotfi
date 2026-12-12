using System.Collections.Generic;
using System.Globalization;
using Unity.Profiling;
using UnityEditor;
using UnityEngine;

namespace Lotfi.Unity.Editor
{
    /// <summary>IMGUI drawing of membership functions, fuzzy sets and activation bars with <see cref="Handles"/>.</summary>
    internal static class FuzzyGraphGUI
    {
        /// <summary>The height of a plot, without its axis labels.</summary>
        public const float PlotHeight = 64f;

        private const float AxisHeight = 14f;

        // The plots' own drawing, for the Profiler window and the test project's performance probe.
        private static readonly ProfilerMarker PlotMarker = new ProfilerMarker("FuzzyGraphGUI.Plot");
        private const float TopPadding = 14f;

        private static readonly Color[] Palette =
        {
            new Color(0.30f, 0.55f, 0.96f),
            new Color(0.95f, 0.66f, 0.23f),
            new Color(0.94f, 0.33f, 0.31f),
            new Color(0.36f, 0.76f, 0.48f),
            new Color(0.65f, 0.55f, 0.98f),
            new Color(0.18f, 0.77f, 0.71f),
            new Color(0.96f, 0.45f, 0.71f),
            new Color(0.61f, 0.64f, 0.69f),
        };

        private static readonly Vector3[] Quad = new Vector3[4];
        private static readonly List<Vector2> Scratch = new List<Vector2>();
        private static Vector3[] _polyline = new Vector3[256];
        private static GUIStyle _centeredMiniLabel;
        private static GUIStyle _rightMiniLabel;

        private static Color Background => EditorGUIUtility.isProSkin ? new Color(0.16f, 0.16f, 0.16f) : new Color(0.93f, 0.93f, 0.93f);

        private static Color Grid => EditorGUIUtility.isProSkin ? new Color(1f, 1f, 1f, 0.08f) : new Color(0f, 0f, 0f, 0.1f);

        private static Color Marker => EditorGUIUtility.isProSkin ? new Color(1f, 1f, 1f, 0.9f) : new Color(0.1f, 0.1f, 0.1f, 0.9f);

        private static GUIStyle CenteredMiniLabel => _centeredMiniLabel ?? (_centeredMiniLabel = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.UpperCenter });

        private static GUIStyle RightMiniLabel => _rightMiniLabel ?? (_rightMiniLabel = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.UpperRight });

        /// <summary>The colour of the term at <paramref name="index"/>.</summary>
        public static Color TermColor(int index) => Palette[index % Palette.Length];

        /// <summary>Reserves a full-width plot area (with room for the axis labels) in the current layout.</summary>
        public static Rect ReservePlot() =>
            GUILayoutUtility.GetRect(GUIContent.none, GUIStyle.none, GUILayout.Height(PlotHeight + AxisHeight), GUILayout.ExpandWidth(true));

        /// <summary>
        /// Draws every term of a variable, optionally with a value marker and, per term, the area up to its degree
        /// (input fuzzification) or activation (output implication).
        /// </summary>
        public static void DrawVariable(Rect area, Variable variable, OutlineCache outlines, double marker, IReadOnlyList<TermDegree> degrees)
        {
            using var scope = PlotMarker.Auto();
            var plot = BeginPlot(area, variable.Min, variable.Max);
            if (Event.current.type != EventType.Repaint)
            {
                return;
            }

            var scale = YScale(variable, outlines);
            for (var t = 0; t < variable.Terms.Count; t++)
            {
                var points = outlines.Get(variable.Terms[t], variable.Min, variable.Max);
                var color = TermColor(t);
                if (degrees != null && t < degrees.Count && degrees[t].Degree > 0)
                {
                    FillUnder(plot, points, variable.Min, variable.Max, scale, (float)degrees[t].Degree, new Color(color.r, color.g, color.b, 0.35f));
                }

                DrawLine(plot, points, variable.Min, variable.Max, scale, color, 2f);
            }

            DrawTermLabels(plot, variable, outlines, scale, degrees);
            if (!double.IsNaN(marker))
            {
                DrawMarker(plot, variable.Min, variable.Max, marker, Marker);
            }
        }

        /// <summary>Draws an output's terms faintly, its aggregated set filled, and the crisp value.</summary>
        public static void DrawAggregate(Rect area, OutputVariable variable, OutlineCache outlines, OutputExplanation output)
        {
            using var scope = PlotMarker.Auto();
            var plot = BeginPlot(area, variable.Min, variable.Max);
            if (Event.current.type != EventType.Repaint)
            {
                return;
            }

            var scale = YScale(variable, outlines);
            for (var t = 0; t < variable.Terms.Count; t++)
            {
                var color = TermColor(t);
                DrawLine(plot, outlines.Get(variable.Terms[t], variable.Min, variable.Max), variable.Min, variable.Max, scale, new Color(color.r, color.g, color.b, 0.45f), 1.5f);
            }

            if (output.AggregatedSet != null)
            {
                FuzzyPlot.GetOutline(output.AggregatedSet, Scratch);
                var fill = EditorGUIUtility.isProSkin ? new Color(1f, 1f, 1f, 0.28f) : new Color(0f, 0f, 0f, 0.2f);
                FillUnder(plot, Scratch, variable.Min, variable.Max, scale, float.PositiveInfinity, fill);
                DrawLine(plot, Scratch, variable.Min, variable.Max, scale, Marker, 2f);
            }
            else
            {
                // Sugeno and Tsukamoto: one spike per term, as tall as its activation.
                for (var t = 0; t < output.Activations.Count; t++)
                {
                    if (variable.Terms[t].Function is Lotfi.Membership.Constant constant && output.Activations[t].Degree > 0)
                    {
                        var x = Mathf.Clamp(X(plot, variable.Min, variable.Max, constant.Value), plot.x + 1.5f, plot.xMax - 1.5f);
                        var top = Y(plot, output.Activations[t].Degree, scale);
                        EditorGUI.DrawRect(new Rect(x - 1.5f, top, 3f, plot.yMax - top), TermColor(t));
                    }
                }
            }

            DrawTermLabels(plot, variable, outlines, scale, output.Activations);
            if (!double.IsNaN(output.Value))
            {
                DrawMarker(plot, variable.Min, variable.Max, output.Value, new Color(0.95f, 0.26f, 0.21f));
            }
        }

        /// <summary>Draws a horizontal bar filled to <paramref name="fraction"/> with a label on top.</summary>
        public static void DrawBar(Rect rect, float fraction, Color color, string label)
        {
            using var scope = PlotMarker.Auto();
            if (Event.current.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(rect, Background);
                var filled = Mathf.Clamp01(fraction);
                if (filled > 0f)
                {
                    EditorGUI.DrawRect(new Rect(rect.x, rect.y, rect.width * filled, rect.height), color);
                }
            }

            EditorGUI.LabelField(new Rect(rect.x + 4f, rect.y, rect.width - 8f, rect.height), label, EditorStyles.miniLabel);
        }

        /// <summary>Formats a number compactly in invariant culture.</summary>
        public static string Number(double value) =>
            double.IsNaN(value) ? "NaN" : value.ToString(System.Math.Abs(value) >= 100 ? "0.#" : "0.###", CultureInfo.InvariantCulture);

        private static Rect BeginPlot(Rect area, double min, double max)
        {
            var plot = new Rect(area.x, area.y, area.width, area.height - AxisHeight);
            if (Event.current.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(plot, Background);
                for (var i = 1; i < 4; i++)
                {
                    EditorGUI.DrawRect(new Rect(plot.x + (plot.width * i / 4f), plot.y, 1f, plot.height), Grid);
                }

                EditorGUI.DrawRect(new Rect(plot.x, Y(plot, 1.0, 1f), plot.width, 1f), Grid);
            }

            var axis = new Rect(plot.x, plot.yMax, plot.width, AxisHeight);
            GUI.Label(axis, Number(min), EditorStyles.miniLabel);
            GUI.Label(axis, Number(max), RightMiniLabel);
            return plot;
        }

        private static float YScale(Variable variable, OutlineCache outlines)
        {
            var scale = 1f;
            for (var t = 0; t < variable.Terms.Count; t++)
            {
                foreach (var point in outlines.Get(variable.Terms[t], variable.Min, variable.Max))
                {
                    scale = Mathf.Max(scale, point.y);
                }
            }

            return scale;
        }

        private static float X(Rect plot, double min, double max, double x) =>
            plot.x + (float)((x - min) / (max - min) * plot.width);

        private static float Y(Rect plot, double y, float scale) =>
            plot.yMax - ((float)y / scale * (plot.height - TopPadding));

        private static void DrawLine(Rect plot, List<Vector2> points, double min, double max, float scale, Color color, float width)
        {
            if (points.Count < 2)
            {
                return;
            }

            if (_polyline.Length < points.Count)
            {
                _polyline = new Vector3[Mathf.NextPowerOfTwo(points.Count)];
            }

            for (var i = 0; i < points.Count; i++)
            {
                var x = Mathf.Clamp(X(plot, min, max, points[i].x), plot.x, plot.xMax);
                _polyline[i] = new Vector3(x, Y(plot, points[i].y, scale), 0f);
            }

            using (new Handles.DrawingScope(color))
            {
                Handles.DrawAAPolyLine(width, points.Count, _polyline);
            }
        }

        /// <summary>Fills the area under a polyline, capped at <paramref name="cap"/>, with one convex quad per piece.</summary>
        private static void FillUnder(Rect plot, List<Vector2> points, double min, double max, float scale, float cap, Color color)
        {
            using var scope = new Handles.DrawingScope(color);
            for (var i = 0; i + 1 < points.Count; i++)
            {
                var a = points[i];
                var b = points[i + 1];
                if (b.x <= a.x)
                {
                    continue;
                }

                var aAbove = a.y > cap;
                var bAbove = b.y > cap;
                if (aAbove == bAbove)
                {
                    FillPiece(plot, min, max, scale, a.x, Mathf.Min(a.y, cap), b.x, Mathf.Min(b.y, cap));
                    continue;
                }

                // The segment crosses the cap: split it where it does.
                var crossing = a.x + ((cap - a.y) / (b.y - a.y) * (b.x - a.x));
                FillPiece(plot, min, max, scale, a.x, Mathf.Min(a.y, cap), crossing, cap);
                FillPiece(plot, min, max, scale, crossing, cap, b.x, Mathf.Min(b.y, cap));
            }
        }

        private static void FillPiece(Rect plot, double min, double max, float scale, float x0, float y0, float x1, float y1)
        {
            if (y0 <= 0f && y1 <= 0f)
            {
                return;
            }

            var left = Mathf.Clamp(X(plot, min, max, x0), plot.x, plot.xMax);
            var right = Mathf.Clamp(X(plot, min, max, x1), plot.x, plot.xMax);
            Quad[0] = new Vector3(left, plot.yMax, 0f);
            Quad[1] = new Vector3(left, Y(plot, y0, scale), 0f);
            Quad[2] = new Vector3(right, Y(plot, y1, scale), 0f);
            Quad[3] = new Vector3(right, plot.yMax, 0f);
            Handles.DrawAAConvexPolygon(Quad);
        }

        private static void DrawMarker(Rect plot, double min, double max, double value, Color color)
        {
            var x = Mathf.Clamp(X(plot, min, max, value), plot.x, plot.xMax - 2f);
            EditorGUI.DrawRect(new Rect(x - 1f, plot.y, 2f, plot.height), color);
        }

        private static void DrawTermLabels(Rect plot, Variable variable, OutlineCache outlines, float scale, IReadOnlyList<TermDegree> degrees)
        {
            for (var t = 0; t < variable.Terms.Count; t++)
            {
                var points = outlines.Get(variable.Terms[t], variable.Min, variable.Max);
                if (points.Count == 0)
                {
                    continue;
                }

                var peak = points[0];
                foreach (var point in points)
                {
                    if (point.y > peak.y)
                    {
                        peak = point;
                    }
                }

                var term = variable.Terms[t];
                var text = degrees != null && t < degrees.Count ? $"{term.Name} {Number(degrees[t].Degree)}" : term.Name;
                var width = CenteredMiniLabel.CalcSize(new GUIContent(text)).x;
                var center = Mathf.Clamp(X(plot, variable.Min, variable.Max, peak.x), plot.x + (width / 2f), plot.xMax - (width / 2f));
                var previous = GUI.contentColor;
                GUI.contentColor = Color.Lerp(TermColor(t), EditorGUIUtility.isProSkin ? Color.white : Color.black, 0.35f);
                GUI.Label(new Rect(center - (width / 2f), plot.y, width, TopPadding), text, CenteredMiniLabel);
                GUI.contentColor = previous;
            }
        }
    }

    /// <summary>Caches the outlines of a system's terms between repaints.</summary>
    internal sealed class OutlineCache
    {
        private static readonly List<Vector2> Empty = new List<Vector2>();
        private readonly Dictionary<Term, List<Vector2>> _outlines = new Dictionary<Term, List<Vector2>>();

        /// <summary>Forgets every outline (call when the system changes).</summary>
        public void Clear() => _outlines.Clear();

        /// <summary>The outline of a term over its variable's range (empty for a Sugeno Linear term).</summary>
        public List<Vector2> Get(Term term, double min, double max)
        {
            if (!_outlines.TryGetValue(term, out var points))
            {
                points = new List<Vector2>();
                if (!FuzzyPlot.TryGetOutline(term.Function, min, max, points))
                {
                    points = Empty;
                }

                _outlines.Add(term, points);
            }

            return points;
        }
    }
}
