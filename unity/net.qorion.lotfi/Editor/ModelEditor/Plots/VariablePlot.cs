using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Lotfi.Unity.Editor.ModelEditor
{
    /// <summary>
    /// The plot of a variable on its detail page: every term in its series colour, the selected one thicker and with
    /// drag handles (one per breakpoint of a Triangle, Trapezoid, Ramp or Rectangle; a centre and a width handle for a
    /// Gaussian or Bell). Dragging a handle reports the new value; clicking a curve selects its term. The plot draws the
    /// working document, so it follows every edit at once, including terms the library has not accepted yet.
    /// </summary>
    internal sealed class VariablePlot : VisualElement
    {
        private const float HandleRadius = 4.5f;
        private const float HandlePick = 8f;
        private const float CurvePick = 6f;

        private readonly PlotFrame _frame;
        private readonly List<PlotTerm> _terms = new List<PlotTerm>();
        private readonly List<Vector2> _scratch = new List<Vector2>();
        private VariableDocument _variable;
        private int _inputCount;
        private int _selectedTerm;
        private int _hoverHandle = -1;
        private int _dragParameter = -1;
        private int _dragPointer = -1;
        private bool _hasRange;

        public VariablePlot()
        {
            AddToClassList("lotfi-plot");
            AddToClassList("lotfi-variable-plot");
            _frame = new PlotFrame(this);
            generateVisualContent += Draw;
            RegisterCallback<GeometryChangedEvent>(_ => Relayout());
            RegisterCallback<PointerDownEvent>(OnPointerDown);
            RegisterCallback<PointerMoveEvent>(OnPointerMove);
            RegisterCallback<PointerUpEvent>(OnPointerUp);
            RegisterCallback<PointerLeaveEvent>(_ => SetHover(-1));
        }

        /// <summary>Raised when a curve is clicked, with the term's id.</summary>
        public event Action<int> TermClicked;

        /// <summary>Raised when a drag starts.</summary>
        public event Action DragStarted;

        /// <summary>Raised for every move of a dragged handle: term id, parameter index, the value under the pointer, whether to snap.</summary>
        public event Action<int, int, double, bool> HandleDragged;

        /// <summary>Raised when a drag ends.</summary>
        public event Action DragEnded;

        /// <summary>The element position of a value on the axes, for tests.</summary>
        public Vector2 PositionOf(double x, double membership) => new Vector2(_frame.X(x), _frame.Y(membership));

        /// <summary>Shows a variable of the working document.</summary>
        public void SetVariable(VariableDocument variable, int inputCount, int selectedTerm)
        {
            _variable = variable;
            _inputCount = inputCount;
            _selectedTerm = selectedTerm;
            _terms.Clear();
            var (min, max) = ModelEdits.UsableRange(variable);
            _hasRange = min == variable.min && max == variable.max;
            for (var t = 0; t < variable.terms.Count; t++)
            {
                var term = variable.terms[t];
                var plotted = new PlotTerm { Id = term.id, Name = term.name, Index = t };
                var function = TermCatalog.TryCreate(term.type, term.parameters, inputCount);
                if (function != null && FuzzyPlot.TryGetOutline(function, min, max, plotted.Points))
                {
                    plotted.Valid = true;
                    foreach (var point in plotted.Points)
                    {
                        plotted.Height = Math.Max(plotted.Height, point.y);
                    }
                }

                _terms.Add(plotted);
            }

            Relayout();
        }

        private void Relayout()
        {
            if (_variable == null)
            {
                return;
            }

            var (min, max) = ModelEdits.UsableRange(_variable);
            var yMax = 1.0;
            foreach (var term in _terms)
            {
                yMax = Math.Max(yMax, term.Height);
            }

            _frame.Layout(min, max, yMax);
            LayoutTermLabels();
            MarkDirtyRepaint();
        }

        /// <summary>Names at the terms' peaks, in ink (never a series colour), skipping any that would overlap.</summary>
        private void LayoutTermLabels()
        {
            var placed = new List<(float Left, float Right)>();
            var order = new List<PlotTerm>(_terms);

            // The selected term's label wins a collision.
            order.Sort((a, b) => (b.Id == _selectedTerm).CompareTo(a.Id == _selectedTerm));
            foreach (var term in order)
            {
                if (!term.Valid || term.Points.Count == 0)
                {
                    continue;
                }

                var peak = term.Points[0];
                foreach (var point in term.Points)
                {
                    if (point.y > peak.y + 1e-6f)
                    {
                        peak = point;
                    }
                }

                // The middle of the plateau at the peak.
                var last = peak.x;
                foreach (var point in term.Points)
                {
                    if (point.x >= peak.x && Math.Abs(point.y - peak.y) < 1e-6f)
                    {
                        last = point.x;
                    }
                }

                var width = 7f * term.Name.Length + 8f;
                var center = Mathf.Clamp(_frame.X(0.5 * (peak.x + last)), _frame.Area.xMin + (width / 2f), _frame.Area.xMax - (width / 2f));
                var span = (center - (width / 2f), center + (width / 2f));
                if (placed.Exists(p => span.Item1 < p.Right + 4f && span.Item2 > p.Left - 4f))
                {
                    continue;
                }

                placed.Add(span);
                var label = _frame.NextLabel(term.Id == _selectedTerm ? "lotfi-plot__term lotfi-plot__term--selected" : "lotfi-plot__term");
                label.text = term.Name;
                label.style.left = span.Item1;
                label.style.width = width;
                label.style.top = Math.Max(0f, _frame.Y(peak.y) - 17f);
            }

            _frame.EndLabels();
        }

        private void Draw(MeshGenerationContext context)
        {
            if (_variable == null || contentRect.width < 10f || contentRect.height < 10f)
            {
                return;
            }

            var colors = PlotColors.Current;
            var painter = new PlotPainter(context);
            _frame.DrawAxes(painter, colors);
            PlotTerm selected = null;
            foreach (var term in _terms)
            {
                if (term.Id == _selectedTerm)
                {
                    selected = term;
                    continue;
                }

                DrawTerm(painter, colors, term, 1.5f);
            }

            if (selected != null)
            {
                DrawTerm(painter, colors, selected, 2.75f);
                DrawHandles(painter, colors, selected);
            }
        }

        private void DrawTerm(PlotPainter painter, PlotColors colors, PlotTerm term, float width)
        {
            if (!term.Valid)
            {
                return;
            }

            ToPixels(term.Points, _scratch);
            var (dash, gap) = PlotColors.Pattern(term.Index);
            painter.Polyline(_scratch, width, colors.Series(term.Index), dash * width / 1.5f, gap * width / 1.5f);
        }

        private void DrawHandles(PlotPainter painter, PlotColors colors, PlotTerm term)
        {
            var document = _variable.FindTerm(term.Id);
            if (document == null)
            {
                return;
            }

            var color = colors.Series(term.Index);
            foreach (var handle in TermCatalog.Handles(document, _inputCount))
            {
                var position = Clamp(new Vector2(_frame.X(handle.X), _frame.Y(handle.Y)));
                var active = handle.Parameter == _hoverHandle || handle.Parameter == _dragParameter;
                var radius = active ? HandleRadius + 1f : HandleRadius;
                if (handle.IsWidth)
                {
                    // A width handle is a square, so it reads as different from a position.
                    painter.Rect(new Rect(position.x - radius, position.y - radius, 2f * radius, 2f * radius), color);
                    painter.Rect(new Rect(position.x - radius + 1.5f, position.y - radius + 1.5f, (2f * radius) - 3f, (2f * radius) - 3f), active ? color : colors.Surface);
                }
                else
                {
                    painter.Disc(position, radius, active ? color : colors.Surface, color, 1.5f);
                }
            }
        }

        private Vector2 Clamp(Vector2 position)
        {
            var area = _frame.Area;
            return new Vector2(Mathf.Clamp(position.x, area.xMin, area.xMax), Mathf.Clamp(position.y, area.yMin, area.yMax));
        }

        private void ToPixels(List<Vector2> points, List<Vector2> pixels)
        {
            pixels.Clear();
            var area = _frame.Area;
            foreach (var point in points)
            {
                pixels.Add(new Vector2(Mathf.Clamp(_frame.X(point.x), area.xMin, area.xMax), _frame.Y(point.y)));
            }
        }

        private int HandleAt(Vector2 position)
        {
            var term = _terms.Find(t => t.Id == _selectedTerm);
            var document = term == null ? null : _variable?.FindTerm(term.Id);
            if (document == null)
            {
                return -1;
            }

            var best = -1;
            var bestDistance = HandlePick;
            foreach (var handle in TermCatalog.Handles(document, _inputCount))
            {
                var distance = Vector2.Distance(position, Clamp(new Vector2(_frame.X(handle.X), _frame.Y(handle.Y))));
                if (distance <= bestDistance)
                {
                    best = handle.Parameter;
                    bestDistance = distance;
                }
            }

            return best;
        }

        private int TermAt(Vector2 position)
        {
            var best = 0;
            var bestDistance = CurvePick;
            foreach (var term in _terms)
            {
                if (!term.Valid)
                {
                    continue;
                }

                ToPixels(term.Points, _scratch);
                for (var i = 0; i + 1 < _scratch.Count; i++)
                {
                    var distance = DistanceToSegment(position, _scratch[i], _scratch[i + 1]);
                    if (distance < bestDistance || (distance <= bestDistance && term.Id == _selectedTerm))
                    {
                        best = term.Id;
                        bestDistance = distance;
                    }
                }
            }

            return best;
        }

        private static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            var t = ab.sqrMagnitude < 1e-6f ? 0f : Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return Vector2.Distance(p, a + (t * ab));
        }

        private void OnPointerDown(PointerDownEvent evt)
        {
            if (evt.button != 0 || _variable == null)
            {
                return;
            }

            var position = (Vector2)evt.localPosition;
            var handle = _hasRange ? HandleAt(position) : -1;
            if (handle >= 0)
            {
                _dragParameter = handle;
                _dragPointer = evt.pointerId;
                this.CapturePointer(evt.pointerId);
                DragStarted?.Invoke();
                evt.StopPropagation();
                MarkDirtyRepaint();
                return;
            }

            var term = TermAt(position);
            if (term != 0)
            {
                TermClicked?.Invoke(term);
                evt.StopPropagation();
            }
        }

        private void OnPointerMove(PointerMoveEvent evt)
        {
            var position = (Vector2)evt.localPosition;
            if (_dragParameter >= 0 && evt.pointerId == _dragPointer)
            {
                HandleDragged?.Invoke(_selectedTerm, _dragParameter, _frame.ValueAt(position.x), evt.ctrlKey || evt.commandKey);
                evt.StopPropagation();
                return;
            }

            SetHover(_hasRange ? HandleAt(position) : -1);
        }

        private void OnPointerUp(PointerUpEvent evt)
        {
            if (_dragParameter < 0 || evt.pointerId != _dragPointer)
            {
                return;
            }

            this.ReleasePointer(evt.pointerId);
            _dragParameter = -1;
            _dragPointer = -1;
            DragEnded?.Invoke();
            evt.StopPropagation();
            MarkDirtyRepaint();
        }

        private void SetHover(int handle)
        {
            if (handle == _hoverHandle)
            {
                return;
            }

            _hoverHandle = handle;
            EnableInClassList("lotfi-plot--over-handle", handle >= 0);
            MarkDirtyRepaint();
        }

        private sealed class PlotTerm
        {
            public int Id;
            public string Name;
            public int Index;
            public bool Valid;
            public float Height;
            public readonly List<Vector2> Points = new List<Vector2>();
        }
    }
}
