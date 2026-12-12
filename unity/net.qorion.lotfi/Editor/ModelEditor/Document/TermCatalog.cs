using System;
using System.Collections.Generic;
using System.Linq;

namespace Lotfi.Unity.Editor.ModelEditor
{
    /// <summary>How a term type lays out its parameters.</summary>
    internal enum TermLayout
    {
        /// <summary>A fixed number of shape parameters followed by an optional height.</summary>
        Shape,

        /// <summary><c>x y</c> pairs followed by an optional height.</summary>
        Discrete,

        /// <summary>One value (Sugeno).</summary>
        Constant,

        /// <summary>One coefficient per input and a constant (Sugeno).</summary>
        Linear,
    }

    /// <summary>A FuzzyLite term type: its name and the names of its parameters in FuzzyLite order.</summary>
    internal sealed class TermType
    {
        public TermType(string name, TermLayout layout, params string[] parameterNames)
        {
            Name = name;
            Layout = layout;
            ParameterNames = parameterNames;
        }

        /// <summary>The FuzzyLite class name.</summary>
        public string Name { get; }

        /// <summary>How the parameters are laid out.</summary>
        public TermLayout Layout { get; }

        /// <summary>The shape parameters of a <see cref="TermLayout.Shape"/> type, as the library's builder names them.</summary>
        public IReadOnlyList<string> ParameterNames { get; }

        /// <summary>Whether a trailing height may follow the parameters.</summary>
        public bool HasHeight => Layout == TermLayout.Shape || Layout == TermLayout.Discrete;
    }

    /// <summary>A point on a term's curve that can be dragged horizontally to change one parameter.</summary>
    internal readonly struct TermHandle
    {
        public TermHandle(int parameter, double x, double y, bool isWidth)
        {
            Parameter = parameter;
            X = x;
            Y = y;
            IsWidth = isWidth;
        }

        /// <summary>The index of the parameter the handle moves.</summary>
        public int Parameter { get; }

        /// <summary>The handle's position on the variable's axis.</summary>
        public double X { get; }

        /// <summary>The membership degree at the handle.</summary>
        public double Y { get; }

        /// <summary>Whether the handle sets a width relative to the centre (Gaussian, Bell) rather than a position.</summary>
        public bool IsWidth { get; }
    }

    /// <summary>
    /// The term types the library's <c>.fll</c> reader accepts, with what the editor needs to know about them: parameter
    /// names, membership functions built through the library's public constructors, default shapes, drag handles and the
    /// constraints that keep a dragged term valid.
    /// </summary>
    internal static class TermCatalog
    {
        /// <summary>Every term type, in the order of the library's documentation.</summary>
        public static readonly IReadOnlyList<TermType> Types = new[]
        {
            new TermType("Triangle", TermLayout.Shape, "a", "b", "c"),
            new TermType("Trapezoid", TermLayout.Shape, "a", "b", "c", "d"),
            new TermType("Gaussian", TermLayout.Shape, "center", "sigma"),
            new TermType("GaussianProduct", TermLayout.Shape, "center1", "sigma1", "center2", "sigma2"),
            new TermType("Bell", TermLayout.Shape, "center", "width", "slope"),
            new TermType("Sigmoid", TermLayout.Shape, "inflection", "slope"),
            new TermType("SigmoidDifference", TermLayout.Shape, "left", "rising", "falling", "right"),
            new TermType("SigmoidProduct", TermLayout.Shape, "left", "rising", "falling", "right"),
            new TermType("ZShape", TermLayout.Shape, "start", "end"),
            new TermType("SShape", TermLayout.Shape, "start", "end"),
            new TermType("PiShape", TermLayout.Shape, "bottomLeft", "topLeft", "topRight", "bottomRight"),
            new TermType("Ramp", TermLayout.Shape, "start", "end"),
            new TermType("Rectangle", TermLayout.Shape, "start", "end"),
            new TermType("Cosine", TermLayout.Shape, "center", "width"),
            new TermType("Concave", TermLayout.Shape, "inflection", "end"),
            new TermType("Spike", TermLayout.Shape, "center", "width"),
            new TermType("Binary", TermLayout.Shape, "start", "direction"),
            new TermType("Discrete", TermLayout.Discrete),
            new TermType("Constant", TermLayout.Constant, "value"),
            new TermType("Linear", TermLayout.Linear),
        };

