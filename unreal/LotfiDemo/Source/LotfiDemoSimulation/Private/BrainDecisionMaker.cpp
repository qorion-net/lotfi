// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi

#include "BrainDecisionMaker.h"

#include "LotfiBrainComponent.h"

#include <limits>

const FName FBrainDecisionMaker::Health(TEXT("health"));
const FName FBrainDecisionMaker::Distance(TEXT("distance"));
const FName FBrainDecisionMaker::Threat(TEXT("threat"));
const FName FBrainDecisionMaker::Aggression(TEXT("aggression"));
const FName FBrainDecisionMaker::Urgency(TEXT("urgency"));

FBrainDecisionMaker::FBrainDecisionMaker(ULotfiBrainComponent* InBrain)
	: Brain(InBrain)
{
}

void FBrainDecisionMaker::Decide(double InHealth, double InDistance, double InThreat, double& OutAggression, double& OutUrgency)
{
	ULotfiBrainComponent* Component = Brain.Get();
	if (Component != nullptr && Component->SetInput(Health, InHealth) && Component->SetInput(Distance, InDistance) && Component->SetInput(Threat, InThreat)
		&& Component->Evaluate())
	{
		OutAggression = Component->GetOutput(Aggression);
		OutUrgency = Component->GetOutput(Urgency);
		return;
	}

	++Failures;
	OutAggression = std::numeric_limits<double>::quiet_NaN();
	OutUrgency = std::numeric_limits<double>::quiet_NaN();
}
