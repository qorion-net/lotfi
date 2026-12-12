using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Lotfi.Membership;
using UnityEngine;

namespace Lotfi.Unity
{
    /// <summary>
    /// Bridges membership functions and <see cref="AnimationCurve"/>: draw a term as a curve in the Inspector and turn it
    /// into a <see cref="Discrete"/> membership function, or show any membership function as a curve.
    /// </summary>
    public static class FuzzyCurves
    {
        /// <summary>The default number of samples taken from a curve.</summary>
        public const int DefaultSamples = 64;

        /// <summary>
        /// Samples a curve into a <see cref="Discrete"/> membership function (straight lines between evenly spaced samples).
        /// Negative curve values become 0. The result is immutable, piecewise-linear (so the exact pipeline can use it) and
        /// thread-safe; the curve is only read here, on the calling thread.
        /// </summary>
        /// <param name="curve">The curve; x is the variable's value, y the membership degree.</param>
        /// <param name="min">The first sampled x.</param>
        /// <param name="max">The last sampled x (greater than <paramref name="min"/>).</param>
        /// <param name="samples">The number of samples, at least 2.</param>
        /// <returns>The membership function.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="curve"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException">The range or the sample count is invalid, or the curve returns NaN or infinity.</exception>
        public static Discrete ToDiscrete(AnimationCurve curve, float min, float max, int samples = DefaultSamples)
        {
            if (curve == null)
            {
                throw new ArgumentNullException(nameof(curve));
            }

            if (!(min < max) || float.IsInfinity(min) || float.IsInfinity(max))
            {
                throw new ArgumentException(FormattableString.Invariant($"The sampled range must be finite with min < max, but is [{min}, {max}]."), nameof(max));
            }

            if (samples < 2)
            {
                throw new ArgumentException($"At least 2 samples are needed, but {samples} were requested.", nameof(samples));
            }

            var points = new (double X, double Y)[samples];
            for (var i = 0; i < samples; i++)
            {
                var x = i == samples - 1 ? max : min + ((max - min) * i / (samples - 1));
                var y = curve.Evaluate(x);
                if (float.IsNaN(y) || float.IsInfinity(y))
                {
                    throw new ArgumentException(FormattableString.Invariant($"The curve is {y} at x = {x}; membership degrees must be finite."), nameof(curve));
                }

                points[i] = (x, Math.Max(0.0, y));
            }

            return new Discrete(points);
        }

        /// <summary>Samples a curve over the time range of its keys (see <see cref="ToDiscrete(AnimationCurve, float, float, int)"/>).</summary>
        /// <param name="curve">The curve, with at least two keys at different times.</param>
        /// <param name="samples">The number of samples, at least 2.</param>
        /// <returns>The membership function.</returns>
        /// <exception cref="ArgumentException">The curve has fewer than two distinct key times.</exception>
        public static Discrete ToDiscrete(AnimationCurve curve, int samples = DefaultSamples)
        {
            if (curve == null)
            {
                throw new ArgumentNullException(nameof(curve));
            }

            var keys = curve.length;
            if (keys < 2)
            {
                throw new ArgumentException("The curve needs at least two keys to define a range; pass min and max explicitly.", nameof(curve));
            }

            return ToDiscrete(curve, curve[0].time, curve[keys - 1].time, samples);
        }

        /// <summary>
        /// Adds a term sampled from a curve over the variable's range, e.g.
        /// <c>.Input("health", 0, 100, v =&gt; v.Curve("low", lowCurve))</c>.
        /// </summary>
        /// <typeparam name="TBuilder">The variable builder type.</typeparam>
        /// <param name="builder">The variable builder.</param>
        /// <param name="name">The term name.</param>
        /// <param name="curve">The curve; x is the variable's value, y the membership degree.</param>
        /// <param name="samples">The number of samples, at least 2.</param>
        /// <returns>The builder, for chaining.</returns>
        public static TBuilder Curve<TBuilder>(this TBuilder builder, string name, AnimationCurve curve, int samples = DefaultSamples)
            where TBuilder : VariableBuilder<TBuilder>
        {
            if (builder == null)
            {
                throw new ArgumentNullException(nameof(builder));
            }

            return builder.Term(name, ToDiscrete(curve, (float)builder.Min, (float)builder.Max, samples));
        }

