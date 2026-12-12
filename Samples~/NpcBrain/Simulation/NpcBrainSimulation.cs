using System;

namespace Lotfi.Samples.NpcBrain
{
    /// <summary>What the opponent is doing.</summary>
    public enum OpponentState
    {
        /// <summary>Walking between random waypoints.</summary>
        Patrol = 0,

        /// <summary>Running after the NPC.</summary>
        Chase,

        /// <summary>Gave up a chase: walking away from the NPC and ignoring it for a while.</summary>
        Rest,
    }

    /// <summary>Things that happened during the most recent step (for sound, particles or a log).</summary>
    [Flags]
    public enum SimulationEvents
    {
        /// <summary>Nothing noteworthy.</summary>
        None = 0,

        /// <summary>The NPC struck the opponent.</summary>
        NpcStruck = 1,

        /// <summary>The opponent hurt the NPC.</summary>
        NpcHurt = 2,

        /// <summary>The opponent spotted the NPC and started a chase.</summary>
        ChaseStarted = 4,

        /// <summary>The opponent gave up the chase and went to rest.</summary>
        ChaseAbandoned = 8,

        /// <summary>The NPC's health reached zero.</summary>
        NpcDowned = 16,
    }

    /// <summary>
    /// A deterministic arena fight between an NPC driven by a fuzzy brain and an autonomous opponent. Pure C#: no game
    /// engine types, so the same simulation runs in Unity and headless.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Every step the NPC's brain receives its <c>health</c>, the <c>distance</c> to the opponent and the opponent's
    /// strength as <c>threat</c>, and answers with <c>aggression</c> (0 = flee, 50 = cautious, 100 = attack) and
    /// <c>urgency</c> (0–1). The NPC blends three steering directions by aggression — away from the opponent, circling it
    /// at a safe distance, and towards it — and scales its speed by urgency, so its behaviour changes as smoothly as the
    /// brain's outputs.
    /// </para>
    /// <para>
    /// The opponent patrols, chases the NPC when it comes close and hurts it at close range. It tires during long chases,
    /// and gives up and rests for a while when the NPC escapes or it lands no hit. Its strength swings slowly over time and
    /// is knocked down temporarily while the NPC strikes it. The NPC regenerates health when it has not been hit for a
    /// while, faster when it is far from the opponent. Given the same brain, seed and settings, a run is identical step
    /// for step on a given runtime (math library differences between runtimes can make long runs diverge).
    /// </para>
    /// </remarks>
    public sealed class NpcBrainSimulation
    {
        /// <summary>The largest number of steps <see cref="Advance"/> takes at once (avoids a spiral after a stall).</summary>
        public const int MaxStepsPerAdvance = 30;

        private const double TwoPi = 2.0 * Math.PI;

        private readonly INpcDecisionMaker _decisionMaker;
        private readonly SimRandom _random;
        private readonly double _strengthPhase;
        private double _accumulator;
        private double _orbitSign;
        private double _orbitFlipCooldown;
        private double _lastHurtTime = double.NegativeInfinity;
        private double _lastStruckTime = double.NegativeInfinity;
        private double _beyondLoseRadiusTime;
        private double _restUntil;
        private double _stamina = 1.0;
        private double _chaseStartTime;
        private double _bruise;
        private SimVector _waypoint;

        /// <summary>Creates a simulation whose NPC is driven by a fuzzy brain.</summary>
        /// <param name="brain">A system with the inputs <c>health</c>, <c>distance</c>, <c>threat</c> and the outputs <c>aggression</c>, <c>urgency</c>.</param>
        /// <param name="seed">The seed of the run (start positions, waypoints, strength cycle).</param>
        /// <param name="settings">The tuning; <c>null</c> for the defaults.</param>
        /// <exception cref="ArgumentNullException"><paramref name="brain"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException">The brain lacks a required variable, or the settings are inconsistent.</exception>
        public NpcBrainSimulation(FuzzySystem brain, int seed = 1, NpcBrainSettings settings = null)
            : this(new FuzzyDecisionMaker(brain), seed, settings)
        {
        }

