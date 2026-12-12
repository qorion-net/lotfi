// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi

#pragma once

#include "CoreMinimal.h"

// A line-by-line C++ port of the Unity sample's engine-independent simulation
// (unity/net.qorion.lotfi/Samples~/NpcBrain/Simulation/*.cs): an NPC whose fuzzy brain turns health, distance and
// threat into aggression and urgency attacks, circles or flees an autonomous opponent in a round arena. Same rules,
// same tuning, same SplitMix64 seeding and the same order of random draws; only the presentation events (SimulationEvents)
// are left out. It computes in doubles with the C runtime's sqrt/sin/cos/exp and the module builds with precise
// floating point, so a seed gives the same run, bit for bit, in the Editor and in a packaged Shipping build. Against
// .NET or Mono the math library can differ in the last bit, which long runs amplify. No engine types: it runs headless.

/** A 2-D vector on the arena floor (x to the right, y forward), as SimVector. */
struct LOTFIDEMOSIMULATION_API FSimVector
{
	double X = 0.0;
	double Y = 0.0;

	FSimVector() = default;
	FSimVector(double InX, double InY) : X(InX), Y(InY) {}

	double Length() const;
	FSimVector Perpendicular() const { return FSimVector(-Y, X); }
	FSimVector NormalizedOr(const FSimVector& Fallback) const;

	FSimVector operator+(const FSimVector& Other) const { return FSimVector(X + Other.X, Y + Other.Y); }
	FSimVector operator-(const FSimVector& Other) const { return FSimVector(X - Other.X, Y - Other.Y); }
	FSimVector operator-() const { return FSimVector(-X, -Y); }
	FSimVector operator*(double K) const { return FSimVector(X * K, Y * K); }
	FSimVector operator/(double K) const { return FSimVector(X / K, Y / K); }
	FSimVector& operator+=(const FSimVector& Other) { *this = *this + Other; return *this; }
	FSimVector& operator-=(const FSimVector& Other) { *this = *this - Other; return *this; }

	static double Dot(const FSimVector& A, const FSimVector& B) { return (A.X * B.X) + (A.Y * B.Y); }
	static double Distance(const FSimVector& A, const FSimVector& B) { return (A - B).Length(); }
	static FSimVector Lerp(const FSimVector& A, const FSimVector& B, double T) { return A + ((B - A) * T); }
	static FSimVector FromAngle(double Radians);
};

inline FSimVector operator*(double K, const FSimVector& A)
{
	return FSimVector(A.X * K, A.Y * K);
}

/** SplitMix64, as SimRandom: a seed reproduces the same sequence everywhere. */
class LOTFIDEMOSIMULATION_API FSimRandom
{
public:
	explicit FSimRandom(int32 Seed);
	uint64 NextUInt64();
	double NextDouble();
	double Range(double Min, double Max);

private:
	uint64 State;
};

/** The tuning of the arena simulation, as NpcBrainSettings (same defaults). */
struct FNpcBrainSettings
{
	double TimeStep = 1.0 / 60.0;
	double ArenaRadius = 14.0;
	double WallMargin = 3.0;
	double NpcMaxSpeed = 6.0;
	double NpcMinSpeedFraction = 0.2;
	double NpcResponsiveness = 3.5;
	double OrbitRadius = 6.5;
	double ContactDistance = 1.3;
	double NpcStrikeRange = 1.8;
	double StrikeAggression = 55.0;
	double NpcDamage = 11.0;
	double MaxBruise = 25.0;
	double BruiseRecoveryTime = 4.5;
	double PatrolSpeed = 2.0;
	double ChaseSpeed = 3.2;
	double ChaseSpeedPerStrength = 1.6;
	double ChaseFatigue = 0.35;
	double ChaseEndurance = 6.0;
	double OpponentResponsiveness = 2.5;
	double DetectRadius = 8.0;
	double LoseRadius = 10.0;
	double LoseTime = 1.0;
	double GiveUpTime = 4.0;
	double RestTime = 3.0;
	double OpponentHitRange = 2.0;
	double OpponentDamage = 10.0;
	double OpponentDamagePerStrength = 17.0;
	double RegenerationDelay = 1.5;
	double RegenerationRate = 11.0;
	double SafeDistance = 10.0;
	double NearRegenerationFactor = 0.25;
	double StrengthBaseline = 50.0;
	double StrengthSwing = 35.0;
	double StrengthPeriod = 22.0;
};

/** The kinematic state of an agent, with the previous step kept for interpolation, as SimAgent. */
struct LOTFIDEMOSIMULATION_API FSimAgent
{
	FSimVector Position;
	FSimVector PreviousPosition;
	FSimVector Velocity;
	FSimVector Facing;
	FSimVector PreviousFacing;

