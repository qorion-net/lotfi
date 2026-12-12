// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi

#include "LotfiSystem.h"

#include "LotfiConversion.h"
#include "LotfiCore.h"
#include "LotfiLog.h"
#include "Misc/ScopeLock.h"
#include "UObject/Package.h"

#if WITH_EDITORONLY_DATA
#include "EditorFramework/AssetImportData.h"
#include "UObject/AssetRegistryTagsContext.h"
#endif

#if WITH_EDITOR
#include "UObject/UnrealType.h"
#endif

// A named namespace (not an anonymous one) keeps the helpers unique when Unreal merges .cpp files in unity builds.
namespace LotfiSystemPrivate
{
static FString JoinNames(const TArray<FName>& Names)
{
	FString Text;
	for (const FName& Name : Names)
	{
		if (!Text.IsEmpty())
		{
			Text += TEXT(", ");
		}

		Text += Name.ToString();
	}

	return Text;
}
}

ULotfiSystem* ULotfiSystem::CreateFromString(const FString& FllSource, ELotfiIntegration IntegrationMode, FString& Error)
{
	ULotfiSystem* System = NewObject<ULotfiSystem>(GetTransientPackage());
	System->Integration = IntegrationMode;
	if (!System->SetSource(FllSource))
	{
		Error = System->GetLastError();
		return nullptr;
	}

	Error.Reset();
	return System;
}

bool ULotfiSystem::SetSource(const FString& NewSource)
{
	FScopeLock ScopeLock(&Lock);
	Source = NewSource;
	InvalidateLocked();
	return EnsureCompiledLocked();
}

bool ULotfiSystem::Compile()
{
	FScopeLock ScopeLock(&Lock);
	InvalidateLocked();
	return EnsureCompiledLocked();
}

bool ULotfiSystem::IsReady()
{
	FScopeLock ScopeLock(&Lock);
	return EnsureCompiledLocked();
}

FString ULotfiSystem::GetLastError() const
{
	FScopeLock ScopeLock(&Lock);
	return LastError;
}

TArray<FName> ULotfiSystem::GetInputNames()
{
	FScopeLock ScopeLock(&Lock);
	EnsureCompiledLocked();
	return InputNames;
}

TArray<FName> ULotfiSystem::GetOutputNames()
{
	FScopeLock ScopeLock(&Lock);
	EnsureCompiledLocked();
	return OutputNames;
}

int32 ULotfiSystem::FindInputIndex(FName Name)
{
	FScopeLock ScopeLock(&Lock);
	EnsureCompiledLocked();
	return InputNames.IndexOfByKey(Name);
}

int32 ULotfiSystem::FindOutputIndex(FName Name)
{
	FScopeLock ScopeLock(&Lock);
	EnsureCompiledLocked();
	return OutputNames.IndexOfByKey(Name);
}

TSharedPtr<const lotfi::fuzzy_system, ESPMode::ThreadSafe> ULotfiSystem::GetEngine()
{
	FScopeLock ScopeLock(&Lock);
	EnsureCompiledLocked();
	return Engine;
}

bool ULotfiSystem::GatherInputsLocked(const TMap<FName, double>& Inputs)
{
	for (const TPair<FName, double>& Entry : Inputs)
	{
		if (!InputNames.Contains(Entry.Key))
		{
			FailLocked(FString::Printf(TEXT("Unknown input '%s'; the inputs are: %s."), *Entry.Key.ToString(), *LotfiSystemPrivate::JoinNames(InputNames)));
			return false;
		}
	}

	for (int32 Index = 0; Index < InputNames.Num(); ++Index)
	{
		const double* Value = Inputs.Find(InputNames[Index]);
		if (Value == nullptr)
		{
			FailLocked(FString::Printf(TEXT("Missing value for input '%s'; every input needs a value."), *InputNames[Index].ToString()));
			return false;
		}

		InputScratch[Index] = *Value;
	}

	return true;
}

