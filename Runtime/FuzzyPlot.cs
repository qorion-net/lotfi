using System;
using System.Collections.Generic;
using Lotfi.Membership;
using UnityEngine;

namespace Lotfi.Unity
{
    /// <summary>
    /// Turns membership functions and aggregated fuzzy sets into points for drawing (x = the variable's value,
    /// y = the membership degree), for inspectors, debug views and in-game UI.
    /// </summary>
    public static class FuzzyPlot
    {
        /// <summary>The default number of segments used to draw smooth membership functions.</summary>
        public const int DefaultResolution = 96;

        /// <summary>
        /// The outline of a membership function over <c>[min, max]</c>: its exact breakpoints when it is piecewise-linear,
        /// otherwise <paramref name="resolution"/> uniform segments plus its peaks and kinks. A Sugeno <see cref="Constant"/>
        /// is drawn as a spike of height 1 at its value; a Sugeno <see cref="Linear"/> term depends on every input and
        /// has no outline.
        /// </summary>
        /// <param name="function">The membership function.</param>
        /// <param name="min">The start of the range.</param>
        /// <param name="max">The end of the range (greater than <paramref name="min"/>).</param>
        /// <param name="points">Cleared, then receives the points in order of increasing x (a jump repeats an x).</param>
        /// <param name="resolution">The number of segments for smooth functions, at least 1.</param>
        /// <returns><c>false</c> (and no points) for a Linear term.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="function"/> or <paramref name="points"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException">The range or the resolution is invalid.</exception>
        public static bool TryGetOutline(MembershipFunction function, double min, double max, List<Vector2> points, int resolution = DefaultResolution)
        {
            if (function == null)
            {
                throw new ArgumentNullException(nameof(function));
            }

            if (points == null)
            {
                throw new ArgumentNullException(nameof(points));
            }

            CheckRange(min, max);
            if (resolution < 1)
            {
                throw new ArgumentException($"The resolution must be at least 1, but is {resolution}.", nameof(resolution));
            }

            points.Clear();
            switch (function)
            {
                case Linear _:
                    return false;
                case Constant constant:
                    var x = (float)constant.Value;
                    points.Add(new Vector2(x, 0f));
                    points.Add(new Vector2(x, 1f));
                    points.Add(new Vector2(x, 0f));
                    return true;
                default:
                    AddBreakpoints(function.ToPiecewiseLinear(min, max, resolution), points);
                    return true;
            }
        }

        /// <summary>The breakpoints of an aggregated set (or any piecewise-linear set).</summary>
        /// <param name="set">The set, for example <see cref="OutputExplanation.AggregatedSet"/>.</param>
        /// <param name="points">Cleared, then receives the breakpoints in order (the set is zero outside them).</param>
        /// <exception cref="ArgumentNullException">An argument is <c>null</c>.</exception>
        public static void GetOutline(PiecewiseLinear set, List<Vector2> points)
        {
            if (set == null)
            {
                throw new ArgumentNullException(nameof(set));
            }

            if (points == null)
            {
                throw new ArgumentNullException(nameof(points));
            }

            points.Clear();
            AddBreakpoints(set, points);
        }

        /// <summary>
        /// Samples a membership function at evenly spaced points from <paramref name="min"/> to <paramref name="max"/>
        /// (both included) without allocating, e.g. once per frame for a texture or a line renderer.
        /// </summary>
        /// <param name="function">The membership function (not a Sugeno Linear term).</param>
        /// <param name="min">The first sampled x.</param>
        /// <param name="max">The last sampled x.</param>
        /// <param name="degrees">Receives one degree per sample; its length is the number of samples (at least 2).</param>
        /// <exception cref="ArgumentNullException"><paramref name="function"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException">The range is invalid or <paramref name="degrees"/> is shorter than 2.</exception>
        /// <exception cref="NotSupportedException"><paramref name="function"/> is a Linear term.</exception>
        public static void Sample(MembershipFunction function, double min, double max, Span<float> degrees)
        {
            if (function == null)
            {
                throw new ArgumentNullException(nameof(function));
            }

            CheckRange(min, max);
            if (degrees.Length < 2)
            {
                throw new ArgumentException("At least 2 samples are needed.", nameof(degrees));
            }

            var last = degrees.Length - 1;
            for (var i = 0; i <= last; i++)
            {
                degrees[i] = (float)function.Evaluate(i == last ? max : min + ((max - min) * i / last));
            }
        }

        /// <summary>
        /// Samples a piecewise-linear set at evenly spaced points from <paramref name="min"/> to <paramref name="max"/>
        /// (both included) without allocating.
        /// </summary>
        /// <param name="set">The set, for example <see cref="OutputExplanation.AggregatedSet"/>.</param>
        /// <param name="min">The first sampled x.</param>
        /// <param name="max">The last sampled x.</param>
        /// <param name="degrees">Receives one degree per sample; its length is the number of samples (at least 2).</param>
        /// <exception cref="ArgumentNullException"><paramref name="set"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException">The range is invalid or <paramref name="degrees"/> is shorter than 2.</exception>
        public static void Sample(PiecewiseLinear set, double min, double max, Span<float> degrees)
        {
            if (set == null)
            {
                throw new ArgumentNullException(nameof(set));
            }

            CheckRange(min, max);
            if (degrees.Length < 2)
            {
                throw new ArgumentException("At least 2 samples are needed.", nameof(degrees));
            }

            var last = degrees.Length - 1;
            for (var i = 0; i <= last; i++)
            {
                degrees[i] = (float)set.Evaluate(i == last ? max : min + ((max - min) * i / last));
            }
        }

        private static void AddBreakpoints(PiecewiseLinear set, List<Vector2> points)
        {
            var xs = set.X;
            var ys = set.Y;
            for (var i = 0; i < xs.Length; i++)
            {
                points.Add(new Vector2((float)xs[i], (float)ys[i]));
            }
        }

        private static void CheckRange(double min, double max)
        {
            if (!(min < max) || double.IsInfinity(min) || double.IsInfinity(max))
            {
                throw new ArgumentException(FormattableString.Invariant($"The range must be finite with min < max, but is [{min}, {max}]."), nameof(max));
            }
        }
    }
}
