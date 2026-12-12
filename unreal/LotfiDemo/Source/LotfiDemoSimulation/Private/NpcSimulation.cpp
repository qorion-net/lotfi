// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi

#include "NpcSimulation.h"

#include <cmath>
#include <limits>

namespace NpcSimulationPrivate
{
constexpr double Pi = 3.14159265358979323846;
constexpr double TwoPi = 2.0 * Pi;

static double Clamp(double Value, double Min, double Max)
{
	return Value < Min ? Min : Value > Max ? Max : Value;
}

static double Clamp01(double Value)
{
	return Clamp(Value, 0.0, 1.0);
}

static double SmoothStep(double Edge0, double Edge1, double X)
{
	const double T = Clamp01((X - Edge0) / (Edge1 - Edge0));
	return T * T * (3.0 - (2.0 * T));
}

static FSimVector Follow(const FSimVector& Current, const FSimVector& Target, double Rate, double Dt)
{
	return Current + ((Target - Current) * (1.0 - std::exp(-Rate * Dt)));
}

static FSimVector Turn(const FSimVector& Facing, const FSimVector& Target, double Dt)
{
	if (Target.Length() < 0.3)
	{
		return Facing;
	}

	return Follow(Facing, Target.NormalizedOr(Facing), 8.0, Dt).NormalizedOr(Facing);
}

/** Math.Sign for a double that is not NaN. */
static double Sign(double Value)
{
	return Value > 0.0 ? 1.0 : Value < 0.0 ? -1.0 : 0.0;
}
}

ENpcBehaviour ClassifyBehaviour(double Aggression)
{
	return Aggression < 35.0 ? ENpcBehaviour::Flee : Aggression > 65.0 ? ENpcBehaviour::Attack : ENpcBehaviour::Circle;
}

const TCHAR* BehaviourName(ENpcBehaviour Behaviour)
{
	switch (Behaviour)
	{
	case ENpcBehaviour::Flee:
		return TEXT("flee");
	case ENpcBehaviour::Attack:
		return TEXT("attack");
	default:
		return TEXT("circle");
	}
}

double FSimVector::Length() const
{
	return std::sqrt((X * X) + (Y * Y));
}

FSimVector FSimVector::NormalizedOr(const FSimVector& Fallback) const
{
	const double L = Length();
	return L > 1e-9 ? *this / L : Fallback;
}

FSimVector FSimVector::FromAngle(double Radians)
{
	return FSimVector(std::cos(Radians), std::sin(Radians));
}

FSimRandom::FSimRandom(int32 Seed)
	: State((static_cast<uint64>(static_cast<uint32>(Seed)) * 0x9E3779B97F4A7C15ULL) ^ 0xD1B54A32D192ED03ULL)
{
}

uint64 FSimRandom::NextUInt64()
{
	State += 0x9E3779B97F4A7C15ULL;
	uint64 Z = State;
	Z = (Z ^ (Z >> 30)) * 0xBF58476D1CE4E5B9ULL;
	Z = (Z ^ (Z >> 27)) * 0x94D049BB133111EBULL;
	return Z ^ (Z >> 31);
}

double FSimRandom::NextDouble()
{
	return static_cast<double>(NextUInt64() >> 11) * (1.0 / 9007199254740992.0);
}

double FSimRandom::Range(double Min, double Max)
{
	return Min + ((Max - Min) * NextDouble());
}

void FSimAgent::BeginStep()
{
	PreviousPosition = Position;
	PreviousFacing = Facing;
}

FNpcBrainSimulation::FNpcBrainSimulation(INpcDecisionMaker& InDecisionMaker, int32 InSeed, const FNpcBrainSettings& InSettings)
	: DecisionMaker(InDecisionMaker)
	, Settings(InSettings)
	, Seed(InSeed)
	, Random(InSeed)
{
	using namespace NpcSimulationPrivate;
	check(Settings.TimeStep > 0.0 && Settings.WallMargin > 0.0 && Settings.ArenaRadius > Settings.WallMargin);

	LastHurtTime = -std::numeric_limits<double>::infinity();
	LastStruckTime = -std::numeric_limits<double>::infinity();
	const double Radius = Settings.ArenaRadius;
	const double Angle = Random.Range(0.0, TwoPi);
	const FSimVector NpcStart = FSimVector::FromAngle(Angle) * (0.6 * Radius);
	const FSimVector OpponentStart = FSimVector::FromAngle(Angle + Pi + Random.Range(-0.7, 0.7)) * (0.5 * Radius);
	Npc.Position = NpcStart;
	Npc.PreviousPosition = NpcStart;
	Npc.Facing = (-NpcStart).NormalizedOr(FSimVector(1.0, 0.0));
	Npc.PreviousFacing = Npc.Facing;
	Opponent.Position = OpponentStart;
	Opponent.PreviousPosition = OpponentStart;
	Opponent.Facing = (NpcStart - OpponentStart).NormalizedOr(FSimVector(-1.0, 0.0));
	Opponent.PreviousFacing = Opponent.Facing;
	OrbitSign = Random.NextDouble() < 0.5 ? -1.0 : 1.0;
	StrengthPhase = Random.Range(0.0, TwoPi);
	Waypoint = RandomPoint(0.7);
	NpcHealth = 100.0;
	Threat = BaseStrength(0.0);
	Decide();
}