bool ULotfiSystem::Evaluate(const TMap<FName, double>& Inputs, TMap<FName, double>& Outputs)
{
	FScopeLock ScopeLock(&Lock);
	Outputs.Reset();
	if (!EnsureCompiledLocked() || !GatherInputsLocked(Inputs))
	{
		return false;
	}

	const bool bEvaluated = Engine->evaluate(InputScratch.GetData(), static_cast<std::size_t>(InputScratch.Num()), OutputScratch.GetData(),
		static_cast<std::size_t>(OutputScratch.Num()), *Workspace);
	if (!bEvaluated)
	{
		FailLocked(TEXT("An input is outside its range and its policy is 'out-of-range Throw'."));
		return false;
	}

	for (int32 Index = 0; Index < OutputNames.Num(); ++Index)
	{
		Outputs.Add(OutputNames[Index], OutputScratch[Index]);
	}

	return true;
}

bool ULotfiSystem::EvaluateIndexed(TConstArrayView<double> InputValues, TArrayView<double> OutputValues)
{
	FScopeLock ScopeLock(&Lock);
	if (!EnsureCompiledLocked())
	{
		return false;
	}

	if (InputValues.Num() != InputNames.Num() || OutputValues.Num() < OutputNames.Num())
	{
		FailLocked(FString::Printf(TEXT("EvaluateIndexed needs %d input value(s) and room for %d output(s), but got %d and %d."), InputNames.Num(),
			OutputNames.Num(), InputValues.Num(), OutputValues.Num()));
		return false;
	}

	const bool bEvaluated = Engine->evaluate(InputValues.GetData(), static_cast<std::size_t>(InputValues.Num()), OutputValues.GetData(),
		static_cast<std::size_t>(OutputValues.Num()), *Workspace);
	if (!bEvaluated)
	{
		FailLocked(TEXT("An input is outside its range and its policy is 'out-of-range Throw'."));
	}

	return bEvaluated;
}

bool ULotfiSystem::Explain(const TMap<FName, double>& Inputs, FLotfiExplanation& OutExplanation)
{
	FScopeLock ScopeLock(&Lock);
	OutExplanation = FLotfiExplanation();
	if (!EnsureCompiledLocked() || !GatherInputsLocked(Inputs))
	{
		return false;
	}

	if (!LotfiConversion::Explain(*Engine, InputScratch, OutExplanation))
	{
		FailLocked(TEXT("An input is outside its range and its policy is 'out-of-range Throw'."));
		return false;
	}

	return true;
}

bool ULotfiSystem::ExplainIndexed(TConstArrayView<double> InputValues, FLotfiExplanation& OutExplanation)
{
	FScopeLock ScopeLock(&Lock);
	OutExplanation = FLotfiExplanation();
	if (!EnsureCompiledLocked())
	{
		return false;
	}

	if (InputValues.Num() != InputNames.Num())
	{
		FailLocked(FString::Printf(TEXT("ExplainIndexed needs %d input value(s), but got %d."), InputNames.Num(), InputValues.Num()));
		return false;
	}

	if (!LotfiConversion::Explain(*Engine, InputValues, OutExplanation))
	{
		FailLocked(TEXT("An input is outside its range and its policy is 'out-of-range Throw'."));
		return false;
	}

	return true;
}

TArray<FLotfiVariable> ULotfiSystem::GetInputVariables()
{
	FScopeLock ScopeLock(&Lock);
	return EnsureCompiledLocked() ? LotfiConversion::DescribeVariables(*Engine, false) : TArray<FLotfiVariable>();
}

TArray<FLotfiVariable> ULotfiSystem::GetOutputVariables()
{
	FScopeLock ScopeLock(&Lock);
	return EnsureCompiledLocked() ? LotfiConversion::DescribeVariables(*Engine, true) : TArray<FLotfiVariable>();
}

void ULotfiSystem::PostInitProperties()
{
#if WITH_EDITORONLY_DATA
	if (!HasAnyFlags(RF_ClassDefaultObject))
	{
		AssetImportData = NewObject<UAssetImportData>(this, TEXT("AssetImportData"));
	}
#endif

	Super::PostInitProperties();
}

