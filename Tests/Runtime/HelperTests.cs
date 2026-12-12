using System;
using System.Collections.Generic;
using Lotfi.Membership;
using NUnit.Framework;
using UnityEngine;

namespace Lotfi.Unity.Tests
{
    public sealed class HelperTests
    {
        [Test]
        public void FloatEvaluationEqualsTheDoubleResultRounded()
        {
            Assert.That(FuzzySystemAsset.TryCompile(TestModels.TipperFll, FuzzyModelFormat.Fll, FuzzyIntegrationMode.Auto, out var system, out _, out _), Is.True);
            var workspace = system.CreateWorkspace();
            var outputs = new float[3];

            system.Evaluate(new[] { 3f, 8f }, outputs, workspace);
            Assert.That(outputs[0], Is.EqualTo((float)system.Evaluate(3.0, 8.0)[0]));
            Assert.That(outputs[1], Is.Zero, "slots beyond the outputs are left alone");

            system.Evaluate(new[] { 7.5f, 2f }, outputs);
            Assert.That(outputs[0], Is.EqualTo((float)TestModels.TipperExactSecondCase));

            Assert.Throws<ArgumentException>(() => system.Evaluate(new[] { 3f }, outputs));
            Assert.Throws<ArgumentException>(() => system.Evaluate(new[] { 3f, 8f }, new float[0], workspace));
            Assert.Throws<ArgumentNullException>(() => ((FuzzySystem)null).Evaluate(new[] { 3f, 8f }, outputs));
            Assert.That(system.Evaluate(3.0, 8.0).GetFloat("tip"), Is.EqualTo((float)system.Evaluate(3.0, 8.0)[0]));
            Assert.That(system.Evaluate(3.0, 8.0).GetFloat(0), Is.EqualTo((float)system.Evaluate(3.0, 8.0)[0]));
        }

        [Test]
        public void LerpAndInverseLerpMapTheRange()
        {
            Assert.That(FuzzySystemAsset.TryCompile(TestModels.TipperFll, FuzzyModelFormat.Fll, FuzzyIntegrationMode.Auto, out var system, out _, out _), Is.True);
            var tip = system.Outputs[0];

            Assert.That(tip.InverseLerp(7.5), Is.EqualTo(0.25f));
            Assert.That(tip.InverseLerp(-1), Is.Zero);
            Assert.That(tip.InverseLerp(31), Is.EqualTo(1f));
            Assert.That(tip.Lerp(0.5f), Is.EqualTo(15f));
            Assert.That(tip.Lerp(2f), Is.EqualTo(30f));
            Assert.Throws<ArgumentNullException>(() => ((Variable)null).Lerp(0.5f));
        }

        [Test]
        public void ACurveBecomesAnExactDiscreteTerm()
        {
            var curve = new AnimationCurve(new Keyframe(0f, 0f, 0f, 0.25f), new Keyframe(4f, 1f, 0.25f, -0.5f), new Keyframe(6f, 0f, -0.5f, 0f));
            var term = FuzzyCurves.ToDiscrete(curve, 5);

            Assert.That(term.IsPiecewiseLinear, Is.True);
            Assert.That(term.Points.Count, Is.EqualTo(5));
            Assert.That(term.Points[0].X, Is.EqualTo(0.0));
            Assert.That(term.Points[4].X, Is.EqualTo(6.0));
            for (var i = 0; i < term.Points.Count; i++)
            {
                Assert.That(term.Points[i].Y, Is.EqualTo(Math.Max(0.0, curve.Evaluate((float)term.Points[i].X))).Within(1e-6));
            }

            // Build() rejects Integration.Exact unless every output term is piecewise-linear, so this proves the curve
            // terms keep the exact pipeline.
            var system = FuzzySystem.Mamdani()
                .Input("x", 0, 6, v => v.Curve("bump", curve).Triangle("flat", 0, 3, 6))
                .Output("y", 0, 1, v => v.Curve("rise", AnimationCurve.Linear(0f, 0f, 1f, 1f), 3).Triangle("fall", 0, 0, 1))
                .Defuzzifier(Defuzzifier.Centroid(Integration.Exact))
                .Rules("if x is bump then y is rise\nif x is flat then y is fall")
                .Build();
            Assert.That(system.Inputs[0].Terms[0].Function, Is.InstanceOf<Discrete>());
            Assert.That(system.Evaluate(4.0)[0], Is.InRange(0.0, 1.0));

            Assert.Throws<ArgumentException>(() => FuzzyCurves.ToDiscrete(AnimationCurve.Constant(0f, 0f, 1f)));
            Assert.Throws<ArgumentException>(() => FuzzyCurves.ToDiscrete(curve, 0f, 6f, 1));
            Assert.Throws<ArgumentException>(() => FuzzyCurves.ToDiscrete(curve, 2f, 2f));
            Assert.Throws<ArgumentNullException>(() => FuzzyCurves.ToDiscrete(null));
        }

