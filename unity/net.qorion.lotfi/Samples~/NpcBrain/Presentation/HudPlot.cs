using System;
using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;

namespace Lotfi.Samples.NpcBrain
{
    /// <summary>
    /// A part of the panel drawn on the CPU into a texture at screen resolution, with anti-aliased strokes (round joins and
    /// caps), area fills and dots, so the panel looks the same in every render pipeline without any asset.
    /// Coordinates are texture pixels, y pointing down. Each frame starts from a cached layer of what does not move
    /// (<see cref="SaveBase"/>/<see cref="RestoreBase"/>), and a second cached layer can go on top of what moves
    /// (<see cref="BeginOverlay"/>/<see cref="DrawOverlay"/>).
    /// </summary>
    internal sealed class HudPlot
    {
        private static readonly ProfilerMarker UploadMarker = new ProfilerMarker("NpcBrainHud.Upload");

        /// <summary>The sub-samples per pixel column of <see cref="FillUnder"/>.</summary>
        private const int Subsamples = 4;

        private readonly float[] _tops = new float[Subsamples];
        private Color32[] _pixels = Array.Empty<Color32>();
        private Color32[] _base = Array.Empty<Color32>();
        private Color32[] _overlay = Array.Empty<Color32>();
        private float[] _coverage = Array.Empty<float>();
        private int[] _overlayPixels = Array.Empty<int>();
        private int _overlayCount;
        private bool _toOverlay;
        private int _minX;
        private int _minY;
        private int _maxX;
        private int _maxY;

        /// <summary>The texture (valid after <see cref="Resize"/>).</summary>
        public Texture2D Texture { get; private set; }

        /// <summary>The width in pixels.</summary>
        public int Width { get; private set; }

        /// <summary>The height in pixels.</summary>
        public int Height { get; private set; }

        /// <summary>Recreates the texture when the size changes.</summary>
        /// <returns><c>true</c> when the size changed, so the cached layers must be drawn again.</returns>
        public bool Resize(int width, int height)
        {
            width = Mathf.Max(1, width);
            height = Mathf.Max(1, height);
            if (Texture != null && width == Width && height == Height)
            {
                return false;
            }

            Release();
            Width = width;
            Height = height;
            Texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
            };
            _pixels = new Color32[width * height];
            _base = new Color32[width * height];
            _overlay = new Color32[width * height];
            _coverage = new float[width * height];
            _overlayCount = 0;
            return true;
        }

        /// <summary>Fills the whole texture with one colour.</summary>
        public void Clear(Color color)
        {
            Color32 value = color;
            for (var i = 0; i < _pixels.Length; i++)
            {
                _pixels[i] = value;
            }
        }

        /// <summary>Keeps the current pixels as the layer every frame starts from.</summary>
        public void SaveBase() => Array.Copy(_pixels, _base, _pixels.Length);

        /// <summary>Starts a frame from the saved layer.</summary>
        public void RestoreBase() => Array.Copy(_base, _pixels, _pixels.Length);

        /// <summary>Directs the following drawing into the overlay layer (cleared first) until <see cref="EndOverlay"/>.</summary>
        public void BeginOverlay()
        {
            Array.Clear(_overlay, 0, _overlay.Length);
            _toOverlay = true;
        }

        /// <summary>Directs drawing to the pixels again.</summary>
        public void EndOverlay()
        {
            _toOverlay = false;

            // The overlay is thin lines: keep where it has pixels, so that compositing visits only those.
            _overlayCount = 0;
            for (var i = 0; i < _overlay.Length; i++)
            {
                if (_overlay[i].a > 0)
                {
                    if (_overlayCount == _overlayPixels.Length)
                    {
                        Array.Resize(ref _overlayPixels, Math.Max(1024, 2 * _overlayPixels.Length));
                    }

                    _overlayPixels[_overlayCount++] = i;
                }
            }
        }

        /// <summary>Composites the overlay layer over the pixels.</summary>
        public void DrawOverlay()
        {
            for (var n = 0; n < _overlayCount; n++)
            {
                var i = _overlayPixels[n];
                var top = _overlay[i];
                _pixels[i] = Over(_pixels[i], top, top.a / 255f);
            }
        }

        /// <summary>An axis-aligned rectangle with anti-aliased edges.</summary>
        public void Rect(float x0, float y0, float x1, float y1, Color color)
        {
            Begin();
            var left = Mathf.Max(0, Mathf.FloorToInt(x0));
            var right = Mathf.Min(Width - 1, Mathf.CeilToInt(x1) - 1);
            var top = Mathf.Max(0, Mathf.FloorToInt(y0));
            var bottom = Mathf.Min(Height - 1, Mathf.CeilToInt(y1) - 1);
            for (var y = top; y <= bottom; y++)
            {
                var cy = Mathf.Clamp01(Mathf.Min(y + 1, y1) - Mathf.Max(y, y0));
                for (var x = left; x <= right; x++)
                {
                    Cover(x, y, cy * Mathf.Clamp01(Mathf.Min(x + 1, x1) - Mathf.Max(x, x0)));
                }
            }

            End(color);
        }

