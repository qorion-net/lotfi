// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi
//
// The C++ example of unreal/README.md ("C++ example: the NPC brain"), compiled here so that the documentation cannot
// drift from code that builds; LotfiDemo.Readme.CppExample runs it. Keep the two identical below this comment.

#pragma once

#include "CoreMinimal.h"
#include "GameFramework/Character.h"
#include "NpcCharacter.generated.h"

class ULotfiSystem;

UCLASS()
class ANpcCharacter : public ACharacter
{
	GENERATED_BODY()

public:
	/** The imported npc-brain.fll asset. */
	UPROPERTY(EditAnywhere, Category = "AI")
	TObjectPtr<ULotfiSystem> Brain;

	/** Aggression from 0 (flee) to 100 (attack) and urgency from 0 (stroll) to 1 (sprint); false when the brain is unusable. */
	bool Decide(double Health, double DistanceToOpponent, double Threat, double& OutAggression, double& OutUrgency);

private:
	int32 HealthIndex = INDEX_NONE;
	int32 DistanceIndex = INDEX_NONE;
	int32 ThreatIndex = INDEX_NONE;
	int32 AggressionIndex = INDEX_NONE;
	int32 UrgencyIndex = INDEX_NONE;
};