        [Test]
        public void ACurveShowsTheExactBreakpoints()
        {
            var triangle = FuzzyCurves.ToAnimationCurve(new Triangle(0, 5, 10), 0f, 10f);
            Assert.That(Times(triangle), Is.EqualTo(new[] { 0f, 5f, 10f }));
            Assert.That(triangle.Evaluate(2.5f), Is.EqualTo(0.5f).Within(1e-6f), "linear tangents");

            // Jumps stay jumps, with the function's value (the larger one) at the jump. This used to ramp across the
            // neighbouring segments: Rectangle(2, 4) gave 0.5 at x = 1.
            var rectangle = FuzzyCurves.ToAnimationCurve(new Lotfi.Membership.Rectangle(2, 4), 0f, 10f);
            AssertCurveMatches(new Lotfi.Membership.Rectangle(2, 4), rectangle, 0f, 10f);
            Assert.That(rectangle.Evaluate(2f), Is.EqualTo(1f));
            Assert.That(rectangle.Evaluate(4f), Is.EqualTo(1f));
            Assert.That(rectangle.Evaluate(1f), Is.Zero);
            Assert.That(rectangle.Evaluate(1.999f), Is.Zero);
            Assert.That(rectangle.Evaluate(4.001f), Is.Zero);

            var binary = new Binary(5, 10);
            AssertCurveMatches(binary, FuzzyCurves.ToAnimationCurve(binary, 0f, 10f), 0f, 10f);

            // A jump between two sloped segments.
            var discrete = new Discrete((0, 0), (2, 0.5), (2, 1), (4, 0.25), (4, 0), (6, 0.5));
            var curve = FuzzyCurves.ToAnimationCurve(discrete, 0f, 6f);
            AssertCurveMatches(discrete, curve, 0f, 6f);
            Assert.That(curve.Evaluate(1.9f), Is.EqualTo(0.475f).Within(1e-6f));
            Assert.That(curve.Evaluate(2f), Is.EqualTo(1f));
            Assert.That(curve.Evaluate(4f), Is.EqualTo(0.25f));
            Assert.That(curve.Evaluate(5f), Is.EqualTo(0.25f).Within(1e-6f));

            var gaussian = FuzzyCurves.ToAnimationCurve(new Gaussian(5, 1), 0f, 10f, 20);
            Assert.That(gaussian.length, Is.GreaterThanOrEqualTo(21));
            Assert.That(gaussian.Evaluate(5f), Is.EqualTo(1f).Within(1e-6f));

            Assert.Throws<ArgumentException>(() => FuzzyCurves.ToAnimationCurve(new Constant(3), 0f, 10f));
            Assert.Throws<ArgumentException>(() => FuzzyCurves.ToAnimationCurve(new Linear(new[] { 1.0 }, 0), 0f, 10f));
        }

        [Test]
        public void OutlinesAreExactForPiecewiseLinearTerms()
        {
            var points = new List<Vector2>();

            var trapezoid = new Trapezoid(1, 2, 3, 4);
            Assert.That(FuzzyPlot.TryGetOutline(trapezoid, 0, 5, points), Is.True);
            Assert.That(points.ConvertAll(p => p.x), Is.SupersetOf(new[] { 1f, 2f, 3f, 4f }));
            Assert.That(points.Count, Is.LessThanOrEqualTo(6), "the breakpoints, not samples");
            foreach (var point in points)
            {
                Assert.That(point.x, Is.InRange(0f, 5f));
                Assert.That(point.y, Is.EqualTo((float)trapezoid.Evaluate(point.x)));
            }

            Assert.That(FuzzyPlot.TryGetOutline(new Constant(3), 0, 5, points), Is.True);
            Assert.That(points, Is.EqualTo(new[] { new Vector2(3, 0), new Vector2(3, 1), new Vector2(3, 0) }));

            Assert.That(FuzzyPlot.TryGetOutline(new Linear(new[] { 1.0 }, 0), 0, 5, points), Is.False);
            Assert.That(points, Is.Empty);

            Assert.Throws<ArgumentException>(() => FuzzyPlot.TryGetOutline(new Trapezoid(1, 2, 3, 4), 5, 5, points));
            Assert.Throws<ArgumentException>(() => FuzzyPlot.TryGetOutline(new Trapezoid(1, 2, 3, 4), 0, double.PositiveInfinity, points));
            Assert.Throws<ArgumentException>(() => FuzzyPlot.TryGetOutline(new Gaussian(1, 1), 0, 5, points, 0));
            Assert.Throws<ArgumentException>(() => FuzzyPlot.Sample(new Gaussian(1, 1), 0, 5, new float[1]));
        }

        [Test]
        public void SamplingIncludesBothEnds()
        {
            var degrees = new float[11];
            FuzzyPlot.Sample(new Triangle(0, 5, 10), 0, 10, degrees);
            Assert.That(degrees, Is.EqualTo(new[] { 0f, 0.2f, 0.4f, 0.6f, 0.8f, 1f, 0.8f, 0.6f, 0.4f, 0.2f, 0f }).Within(1e-6f));

            var set = PiecewiseLinear.FromPoints((2, 0), (4, 1), (6, 0));
            FuzzyPlot.Sample(set, 0, 10, degrees);
            Assert.That(degrees[3], Is.EqualTo(0.5f));
            Assert.That(degrees[4], Is.EqualTo(1f));
            Assert.That(degrees[10], Is.Zero);

            var points = new List<Vector2> { Vector2.one };
            FuzzyPlot.GetOutline(set, points);
            Assert.That(points, Is.EqualTo(new[] { new Vector2(2, 0), new Vector2(4, 1), new Vector2(6, 0) }));
        }

        /// <summary>The curve equals the function at 1001 points (each jump is narrower than the spacing).</summary>
        private static void AssertCurveMatches(MembershipFunction function, AnimationCurve curve, float min, float max)
        {
            for (var i = 0; i <= 1000; i++)
            {
                var x = min + ((max - min) * i / 1000f);
                Assert.That(curve.Evaluate(x), Is.EqualTo((float)function.Evaluate(x)).Within(1e-5f), $"{function} at x = {x.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
            }
        }

        private static float[] Times(AnimationCurve curve)
        {
            var times = new float[curve.length];
            for (var i = 0; i < times.Length; i++)
            {
                times[i] = curve[i].time;
            }

            return times;
        }
    }
}