int32 FNpcBrainSimulation::Advance(double Seconds)
{
	if (!(Seconds > 0.0))
	{
		return 0;
	}

	Accumulator += Seconds;
	int32 Steps = 0;
	while (Accumulator >= Settings.TimeStep)
	{
		Step();
		Accumulator -= Settings.TimeStep;
		if (++Steps == MaxStepsPerAdvance)
		{
			Accumulator = 0.0;
			break;
		}
	}

	return Steps;
}

void FNpcBrainSimulation::Step()
{
	const double Dt = Settings.TimeStep;
	bNpcHurtThisStep = false;
	Npc.BeginStep();
	Opponent.BeginStep();
	MoveNpc(Dt);
	MoveOpponent(Dt);
	Separate();
	Fight(Dt);
	Time += Dt;
	++StepCount;
	Decide();
}

void FNpcBrainSimulation::Decide()
{
	using namespace NpcSimulationPrivate;
	double NewAggression = 0.0;
	double NewUrgency = 0.0;
	DecisionMaker.Decide(NpcHealth, GetDistance(), Threat, NewAggression, NewUrgency);
	Aggression = std::isnan(NewAggression) ? 50.0 : Clamp(NewAggression, 0.0, 100.0);
	Urgency = std::isnan(NewUrgency) ? 0.5 : Clamp01(NewUrgency);
}

void FNpcBrainSimulation::MoveNpc(double Dt)
{
	using namespace NpcSimulationPrivate;
	const FNpcBrainSettings& S = Settings;
	const FSimVector ToOpponent = Opponent.Position - Npc.Position;
	const double Distance = ToOpponent.Length();
	const FSimVector Towards = ToOpponent.NormalizedOr(Npc.Facing);

	// Three behaviours blended by aggression: flee (0), circle at a safe distance (50), attack (100).
	const double A = Aggression / 100.0;
	const double Flee = Clamp01((0.5 - A) * 2.0);
	const double Attack = Clamp01((A - 0.5) * 2.0);
	const double Circle = 1.0 - Flee - Attack;

	UpdateOrbitDirection(Towards, Dt);
	const double Radial = Clamp((Distance - S.OrbitRadius) / S.OrbitRadius, -1.0, 1.0);
	const FSimVector Orbit = ((Towards.Perpendicular() * OrbitSign) + (Towards * Radial)).NormalizedOr(Towards.Perpendicular());

	// Attacking: close in, then circle the opponent while trading blows.
	const double Closeness = 1.0 - Clamp01((Distance - S.ContactDistance) / 2.0);
	const FSimVector Approach = (Towards * Clamp01((Distance - S.ContactDistance) / 1.5)) + (Towards.Perpendicular() * (OrbitSign * 0.7 * Closeness));
	FSimVector Desired = (-Towards * Flee) + (Orbit * Circle) + (Approach * Attack);
	Desired = AvoidWalls(Npc.Position, Desired, OrbitSign);

	const double Speed = S.NpcMaxSpeed * (S.NpcMinSpeedFraction + ((1.0 - S.NpcMinSpeedFraction) * Urgency));
	const FSimVector Direction = Desired.NormalizedOr(FSimVector()) * FMath::Min(1.0, Desired.Length());
	Npc.Velocity = Follow(Npc.Velocity, Direction * Speed, S.NpcResponsiveness, Dt);
	Npc.Position = KeepInside(Npc.Position + (Npc.Velocity * Dt));
	Npc.Facing = Turn(Npc.Facing, Distance < S.NpcStrikeRange + 1.0 ? Towards : Npc.Velocity, Dt);
}