        /// <summary>Creates a simulation whose NPC is driven by any decision maker.</summary>
        /// <param name="decisionMaker">Turns health, distance and threat into aggression and urgency.</param>
        /// <param name="seed">The seed of the run (start positions, waypoints, strength cycle).</param>
        /// <param name="settings">The tuning; <c>null</c> for the defaults.</param>
        /// <exception cref="ArgumentNullException"><paramref name="decisionMaker"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException">The settings are inconsistent.</exception>
        public NpcBrainSimulation(INpcDecisionMaker decisionMaker, int seed = 1, NpcBrainSettings settings = null)
        {
            _decisionMaker = decisionMaker ?? throw new ArgumentNullException(nameof(decisionMaker));
            Settings = settings ?? new NpcBrainSettings();
            if (!(Settings.TimeStep > 0) || !(Settings.ArenaRadius > Settings.WallMargin) || !(Settings.WallMargin > 0))
            {
                throw new ArgumentException("The time step and the wall margin must be positive and the arena larger than the margin.", nameof(settings));
            }

            Seed = seed;
            _random = new SimRandom(seed);
            var radius = Settings.ArenaRadius;
            var angle = _random.Range(0, TwoPi);
            var npcStart = SimVector.FromAngle(angle) * (0.6 * radius);
            var opponentStart = SimVector.FromAngle(angle + Math.PI + _random.Range(-0.7, 0.7)) * (0.5 * radius);
            Npc = new SimAgent(npcStart, (-npcStart).NormalizedOr(new SimVector(1, 0)));
            Opponent = new SimAgent(opponentStart, (npcStart - opponentStart).NormalizedOr(new SimVector(-1, 0)));
            _orbitSign = _random.NextDouble() < 0.5 ? -1.0 : 1.0;
            _strengthPhase = _random.Range(0, TwoPi);
            _waypoint = RandomPoint(0.7);
            NpcHealth = 100.0;
            Threat = BaseStrength(0.0);
            Decide();
        }

        /// <summary>The tuning of this run.</summary>
        public NpcBrainSettings Settings { get; }

        /// <summary>The seed of this run.</summary>
        public int Seed { get; }

        /// <summary>The simulated time in seconds.</summary>
        public double Time { get; private set; }

        /// <summary>The number of steps taken.</summary>
        public long StepCount { get; private set; }

        /// <summary>The NPC driven by the brain.</summary>
        public SimAgent Npc { get; }

        /// <summary>The autonomous opponent.</summary>
        public SimAgent Opponent { get; }

        /// <summary>The NPC's health, 0–100 (the brain's <c>health</c> input).</summary>
        public double NpcHealth { get; private set; }

        /// <summary>The opponent's strength, 0–100 (the brain's <c>threat</c> input).</summary>
        public double Threat { get; private set; }

        /// <summary>The distance between the NPC and the opponent in metres (the brain's <c>distance</c> input).</summary>
        public double Distance => SimVector.Distance(Npc.Position, Opponent.Position);

        /// <summary>The brain's latest <c>aggression</c>: 0 = flee, 50 = cautious, 100 = attack.</summary>
        public double Aggression { get; private set; }

        /// <summary>The brain's latest <c>urgency</c>: 0 = stroll, 1 = sprint.</summary>
        public double Urgency { get; private set; }

        /// <summary>What the opponent is doing.</summary>
        public OpponentState OpponentState { get; private set; }

        /// <summary>What happened during the most recent step.</summary>
        public SimulationEvents Events { get; private set; }

        /// <summary>What happened during all the steps taken by the most recent <see cref="Advance"/>.</summary>
        public SimulationEvents AdvanceEvents { get; private set; }

        /// <summary>How often the NPC's health has reached zero.</summary>
        public int Downs { get; private set; }

        /// <summary>
        /// How far real time has progressed past the latest step, as a fraction of a step: pass it to
        /// <see cref="SimAgent.InterpolatedPosition"/> for smooth rendering at any frame rate.
        /// </summary>
        public double InterpolationAlpha => _accumulator / Settings.TimeStep;

