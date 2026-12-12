using System;
using System.Globalization;

namespace Lotfi.Samples.NpcBrain
{
    /// <summary>
    /// A 2-D vector on the arena floor, independent of any game engine (x to the right, y forward).
    /// </summary>
    public readonly struct SimVector : IEquatable<SimVector>
    {
        /// <summary>Creates a vector.</summary>
        /// <param name="x">The x component.</param>
        /// <param name="y">The y component.</param>
        public SimVector(double x, double y)
        {
            X = x;
            Y = y;
        }

        /// <summary>The zero vector.</summary>
        public static SimVector Zero => default;

        /// <summary>The x component.</summary>
        public double X { get; }

        /// <summary>The y component.</summary>
        public double Y { get; }

        /// <summary>The Euclidean length.</summary>
        public double Length => Math.Sqrt((X * X) + (Y * Y));

        /// <summary>The vector rotated by +90° (counter-clockwise).</summary>
        public SimVector Perpendicular => new SimVector(-Y, X);

        /// <summary>Adds two vectors.</summary>
        /// <param name="a">The first vector.</param>
        /// <param name="b">The second vector.</param>
        /// <returns>The sum.</returns>
        public static SimVector operator +(SimVector a, SimVector b) => new SimVector(a.X + b.X, a.Y + b.Y);

        /// <summary>Subtracts two vectors.</summary>
        /// <param name="a">The first vector.</param>
        /// <param name="b">The vector to subtract.</param>
        /// <returns>The difference.</returns>
        public static SimVector operator -(SimVector a, SimVector b) => new SimVector(a.X - b.X, a.Y - b.Y);

        /// <summary>Negates a vector.</summary>
        /// <param name="a">The vector.</param>
        /// <returns>The opposite vector.</returns>
        public static SimVector operator -(SimVector a) => new SimVector(-a.X, -a.Y);

        /// <summary>Scales a vector.</summary>
        /// <param name="a">The vector.</param>
        /// <param name="k">The factor.</param>
        /// <returns>The scaled vector.</returns>
        public static SimVector operator *(SimVector a, double k) => new SimVector(a.X * k, a.Y * k);

        /// <summary>Scales a vector.</summary>
        /// <param name="k">The factor.</param>
        /// <param name="a">The vector.</param>
        /// <returns>The scaled vector.</returns>
        public static SimVector operator *(double k, SimVector a) => new SimVector(a.X * k, a.Y * k);

        /// <summary>Divides a vector by a scalar.</summary>
        /// <param name="a">The vector.</param>
        /// <param name="k">The divisor.</param>
        /// <returns>The scaled vector.</returns>
        public static SimVector operator /(SimVector a, double k) => new SimVector(a.X / k, a.Y / k);

        /// <summary>Compares two vectors component-wise.</summary>
        /// <param name="a">The first vector.</param>
        /// <param name="b">The second vector.</param>
        /// <returns><c>true</c> when both components are equal.</returns>
        public static bool operator ==(SimVector a, SimVector b) => a.Equals(b);

        /// <summary>Compares two vectors component-wise.</summary>
        /// <param name="a">The first vector.</param>
        /// <param name="b">The second vector.</param>
        /// <returns><c>true</c> when a component differs.</returns>
        public static bool operator !=(SimVector a, SimVector b) => !a.Equals(b);

        /// <summary>The dot product.</summary>
        /// <param name="a">The first vector.</param>
        /// <param name="b">The second vector.</param>
        /// <returns><c>a · b</c>.</returns>
        public static double Dot(SimVector a, SimVector b) => (a.X * b.X) + (a.Y * b.Y);

        /// <summary>The distance between two points.</summary>
        /// <param name="a">The first point.</param>
        /// <param name="b">The second point.</param>
        /// <returns>The Euclidean distance.</returns>
        public static double Distance(SimVector a, SimVector b) => (a - b).Length;

        /// <summary>Linear interpolation.</summary>
        /// <param name="a">The value at <paramref name="t"/> = 0.</param>
        /// <param name="b">The value at <paramref name="t"/> = 1.</param>
        /// <param name="t">The interpolation parameter (not clamped).</param>
        /// <returns><c>a + (b − a)·t</c>.</returns>
        public static SimVector Lerp(SimVector a, SimVector b, double t) => a + ((b - a) * t);

        /// <summary>The unit vector at an angle measured counter-clockwise from the x axis.</summary>
        /// <param name="radians">The angle in radians.</param>
        /// <returns>The unit vector.</returns>
        public static SimVector FromAngle(double radians) => new SimVector(Math.Cos(radians), Math.Sin(radians));

        /// <summary>The unit vector in the same direction, or <paramref name="fallback"/> for a (near) zero vector.</summary>
        /// <param name="fallback">The result for a vector shorter than 1e-9.</param>
        /// <returns>The normalized vector.</returns>
        public SimVector NormalizedOr(SimVector fallback)
        {
            var length = Length;
            return length > 1e-9 ? this / length : fallback;
        }

        /// <inheritdoc />
        public bool Equals(SimVector other) => X.Equals(other.X) && Y.Equals(other.Y);

        /// <inheritdoc />
        public override bool Equals(object obj) => obj is SimVector other && Equals(other);

        /// <inheritdoc />
        public override int GetHashCode() => (X.GetHashCode() * 397) ^ Y.GetHashCode();

        /// <summary>For example <c>(1.25, -3.5)</c>.</summary>
        /// <returns>The components in invariant culture.</returns>
        public override string ToString() =>
            string.Format(CultureInfo.InvariantCulture, "({0:0.###}, {1:0.###})", X, Y);
    }
}
