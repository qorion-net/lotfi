// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi

#pragma once

#include "CoreMinimal.h"
#include "NpcSimulation.h"
#include "UObject/WeakObjectPtr.h"

class ULotfiBrainComponent;

/**
 * The simulation's decision maker backed by the plugin's Lotfi Brain component - the API a game would use: SetInput for
 * health, distance and threat, Evaluate, GetOutput for aggression and urgency. When an evaluation fails the outputs
 * are NaN, which the simulation replaces by "cautious, medium speed" (50 and 0.5).
 */
class LOTFIDEMOSIMULATION_API FBrainDecisionMaker final : public INpcDecisionMaker
{
public:
	explicit FBrainDecisionMaker(ULotfiBrainComponent* InBrain);

	virtual void Decide(double Health, double Distance, double Threat, double& OutAggression, double& OutUrgency) override;

	/** How many evaluations failed (0 for a brain that matches the sample's variables). */
	int32 GetFailures() const { return Failures; }

	/** The variable names of npc-brain.fll. */
	static const FName Health;
	static const FName Distance;
	static const FName Threat;
	static const FName Aggression;
	static const FName Urgency;

private:
	TWeakObjectPtr<ULotfiBrainComponent> Brain;
	int32 Failures = 0;
};