        /// <summary>A polyline of the given width with round joins and caps.</summary>
        /// <param name="points">The points.</param>
        /// <param name="width">The line width in pixels.</param>
        /// <param name="color">The colour.</param>
        public void Stroke(IReadOnlyList<Vector2> points, float width, Color color)
        {
            Begin();
            var half = 0.5f * width;
            for (var i = 0; i + 1 < points.Count; i++)
            {
                Segment(points[i], points[i + 1], half);
            }

            End(color);
        }

        /// <summary>Fills the area between a polyline that runs left to right and a horizontal base line.</summary>
        public void FillUnder(IReadOnlyList<Vector2> points, float baseY, Color color)
        {
            if (points.Count < 2)
            {
                return;
            }

            Begin();
            var left = Mathf.Max(0, Mathf.FloorToInt(points[0].x));
            var right = Mathf.Min(Width - 1, Mathf.CeilToInt(points[points.Count - 1].x));
            var last = Mathf.Min(Height - 1, Mathf.CeilToInt(baseY) - 1);

            // Where x never decreases along the polyline, the segment found for a sample is never before the one found
            // for the previous (smaller) sample, so the search goes on from there instead of from the start.
            var monotone = true;
            for (var i = 0; i + 1 < points.Count && monotone; i++)
            {
                monotone = points[i + 1].x >= points[i].x;
            }

            var cursor = 0;
            for (var x = left; x <= right; x++)
            {
                var valid = 0;
                var deepest = float.NegativeInfinity;
                for (var s = 0; s < Subsamples; s++)
                {
                    var from = monotone ? cursor : 0;
                    var top = CurveY(points, x + ((s + 0.5f) / Subsamples), ref from);
                    cursor = from;
                    _tops[s] = top;
                    if (!float.IsNaN(top) && top < baseY)
                    {
                        valid++;
                        deepest = Mathf.Max(deepest, top);
                    }
                }

                // A row that every sub-sample covers entirely (below all four tops, above the base) gets exactly 1/4 from
                // each, so its coverage is exactly 1: set it at once. The other rows add up their sub-samples in order.
                var full = valid == Subsamples ? Mathf.Max(0, Mathf.CeilToInt(deepest)) : last + 1;
                var fullLast = Mathf.Min(last, Mathf.FloorToInt(baseY) - 1);
                if (full > fullLast)
                {
                    full = last + 1;
                    fullLast = last;
                }

                for (var y = full; y <= fullLast; y++)
                {
                    _coverage[Index(x, y)] = 1f;
                }

                if (full <= fullLast)
                {
                    Grow(x, full);
                    Grow(x, fullLast);
                }

                for (var s = 0; s < Subsamples; s++)
                {
                    var top = _tops[s];
                    if (float.IsNaN(top) || top >= baseY)
                    {
                        continue;
                    }

                    var first = Mathf.Max(0, Mathf.FloorToInt(top));
                    Accumulate(x, first, Mathf.Min(last, full - 1), top, baseY);
                    Accumulate(x, Mathf.Max(first, fullLast + 1), last, top, baseY);
                }
            }

            End(color);
        }

        /// <summary>A filled, anti-aliased circle.</summary>
        public void Dot(Vector2 center, float radius, Color color)
        {
            Begin();
            Segment(center, center, radius);
            End(color);
        }

        /// <summary>Uploads the pixels to the texture.</summary>
        public void Apply()
        {
            using var scope = UploadMarker.Auto();
            Texture.SetPixels32(_pixels);
            Texture.Apply(false);
        }

        /// <summary>Destroys the texture.</summary>
        public void Release()
        {
            UnityObjects.Release(Texture);
            Texture = null;
        }

        /// <summary>Paints a colour with the given coverage over an opaque pixel.</summary>
        private static Color32 Over(Color32 below, Color32 color, float alpha)
        {
            var keep = 1f - alpha;
            return new Color32(
                (byte)((color.r * alpha) + (below.r * keep) + 0.5f),
                (byte)((color.g * alpha) + (below.g * keep) + 0.5f),
                (byte)((color.b * alpha) + (below.b * keep) + 0.5f),
                255);
        }

        /// <summary>Paints a colour with the given coverage over a pixel of the transparent overlay (straight alpha).</summary>
        private static Color32 OverTransparent(Color32 below, Color32 color, float alpha)
        {
            var belowAlpha = below.a / 255f;
            var outAlpha = alpha + (belowAlpha * (1f - alpha));
            if (outAlpha <= 0f)
            {
                return below;
            }

            var keep = belowAlpha * (1f - alpha);
            return new Color32(
                (byte)((((color.r * alpha) + (below.r * keep)) / outAlpha) + 0.5f),
                (byte)((((color.g * alpha) + (below.g * keep)) / outAlpha) + 0.5f),
                (byte)((((color.b * alpha) + (below.b * keep)) / outAlpha) + 0.5f),
                (byte)((outAlpha * 255f) + 0.5f));
        }

