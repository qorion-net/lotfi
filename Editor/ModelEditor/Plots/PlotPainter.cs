using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Lotfi.Unity.Editor.ModelEditor
{
    /// <summary>
    /// Draws the plots' lines, areas and markers in a <see cref="VisualElement.generateVisualContent"/> callback: with
    /// the anti-aliased vector API (<c>Painter2D</c>) from Unity 2022.1 on, and with plain triangles on 2021.3, which has
    /// no vector API. Coordinates are in the element's local space (pixels, y down).
    /// </summary>
    internal sealed class PlotPainter
    {
        private const int DiscSegments = 20;
        private readonly MeshGenerationContext _context;
        private readonly List<Vector2> _dashes = new List<Vector2>();

        public PlotPainter(MeshGenerationContext context)
        {
            _context = context;
        }

        /// <summary>A polyline, solid or dashed (<paramref name="dash"/> and <paramref name="gap"/> in pixels; 0 for solid).</summary>
        public void Polyline(IReadOnlyList<Vector2> points, float width, Color color, float dash = 0f, float gap = 0f)
        {
            if (points.Count < 2)
            {
                return;
            }

            if (dash > 0f)
            {
                Dashes(points, dash, gap);
                for (var i = 0; i + 1 < _dashes.Count; i += 2)
                {
                    Segment(_dashes[i], _dashes[i + 1], width, color);
                }

                return;
            }

#if UNITY_2022_1_OR_NEWER
            var painter = _context.painter2D;
            painter.lineWidth = width;
            painter.strokeColor = color;
            painter.lineJoin = LineJoin.Round;
            painter.lineCap = LineCap.Butt;
            painter.BeginPath();
            painter.MoveTo(points[0]);
            for (var i = 1; i < points.Count; i++)
            {
                painter.LineTo(points[i]);
            }

            painter.Stroke();
#else
            for (var i = 0; i + 1 < points.Count; i++)
            {
                Quad(points[i], points[i + 1], width, color);
            }
#endif
        }

        /// <summary>A straight line.</summary>
        public void Segment(Vector2 from, Vector2 to, float width, Color color)
        {
#if UNITY_2022_1_OR_NEWER
            var painter = _context.painter2D;
            painter.lineWidth = width;
            painter.strokeColor = color;
            painter.lineCap = LineCap.Butt;
            painter.BeginPath();
            painter.MoveTo(from);
            painter.LineTo(to);
            painter.Stroke();
#else
            Quad(from, to, width, color);
#endif
        }

        /// <summary>The area between a polyline (ordered by x; a jump repeats an x) and the horizontal line at <paramref name="baseline"/>.</summary>
        public void FillUnder(IReadOnlyList<Vector2> points, float baseline, Color color)
        {
            if (points.Count < 2)
            {
                return;
            }

#if UNITY_2022_1_OR_NEWER
            var painter = _context.painter2D;
            painter.fillColor = color;
            painter.BeginPath();
            painter.MoveTo(new Vector2(points[0].x, baseline));
            for (var i = 0; i < points.Count; i++)
            {
                painter.LineTo(points[i]);
            }

            painter.LineTo(new Vector2(points[points.Count - 1].x, baseline));
            painter.ClosePath();
            painter.Fill();
#else
            // One convex quad per piece: the vertical strip under each segment.
            for (var i = 0; i + 1 < points.Count; i++)
            {
                var a = points[i];
                var b = points[i + 1];
                if (b.x - a.x > 0.01f)
                {
                    Polygon(color, new Vector2(a.x, baseline), a, b, new Vector2(b.x, baseline));
                }
            }
#endif
        }

        /// <summary>A filled rectangle.</summary>
        public void Rect(Rect rect, Color color)
        {
            if (rect.width <= 0f || rect.height <= 0f)
            {
                return;
            }

#if UNITY_2022_1_OR_NEWER
            var painter = _context.painter2D;
            painter.fillColor = color;
            painter.BeginPath();
            painter.MoveTo(new Vector2(rect.xMin, rect.yMin));
            painter.LineTo(new Vector2(rect.xMax, rect.yMin));
            painter.LineTo(new Vector2(rect.xMax, rect.yMax));
            painter.LineTo(new Vector2(rect.xMin, rect.yMax));
            painter.ClosePath();
            painter.Fill();
#else
            Polygon(color, new Vector2(rect.xMin, rect.yMin), new Vector2(rect.xMax, rect.yMin), new Vector2(rect.xMax, rect.yMax), new Vector2(rect.xMin, rect.yMax));
#endif
        }

        /// <summary>A disc with an outline (a drag handle or a marker).</summary>
        public void Disc(Vector2 center, float radius, Color fill, Color stroke, float strokeWidth)
        {
#if UNITY_2022_1_OR_NEWER
            var painter = _context.painter2D;
            painter.fillColor = fill;
            painter.strokeColor = stroke;
            painter.lineWidth = strokeWidth;
            painter.BeginPath();
            painter.Arc(center, radius, 0f, 360f);
            painter.ClosePath();
            painter.Fill();
            if (strokeWidth > 0f)
            {
                painter.Stroke();
            }
#else
            var points = new Vector2[DiscSegments];
            for (var i = 0; i < DiscSegments; i++)
            {
                var angle = 2f * Mathf.PI * i / DiscSegments;
                points[i] = center + (radius * new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)));
            }

            Polygon(fill, points);
            if (strokeWidth > 0f)
            {
                for (var i = 0; i < DiscSegments; i++)
                {
                    Quad(points[i], points[(i + 1) % DiscSegments], strokeWidth, stroke);
                }
            }
#endif
        }

        /// <summary>Splits a polyline into dash segments (pairs of points) of the given lengths.</summary>
        private void Dashes(IReadOnlyList<Vector2> points, float dash, float gap)
        {
            _dashes.Clear();
            var drawing = true;
            var left = dash;
            for (var i = 0; i + 1 < points.Count; i++)
            {
                var a = points[i];
                var b = points[i + 1];
                var length = Vector2.Distance(a, b);
                var start = a;
                var travelled = 0f;
                while (length - travelled > 1e-4f)
                {
                    var step = Math.Min(left, length - travelled);
                    var end = Vector2.Lerp(a, b, (travelled + step) / length);
                    if (drawing)
                    {
                        _dashes.Add(start);
                        _dashes.Add(end);
                    }

                    travelled += step;
                    left -= step;
                    start = end;
                    if (left <= 1e-4f)
                    {
                        drawing = !drawing;
                        left = drawing ? dash : gap;
                    }
                }
            }
        }