	FSimVector InterpolatedPosition(double Alpha) const { return FSimVector::Lerp(PreviousPosition, Position, Alpha); }
	FSimVector InterpolatedFacing(double Alpha) const { return FSimVector::Lerp(PreviousFacing, Facing, Alpha).NormalizedOr(Facing); }
	void BeginStep();
};

/** What the opponent is doing, as OpponentState. */
enum class ENpcOpponentState : uint8
{
	Patrol,
	Chase,
	Rest,
};

/** What the NPC does, named after its dominant behaviour. */
enum class ENpcBehaviour : uint8
{
	Flee,
	Circle,
	Attack,
};

/** The behaviour for an aggression value: below 35 flee, above 65 attack, circle in between (as the Unity sample's labels). */
LOTFIDEMOSIMULATION_API ENpcBehaviour ClassifyBehaviour(double Aggression);

/** "flee", "circle" or "attack". */
LOTFIDEMOSIMULATION_API const TCHAR* BehaviourName(ENpcBehaviour Behaviour);

/** Turns what the NPC perceives into a decision, as INpcDecisionMaker. */
class INpcDecisionMaker
{
public:
	virtual ~INpcDecisionMaker() = default;

	/** Health 0-100, distance in metres 0-30, threat 0-100 in; aggression (0 flee, 50 cautious, 100 attack) and urgency (0-1) out. */
	virtual void Decide(double Health, double Distance, double Threat, double& OutAggression, double& OutUrgency) = 0;
};

/** The arena fight, as NpcBrainSimulation. The decision maker must outlive the simulation. */
class LOTFIDEMOSIMULATION_API FNpcBrainSimulation
{
public:
	/** The largest number of steps Advance takes at once. */
	static constexpr int32 MaxStepsPerAdvance = 30;

	FNpcBrainSimulation(INpcDecisionMaker& InDecisionMaker, int32 InSeed, const FNpcBrainSettings& InSettings = FNpcBrainSettings());

	/** Advances real time by whole fixed steps; returns the number of steps taken. */
	int32 Advance(double Seconds);

	/** Takes one fixed step of Settings.TimeStep seconds. */
	void Step();

	const FNpcBrainSettings& GetSettings() const { return Settings; }
	int32 GetSeed() const { return Seed; }
	double GetTime() const { return Time; }
	int64 GetStepCount() const { return StepCount; }
	const FSimAgent& GetNpc() const { return Npc; }
	const FSimAgent& GetOpponent() const { return Opponent; }
	double GetNpcHealth() const { return NpcHealth; }
	double GetThreat() const { return Threat; }
	double GetDistance() const { return FSimVector::Distance(Npc.Position, Opponent.Position); }
	double GetAggression() const { return Aggression; }
	double GetUrgency() const { return Urgency; }
	ENpcOpponentState GetOpponentState() const { return OpponentState; }
	int32 GetDowns() const { return Downs; }
	double GetInterpolationAlpha() const { return Accumulator / Settings.TimeStep; }

private:
	void Decide();
	void MoveNpc(double Dt);
	void MoveOpponent(double Dt);
	void Fight(double Dt);
	void Separate();
	void UpdateOrbitDirection(const FSimVector& Towards, double Dt);
	FSimVector AvoidWalls(const FSimVector& Position, FSimVector Desired, double SlideSign) const;
	FSimVector KeepInside(const FSimVector& Position) const;
	double BaseStrength(double At) const;
	FSimVector RandomPoint(double Fraction);
	FSimVector WaypointAwayFrom(const FSimVector& Point);

	INpcDecisionMaker& DecisionMaker;
	FNpcBrainSettings Settings;
	int32 Seed = 0;
	FSimRandom Random;
	double StrengthPhase = 0.0;
	double Accumulator = 0.0;
	double OrbitSign = 1.0;
	double OrbitFlipCooldown = 0.0;
	double LastHurtTime = 0.0;
	double LastStruckTime = 0.0;
	double BeyondLoseRadiusTime = 0.0;
	double RestUntil = 0.0;
	double Stamina = 1.0;
	double ChaseStartTime = 0.0;
	double Bruise = 0.0;
	FSimVector Waypoint;
	double Time = 0.0;
	int64 StepCount = 0;
	FSimAgent Npc;
	FSimAgent Opponent;
	double NpcHealth = 100.0;
	double Threat = 0.0;
	double Aggression = 50.0;
	double Urgency = 0.5;
	ENpcOpponentState OpponentState = ENpcOpponentState::Patrol;
	int32 Downs = 0;
	bool bNpcHurtThisStep = false;
};
