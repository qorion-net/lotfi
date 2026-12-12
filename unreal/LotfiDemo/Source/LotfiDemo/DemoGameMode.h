// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi

#pragma once

#include "CoreMinimal.h"
#include "BrainDecisionMaker.h"
#include "DemoAgent.h"
#include "DemoCapture.h"
#include "GameFramework/GameModeBase.h"
#include "LotfiTypes.h"
#include "NpcSimulation.h"
#include "Templates/UniquePtr.h"

#include "DemoGameMode.generated.h"

class ULotfiBrainComponent;
class ULotfiSystem;

/**
 * The NPC demo: builds a studio scene on the engine's empty map, loads the NPC brain from Data/npc-brain.fll at run
 * time, and runs the arena simulation with every decision made by the NPC's Lotfi Brain component.
 *
 * Command line: -LotfiSeed=<n> (default 3); -LotfiCapture=<folder> writes PNG frames at a fixed 30 frames per second
 * (-LotfiCaptureStart=<seconds of simulation to skip>, -LotfiCaptureSeconds=<length>) and quits.
 */
UCLASS(NotBlueprintable)
class ALotfiDemoGameMode : public AGameModeBase
{
	GENERATED_BODY()

public:
	ALotfiDemoGameMode();
	virtual ~ALotfiDemoGameMode() override;

	virtual void BeginPlay() override;
	virtual void EndPlay(const EEndPlayReason::Type EndPlayReason) override;
	virtual void Tick(float DeltaSeconds) override;

	/** The running simulation (null when the brain did not load). */
	const FNpcBrainSimulation* GetSimulation() const { return Simulation.Get(); }

	/** The NPC's brain component. */
	ULotfiBrainComponent* GetBrain() const { return Brain; }

	/** The brain's variables with their term curves, read once at start. */
	const TArray<FLotfiVariable>& GetInputVariables() const { return InputVariables; }
	const TArray<FLotfiVariable>& GetOutputVariables() const { return OutputVariables; }

	/** The distances (metres) where one distance term takes over from the next: the rings around the opponent. */
	const TArray<double>& GetDistanceBoundaries() const { return DistanceBoundaries; }

	/** The NPC and the opponent (null before BeginPlay). */
	ALotfiDemoAgent* GetNpc() const { return Npc; }
	ALotfiDemoAgent* GetOpponent() const { return Opponent; }

	/** Why the demo cannot run (empty when it runs). */
	const FString& GetProblem() const { return Problem; }

	/** The behaviour word for an aggression value: flee, circle or attack. */
	static const TCHAR* DescribeBehaviour(double Aggression);

private:
	void BuildScene();
	void SpawnAgents();
	void PlaceAgents(double Alpha);

	/** Appends the agents' current positions to their trails and drops what is older than LotfiDemoLook::TrailSeconds. */
	void RecordTrails();

	/** A point of a trail: simulated time and position in metres. */
	struct FTrailPoint
	{
		double Time = 0.0;
		FVector2D Position = FVector2D::ZeroVector;
	};

	UPROPERTY()
	FLotfiDemoAssets Assets;

	UPROPERTY()
	TObjectPtr<ULotfiSystem> BrainModel;

	UPROPERTY()
	TObjectPtr<ULotfiBrainComponent> Brain;

	UPROPERTY()
	TObjectPtr<ALotfiDemoAgent> Npc;

	UPROPERTY()
	TObjectPtr<ALotfiDemoAgent> Opponent;

	TUniquePtr<FBrainDecisionMaker> DecisionMaker;
	TUniquePtr<FNpcBrainSimulation> Simulation;
	TUniquePtr<FDemoCapture> Capture;
	TArray<FLotfiVariable> InputVariables;
	TArray<FLotfiVariable> OutputVariables;
	TArray<double> DistanceBoundaries;
	TArray<FTrailPoint> NpcTrail;
	TArray<FTrailPoint> OpponentTrail;
	FString Problem;
};
