namespace Lotfi.Samples.NpcBrain
{
    /// <summary>
    /// Turns what the NPC perceives into a decision. <see cref="FuzzyDecisionMaker"/> evaluates the fuzzy brain
    /// (<c>npc-brain.fll</c>); a game engine can supply its own implementation, for example one backed by a component.
    /// </summary>
    public interface INpcDecisionMaker
    {
        /// <summary>Decides how aggressively and how urgently to act.</summary>
        /// <param name="health">The NPC's health, 0–100.</param>
        /// <param name="distance">The distance to the opponent in metres, 0–30.</param>
        /// <param name="threat">The opponent's strength, 0–100.</param>
        /// <param name="aggression">0 = flee, 50 = cautious, 100 = attack.</param>
        /// <param name="urgency">How fast to move: 0 = stroll, 1 = sprint.</param>
        void Decide(double health, double distance, double threat, out double aggression, out double urgency);
    }
}
