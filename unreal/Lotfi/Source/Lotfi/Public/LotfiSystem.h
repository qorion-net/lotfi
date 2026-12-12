// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi

#pragma once

#include "CoreMinimal.h"
#include "Containers/ArrayView.h"
#include "Engine/DataAsset.h"
#include "HAL/CriticalSection.h"
#include "LotfiTypes.h"
#include "Templates/SharedPointer.h"

#include "LotfiSystem.generated.h"

class UAssetImportData;

namespace lotfi
{
class fuzzy_system;
class workspace;
}

/** How the integral (Mamdani) defuzzifiers of a model integrate the aggregated output set. */
UENUM(BlueprintType)
enum class ELotfiIntegration : uint8
{
	/** As the file says: FuzzyLite-compatible midpoint sampling ("defuzzifier: Centroid 100"), unless a Lotfi directive in the file overrides it. */
	FromFile UMETA(DisplayName = "From File"),

	/** Exact whenever possible, otherwise a fine approximation (the default of the Lotfi C# library). */
	Automatic,

	/** Exact piecewise-linear integration only; compiling fails when the model is not exactly integrable. */
	Exact,
};

/**
 * A fuzzy inference system defined in the FuzzyLite Language (.fll). Import a .fll file into the Content Browser, or
 * create one at run time with CreateFromString. The model is compiled lazily on first use into an immutable engine
 * that gives the same numbers as the Lotfi .NET and Unity packages.
 *
 * Blueprint: Evaluate (by variable names). C++: FindInputIndex / FindOutputIndex once, then EvaluateIndexed, or
 * GetEngine for lock-free evaluation with one lotfi::workspace per thread.
 */
UCLASS(BlueprintType)
class LOTFI_API ULotfiSystem : public UDataAsset
{
	GENERATED_BODY()

public:
	/** The model in the FuzzyLite Language. */
	UPROPERTY(EditAnywhere, BlueprintReadOnly, Category = "Lotfi", meta = (MultiLine = true))
	FString Source;

	/** How integral defuzzifiers integrate; From File reproduces FuzzyLite, Automatic gives exact results. */
	UPROPERTY(EditAnywhere, BlueprintReadOnly, Category = "Lotfi")
	ELotfiIntegration Integration = ELotfiIntegration::FromFile;

#if WITH_EDITORONLY_DATA
	/** The .fll file the asset was imported from (used to reimport). */
	UPROPERTY(VisibleAnywhere, Instanced, Category = "Import Settings")
	TObjectPtr<UAssetImportData> AssetImportData;
#endif

	/**
	 * Creates a system from .fll text at run time. Returns null and sets Error when the model is invalid. Keep a
	 * reference to the result (for example in a variable) so that it is not garbage collected.
	 */
	UFUNCTION(BlueprintCallable, Category = "Lotfi", meta = (DisplayName = "Create Lotfi System From String"))
	static ULotfiSystem* CreateFromString(const FString& FllSource, ELotfiIntegration IntegrationMode, FString& Error);

	/** Replaces the model text and compiles it. Returns false (see GetLastError) when the model is invalid. */
	UFUNCTION(BlueprintCallable, Category = "Lotfi")
	bool SetSource(const FString& NewSource);

	/** Compiles the model again (after changing Source or Integration). Returns false when it is invalid. */
	UFUNCTION(BlueprintCallable, Category = "Lotfi")
	bool Compile();

	/** Whether the model compiles (compiles it on first use). */
	UFUNCTION(BlueprintPure, Category = "Lotfi")
	bool IsReady();

	/** The last compile or evaluation error, with its line and column in the model; empty when there is none. */
	UFUNCTION(BlueprintPure, Category = "Lotfi")
	FString GetLastError() const;

	/** The input variable names, in declared order (empty when the model does not compile). */
	UFUNCTION(BlueprintPure, Category = "Lotfi")
	TArray<FName> GetInputNames();

	/** The output variable names, in declared order (empty when the model does not compile). */
	UFUNCTION(BlueprintPure, Category = "Lotfi")
	TArray<FName> GetOutputNames();

