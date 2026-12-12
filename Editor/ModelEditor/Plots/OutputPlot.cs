using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;

namespace Lotfi.Unity.Editor.ModelEditor
{
    /// <summary>
    /// An output in Try it, in the style of the library's inference figure: the term outlines, the aggregated set
    /// (Mamdani) as a neutral area with an ink outline, or one spike per consequent as tall as its activation (Sugeno and
    /// Tsukamoto), and a line at the result with its value.
    /// </summary>
    internal sealed class OutputPlot : VisualElement
    {
        private readonly PlotFrame _frame;
        private readonly List<List<Vector2>> _terms = new List<List<Vector2>>();
        private readonly List<Vector2> _set = new List<Vector2>();
        private readonly List<(double X, double Height, int Index)> _spikes = new List<(double, double, int)>();
        private readonly List<Vector2> _scratch = new List<Vector2>();
        private OutputVariable _variable;
        private double _value = double.NaN;
        private string _caption = string.Empty;

        public OutputPlot()
        {
            AddToClassList("lotfi-plot");
            AddToClassList("lotfi-output-plot");
            _frame = new PlotFrame(this) { Top = 18f, Left = 26f };
            generateVisualContent += Draw;
            RegisterCallback<GeometryChangedEvent>(_ => Relayout());
        }

        /// <summary>Shows an output of an evaluation.</summary>
        public void SetOutput(OutputVariable variable, OutputExplanation output, IReadOnlyList<double> inputs)
        {
            _variable = variable;
            _terms.Clear();
            _set.Clear();
            _spikes.Clear();
            foreach (var term in variable.Terms)
            {
                var points = new List<Vector2>();
                if (!(term.Function is Membership.Constant) && FuzzyPlot.TryGetOutline(term.Function, variable.Min, variable.Max, points))
                {
                    _terms.Add(points);
                }
                else
                {
                    _terms.Add(null);
                }
            }

            if (output.AggregatedSet != null)
            {
                FuzzyPlot.GetOutline(output.AggregatedSet, _set);
            }
            else
            {
                var values = new double[inputs.Count];
                for (var i = 0; i < values.Length; i++)
                {
                    values[i] = inputs[i];
                }

                for (var t = 0; t < variable.Terms.Count && t < output.Activations.Count; t++)
                {
                    var function = variable.Terms[t].Function;
                    var x = function is Membership.Constant constant ? constant.Value
                        : function is Membership.Linear linear ? linear.Evaluate(values)
                        : double.NaN;
                    if (!double.IsNaN(x) && output.Activations[t].Degree > 0)
                    {
                        _spikes.Add((x, output.Activations[t].Degree, t));
                    }
                }
            }

            _value = output.Value;
            _caption = double.IsNaN(_value) ? string.Empty
                : output.IsDefault ? "default " + Short(_value)
                : Describe(variable.Defuzzifier.Kind) + " " + Short(_value);
            Relayout();
        }

        /// <summary>A number with at most three decimals, invariant.</summary>
        public static string Short(double value)
        {
            if (double.IsNaN(value))
            {
                return "NaN";
            }

            var text = value.ToString(Math.Abs(value) >= 1000 ? "0.#" : "0.###", CultureInfo.InvariantCulture);
            return text.StartsWith('-') ? "\u2212" + text.Substring(1) : text;
        }

        private static string Describe(DefuzzifierKind kind) => kind switch
        {
            DefuzzifierKind.Centroid => "centroid",
            DefuzzifierKind.Bisector => "bisector",
            DefuzzifierKind.MeanOfMaxima => "mean of maximum",
            DefuzzifierKind.SmallestOfMaxima => "smallest of maximum",
            DefuzzifierKind.LargestOfMaxima => "largest of maximum",
            DefuzzifierKind.WeightedAverage => "weighted average",
            _ => "weighted sum",
        };

        private void Relayout()
        {
            if (_variable == null)
            {
                return;
            }

            var yMax = 1.0;
            foreach (var spike in _spikes)
            {
                yMax = Math.Max(yMax, spike.Height);
            }

            foreach (var point in _set)
            {
                yMax = Math.Max(yMax, point.y);
            }

            _frame.Layout(_variable.Min, _variable.Max, yMax);
            if (_caption.Length > 0 && !double.IsNaN(_value))
            {
                var label = _frame.NextLabel("lotfi-plot__value");
                label.text = _caption;
                var area = _frame.Area;
                // Above the data area, centred on the result line where there is room: it never covers a curve.
                var x = Mathf.Clamp(_frame.X(_value), area.xMin, area.xMax);
                var width = (7f * _caption.Length) + 6f;
                label.style.left = Mathf.Clamp(x - (width / 2f), 0f, Math.Max(0f, contentRect.width - width));
                label.style.width = width;
                label.style.top = 0f;
            }

            _frame.EndLabels();
            MarkDirtyRepaint();
        }

        private void Draw(MeshGenerationContext context)
        {
            if (_variable == null || contentRect.width < 10f || contentRect.height < 10f)
            {
                return;
            }

            var colors = PlotColors.Current;
            var painter = new PlotPainter(context);
            var area = _frame.Area;
            if (_set.Count > 1)
            {
                ToPixels(_set);
                painter.FillUnder(_scratch, area.yMax, colors.Fill);
            }

            _frame.DrawAxes(painter, colors);
            for (var t = 0; t < _terms.Count; t++)
            {
                if (_terms[t] == null)
                {
                    continue;
                }

                ToPixels(_terms[t]);
                var (dash, gap) = PlotColors.Pattern(t);
                painter.Polyline(_scratch, 1f, colors.Series(t), dash, gap);
            }

            if (_set.Count > 1)
            {
                ToPixels(_set);
                painter.Polyline(_scratch, 1.5f, colors.Ink);
            }

            foreach (var (x, height, index) in _spikes)
            {
                var px = Mathf.Clamp(_frame.X(x), area.xMin + 1f, area.xMax - 1f);
                painter.Segment(new Vector2(px, area.yMax), new Vector2(px, _frame.Y(height)), 2f, colors.Series(index));
            }

            if (!double.IsNaN(_value))
            {
                var x = PlotFrame.Snap(Mathf.Clamp(_frame.X(_value), area.xMin, area.xMax));
                painter.Segment(new Vector2(x, area.yMin), new Vector2(x, area.yMax), 1.25f, colors.Ink);
            }
        }

        private void ToPixels(List<Vector2> points)
        {
            _scratch.Clear();
            var area = _frame.Area;
            foreach (var point in points)
            {
                _scratch.Add(new Vector2(Mathf.Clamp(_frame.X(point.x), area.xMin, area.xMax), _frame.Y(point.y)));
            }
        }
    }
}
