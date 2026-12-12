// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi

#pragma once

#include "CoreMinimal.h"
#include "Components/ActorComponent.h"
#include "LotfiTypes.h"
#include "Templates/SharedPointer.h"

#include "LotfiBrainComponent.generated.h"

class ULotfiSystem;

namespace lotfi
{
class fuzzy_system;
class workspace;
}

/**
 * Gives an actor a fuzzy "brain" for Blueprint: assign a Lotfi system, call SetInput for every input variable, call
 * Evaluate, then read results with GetOutput. Values persist between evaluations, so only changed inputs need to be
 * set again. Use it from the game thread.
 */
UCLASS(ClassGroup = (AI), meta = (BlueprintSpawnableComponent, DisplayName = "Lotfi Brain"))
class LOTFI_API ULotfiBrainComponent : public UActorComponent
{
	GENERATED_BODY()

public:
	ULotfiBrainComponent();

	/** The fuzzy system to evaluate. */
	UPROPERTY(EditAnywhere, BlueprintReadWrite, Category = "Lotfi")
	TObjectPtr<ULotfiSystem> System;

	/** Sets the value of an input variable for the next Evaluate. Returns false (see GetLastError) for an unknown name. */
	UFUNCTION(BlueprintCallable, Category = "Lotfi")
	bool SetInput(FName Name, double Value);

	/** Evaluates the system with the current inputs. Returns false (see GetLastError) when it cannot. */
	UFUNCTION(BlueprintCallable, Category = "Lotfi")
	bool Evaluate();

	/**
	 * The value of an output variable after the last successful Evaluate (0 before; NaN when no rule fired and the
	 * output's default is NaN). Logs a warning and returns 0 for an unknown name.
	 */
	UFUNCTION(BlueprintPure, Category = "Lotfi")
	double GetOutput(FName Name) const;

	/** The last error (unknown name, missing input, invalid model); empty when there is none. */
	UFUNCTION(BlueprintPure, Category = "Lotfi")
	FString GetLastError() const;

	/**
	 * Explains what Evaluate computes for the current inputs, step by step (see ULotfiSystem::Explain); the outputs read
	 * by GetOutput do not change. Returns false (see GetLastError) when Evaluate would. Allocates; meant for debugging
	 * views.
	 */
	UFUNCTION(BlueprintCallable, Category = "Lotfi")
	bool Explain(FLotfiExplanation& OutExplanation);

private:
	/** Follows the assigned system's engine, resizing the value arrays and names when it changes. */
	bool Bind();

	/** Whether every input has a value; records the error otherwise. */
	bool CheckInputsSet() const;

	void Fail(const FString& Message) const;

	/** The bound engine; the names and values below always belong to it. */
	TSharedPtr<const lotfi::fuzzy_system, ESPMode::ThreadSafe> Engine;
	TSharedPtr<lotfi::workspace, ESPMode::ThreadSafe> Workspace;
	TArray<FName> InputNames;
	TArray<FName> OutputNames;
	TArray<double> Inputs;
	TArray<bool> InputIsSet;
	TArray<double> Outputs;
	mutable FString LastError;
	mutable FString LastLoggedError;
};