	/**
	 * Evaluates the system. Inputs needs a value for every input variable (and no other names); Outputs receives every
	 * output. A NaN output means that no rule fired and the output's default is NaN. Returns false (see GetLastError)
	 * when the model does not compile, an input is missing or unknown, or an input with the policy 'out-of-range Throw'
	 * is outside its range.
	 */
	UFUNCTION(BlueprintCallable, Category = "Lotfi")
	bool Evaluate(const TMap<FName, double>& Inputs, TMap<FName, double>& Outputs);

	/**
	 * Evaluates the system like Evaluate and records every step: the inputs' term degrees, every rule's activation, and
	 * per output the term activations and the aggregated set that was defuzzified. Returns false (see GetLastError)
	 * when Evaluate would. Allocates; meant for debugging views and tools, not for every agent every frame.
	 */
	UFUNCTION(BlueprintCallable, Category = "Lotfi")
	bool Explain(const TMap<FName, double>& Inputs, FLotfiExplanation& OutExplanation);

	/**
	 * The input variables with their ranges and terms, each term with its membership function as a curve for plotting
	 * (empty when the model does not compile). Allocates.
	 */
	UFUNCTION(BlueprintCallable, Category = "Lotfi")
	TArray<FLotfiVariable> GetInputVariables();

	/** The output variables with their ranges and terms, like GetInputVariables (empty when the model does not compile). */
	UFUNCTION(BlueprintCallable, Category = "Lotfi")
	TArray<FLotfiVariable> GetOutputVariables();

	/** Explain with values in declared order (one per input), like EvaluateIndexed. */
	bool ExplainIndexed(TConstArrayView<double> InputValues, FLotfiExplanation& OutExplanation);

	/** The position of an input variable for EvaluateIndexed, or INDEX_NONE (names compare like FName: ignoring case). */
	int32 FindInputIndex(FName Name);

	/** The position of an output variable for EvaluateIndexed, or INDEX_NONE (names compare like FName: ignoring case). */
	int32 FindOutputIndex(FName Name);

	/**
	 * Evaluates the system with values in declared order: InputValues must hold one value per input and OutputValues
	 * room for every output. Thread-safe (calls are serialised by a lock); for parallel evaluation use GetEngine with
	 * one lotfi::workspace per thread. Allocation-free after the first call.
	 */
	bool EvaluateIndexed(TConstArrayView<double> InputValues, TArrayView<double> OutputValues);

	/**
	 * The compiled engine (null when the model does not compile). It is immutable and safe to share across threads. To
	 * call it, include "LotfiCore.h" (which requires FPSemantics = FPSemanticsMode.Precise in your module).
	 */
	TSharedPtr<const lotfi::fuzzy_system, ESPMode::ThreadSafe> GetEngine();

	virtual void PostInitProperties() override;

#if WITH_EDITORONLY_DATA
	/** Publishes the source file of an imported model, which the Content Browser needs to offer Reimport. */
	virtual void GetAssetRegistryTags(FAssetRegistryTagsContext Context) const override;
#endif

#if WITH_EDITOR
	virtual void PostEditChangeProperty(FPropertyChangedEvent& PropertyChangedEvent) override;
#endif

private:
	/** Compiles the model unless that was already attempted; the lock must be held. */
	bool EnsureCompiledLocked();

	/** Forgets the compiled engine; the lock must be held. */
	void InvalidateLocked();

	/** Records and logs an error; the lock must be held. */
	void FailLocked(const FString& Message);

	/** Copies named inputs into InputScratch in declared order; false (with the error recorded) for an unknown or missing name. The lock must be held. */
	bool GatherInputsLocked(const TMap<FName, double>& Inputs);

	mutable FCriticalSection Lock;
	TSharedPtr<const lotfi::fuzzy_system, ESPMode::ThreadSafe> Engine;
	TSharedPtr<lotfi::workspace, ESPMode::ThreadSafe> Workspace;
	TArray<FName> InputNames;
	TArray<FName> OutputNames;
	TArray<double> InputScratch;
	TArray<double> OutputScratch;
	FString LastError;
	FString LastLoggedError;
	bool bCompileAttempted = false;
};
