using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Lotfi.Unity.Editor.ModelEditor
{
    /// <summary>
    /// The frame of a membership plot in the publication style of the library's figures: left and bottom axes, ticks
    /// pointing out, tick labels under and beside them, a data area mapping the variable's range to x and membership to
    /// y. Labels are elements (the editor's font), lines are drawn by <see cref="PlotPainter"/>.
    /// </summary>
    internal sealed class PlotFrame
    {
        private const float TickLength = 4f;
        private static readonly double[] NiceSteps = { 1.0, 2.0, 5.0, 10.0 };
        private readonly VisualElement _owner;
        private readonly List<Label> _labels = new List<Label>();
        private readonly List<double> _xTicks = new List<double>();
        private readonly List<double> _yTicks = new List<double>();
        private int _used;

        public PlotFrame(VisualElement owner)
        {
            _owner = owner;
        }

        /// <summary>Space around the data area: room for labels above, tick labels left and below.</summary>
        public float Left { get; set; } = 30f;

        public float Right { get; set; } = 22f;

        public float Top { get; set; } = 18f;

        public float Bottom { get; set; } = 20f;

        public double Min { get; private set; }

        public double Max { get; private set; } = 1;

        /// <summary>The largest membership shown (1, or the tallest term).</summary>
        public double YMax { get; private set; } = 1;

        /// <summary>The data area in local coordinates.</summary>
        public Rect Area
        {
            get
            {
                var bounds = _owner.contentRect;
                return new Rect(Left, Top, Math.Max(1f, bounds.width - Left - Right), Math.Max(1f, bounds.height - Top - Bottom));
            }
        }

        /// <summary>Sets the axes' extents and lays out the tick labels.</summary>
        public void Layout(double min, double max, double yMax)
        {
            Min = min;
            Max = max;
            YMax = Math.Max(1, yMax);
            BeginLabels();
            var area = Area;
            Ticks(min, max, area.width, _xTicks);
            foreach (var tick in _xTicks)
            {
                var label = NextLabel("lotfi-plot__tick lotfi-plot__tick--x");
                label.text = TickText(tick);
                label.style.left = X(tick) - 22f;
                label.style.top = area.yMax + TickLength + 1f;
                label.style.width = 44f;
            }

            _yTicks.Clear();
            _yTicks.Add(0);
            _yTicks.Add(1);
            if (YMax > 1)
            {
                _yTicks.Add(YMax);
            }

            foreach (var tick in _yTicks)
            {
                var label = NextLabel("lotfi-plot__tick lotfi-plot__tick--y");
                label.text = TickText(tick);
                label.style.left = 0f;
                label.style.width = Left - TickLength - 3f;
                label.style.top = Y(tick) - 8f;
            }

            EndLabels();
        }

        /// <summary>A label for the owner's own use (term names, values), laid out in this pass.</summary>
        public Label NextLabel(string classes)
        {
            Label label;
            if (_used < _labels.Count)
            {
                label = _labels[_used];
            }
            else
            {
                label = new Label { pickingMode = PickingMode.Ignore };
                label.style.position = Position.Absolute;
                _labels.Add(label);
                _owner.Add(label);
            }

            _used++;
            label.ClearClassList();
            foreach (var name in classes.Split(' '))
            {
                label.AddToClassList(name);
            }

            label.style.display = DisplayStyle.Flex;
            return label;
        }

        /// <summary>Starts a layout pass of the labels.</summary>
        public void BeginLabels() => _used = 0;

        /// <summary>Hides the labels not used in this pass.</summary>
        public void EndLabels()
        {
            for (var i = _used; i < _labels.Count; i++)
            {
                _labels[i].style.display = DisplayStyle.None;
            }
        }

        public float X(double value) => Area.xMin + (float)((value - Min) / (Max - Min) * Area.width);

        public float Y(double membership) => Area.yMax - (float)(membership / YMax * Area.height);

        public double ValueAt(float x) => Min + ((x - Area.xMin) / Area.width * (Max - Min));

        /// <summary>Draws the axes and ticks.</summary>
        public void DrawAxes(PlotPainter painter, PlotColors colors)
        {
            var area = Area;
            painter.Segment(new Vector2(area.xMin, area.yMin - 0.5f), new Vector2(area.xMin, area.yMax + 0.5f), 1f, colors.Ink);
            painter.Segment(new Vector2(area.xMin - 0.5f, area.yMax), new Vector2(area.xMax, area.yMax), 1f, colors.Ink);
            foreach (var tick in _xTicks)
            {
                var x = Snap(X(tick));
                painter.Segment(new Vector2(x, area.yMax), new Vector2(x, area.yMax + TickLength), 1f, colors.Ink);
            }

            foreach (var tick in _yTicks)
            {
                var y = Snap(Y(tick));
                painter.Segment(new Vector2(area.xMin - TickLength, y), new Vector2(area.xMin, y), 1f, colors.Ink);
            }

            // The reference line at full membership, where read-off matters.
            var one = Snap(Y(1));
            painter.Segment(new Vector2(area.xMin + 1f, one), new Vector2(area.xMax, one), 1f, colors.Grid);
        }

        /// <summary>Pixel-aligns a coordinate for a crisp 1 px line.</summary>
        public static float Snap(float coordinate) => Mathf.Round(coordinate - 0.5f) + 0.5f;

        /// <summary>A number for a tick label: short, invariant, with a true minus sign.</summary>
        public static string TickText(double value)
        {
            var text = ModelNumber.Format(ModelNumber.Clean(value));
            return text.StartsWith('-') ? "\u2212" + text.Substring(1) : text;
        }

        /// <summary>
        /// Ticks at round numbers (steps of 1, 2 or 5 times a power of ten) and at both ends of the range, without
        /// round ticks so close to an end that their labels would collide.
        /// </summary>
        public static void Ticks(double min, double max, float width, List<double> ticks)
        {
            ticks.Clear();
            ticks.Add(min);
            var span = max - min;
            var wanted = Math.Max(2, Math.Min(10, (int)(width / 70f)));
            var raw = span / wanted;
            var magnitude = Math.Pow(10, Math.Floor(Math.Log10(raw)));
            var step = Array.Find(NiceSteps, m => m * magnitude >= raw) * magnitude;
            var minimumGap = span * 36.0 / Math.Max(1f, width);
            for (var tick = Math.Ceiling(min / step) * step; tick < max; tick += step)
            {
                var value = ModelNumber.Clean(tick);
                if (value - min >= minimumGap && max - value >= minimumGap)
                {
                    ticks.Add(value);
                }
            }

            ticks.Add(max);
        }
    }
}
