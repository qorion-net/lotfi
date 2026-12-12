// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi

#include "SelfCheck.h"

#include "BrainDecisionMaker.h"
#include "DemoConformance.h"
#include "HAL/PlatformMisc.h"
#include "LotfiBrainComponent.h"
#include "LotfiSystem.h"
#include "Misc/CommandLine.h"
#include "Misc/FileHelper.h"
#include "Misc/Parse.h"
#include "Misc/Paths.h"
#include "NpcSimulation.h"
#include "UObject/Package.h"
#include "UObject/StrongObjectPtr.h"

#include <cmath>

namespace DemoSelfCheck
{
const TCHAR* const Suites[] = {
	TEXT("lotfi-unity-npc-brain"),
	TEXT("fl-npc-brain"),
	TEXT("fl-thermostat"),
	TEXT("lotfi-smooth-auto"),
	TEXT("lotfi-edge-cases"),
	TEXT("lotfi-lukasiewicz"),
	TEXT("lotfi-fan-ops-d-auto"),
	TEXT("lotfi-sugeno-linear"),
	TEXT("lotfi-tsukamoto-smooth"),
};

const int32 SuiteCount = UE_ARRAY_COUNT(Suites);

namespace
{
/** The NPC table of unreal/README.md: inputs and the C++ core's outputs (standalone MSVC /fp:precise build, %.17g). */
struct FTableRow
{
	double Health;
	double Distance;
	double Threat;
	double Aggression;
	double Urgency;
};

const FTableRow NpcTable[] = {
	{90.0, 20.0, 30.0, 85.303030303030297, 0.5},
	{50.0, 5.0, 85.0, 15.555555555555554, 0.84444444444444444},
	{85.0, 25.0, 85.0, 50.0, 0.43248587570621472},
};

uint64 Bits(double Value)
{
	uint64 Result = 0;
	FMemory::Memcpy(&Result, &Value, sizeof(Result));
	return Result;
}

FString Hex(double Value)
{
	return FString::Printf(TEXT("%016llx"), static_cast<unsigned long long>(Bits(Value)));
}

/** FNV-1a over the bits of every recorded value: one number that changes when any step changes. */
struct FHash
{
	uint64 State = 14695981039346656037ULL;