        /// <summary>Advances real time: takes as many fixed steps as fit, keeping the remainder for later.</summary>
        /// <param name="seconds">The elapsed time; ignored unless positive.</param>
        /// <returns>The number of steps taken (at most <see cref="MaxStepsPerAdvance"/>).</returns>
        public int Advance(double seconds)
        {
            AdvanceEvents = SimulationEvents.None;
            if (!(seconds > 0))
            {
                return 0;
            }

            _accumulator += seconds;
            var steps = 0;
            while (_accumulator >= Settings.TimeStep)
            {
                Step();
                AdvanceEvents |= Events;
                _accumulator -= Settings.TimeStep;
                if (++steps == MaxStepsPerAdvance)
                {
                    _accumulator = 0;
                    break;
                }
            }

            return steps;
        }

        /// <summary>Takes one fixed step of <see cref="NpcBrainSettings.TimeStep"/> seconds.</summary>
        public void Step()
        {
            var dt = Settings.TimeStep;
            Events = SimulationEvents.None;
            Npc.BeginStep();
            Opponent.BeginStep();
            MoveNpc(dt);
            MoveOpponent(dt);
            Separate();
            Fight(dt);
            Time += dt;
            StepCount++;
            Decide();
        }

        private static double Clamp(double value, double min, double max) => value < min ? min : value > max ? max : value;

        private static double Clamp01(double value) => Clamp(value, 0.0, 1.0);

        private static double SmoothStep(double edge0, double edge1, double x)
        {
            var t = Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3.0 - (2.0 * t));
        }

        private static SimVector Follow(SimVector current, SimVector target, double rate, double dt) =>
            current + ((target - current) * (1.0 - Math.Exp(-rate * dt)));

        private void Decide()
        {
            _decisionMaker.Decide(NpcHealth, Distance, Threat, out var aggression, out var urgency);
            Aggression = double.IsNaN(aggression) ? 50.0 : Clamp(aggression, 0.0, 100.0);
            Urgency = double.IsNaN(urgency) ? 0.5 : Clamp01(urgency);
        }

        private void MoveNpc(double dt)
        {
            var s = Settings;
            var toOpponent = Opponent.Position - Npc.Position;
            var distance = toOpponent.Length;
            var towards = toOpponent.NormalizedOr(Npc.Facing);

            // Three behaviours blended by aggression: flee (0), circle at a safe distance (50), attack (100).
            var a = Aggression / 100.0;
            var flee = Clamp01((0.5 - a) * 2.0);
            var attack = Clamp01((a - 0.5) * 2.0);
            var circle = 1.0 - flee - attack;

            UpdateOrbitDirection(towards, dt);
            var radial = Clamp((distance - s.OrbitRadius) / s.OrbitRadius, -1.0, 1.0);
            var orbit = ((towards.Perpendicular * _orbitSign) + (towards * radial)).NormalizedOr(towards.Perpendicular);

            // Attacking: close in, then circle the opponent while trading blows.
            var closeness = 1.0 - Clamp01((distance - s.ContactDistance) / 2.0);
            var approach = (towards * Clamp01((distance - s.ContactDistance) / 1.5)) + (towards.Perpendicular * (_orbitSign * 0.7 * closeness));
            var desired = (-towards * flee) + (orbit * circle) + (approach * attack);
            desired = AvoidWalls(Npc.Position, desired, _orbitSign);

            var speed = s.NpcMaxSpeed * (s.NpcMinSpeedFraction + ((1.0 - s.NpcMinSpeedFraction) * Urgency));
            var direction = desired.NormalizedOr(SimVector.Zero) * Math.Min(1.0, desired.Length);
            Npc.Velocity = Follow(Npc.Velocity, direction * speed, s.NpcResponsiveness, dt);
            Npc.Position = KeepInside(Npc.Position + (Npc.Velocity * dt));
            Npc.Facing = Turn(Npc.Facing, distance < s.NpcStrikeRange + 1.0 ? towards : Npc.Velocity, dt);
        }

