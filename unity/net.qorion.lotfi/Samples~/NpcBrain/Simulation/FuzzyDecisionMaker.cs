using System;

namespace Lotfi.Samples.NpcBrain
{
    /// <summary>
    /// Evaluates a fuzzy brain with the inputs <c>health</c>, <c>distance</c> and <c>threat</c> and the outputs
    /// <c>aggression</c> and <c>urgency</c> (the variables of <c>npc-brain.fll</c>) without allocating.
    /// </summary>
    public sealed class FuzzyDecisionMaker : INpcDecisionMaker
    {
        /// <summary>The name of the health input (0–100).</summary>
        public const string HealthInput = "health";

        /// <summary>The name of the distance input (metres, 0–30).</summary>
        public const string DistanceInput = "distance";

        /// <summary>The name of the threat input (0–100).</summary>
        public const string ThreatInput = "threat";

        /// <summary>The name of the aggression output (0 = flee, 100 = attack).</summary>
        public const string AggressionOutput = "aggression";

        /// <summary>The name of the urgency output (0–1).</summary>
        public const string UrgencyOutput = "urgency";

        private readonly FuzzyWorkspace _workspace;
        private readonly double[] _inputs;
        private readonly double[] _outputs;
        private readonly int _health;
        private readonly int _distance;
        private readonly int _threat;
        private readonly int _aggression;
        private readonly int _urgency;

        /// <summary>Binds a brain.</summary>
        /// <param name="brain">A system with the inputs and outputs named above; other inputs are held at the middle of their range.</param>
        /// <exception cref="ArgumentNullException"><paramref name="brain"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException">A required variable is missing.</exception>
        public FuzzyDecisionMaker(FuzzySystem brain)
        {
            Brain = brain ?? throw new ArgumentNullException(nameof(brain));
            _health = Require(brain.Inputs.IndexOf(HealthInput), HealthInput, "input", nameof(brain));
            _distance = Require(brain.Inputs.IndexOf(DistanceInput), DistanceInput, "input", nameof(brain));
            _threat = Require(brain.Inputs.IndexOf(ThreatInput), ThreatInput, "input", nameof(brain));
            _aggression = Require(brain.Outputs.IndexOf(AggressionOutput), AggressionOutput, "output", nameof(brain));
            _urgency = Require(brain.Outputs.IndexOf(UrgencyOutput), UrgencyOutput, "output", nameof(brain));
            _workspace = brain.CreateWorkspace();
            _inputs = new double[brain.Inputs.Count];
            _outputs = new double[brain.Outputs.Count];
            for (var i = 0; i < _inputs.Length; i++)
            {
                _inputs[i] = 0.5 * (brain.Inputs[i].Min + brain.Inputs[i].Max);
            }
        }

        /// <summary>The fuzzy system that makes the decisions.</summary>
        public FuzzySystem Brain { get; }

        /// <summary>The input values of the most recent decision, in the brain's declared input order.</summary>
        public ReadOnlySpan<double> LastInputs => _inputs;

        /// <inheritdoc />
        public void Decide(double health, double distance, double threat, out double aggression, out double urgency)
        {
            _inputs[_health] = health;
            _inputs[_distance] = distance;
            _inputs[_threat] = threat;
            Brain.Evaluate(_inputs, _outputs, _workspace);
            aggression = _outputs[_aggression];
            urgency = _outputs[_urgency];
        }

        private static int Require(int index, string name, string role, string parameterName)
        {
            if (index < 0)
            {
                throw new ArgumentException(
                    $"The NPC brain needs an {role} variable named '{name}' (inputs: health, distance, threat; outputs: aggression, urgency).",
                    parameterName);
            }

            return index;
        }
    }
}