        /// <summary>The T-norms of <c>.fll</c> files (conjunction, implication).</summary>
        public static readonly IReadOnlyList<string> TNorms = new[]
        {
            "Minimum", "AlgebraicProduct", "BoundedDifference", "DrasticProduct", "EinsteinProduct", "HamacherProduct", "NilpotentMinimum",
        };

        /// <summary>The S-norms of <c>.fll</c> files (disjunction, aggregation).</summary>
        public static readonly IReadOnlyList<string> SNorms = new[]
        {
            "Maximum", "AlgebraicSum", "BoundedSum", "DrasticSum", "EinsteinSum", "HamacherSum", "NilpotentMaximum", "NormalizedSum", "UnboundedSum",
        };

        /// <summary>The defuzzifiers of <c>.fll</c> files: five integral ones (Mamdani) and two weighted ones (Sugeno, Tsukamoto).</summary>
        public static readonly IReadOnlyList<string> Defuzzifiers = new[]
        {
            "Centroid", "Bisector", "MeanOfMaximum", "SmallestOfMaximum", "LargestOfMaximum", "WeightedAverage", "WeightedSum",
        };

        private static readonly string[] Monotonic = { "Ramp", "Sigmoid", "SShape", "ZShape", "Concave" };

        /// <summary>The type with this name (exact spelling), or <c>null</c>.</summary>
        public static TermType Find(string name) => Types.FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.Ordinal));

        /// <summary>Whether the defuzzifier combines rule outputs by weights (Sugeno, Tsukamoto) instead of integrating a set.</summary>
        public static bool IsWeightedDefuzzifier(string name) =>
            string.Equals(name, "WeightedAverage", StringComparison.Ordinal) || string.Equals(name, "WeightedSum", StringComparison.Ordinal);

        /// <summary>Whether terms of this type are Sugeno consequents (Constant, Linear).</summary>
        public static bool IsSugeno(string type) =>
            string.Equals(type, "Constant", StringComparison.Ordinal) || string.Equals(type, "Linear", StringComparison.Ordinal);

        /// <summary>Whether terms of this type are monotonic for any valid parameters (usable in Tsukamoto outputs).</summary>
        public static bool IsMonotonicType(string type) => Monotonic.Contains(type);

        /// <summary>The number of shape parameters (without the height) that a term of this type has with these parameters.</summary>
        public static int ShapeCount(TermType type, int parameterCount, int inputCount) => type.Layout switch
        {
            TermLayout.Shape => type.ParameterNames.Count,
            TermLayout.Discrete => 2 * (parameterCount / 2),
            TermLayout.Constant => 1,
            _ => inputCount + 1,
        };

        /// <summary>The height of a term (1 unless a trailing height is given).</summary>
        public static double Height(TermDocument term, int inputCount)
        {
            var type = Find(term.type);
            if (type == null || !type.HasHeight)
            {
                return 1.0;
            }

            var count = ShapeCount(type, term.parameters.Length, inputCount);
            return term.parameters.Length > count ? term.parameters[count] : 1.0;
        }

        /// <summary>
        /// Sets the height, keeping the library's convention of omitting a height of 1, so the document stays identical
        /// to what the writer produces.
        /// </summary>
        public static double[] WithHeight(TermDocument term, double height, int inputCount)
        {
            var type = Find(term.type);
            if (type == null || !type.HasHeight)
            {
                return term.parameters;
            }

            var count = ShapeCount(type, term.parameters.Length, inputCount);
            var shape = term.parameters.Take(count);
            return height == 1.0 ? shape.ToArray() : shape.Append(height).ToArray();
        }

        /// <summary>
        /// The membership function the library builds for this term, through its public constructors, with the same
        /// parameter rules as its <c>.fll</c> reader; <c>null</c> when the parameters are not valid for the type.
        /// </summary>
        public static MembershipFunction TryCreate(string typeName, double[] p, int inputCount)
        {
            var type = Find(typeName);
            if (type == null || p == null)
            {
                return null;
            }

            try
            {
                switch (type.Layout)
                {
                    case TermLayout.Constant:
                        return p.Length == 1 ? MembershipFunction.Constant(p[0]) : null;
                    case TermLayout.Linear:
                        return p.Length == inputCount || p.Length == inputCount + 1
                            ? MembershipFunction.Linear(p.AsSpan(0, inputCount), p.Length > inputCount ? p[inputCount] : 0.0)
                            : null;
                    case TermLayout.Discrete:
                        if (p.Length < 2)
                        {
                            return null;
                        }

                        var pairs = p.Length / 2;
                        var points = Enumerable.Range(0, pairs).Select(i => (p[2 * i], p[(2 * i) + 1]));
                        return new Membership.Discrete(points, p.Length > 2 * pairs ? p[2 * pairs] : 1.0);
                }

                var count = type.ParameterNames.Count;
                if (p.Length < count || p.Length > count + 1)
                {
                    return null;
                }

                var h = p.Length > count ? p[count] : 1.0;
                return type.Name switch
                {
                    "Triangle" => MembershipFunction.Triangle(p[0], p[1], p[2], h),
                    "Trapezoid" => MembershipFunction.Trapezoid(p[0], p[1], p[2], p[3], h),
                    "Gaussian" => MembershipFunction.Gaussian(p[0], p[1], h),
                    "GaussianProduct" => MembershipFunction.GaussianProduct(p[0], p[1], p[2], p[3], h),
                    "Bell" => MembershipFunction.Bell(p[0], p[1], p[2], h),
                    "Sigmoid" => MembershipFunction.Sigmoid(p[0], p[1], h),
                    "SigmoidDifference" => MembershipFunction.SigmoidDifference(p[0], p[1], p[2], p[3], h),
                    "SigmoidProduct" => MembershipFunction.SigmoidProduct(p[0], p[1], p[2], p[3], h),
                    "ZShape" => MembershipFunction.ZShape(p[0], p[1], h),
                    "SShape" => MembershipFunction.SShape(p[0], p[1], h),
                    "PiShape" => MembershipFunction.PiShape(p[0], p[1], p[2], p[3], h),
                    "Ramp" => MembershipFunction.Ramp(p[0], p[1], h),
                    "Rectangle" => MembershipFunction.Rectangle(p[0], p[1], h),
                    "Cosine" => MembershipFunction.Cosine(p[0], p[1], h),
                    "Concave" => MembershipFunction.Concave(p[0], p[1], h),
                    "Spike" => MembershipFunction.Spike(p[0], p[1], h),
                    _ => MembershipFunction.Binary(p[0], p[1], h),
                };
            }
            catch (ArgumentException)
            {
                return null;
            }
        }

        /// <summary>
        /// Where a term has its maximum (the middle of its highest plateau) and where its support starts and ends,
        /// within <c>[min, max]</c>; <c>false</c> for a Linear term, which has no shape of its own.
        /// </summary>
        public static bool TryGetFootprint(MembershipFunction function, double min, double max, out double left, out double peak, out double right)
        {
            left = min;
            peak = 0.5 * (min + max);
            right = max;
            if (function == null || function is Membership.Linear || !(min < max))
            {
                return false;
            }

            if (function is Membership.Constant constant)
            {
                peak = Math.Min(Math.Max(constant.Value, min), max);
                left = right = peak;
                return true;
            }

            PiecewiseLinear outline;
            try
            {
                outline = function.ToPiecewiseLinear(min, max, 256);
            }
            catch (InvalidOperationException)
            {
                return false;
            }

            var xs = outline.X;
            var ys = outline.Y;
            var top = 0.0;
            for (var i = 0; i < ys.Length; i++)
            {
                top = Math.Max(top, ys[i]);
            }

            if (!(top > 0))
            {
                return false;
            }

            int first = -1, last = -1, plateauStart = -1, plateauEnd = -1;
            for (var i = 0; i < ys.Length; i++)
            {
                if (ys[i] > top * 1e-3)
                {
                    first = first < 0 ? i : first;
                    last = i;
                }

                if (ys[i] >= top * (1 - 1e-9))
                {
                    if (plateauStart < 0)
                    {
                        plateauStart = i;
                    }

                    if (plateauEnd < 0 || plateauEnd == i - 1)
                    {
                        plateauEnd = i;
                    }
                }
            }

            left = xs[Math.Max(0, first - 1)];
            right = xs[Math.Min(xs.Length - 1, last + 1)];
            peak = 0.5 * (xs[plateauStart] + xs[plateauEnd]);
            return true;
        }

        /// <summary>
        /// Parameters for a term of <paramref name="typeName"/> that covers <c>[left, right]</c> with its maximum at
        /// <paramref name="peak"/> (a Sugeno Constant takes the peak, a Linear term zero coefficients and the peak).
        /// </summary>
        public static double[] DefaultParameters(string typeName, double left, double peak, double right, double height, int inputCount)
        {
            if (!(left < right))
            {
                var half = Math.Max(Math.Abs(peak) * 0.1, 0.5);
                left = peak - half;
                right = peak + half;
            }

            peak = Math.Min(Math.Max(peak, left), right);
            var w = right - left;
            double Mid(double a, double b) => ModelNumber.Clean(0.5 * (a + b));
            double C(double v) => ModelNumber.Clean(v);
            double[] shape = typeName switch
            {
                "Triangle" => new[] { left, peak, right },
                "Trapezoid" => new[] { left, Mid(left, peak), Mid(peak, right), right },
                "Gaussian" => new[] { peak, C(w / 6) },
                "GaussianProduct" => new[] { C(peak - (w / 8)), C(w / 8), C(peak + (w / 8)), C(w / 8) },
                "Bell" => new[] { peak, C(w / 4), 2.0 },
                "Sigmoid" => new[] { peak, C(12 / w) },
                "SigmoidDifference" => new[] { C(left + (w / 4)), C(24 / w), C(24 / w), C(right - (w / 4)) },
                "SigmoidProduct" => new[] { C(left + (w / 4)), C(24 / w), C(-24 / w), C(right - (w / 4)) },
                "ZShape" => new[] { left, right },
                "SShape" => new[] { left, right },
                "PiShape" => new[] { left, Mid(left, peak), Mid(peak, right), right },
                "Ramp" => new[] { left, right },
                "Rectangle" => new[] { Mid(left, peak), Mid(peak, right) },
                "Cosine" => new[] { peak, w },
                "Concave" => new[] { left, right },
                "Spike" => new[] { peak, w },
                "Binary" => new[] { peak, double.PositiveInfinity },
                "Discrete" => new[] { left, 0.0, peak, 1.0, right, 0.0 },
                "Constant" => new[] { peak },
                "Linear" => Enumerable.Repeat(0.0, inputCount).Append(peak).ToArray(),
                _ => new[] { left, peak, right },
            };

            var type = Find(typeName);
            return type != null && type.HasHeight && height != 1.0 ? shape.Append(height).ToArray() : shape;
        }

        /// <summary>
        /// The drag handles of a term: one per breakpoint of a Triangle, Trapezoid, Ramp or Rectangle, a centre and a
        /// width handle for a Gaussian or Bell, none for other types (edited through their fields). Infinite
        /// breakpoints (open shoulders) have no handle.
        /// </summary>
        public static List<TermHandle> Handles(TermDocument term, int inputCount)
        {
            var handles = new List<TermHandle>();
            var p = term.parameters;
            if (TryCreate(term.type, p, inputCount) == null)
            {
                return handles;
            }

            var h = Height(term, inputCount);
            void Add(int index, double y, bool isWidth = false, double? x = null)
            {
                var value = x ?? p[index];
                if (!double.IsInfinity(value))
                {
                    handles.Add(new TermHandle(index, value, y, isWidth));
                }
            }

            switch (term.type)
            {
                case "Triangle":
                    Add(0, 0);
                    Add(1, h);
                    Add(2, 0);
                    break;
                case "Trapezoid":
                    Add(0, 0);
                    Add(1, h);
                    Add(2, h);
                    Add(3, 0);
                    break;
                case "Ramp":
                    Add(0, 0);
                    Add(1, h);
                    break;
                case "Rectangle":
                    Add(0, h);
                    Add(1, h);
                    break;
                case "Gaussian":
                    Add(0, h);
                    Add(1, h * Math.Exp(-0.5), isWidth: true, x: p[0] + p[1]);
                    break;
                case "Bell":
                    Add(0, h);
                    Add(1, 0.5 * h, isWidth: true, x: p[0] + Math.Abs(p[1]));
                    break;
            }

            return handles;
        }

        /// <summary>
        /// The parameters after dragging handle <paramref name="parameter"/> to <paramref name="x"/>: the value is snapped
        /// to <paramref name="step"/>, kept inside <c>[min, max]</c> and limited by its neighbours, so the term stays valid
        /// (a ≤ b ≤ c, start ≠ end for a Ramp, a positive width).
        /// </summary>
        public static double[] Drag(TermDocument term, int parameter, double x, double min, double max, double step)
        {
            var p = (double[])term.parameters.Clone();
            if (parameter < 0 || parameter >= p.Length || double.IsNaN(x))
            {
                return p;
            }

            var epsilon = step > 0 ? step : (max - min) * 1e-6;
            var position = Math.Min(Math.Max(ModelNumber.Snap(x, step), min), max);
            switch (term.type)
            {
                case "Triangle":
                case "Trapezoid":
                    var shapeCount = term.type == "Triangle" ? 3 : 4;
                    if (parameter < shapeCount)
                    {
                        var low = parameter > 0 ? p[parameter - 1] : double.NegativeInfinity;
                        var high = parameter < shapeCount - 1 ? p[parameter + 1] : double.PositiveInfinity;
                        p[parameter] = Math.Min(Math.Max(position, low), high);
                    }

                    break;
                case "Ramp":
                    if (parameter < 2)
                    {
                        // The order of start and end sets the direction: keep it, and keep them apart.
                        var other = p[1 - parameter];
                        var rising = parameter == 0 ? p[0] < p[1] : p[1] > p[0];
                        var beforeOther = parameter == 0 ? rising : !rising;
                        p[parameter] = beforeOther ? Math.Min(position, other - epsilon) : Math.Max(position, other + epsilon);
                        p[parameter] = ModelNumber.Clean(p[parameter]);
                    }

                    break;
                case "Rectangle":
                    if (parameter < 2)
                    {
                        p[parameter] = position;
                    }

                    break;
                case "Gaussian":
                case "Bell":
                    if (parameter == 0)
                    {
                        p[0] = position;
                    }
                    else if (parameter == 1)
                    {
                        var width = Math.Max(ModelNumber.Snap(Math.Abs(x - p[0]), step), epsilon);
                        p[1] = term.type == "Bell" && p[1] < 0 ? -width : width;
                    }

                    break;
            }

            return p;
        }
    }
}