        private void MoveOpponent(double dt)
        {
            var s = Settings;
            var toNpc = Npc.Position - Opponent.Position;
            var distance = toNpc.Length;
            SimVector desired;
            double speed;
            switch (OpponentState)
            {
                case OpponentState.Rest when Time >= _restUntil:
                    OpponentState = OpponentState.Patrol;
                    break;
                case OpponentState.Rest when SimVector.Distance(_waypoint, Opponent.Position) < 1.0:
                    _waypoint = WaypointAwayFrom(Npc.Position);
                    break;
                case OpponentState.Patrol when distance < s.DetectRadius:
                    OpponentState = OpponentState.Chase;
                    _beyondLoseRadiusTime = 0;
                    _chaseStartTime = Time;
                    Events |= SimulationEvents.ChaseStarted;
                    break;
                case OpponentState.Patrol when SimVector.Distance(_waypoint, Opponent.Position) < 1.0:
                    _waypoint = RandomPoint(0.7);
                    break;
                case OpponentState.Chase:
                    // The opponent gives up when the NPC gets away, or when it has not landed a hit for a while.
                    _beyondLoseRadiusTime = distance > s.LoseRadius ? _beyondLoseRadiusTime + dt : 0.0;
                    if (_beyondLoseRadiusTime >= s.LoseTime || Time - Math.Max(_lastHurtTime, _chaseStartTime) >= s.GiveUpTime)
                    {
                        OpponentState = OpponentState.Rest;
                        _restUntil = Time + s.RestTime;
                        _waypoint = WaypointAwayFrom(Npc.Position);
                        Events |= SimulationEvents.ChaseAbandoned;
                    }

                    break;
            }

            if (OpponentState == OpponentState.Chase)
            {
                desired = toNpc.NormalizedOr(Opponent.Facing) * Clamp01((distance - s.ContactDistance) / 1.0);
                speed = (s.ChaseSpeed + (s.ChaseSpeedPerStrength * Threat / 100.0)) * (1.0 - (s.ChaseFatigue * (1.0 - _stamina)));
            }
            else
            {
                desired = (_waypoint - Opponent.Position).NormalizedOr(Opponent.Facing);
                speed = s.PatrolSpeed;
            }

            desired = AvoidWalls(Opponent.Position, desired, 1.0);
            var direction = desired.NormalizedOr(SimVector.Zero) * Math.Min(1.0, desired.Length);
            Opponent.Velocity = Follow(Opponent.Velocity, direction * speed, s.OpponentResponsiveness, dt);

            // Running drains stamina and walking or standing restores it, so long chases slow the opponent down.
            var running = Opponent.Velocity.Length > s.PatrolSpeed + 0.2;
            _stamina = Clamp01(_stamina + ((running ? -1.0 : 0.5) * dt / s.ChaseEndurance));
            Opponent.Position = KeepInside(Opponent.Position + (Opponent.Velocity * dt));
            Opponent.Facing = Turn(Opponent.Facing, distance < s.OpponentHitRange + 1.0 ? toNpc : Opponent.Velocity, dt);
        }

        private void Fight(double dt)
        {
            var s = Settings;
            var distance = Distance;
            if (distance <= s.OpponentHitRange)
            {
                NpcHealth -= (s.OpponentDamage + (s.OpponentDamagePerStrength * Threat / 100.0)) * dt;
                _lastHurtTime = Time;
                Events |= SimulationEvents.NpcHurt;
            }

            if (distance <= s.NpcStrikeRange && Aggression > s.StrikeAggression)
            {
                var force = (Aggression - s.StrikeAggression) / (100.0 - s.StrikeAggression);
                _bruise = Math.Min(s.MaxBruise, _bruise + (s.NpcDamage * force * dt));
                _lastStruckTime = Time;
                Events |= SimulationEvents.NpcStruck;
            }

            if (Time - _lastHurtTime >= s.RegenerationDelay)
            {
                var rate = distance >= s.SafeDistance ? 1.0 : s.NearRegenerationFactor;
                NpcHealth += s.RegenerationRate * rate * dt;
            }

            if (Time - _lastStruckTime >= 1.0)
            {
                _bruise *= Math.Exp(-dt / s.BruiseRecoveryTime);
            }

            if (NpcHealth <= 0.0 && (Events & SimulationEvents.NpcHurt) != 0)
            {
                Downs++;
                Events |= SimulationEvents.NpcDowned;
            }

            NpcHealth = Clamp(NpcHealth, 0.0, 100.0);
            Threat = Clamp(BaseStrength(Time + dt) - _bruise, 0.0, 100.0);
        }

