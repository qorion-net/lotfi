using System;
using Lotfi.Unity;

namespace Lotfi.Samples.NpcBrain
{
    /// <summary>
    /// Lets a <see cref="FuzzyBrain"/> component make the NPC's decisions, so that selecting the NPC in Play Mode shows
    /// the brain's live inputs, rule activations and outputs in the Inspector.
    /// </summary>
    public sealed class FuzzyBrainDecisionMaker : INpcDecisionMaker
    {
        private readonly int _health;
        private readonly int _distance;
        private readonly int _threat;
        private readonly int _aggression;
        private readonly int _urgency;

        /// <summary>Binds a brain whose model has the variables of <c>npc-brain.fll</c>.</summary>
        /// <param name="brain">A brain with a valid model; set it to <see cref="FuzzyBrainUpdateMode.Manual"/>.</param>
        /// <exception cref="ArgumentNullException"><paramref name="brain"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException">The model is missing, invalid, or lacks a required variable.</exception>
        public FuzzyBrainDecisionMaker(FuzzyBrain brain)
        {
            Brain = brain != null ? brain : throw new ArgumentNullException(nameof(brain));
            if (!brain.IsReady)
            {
                throw new ArgumentException("The FuzzyBrain has no valid model.", nameof(brain));
            }

            _health = Require(brain.FindInput(FuzzyDecisionMaker.HealthInput), FuzzyDecisionMaker.HealthInput, nameof(brain));
            _distance = Require(brain.FindInput(FuzzyDecisionMaker.DistanceInput), FuzzyDecisionMaker.DistanceInput, nameof(brain));
            _threat = Require(brain.FindInput(FuzzyDecisionMaker.ThreatInput), FuzzyDecisionMaker.ThreatInput, nameof(brain));
            _aggression = Require(brain.FindOutput(FuzzyDecisionMaker.AggressionOutput), FuzzyDecisionMaker.AggressionOutput, nameof(brain));
            _urgency = Require(brain.FindOutput(FuzzyDecisionMaker.UrgencyOutput), FuzzyDecisionMaker.UrgencyOutput, nameof(brain));
        }

        /// <summary>The brain component.</summary>
        public FuzzyBrain Brain { get; }

        /// <inheritdoc />
        public void Decide(double health, double distance, double threat, out double aggression, out double urgency)
        {
            Brain.SetInput(_health, health);
            Brain.SetInput(_distance, distance);
            Brain.SetInput(_threat, threat);
            Brain.Evaluate();
            var outputs = Brain.OutputValues;
            aggression = outputs.Length > _aggression ? outputs[_aggression] : double.NaN;
            urgency = outputs.Length > _urgency ? outputs[_urgency] : double.NaN;
        }

        private static int Require(int index, string name, string parameterName)
        {
            if (index < 0)
            {
                throw new ArgumentException($"The brain's model has no variable named '{name}' (inputs: health, distance, threat; outputs: aggression, urgency).", parameterName);
            }

            return index;
        }
    }
}
