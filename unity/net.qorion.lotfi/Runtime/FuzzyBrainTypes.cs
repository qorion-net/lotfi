using System;
using UnityEngine;
using UnityEngine.Events;

namespace Lotfi.Unity
{
    /// <summary>When a <see cref="FuzzyBrain"/> evaluates its model by itself.</summary>
    public enum FuzzyBrainUpdateMode
    {
        /// <summary>Once per frame, in <c>Update</c>.</summary>
        EveryFrame = 0,

        /// <summary>Every <see cref="FuzzyBrain.Interval"/> seconds, in <c>Update</c>.</summary>
        Interval = 1,

        /// <summary>Only when a script calls <see cref="FuzzyBrain.Evaluate"/>.</summary>
        Manual = 2,
    }

    /// <summary>A Unity event raised by a <see cref="FuzzyBrain"/> after each evaluation.</summary>
    [Serializable]
    public sealed class FuzzyBrainEvent : UnityEvent<FuzzyBrain>
    {
    }

    /// <summary>The value a <see cref="FuzzyBrain"/> starts with for one input variable, set in the Inspector.</summary>
    [Serializable]
    public struct FuzzyBrainInput : IEquatable<FuzzyBrainInput>
    {
        [SerializeField]
        [Tooltip("The name of the input variable in the model.")]
        private string name;

        [SerializeField]
        [Tooltip("The value used until a script calls SetInput.")]
        private float value;

        /// <summary>Creates an initial input value.</summary>
        /// <param name="name">The name of the input variable in the model.</param>
        /// <param name="value">The value used until a script calls <see cref="FuzzyBrain.SetInput(string, float)"/>.</param>
        public FuzzyBrainInput(string name, float value)
        {
            this.name = name;
            this.value = value;
        }

        /// <summary>The name of the input variable in the model.</summary>
        public string Name => name;

        /// <summary>The value used until a script calls <see cref="FuzzyBrain.SetInput(string, float)"/>.</summary>
        public float Value => value;

        /// <summary>Compares two initial values.</summary>
        /// <param name="left">The first value.</param>
        /// <param name="right">The second value.</param>
        /// <returns><c>true</c> when name and value are equal.</returns>
        public static bool operator ==(FuzzyBrainInput left, FuzzyBrainInput right) => left.Equals(right);

        /// <summary>Compares two initial values.</summary>
        /// <param name="left">The first value.</param>
        /// <param name="right">The second value.</param>
        /// <returns><c>true</c> when name or value differ.</returns>
        public static bool operator !=(FuzzyBrainInput left, FuzzyBrainInput right) => !left.Equals(right);

        /// <inheritdoc />
        public bool Equals(FuzzyBrainInput other) => string.Equals(name, other.name, StringComparison.Ordinal) && value.Equals(other.value);

        /// <inheritdoc />
        public override bool Equals(object obj) => obj is FuzzyBrainInput other && Equals(other);

        /// <inheritdoc />
        public override int GetHashCode() => ((name == null ? 0 : StringComparer.Ordinal.GetHashCode(name)) * 397) ^ value.GetHashCode();

        /// <summary>For example <c>health = 75</c>.</summary>
        /// <returns>A readable description.</returns>
        public override string ToString() => $"{name} = {value.ToString(global::System.Globalization.CultureInfo.InvariantCulture)}";
    }
}