void FNpcBrainSimulation::MoveOpponent(double Dt)
{
	using namespace NpcSimulationPrivate;
	const FNpcBrainSettings& S = Settings;
	const FSimVector ToNpc = Npc.Position - Opponent.Position;
	const double Distance = ToNpc.Length();

	// The C# switch with "when" guards: the first matching case runs.
	if (OpponentState == ENpcOpponentState::Rest && Time >= RestUntil)
	{
		OpponentState = ENpcOpponentState::Patrol;
	}
	else if (OpponentState == ENpcOpponentState::Rest && FSimVector::Distance(Waypoint, Opponent.Position) < 1.0)
	{
		Waypoint = WaypointAwayFrom(Npc.Position);
	}
	else if (OpponentState == ENpcOpponentState::Patrol && Distance < S.DetectRadius)
	{
		OpponentState = ENpcOpponentState::Chase;
		BeyondLoseRadiusTime = 0.0;
		ChaseStartTime = Time;
	}
	else if (OpponentState == ENpcOpponentState::Patrol && FSimVector::Distance(Waypoint, Opponent.Position) < 1.0)
	{
		Waypoint = RandomPoint(0.7);
	}
	else if (OpponentState == ENpcOpponentState::Chase)
	{
		// The opponent gives up when the NPC gets away, or when it has not landed a hit for a while.
		BeyondLoseRadiusTime = Distance > S.LoseRadius ? BeyondLoseRadiusTime + Dt : 0.0;
		if (BeyondLoseRadiusTime >= S.LoseTime || Time - FMath::Max(LastHurtTime, ChaseStartTime) >= S.GiveUpTime)
		{
			OpponentState = ENpcOpponentState::Rest;
			RestUntil = Time + S.RestTime;
			Waypoint = WaypointAwayFrom(Npc.Position);
		}
	}

	FSimVector Desired;
	double Speed = 0.0;
	if (OpponentState == ENpcOpponentState::Chase)
	{
		Desired = ToNpc.NormalizedOr(Opponent.Facing) * Clamp01((Distance - S.ContactDistance) / 1.0);
		Speed = (S.ChaseSpeed + (S.ChaseSpeedPerStrength * Threat / 100.0)) * (1.0 - (S.ChaseFatigue * (1.0 - Stamina)));
	}
	else
	{
		Desired = (Waypoint - Opponent.Position).NormalizedOr(Opponent.Facing);
		Speed = S.PatrolSpeed;
	}

	Desired = AvoidWalls(Opponent.Position, Desired, 1.0);
	const FSimVector Direction = Desired.NormalizedOr(FSimVector()) * FMath::Min(1.0, Desired.Length());
	Opponent.Velocity = Follow(Opponent.Velocity, Direction * Speed, S.OpponentResponsiveness, Dt);

	// Running drains stamina and walking or standing restores it, so long chases slow the opponent down.
	const bool bRunning = Opponent.Velocity.Length() > S.PatrolSpeed + 0.2;
	Stamina = Clamp01(Stamina + ((bRunning ? -1.0 : 0.5) * Dt / S.ChaseEndurance));
	Opponent.Position = KeepInside(Opponent.Position + (Opponent.Velocity * Dt));
	Opponent.Facing = Turn(Opponent.Facing, Distance < S.OpponentHitRange + 1.0 ? ToNpc : Opponent.Velocity, Dt);
}

void FNpcBrainSimulation::Fight(double Dt)
{
	using namespace NpcSimulationPrivate;
	const FNpcBrainSettings& S = Settings;
	const double Distance = GetDistance();
	if (Distance <= S.OpponentHitRange)
	{
		NpcHealth -= (S.OpponentDamage + (S.OpponentDamagePerStrength * Threat / 100.0)) * Dt;
		LastHurtTime = Time;
		bNpcHurtThisStep = true;
	}

	if (Distance <= S.NpcStrikeRange && Aggression > S.StrikeAggression)
	{
		const double Force = (Aggression - S.StrikeAggression) / (100.0 - S.StrikeAggression);
		Bruise = FMath::Min(S.MaxBruise, Bruise + (S.NpcDamage * Force * Dt));
		LastStruckTime = Time;
	}

	if (Time - LastHurtTime >= S.RegenerationDelay)
	{
		const double Rate = Distance >= S.SafeDistance ? 1.0 : S.NearRegenerationFactor;
		NpcHealth += S.RegenerationRate * Rate * Dt;
	}

	if (Time - LastStruckTime >= 1.0)
	{
		Bruise *= std::exp(-Dt / S.BruiseRecoveryTime);
	}

	if (NpcHealth <= 0.0 && bNpcHurtThisStep)
	{
		++Downs;
	}

	NpcHealth = Clamp(NpcHealth, 0.0, 100.0);
	Threat = Clamp(BaseStrength(Time + Dt) - Bruise, 0.0, 100.0);
}