#if WITH_EDITORONLY_DATA
void ULotfiSystem::GetAssetRegistryTags(FAssetRegistryTagsContext Context) const
{
	// The Content Browser reads an asset's source files from this tag (UAssetDefinition::GetSourceFiles); without it,
	// Reimport stays disabled. Same pattern as UDataTable.
	if (AssetImportData != nullptr)
	{
		Context.AddTag(FAssetRegistryTag(SourceFileTagName(), AssetImportData->GetSourceData().ToJson(), FAssetRegistryTag::TT_Hidden));
	}

	Super::GetAssetRegistryTags(Context);
}
#endif

#if WITH_EDITOR
void ULotfiSystem::PostEditChangeProperty(FPropertyChangedEvent& PropertyChangedEvent)
{
	Super::PostEditChangeProperty(PropertyChangedEvent);
	const FName Property = PropertyChangedEvent.GetPropertyName();

	// NAME_None means "something changed" (PostEditChange, which is also what undo and redo call): recompile lazily.
	if (Property.IsNone())
	{
		FScopeLock ScopeLock(&Lock);
		InvalidateLocked();
	}
	else if (Property == GET_MEMBER_NAME_CHECKED(ULotfiSystem, Source) || Property == GET_MEMBER_NAME_CHECKED(ULotfiSystem, Integration))
	{
		FScopeLock ScopeLock(&Lock);
		InvalidateLocked();
		EnsureCompiledLocked();
	}
}
#endif

bool ULotfiSystem::EnsureCompiledLocked()
{
	if (Engine.IsValid())
	{
		return true;
	}

	if (bCompileAttempted)
	{
		return false;
	}

	bCompileAttempted = true;
	lotfi::fll_read_options Options;
	if (Integration == ELotfiIntegration::Automatic)
	{
		Options.integration_override = lotfi::integration::automatic();
	}
	else if (Integration == ELotfiIntegration::Exact)
	{
		Options.integration_override = lotfi::integration::exact();
	}

	const FTCHARToUTF8 Utf8(*Source);
	lotfi::result<lotfi::fuzzy_system> Loaded =
		lotfi::read_fll(std::string_view(reinterpret_cast<const char*>(Utf8.Get()), static_cast<std::size_t>(Utf8.Length())), Options);
	if (!Loaded)
	{
		FailLocked(LotfiConversion::ToFString(Loaded.error().to_string()));
		return false;
	}

	TSharedRef<lotfi::fuzzy_system, ESPMode::ThreadSafe> Compiled = MakeShared<lotfi::fuzzy_system, ESPMode::ThreadSafe>(MoveTemp(Loaded).value());
	Workspace = MakeShared<lotfi::workspace, ESPMode::ThreadSafe>(Compiled->create_workspace());
	LotfiConversion::GetVariableNames(*Compiled, false, InputNames);
	LotfiConversion::GetVariableNames(*Compiled, true, OutputNames);

	// FName compares without case, Lotfi names with case: warn when two variables would be indistinguishable.
	TArray<FName> AllNames = InputNames;
	AllNames.Append(OutputNames);
	for (int32 Index = 0; Index < AllNames.Num(); ++Index)
	{
		if (AllNames.IndexOfByKey(AllNames[Index]) != Index)
		{
			UE_LOG(LogLotfi, Warning, TEXT("%s: variable names that differ only in case ('%s') cannot be told apart by name in Unreal; use the index-based API."),
				*GetPathName(), *AllNames[Index].ToString());
		}
	}

	InputScratch.Init(0.0, InputNames.Num());
	OutputScratch.Init(0.0, OutputNames.Num());
	Engine = Compiled;
	LastError.Reset();
	return true;
}

void ULotfiSystem::InvalidateLocked()
{
	Engine.Reset();
	Workspace.Reset();
	InputNames.Reset();
	OutputNames.Reset();
	LastLoggedError.Reset();
	bCompileAttempted = false;
}

void ULotfiSystem::FailLocked(const FString& Message)
{
	LastError = Message;

	// A failing call is often repeated every frame (a misspelt name in a Tick graph): log a message when it first
	// appears, not each time. GetLastError still reports it on every call.
	if (LastLoggedError != Message)
	{
		LastLoggedError = Message;
		UE_LOG(LogLotfi, Warning, TEXT("%s: %s"), *GetPathName(), *Message);
	}
}
