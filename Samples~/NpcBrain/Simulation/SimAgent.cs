namespace Lotfi.Samples.NpcBrain
{
    /// <summary>
    /// The kinematic state of an agent in the arena. The previous state is kept so that a renderer running at a
    /// different rate can interpolate between two simulation steps.
    /// </summary>
    public sealed class SimAgent
    {
        internal SimAgent(SimVector position, SimVector facing)
        {
            Position = position;
            PreviousPosition = position;
            Facing = facing;
            PreviousFacing = facing;
        }

        /// <summary>The position after the most recent step.</summary>
        public SimVector Position { get; internal set; }

        /// <summary>The position before the most recent step.</summary>
        public SimVector PreviousPosition { get; private set; }

        /// <summary>The velocity in metres per second.</summary>
        public SimVector Velocity { get; internal set; }

        /// <summary>The unit vector the agent faces after the most recent step.</summary>
        public SimVector Facing { get; internal set; }

        /// <summary>The unit vector the agent faced before the most recent step.</summary>
        public SimVector PreviousFacing { get; private set; }

        /// <summary>The position between the previous and the current step.</summary>
        /// <param name="alpha">0 for the previous step, 1 for the current one.</param>
        /// <returns>The interpolated position.</returns>
        public SimVector InterpolatedPosition(double alpha) => SimVector.Lerp(PreviousPosition, Position, alpha);

        /// <summary>The facing direction between the previous and the current step.</summary>
        /// <param name="alpha">0 for the previous step, 1 for the current one.</param>
        /// <returns>The interpolated unit vector.</returns>
        public SimVector InterpolatedFacing(double alpha) => SimVector.Lerp(PreviousFacing, Facing, alpha).NormalizedOr(Facing);

        internal void BeginStep()
        {
            PreviousPosition = Position;
            PreviousFacing = Facing;
        }
    }
}