	void Add(double Value)
	{
		const uint64 Word = Bits(Value);
		for (int32 Byte = 0; Byte < 8; ++Byte)
		{
			State ^= (Word >> (8 * Byte)) & 0xFF;
			State *= 1099511628211ULL;
		}
	}
};

/** Within a relative tolerance of 1e-12, as the lotfi-* golden suites. */
bool Near(double Expected, double Actual)
{
	return std::fabs(Expected - Actual) <= 1e-12 * FMath::Max(1.0, std::fabs(Expected));
}

const TCHAR* BuildDescription()
{
#if UE_BUILD_SHIPPING
	return TEXT("Shipping");
#elif UE_BUILD_TEST
	return TEXT("Test");
#elif UE_BUILD_DEVELOPMENT
	return TEXT("Development");
#else
	return TEXT("Debug");
#endif
}
}

FString DataDirectory()
{
	return FPaths::Combine(FPaths::ProjectDir(), TEXT("Data"));
}

FString BrainPath()
{
	return FPaths::Combine(DataDirectory(), TEXT("npc-brain.fll"));
}

bool Run(FString& OutReport)
{
	TArray<FString> Lines;
	TArray<FString> Problems;
	Lines.Add(TEXT("# Lotfi demo self-check. Lines starting with '#' describe the build and are not compared; values are IEEE 754 bits."));
	Lines.Add(FString::Printf(TEXT("# build: %s, %s"), BuildDescription(), WITH_EDITOR ? TEXT("editor") : TEXT("game")));

	// 1. The brain, from the staged text file.
	FString BrainText;
	FString Error;
	TStrongObjectPtr<ULotfiSystem> Brain;
	if (FFileHelper::LoadFileToString(BrainText, *BrainPath()))
	{
		Brain.Reset(ULotfiSystem::CreateFromString(BrainText, ELotfiIntegration::FromFile, Error));
	}
	else
	{
		Error = FString::Printf(TEXT("cannot read %s"), *BrainPath());
	}

	Lines.Add(FString::Printf(TEXT("brain Data/npc-brain.fll %s"), Brain.IsValid() ? TEXT("compiled") : TEXT("FAILED")));
	if (!Brain.IsValid())
	{
		Problems.Add(FString::Printf(TEXT("The NPC brain does not load: %s"), *Error));
	}

	// 2. The golden subset, through ULotfiSystem.
	FDemoConformance Conformance{FString()};
	const FString SelfCheckDirectory = FPaths::Combine(DataDirectory(), TEXT("SelfCheck"));
	for (int32 Index = 0; Index < SuiteCount; ++Index)
	{
		const FString SuitePath = FPaths::Combine(SelfCheckDirectory, TEXT("golden"), FString(Suites[Index]) + TEXT(".json"));
		const FDemoSuiteResult Result = Conformance.Replay(SuitePath, [&SelfCheckDirectory](const FString& ModelPath)
		{
			// The showcase brain's golden points into the Unity sample; the staged copy is Data/npc-brain.fll.
			return ModelPath.StartsWith(TEXT("../")) && ModelPath.EndsWith(TEXT("/npc-brain.fll")) ? BrainPath() : FPaths::Combine(SelfCheckDirectory, ModelPath);
		});

		Lines.Add(FString::Printf(TEXT("suite %s mode=%s cases=%d values=%d passed=%d failed=%d excluded=%d skipped=%s"), *Result.Suite, *Result.Mode, Result.Cases,
			Result.Values, Result.Passed, Result.Failed, Result.Excluded, Result.Skipped.IsEmpty() ? TEXT("no") : *Result.Skipped));
		Lines.Add(FString::Printf(TEXT("# %s max |expected - actual| %.3g%s"), *Result.Suite, Result.Worst, Result.bRelative ? TEXT(" (relative tolerance)") : TEXT("")));
		for (int32 Value = 0; Value < Result.Actual.Num(); ++Value)
		{
			Lines.Add(FString::Printf(TEXT("v %s %d %s"), *Result.Suite, Value, *Hex(Result.Actual[Value])));
		}

		if (!Result.Skipped.IsEmpty() || Result.Values == 0)
		{
			Problems.Add(FString::Printf(TEXT("Suite %s was not replayed: %s"), *Result.Suite, *Result.Skipped));
		}
	}

	Problems.Append(Conformance.GetProblems());

	// 3. The README's NPC table, and 4. the simulation, through the Lotfi Brain component.
	TStrongObjectPtr<ULotfiBrainComponent> Component(NewObject<ULotfiBrainComponent>(GetTransientPackage()));
	Component->System = Brain.Get();
	FBrainDecisionMaker DecisionMaker(Component.Get());
	for (int32 Row = 0; Row < UE_ARRAY_COUNT(NpcTable); ++Row)
	{
		const FTableRow& Expected = NpcTable[Row];
		double Aggression = 0.0;
		double Urgency = 0.0;
		DecisionMaker.Decide(Expected.Health, Expected.Distance, Expected.Threat, Aggression, Urgency);
		Lines.Add(FString::Printf(TEXT("table %d %s %s"), Row + 1, *Hex(Aggression), *Hex(Urgency)));
		if (!Near(Expected.Aggression, Aggression) || !Near(Expected.Urgency, Urgency))
		{
			Problems.Add(FString::Printf(TEXT("NPC table row %d: aggression %.17g, urgency %.17g; expected %.17g, %.17g"), Row + 1, Aggression, Urgency,
				Expected.Aggression, Expected.Urgency));
		}
	}

	FNpcBrainSimulation Simulation(DecisionMaker, SimulationSeed);
	FHash Hash;
	double FleeSeconds = 0.0;
	double CircleSeconds = 0.0;
	double AttackSeconds = 0.0;
	bool bFinite = true;
	for (int32 Step = 1; Step <= SimulationSteps; ++Step)
	{
		Simulation.Step();
		const double State[] = {Simulation.GetNpc().Position.X, Simulation.GetNpc().Position.Y, Simulation.GetOpponent().Position.X,
			Simulation.GetOpponent().Position.Y, Simulation.GetNpcHealth(), Simulation.GetThreat(), Simulation.GetAggression(), Simulation.GetUrgency()};
		FString Line = FString::Printf(TEXT("s %d"), Step);
		for (const double Value : State)
		{
			Hash.Add(Value);
			bFinite &= std::isfinite(Value);
			Line += TEXT(" ") + Hex(Value);
		}

		if (Step % 15 == 0)
		{
			Lines.Add(Line);
		}

		const double Seconds = Simulation.GetSettings().TimeStep;
		const double Aggression = Simulation.GetAggression();
		const ENpcBehaviour Behaviour = ClassifyBehaviour(Aggression);
		(Behaviour == ENpcBehaviour::Flee ? FleeSeconds : Behaviour == ENpcBehaviour::Attack ? AttackSeconds : CircleSeconds) += Seconds;
	}

	Lines.Add(FString::Printf(TEXT("sim seed=%d steps=%d hash=%016llx failures=%d downs=%d"), SimulationSeed, SimulationSteps,
		static_cast<unsigned long long>(Hash.State), DecisionMaker.GetFailures(), Simulation.GetDowns()));
	Lines.Add(FString::Printf(TEXT("# sim seconds: attack %.2f, circle %.2f, flee %.2f"), AttackSeconds, CircleSeconds, FleeSeconds));
	if (DecisionMaker.GetFailures() > 0 || !bFinite)
	{
		Problems.Add(FString::Printf(TEXT("The simulation had %d failed evaluations%s."), DecisionMaker.GetFailures(), bFinite ? TEXT("") : TEXT(" and non-finite values")));
	}

	if (AttackSeconds < 1.0 || CircleSeconds < 1.0 || FleeSeconds < 1.0)
	{
		Problems.Add(TEXT("The simulation did not attack, circle and flee for at least a second each."));
	}

	for (const FString& Problem : Problems)
	{
		Lines.Add(TEXT("problem ") + Problem.Replace(TEXT("\n"), TEXT(" | ")));
	}

	const bool bPassed = Problems.IsEmpty();
	Lines.Add(bPassed ? TEXT("result pass") : TEXT("result fail"));
	OutReport = FString::Join(Lines, TEXT("\n")) + TEXT("\n");
	return bPassed;
}

void RunFromCommandLine()
{
	FString ResultPath;
	if (!FParse::Value(FCommandLine::Get(), TEXT("-LotfiSelfCheck="), ResultPath) || ResultPath.IsEmpty())
	{
		return;
	}

	FString Report;
	const bool bPassed = Run(Report);
	const bool bWritten = FFileHelper::SaveStringToFile(Report, *ResultPath, FFileHelper::EEncodingOptions::ForceUTF8WithoutBOM);

	// Exit before the engine creates a window or loads a map: the check needs neither.
	FPlatformMisc::RequestExitWithStatus(true, bPassed && bWritten ? 0 : 1);
}
}