        /// <summary>Pushes overlapping agents apart.</summary>
        private void Separate()
        {
            var offset = Npc.Position - Opponent.Position;
            var distance = offset.Length;
            var minimum = Settings.ContactDistance;
            if (distance >= minimum)
            {
                return;
            }

            var normal = offset.NormalizedOr(Npc.Facing.Perpendicular);
            var push = normal * (0.5 * (minimum - distance));
            Npc.Position = KeepInside(Npc.Position + push);
            Opponent.Position = KeepInside(Opponent.Position - push);
        }

        /// <summary>Circles the other way when the orbit would run into the wall.</summary>
        private void UpdateOrbitDirection(SimVector towards, double dt)
        {
            _orbitFlipCooldown -= dt;
            var position = Npc.Position;
            var radius = position.Length;
            if (_orbitFlipCooldown > 0 || radius < 1e-6)
            {
                return;
            }

            var outward = position / radius;
            var edge = SmoothStep(Settings.ArenaRadius - Settings.WallMargin, Settings.ArenaRadius, radius);
            if (edge > 0.5 && SimVector.Dot(towards.Perpendicular * _orbitSign, outward) > 0.25)
            {
                _orbitSign = -_orbitSign;
                _orbitFlipCooldown = 2.5;
            }
        }

        /// <summary>Bends a steering vector along the arena wall instead of into it.</summary>
        private SimVector AvoidWalls(SimVector position, SimVector desired, double slideSign)
        {
            var radius = position.Length;
            if (radius < 1e-6)
            {
                return desired;
            }

            var outward = position / radius;
            var edge = SmoothStep(Settings.ArenaRadius - Settings.WallMargin, Settings.ArenaRadius, radius);
            if (edge <= 0)
            {
                return desired;
            }

            var into = SimVector.Dot(desired, outward);
            if (into > 0)
            {
                desired -= outward * (into * edge);
            }

            // Slide along the wall in the direction the steering already leans to (away from a cornering opponent).
            var tangent = outward.Perpendicular;
            var along = SimVector.Dot(desired, tangent);
            var sign = Math.Abs(along) > 0.05 ? Math.Sign(along) : slideSign;
            var length = desired.Length;
            if (length < 0.6)
            {
                desired += tangent * (sign * (0.6 - length) * edge);
            }

            return desired - (outward * (0.6 * edge * edge));
        }

        private SimVector KeepInside(SimVector position)
        {
            var limit = Settings.ArenaRadius - 0.4;
            var radius = position.Length;
            return radius > limit ? position * (limit / radius) : position;
        }

        private static SimVector Turn(SimVector facing, SimVector target, double dt)
        {
            if (target.Length < 0.3)
            {
                return facing;
            }

            return Follow(facing, target.NormalizedOr(facing), 8.0, dt).NormalizedOr(facing);
        }

        private double BaseStrength(double time) =>
            Settings.StrengthBaseline + (Settings.StrengthSwing * Math.Sin((TwoPi * time / Settings.StrengthPeriod) + _strengthPhase));

        private SimVector RandomPoint(double fraction)
        {
            var angle = _random.Range(0, TwoPi);
            var radius = Settings.ArenaRadius * fraction * Math.Sqrt(_random.NextDouble());
            return SimVector.FromAngle(angle) * radius;
        }

        private SimVector WaypointAwayFrom(SimVector point)
        {
            var best = RandomPoint(0.7);
            for (var i = 0; i < 3; i++)
            {
                var candidate = RandomPoint(0.7);
                if (SimVector.Distance(candidate, point) > SimVector.Distance(best, point))
                {
                    best = candidate;
                }
            }

            return best;
        }
    }
}
