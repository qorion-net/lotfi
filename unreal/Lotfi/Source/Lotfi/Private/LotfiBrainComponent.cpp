// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi

#include "LotfiBrainComponent.h"

#include "GameFramework/Actor.h"
#include "LotfiConversion.h"
#include "LotfiCore.h"
#include "LotfiLog.h"
#include "LotfiSystem.h"

ULotfiBrainComponent::ULotfiBrainComponent()
{
	PrimaryComponentTick.bCanEverTick = false;
}

bool ULotfiBrainComponent::SetInput(FName Name, double Value)
{
	if (!Bind())
	{
		return false;
	}

	const int32 Index = InputNames.IndexOfByKey(Name);
	if (!Inputs.IsValidIndex(Index))
	{
		Fail(FString::Printf(TEXT("Unknown input '%s' in %s."), *Name.ToString(), *GetNameSafe(System)));
		return false;
	}

	Inputs[Index] = Value;
	InputIsSet[Index] = true;
	return true;
}

bool ULotfiBrainComponent::Evaluate()
{
	if (!Bind() || !CheckInputsSet())
	{
		return false;
	}

	if (!Engine->evaluate(Inputs.GetData(), static_cast<std::size_t>(Inputs.Num()), Outputs.GetData(), static_cast<std::size_t>(Outputs.Num()), *Workspace))
	{
		Fail(TEXT("An input is outside its range and its policy is 'out-of-range Throw'."));
		return false;
	}

	LastError.Reset();
	return true;
}

double ULotfiBrainComponent::GetOutput(FName Name) const
{
	// Names and values belong to the engine bound by the last SetInput or Evaluate, even if the asset changed since.
	const int32 Index = OutputNames.IndexOfByKey(Name);
	if (!Outputs.IsValidIndex(Index))
	{
		Fail(FString::Printf(TEXT("Unknown output '%s' (or no system has been evaluated yet)."), *Name.ToString()));
		return 0.0;
	}

	return Outputs[Index];
}

FString ULotfiBrainComponent::GetLastError() const
{
	return LastError;
}

bool ULotfiBrainComponent::Explain(FLotfiExplanation& OutExplanation)
{
	OutExplanation = FLotfiExplanation();
	if (!Bind() || !CheckInputsSet())
	{
		return false;
	}

	if (!LotfiConversion::Explain(*Engine, Inputs, OutExplanation))
	{
		Fail(TEXT("An input is outside its range and its policy is 'out-of-range Throw'."));
		return false;
	}

	return true;
}

bool ULotfiBrainComponent::CheckInputsSet() const
{
	for (int32 Index = 0; Index < InputIsSet.Num(); ++Index)
	{
		if (!InputIsSet[Index])
		{
			Fail(FString::Printf(TEXT("Input '%s' has no value; call SetInput for every input before Evaluate."), *InputNames[Index].ToString()));
			return false;
		}
	}

	return true;
}

bool ULotfiBrainComponent::Bind()
{
	if (System == nullptr)
	{
		Fail(TEXT("No Lotfi system is assigned."));
		return false;
	}

	const TSharedPtr<const lotfi::fuzzy_system, ESPMode::ThreadSafe> Current = System->GetEngine();
	if (!Current.IsValid())
	{
		Fail(System->GetLastError());
		return false;
	}

	if (Current != Engine)
	{
		Engine = Current;
		Workspace = MakeShared<lotfi::workspace, ESPMode::ThreadSafe>(Engine->create_workspace());
		LotfiConversion::GetVariableNames(*Engine, false, InputNames);
		LotfiConversion::GetVariableNames(*Engine, true, OutputNames);
		Inputs.Init(0.0, InputNames.Num());
		InputIsSet.Init(false, InputNames.Num());
		Outputs.Init(0.0, OutputNames.Num());
	}

	return true;
}

void ULotfiBrainComponent::Fail(const FString& Message) const
{
	LastError = Message;

	// Logged when it first appears, not on every call: see ULotfiSystem::FailLocked.
	if (LastLoggedError != Message)
	{
		LastLoggedError = Message;
		UE_LOG(LogLotfi, Warning, TEXT("%s (%s): %s"), *GetNameSafe(GetOwner()), *GetName(), *Message);
	}
}
