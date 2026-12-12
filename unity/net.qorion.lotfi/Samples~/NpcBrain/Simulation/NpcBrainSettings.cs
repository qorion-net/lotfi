namespace Lotfi.Samples.NpcBrain
{
    /// <summary>
    /// The tuning of the NPC arena simulation. Distances are in metres, speeds in metres per second, rates per second.
    /// The defaults produce a continuous engage → get hurt → hesitate → retreat → recover → re-engage loop with the
    /// sample brain. Do not change a settings object while a simulation that uses it is running.
    /// </summary>
    public sealed class NpcBrainSettings
    {
        /// <summary>The duration of one simulation step in seconds (default 1/60).</summary>
        public double TimeStep { get; set; } = 1.0 / 60.0;

        /// <summary>The radius of the circular arena (default 14).</summary>
        public double ArenaRadius { get; set; } = 14.0;

        /// <summary>The width of the band along the wall in which agents are steered back inside (default 3).</summary>
        public double WallMargin { get; set; } = 3.0;

        /// <summary>The NPC's top speed, reached at urgency 1 (default 6).</summary>
        public double NpcMaxSpeed { get; set; } = 6.0;

        /// <summary>The fraction of the top speed used at urgency 0 (default 0.2).</summary>
        public double NpcMinSpeedFraction { get; set; } = 0.2;

        /// <summary>How quickly the NPC's velocity follows its steering, in 1/s (default 3.5; higher is snappier).</summary>
        public double NpcResponsiveness { get; set; } = 3.5;

        /// <summary>The distance the NPC keeps while circling cautiously (default 6.5).</summary>
        public double OrbitRadius { get; set; } = 6.5;

        /// <summary>Agents are pushed apart below this distance (default 1.3).</summary>
        public double ContactDistance { get; set; } = 1.3;

        /// <summary>The NPC strikes the opponent within this distance (default 1.8).</summary>
        public double NpcStrikeRange { get; set; } = 1.8;

        /// <summary>The aggression (0–100) above which the NPC strikes when in range (default 55).</summary>
        public double StrikeAggression { get; set; } = 55.0;

        /// <summary>The opponent strength the NPC knocks off per second at aggression 100 (default 11); it recovers over time.</summary>
        public double NpcDamage { get; set; } = 11.0;

        /// <summary>The most strength the NPC can knock off the opponent's base strength (default 25).</summary>
        public double MaxBruise { get; set; } = 25.0;

        /// <summary>The time constant with which knocked-off strength recovers once the NPC stops striking, in seconds (default 4.5).</summary>
        public double BruiseRecoveryTime { get; set; } = 4.5;

        /// <summary>The opponent's walking speed while patrolling or resting (default 2).</summary>
        public double PatrolSpeed { get; set; } = 2.0;

        /// <summary>The opponent's chase speed at strength 0 (default 3.2).</summary>
        public double ChaseSpeed { get; set; } = 3.2;

        /// <summary>The extra chase speed at strength 100 (default 1.6).</summary>
        public double ChaseSpeedPerStrength { get; set; } = 1.6;

        /// <summary>The fraction of chase speed the opponent loses when out of stamina (default 0.35).</summary>
        public double ChaseFatigue { get; set; } = 0.35;

        /// <summary>How many seconds of running drain the opponent's stamina completely (default 6); walking restores it at half that rate.</summary>
        public double ChaseEndurance { get; set; } = 6.0;

        /// <summary>How quickly the opponent's velocity follows its steering, in 1/s (default 2.5).</summary>
        public double OpponentResponsiveness { get; set; } = 2.5;

        /// <summary>The opponent starts chasing the NPC within this distance (default 8).</summary>
        public double DetectRadius { get; set; } = 8.0;

        /// <summary>The opponent gives up a chase beyond this distance (default 10).</summary>
        public double LoseRadius { get; set; } = 10.0;

        /// <summary>How long the NPC must stay beyond <see cref="LoseRadius"/> before the opponent gives up (default 1 s).</summary>
        public double LoseTime { get; set; } = 1.0;

        /// <summary>The opponent gives up a chase in which it has not hit the NPC for this long (default 4 s).</summary>
        public double GiveUpTime { get; set; } = 4.0;

        /// <summary>After giving up, the opponent rests: it walks away from the NPC and ignores it for this long (default 3 s).</summary>
        public double RestTime { get; set; } = 3.0;

        /// <summary>The opponent hits the NPC within this distance (default 2).</summary>
        public double OpponentHitRange { get; set; } = 2.0;

        /// <summary>Health the opponent removes per second at strength 0 (default 10).</summary>
        public double OpponentDamage { get; set; } = 10.0;

        /// <summary>Extra health removed per second at strength 100 (default 17).</summary>
        public double OpponentDamagePerStrength { get; set; } = 17.0;

        /// <summary>Seconds without being hit before the NPC regenerates (default 1.5).</summary>
        public double RegenerationDelay { get; set; } = 1.5;

        /// <summary>Health regenerated per second when safe (default 11).</summary>
        public double RegenerationRate { get; set; } = 11.0;

        /// <summary>Beyond this distance the NPC regenerates at the full rate, closer at <see cref="NearRegenerationFactor"/> (default 10).</summary>
        public double SafeDistance { get; set; } = 10.0;

        /// <summary>The fraction of the regeneration rate while the opponent is closer than <see cref="SafeDistance"/> (default 0.25).</summary>
        public double NearRegenerationFactor { get; set; } = 0.25;

        /// <summary>The centre of the opponent's slowly oscillating base strength (default 50).</summary>
        public double StrengthBaseline { get; set; } = 50.0;

        /// <summary>The amplitude of the base strength oscillation (default 35).</summary>
        public double StrengthSwing { get; set; } = 35.0;

        /// <summary>The period of the base strength oscillation in seconds (default 22).</summary>
        public double StrengthPeriod { get; set; } = 22.0;
    }
}
