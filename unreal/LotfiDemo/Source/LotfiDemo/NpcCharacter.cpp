// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi
//
// The C++ example of unreal/README.md, compiled (see NpcCharacter.h). Keep it identical to the README below this comment.

#include "NpcCharacter.h"

#include "LotfiSystem.h"

bool ANpcCharacter::Decide(double Health, double DistanceToOpponent, double Threat, double& OutAggression, double& OutUrgency)
{
	if (Brain == nullptr)
	{
		return false;
	}

	if (AggressionIndex == INDEX_NONE)
	{
		HealthIndex = Brain->FindInputIndex(TEXT("health"));
		DistanceIndex = Brain->FindInputIndex(TEXT("distance"));
		ThreatIndex = Brain->FindInputIndex(TEXT("threat"));
		AggressionIndex = Brain->FindOutputIndex(TEXT("aggression"));
		UrgencyIndex = Brain->FindOutputIndex(TEXT("urgency"));
		if (HealthIndex == INDEX_NONE || DistanceIndex == INDEX_NONE || ThreatIndex == INDEX_NONE || AggressionIndex == INDEX_NONE
			|| UrgencyIndex == INDEX_NONE)
		{
			UE_LOG(LogTemp, Error, TEXT("The NPC brain does not match: %s"), *Brain->GetLastError());
			AggressionIndex = INDEX_NONE;
			return false;
		}
	}

	double Inputs[3];
	Inputs[HealthIndex] = Health;
	Inputs[DistanceIndex] = DistanceToOpponent;
	Inputs[ThreatIndex] = Threat;
	double Outputs[2];
	if (!Brain->EvaluateIndexed(MakeArrayView(Inputs), MakeArrayView(Outputs)))
	{
		return false;
	}

	OutAggression = Outputs[AggressionIndex];
	OutUrgency = Outputs[UrgencyIndex];
	return true;
}