#if !UNITY_2022_1_OR_NEWER
        /// <summary>A segment as a rectangle of the given width (2021.3 has no stroking).</summary>
        private void Quad(Vector2 from, Vector2 to, float width, Color color)
        {
            var direction = to - from;
            if (direction.sqrMagnitude < 1e-8f)
            {
                return;
            }

            var normal = new Vector2(-direction.y, direction.x).normalized * (width * 0.5f);
            Polygon(color, from + normal, to + normal, to - normal, from - normal);
        }

        /// <summary>A convex polygon as a triangle fan, wound clockwise as UI Toolkit expects.</summary>
        private void Polygon(Color color, params Vector2[] points)
        {
            var area = 0f;
            for (var i = 0; i < points.Length; i++)
            {
                var a = points[i];
                var b = points[(i + 1) % points.Length];
                area += (a.x * b.y) - (b.x * a.y);
            }

            if (Math.Abs(area) < 1e-6f)
            {
                return;
            }

            var mesh = _context.Allocate(points.Length, 3 * (points.Length - 2));
            Color32 tint = color;
            for (var i = 0; i < points.Length; i++)
            {
                mesh.SetNextVertex(new Vertex { position = new Vector3(points[i].x, points[i].y, Vertex.nearZ), tint = tint });
            }

            // With y pointing down, a positive shoelace area means clockwise on screen.
            var clockwise = area > 0f;
            for (var i = 1; i + 1 < points.Length; i++)
            {
                mesh.SetNextIndex(0);
                mesh.SetNextIndex((ushort)(clockwise ? i : i + 1));
                mesh.SetNextIndex((ushort)(clockwise ? i + 1 : i));
            }
        }
#endif
    }
}
