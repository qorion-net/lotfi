using Lotfi.Unity;
using UnityEngine;

namespace Lotfi.TestProject
{
    /// <summary>
    /// Finds and reads the NPC's <see cref="FuzzyBrain"/> in the running NPC Brain demo, without a compile-time reference
    /// to the sample (its copy in <c>Assets/Samples</c> is not committed).
    /// </summary>
    public static class DemoBrain
    {
        /// <summary>The sample's simulation step (<c>NpcBrainSettings.TimeStep</c>, 1/60 s): the brain evaluates once per step.</summary>
        public const double StepSeconds = 1.0 / 60.0;

        /// <summary>The demo NPC's brain: a ready brain with the inputs <c>health</c>, <c>distance</c> and <c>threat</c>.</summary>
        /// <returns>The brain, or <c>null</c> before the demo has started.</returns>
        public static FuzzyBrain Find()
        {
            foreach (var brain in Object.FindObjectsByType<FuzzyBrain>(FindObjectsSortMode.None))
            {
                if (brain.IsReady && brain.FindInput("health") >= 0 && brain.FindInput("distance") >= 0 && brain.FindInput("threat") >= 0)
                {
                    return brain;
                }
            }

            return null;
        }

        /// <summary>The simulated time: one evaluation per step, after the one the demo makes when a run starts.</summary>
        /// <param name="brain">The NPC's brain.</param>
        /// <returns>The time in seconds.</returns>
        public static double SimulatedSeconds(FuzzyBrain brain) => (brain.EvaluationCount - 1) * StepSeconds;

        /// <summary>The behaviour an aggression value stands for, with the overlay's thresholds (35 and 65).</summary>
        /// <param name="aggression">The brain's <c>aggression</c> output.</param>
        /// <returns><c>flee</c>, <c>cautious</c> or <c>attack</c>.</returns>
        public static string Behaviour(double aggression) => aggression < 35 ? "flee" : aggression > 65 ? "attack" : "cautious";
    }
}