void FNpcBrainSimulation::Separate()
{
	const FSimVector Offset = Npc.Position - Opponent.Position;
	const double Distance = Offset.Length();
	const double Minimum = Settings.ContactDistance;
	if (Distance >= Minimum)
	{
		return;
	}

	const FSimVector Normal = Offset.NormalizedOr(Npc.Facing.Perpendicular());
	const FSimVector Push = Normal * (0.5 * (Minimum - Distance));
	Npc.Position = KeepInside(Npc.Position + Push);
	Opponent.Position = KeepInside(Opponent.Position - Push);
}

void FNpcBrainSimulation::UpdateOrbitDirection(const FSimVector& Towards, double Dt)
{
	using namespace NpcSimulationPrivate;
	OrbitFlipCooldown -= Dt;
	const FSimVector Position = Npc.Position;
	const double Radius = Position.Length();
	if (OrbitFlipCooldown > 0.0 || Radius < 1e-6)
	{
		return;
	}

	const FSimVector Outward = Position / Radius;
	const double Edge = SmoothStep(Settings.ArenaRadius - Settings.WallMargin, Settings.ArenaRadius, Radius);
	if (Edge > 0.5 && FSimVector::Dot(Towards.Perpendicular() * OrbitSign, Outward) > 0.25)
	{
		OrbitSign = -OrbitSign;
		OrbitFlipCooldown = 2.5;
	}
}

FSimVector FNpcBrainSimulation::AvoidWalls(const FSimVector& Position, FSimVector Desired, double SlideSign) const
{
	using namespace NpcSimulationPrivate;
	const double Radius = Position.Length();
	if (Radius < 1e-6)
	{
		return Desired;
	}

	const FSimVector Outward = Position / Radius;
	const double Edge = SmoothStep(Settings.ArenaRadius - Settings.WallMargin, Settings.ArenaRadius, Radius);
	if (Edge <= 0.0)
	{
		return Desired;
	}

	const double Into = FSimVector::Dot(Desired, Outward);
	if (Into > 0.0)
	{
		Desired -= Outward * (Into * Edge);
	}

	// Slide along the wall in the direction the steering already leans to (away from a cornering opponent).
	const FSimVector Tangent = Outward.Perpendicular();
	const double Along = FSimVector::Dot(Desired, Tangent);
	const double SlideDirection = std::fabs(Along) > 0.05 ? Sign(Along) : SlideSign;
	const double Length = Desired.Length();
	if (Length < 0.6)
	{
		Desired += Tangent * (SlideDirection * (0.6 - Length) * Edge);
	}

	return Desired - (Outward * (0.6 * Edge * Edge));
}

FSimVector FNpcBrainSimulation::KeepInside(const FSimVector& Position) const
{
	const double Limit = Settings.ArenaRadius - 0.4;
	const double Radius = Position.Length();
	return Radius > Limit ? Position * (Limit / Radius) : Position;
}

double FNpcBrainSimulation::BaseStrength(double At) const
{
	using namespace NpcSimulationPrivate;
	return Settings.StrengthBaseline + (Settings.StrengthSwing * std::sin((TwoPi * At / Settings.StrengthPeriod) + StrengthPhase));
}

FSimVector FNpcBrainSimulation::RandomPoint(double Fraction)
{
	using namespace NpcSimulationPrivate;
	const double Angle = Random.Range(0.0, TwoPi);
	const double Radius = Settings.ArenaRadius * Fraction * std::sqrt(Random.NextDouble());
	return FSimVector::FromAngle(Angle) * Radius;
}

FSimVector FNpcBrainSimulation::WaypointAwayFrom(const FSimVector& Point)
{
	FSimVector Best = RandomPoint(0.7);
	for (int32 Index = 0; Index < 3; ++Index)
	{
		const FSimVector Candidate = RandomPoint(0.7);
		if (FSimVector::Distance(Candidate, Point) > FSimVector::Distance(Best, Point))
		{
			Best = Candidate;
		}
	}

	return Best;
}