        /// <summary>
        /// A curve that shows a membership function over a range, with linear tangents: the exact breakpoints of a
        /// piecewise-linear function, or <paramref name="samples"/> segments of a smooth one. A jump (for example the
        /// edges of a Rectangle) stays a jump, with the function's value (the larger one) at the jump. Useful for
        /// <c>EditorGUILayout.CurveField</c> previews and runtime UI.
        /// </summary>
        /// <param name="function">The membership function (not a Sugeno Constant or Linear term).</param>
        /// <param name="min">The start of the range.</param>
        /// <param name="max">The end of the range (greater than <paramref name="min"/>).</param>
        /// <param name="samples">The number of segments used for smooth functions, at least 1.</param>
        /// <returns>A new curve.</returns>
        /// <exception cref="ArgumentException">The function is a Sugeno consequent, or the range is invalid.</exception>
        public static AnimationCurve ToAnimationCurve(this MembershipFunction function, float min, float max, int samples = DefaultSamples)
        {
            var points = new List<Vector2>();
            if (!FuzzyPlot.TryGetOutline(function, min, max, points, samples) || function is Constant)
            {
                throw new ArgumentException($"{function} is a Sugeno consequent, not a fuzzy set over one variable.", nameof(function));
            }

            // Curve keys need distinct times, so a jump (several outline points at one x) cannot be two keys at that x.
            // It becomes a key at x with the function's value there (the largest y), plus a key one float step before
            // x holding the left limit and one after x holding the right limit, joined to it by stepped segments: the
            // curve then equals the function everywhere except within one float step of a jump.
            var keys = new List<Keyframe>(points.Count + 4);
            var stepped = new List<bool>(points.Count + 4);
            for (var i = 0; i < points.Count;)
            {
                var x = points[i].x;
                var last = i;
                var top = points[i].y;
                while (last + 1 < points.Count && points[last + 1].x <= x)
                {
                    last++;
                    top = Mathf.Max(top, points[last].y);
                }

                var left = points[i].y;
                var right = points[last].y;
                var hasNext = last + 1 < points.Count;
                if (i > 0 && left != top)
                {
                    AddKey(keys, stepped, NextFloat(x, -1), left, true);
                }

                AddKey(keys, stepped, x, top, hasNext && right != top);
                if (hasNext && right != top)
                {
                    AddKey(keys, stepped, NextFloat(x, +1), right, false);
                }

                i = last + 1;
            }

            for (var k = 0; k < keys.Count; k++)
            {
                var key = keys[k];
                key.inTangent = k == 0 ? 0f : stepped[k - 1] ? float.PositiveInfinity : Slope(keys[k - 1], key);
                key.outTangent = k == keys.Count - 1 ? 0f : stepped[k] ? float.PositiveInfinity : Slope(key, keys[k + 1]);
                keys[k] = key;
            }

            return new AnimationCurve(keys.ToArray());
        }

        /// <summary>Appends a key; <paramref name="steppedAfter"/> holds its value until the next key (infinite tangents).</summary>
        private static void AddKey(List<Keyframe> keys, List<bool> stepped, float time, float value, bool steppedAfter)
        {
            // Two jumps one float step apart would need the same time twice; keep the earlier key.
            if (keys.Count > 0 && time <= keys[keys.Count - 1].time)
            {
                return;
            }

            keys.Add(new Keyframe(time, value));
            stepped.Add(steppedAfter);
        }

        private static float Slope(Keyframe from, Keyframe to) => (to.value - from.value) / (to.time - from.time);

        /// <summary>The neighbouring float of <paramref name="x"/> in the given direction (no reflection or unsafe code, for IL2CPP).</summary>
        private static float NextFloat(float x, int direction)
        {
            if (x == 0f)
            {
                return direction > 0 ? float.Epsilon : -float.Epsilon;
            }

            var bits = new FloatBits { Value = x };
            bits.Bits += (x > 0f) == (direction > 0) ? 1 : -1;
            return bits.Value;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct FloatBits
        {
            [FieldOffset(0)]
            public float Value;

            [FieldOffset(0)]
            public int Bits;
        }
    }
}