        /// <summary>Adds one sub-sample's share of rows <paramref name="first"/> to <paramref name="last"/> of a column under a curve.</summary>
        private void Accumulate(int x, int first, int last, float top, float baseY)
        {
            for (var y = first; y <= last; y++)
            {
                var covered = Mathf.Clamp01(Mathf.Min(y + 1, baseY) - Mathf.Max(y, top)) / Subsamples;
                var index = Index(x, y);
                _coverage[index] = Mathf.Min(1f, _coverage[index] + covered);
                Grow(x, y);
            }
        }

        /// <summary>
        /// The y of a left-to-right polyline at x (NaN outside it); vertical steps are skipped. The search starts at
        /// <paramref name="from"/> and leaves it at the segment found.
        /// </summary>
        private static float CurveY(IReadOnlyList<Vector2> points, float x, ref int from)
        {
            for (var i = from; i + 1 < points.Count; i++)
            {
                var a = points[i];
                var b = points[i + 1];
                if (b.x > a.x && x >= a.x && x <= b.x)
                {
                    from = i;
                    return Mathf.Lerp(a.y, b.y, (x - a.x) / (b.x - a.x));
                }
            }

            return float.NaN;
        }

        private int Index(int x, int y) => ((Height - 1 - y) * Width) + x;

        private void Begin()
        {
            _minX = int.MaxValue;
            _minY = int.MaxValue;
            _maxX = int.MinValue;
            _maxY = int.MinValue;
        }

        private void Grow(int x, int y)
        {
            _minX = Mathf.Min(_minX, x);
            _minY = Mathf.Min(_minY, y);
            _maxX = Mathf.Max(_maxX, x);
            _maxY = Mathf.Max(_maxY, y);
        }

        private void Cover(int x, int y, float coverage)
        {
            if (coverage <= 0f)
            {
                return;
            }

            var index = Index(x, y);
            if (coverage > _coverage[index])
            {
                _coverage[index] = coverage;
            }

            Grow(x, y);
        }

        /// <summary>The coverage of a capsule: the distance to the segment within half the width, anti-aliased by one pixel.</summary>
        private void Segment(Vector2 a, Vector2 b, float half)
        {
            var left = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, b.x) - half - 1f));
            var right = Mathf.Min(Width - 1, Mathf.CeilToInt(Mathf.Max(a.x, b.x) + half + 1f));
            var top = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, b.y) - half - 1f));
            var bottom = Mathf.Min(Height - 1, Mathf.CeilToInt(Mathf.Max(a.y, b.y) + half + 1f));
            var ab = b - a;
            var lengthSquared = ab.sqrMagnitude;

            // A pixel is covered only if its centre lies closer than half + 0.5 to the segment, so within that distance of
            // the segment's line; on a row, those centres form one interval. Only that interval (plus a pixel either side)
            // is visited; the pixels left out would get no coverage.
            var steep = Mathf.Abs(ab.y) > 1e-3f;
            var reach = steep ? (half + 0.5f) * Mathf.Sqrt(lengthSquared) / Mathf.Abs(ab.y) : 0f;
            for (var y = top; y <= bottom; y++)
            {
                var from = left;
                var to = right;
                if (steep)
                {
                    // Compared as floats first, so that a far-off bound never overflows an int.
                    var center = a.x + (ab.x * (y + 0.5f - a.y) / ab.y);
                    var low = center - reach - 0.5f;
                    var high = center + reach - 0.5f;
                    if (low > left + 1)
                    {
                        from = low > right ? right + 1 : Mathf.FloorToInt(low) - 1;
                    }

                    if (high < right - 1)
                    {
                        to = high < left ? left - 1 : Mathf.CeilToInt(high) + 1;
                    }
                }

                for (var x = from; x <= to; x++)
                {
                    var p = new Vector2(x + 0.5f, y + 0.5f);
                    var t = lengthSquared > 0f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / lengthSquared) : 0f;
                    var distance = Vector2.Distance(p, a + (ab * t));
                    Cover(x, y, Mathf.Clamp01(half + 0.5f - distance));
                }
            }
        }

        /// <summary>Paints the accumulated coverage in one colour and clears it.</summary>
        private void End(Color color)
        {
            Color32 value = color;
            var opaque = new Color32(value.r, value.g, value.b, 255);
            for (var y = _minY; y <= _maxY; y++)
            {
                for (var x = _minX; x <= _maxX; x++)
                {
                    var index = Index(x, y);
                    var coverage = _coverage[index];
                    if (coverage <= 0f)
                    {
                        continue;
                    }

                    _coverage[index] = 0f;
                    if (coverage >= 1f)
                    {
                        // What Over and OverTransparent give for full coverage, without their arithmetic.
                        (_toOverlay ? _overlay : _pixels)[index] = opaque;
                    }
                    else if (_toOverlay)
                    {
                        _overlay[index] = OverTransparent(_overlay[index], value, coverage);
                    }
                    else
                    {
                        _pixels[index] = Over(_pixels[index], value, coverage);
                    }
                }
            }
        }
    }
}
