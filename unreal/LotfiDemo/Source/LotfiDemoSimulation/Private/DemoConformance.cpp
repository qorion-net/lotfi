// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi

#include "DemoConformance.h"

#include "LotfiCore.h"
#include "LotfiSystem.h"
#include "Misc/FileHelper.h"
#include "Misc/Paths.h"
#include "UObject/StrongObjectPtr.h"

#include <memory>
#include <string>
#include <vector>

THIRD_PARTY_INCLUDES_START
#include "conformance_replay.hpp"
THIRD_PARTY_INCLUDES_END

namespace DemoConformancePrivate
{
static std::string ToUtf8(const FString& Text)
{
	const FTCHARToUTF8 Converted(*Text);
	return std::string(Converted.Get(), static_cast<std::size_t>(Converted.Length()));
}

static FString FromUtf8(const std::string& Text)
{
	const FUTF8ToTCHAR Converted(Text.data(), static_cast<int32>(Text.size()));
	return FString(Converted.Length(), Converted.Get());
}

/** Owns what a compiled model refers to: the asset and its engine. */
struct FCompiledOwner
{
	TStrongObjectPtr<ULotfiSystem> System;
	TSharedPtr<const lotfi::fuzzy_system, ESPMode::ThreadSafe> Engine;
};

/**
 * Compiles a suite's model through ULotfiSystem. Exact and automatic integration map to the asset's Integration; a
 * midpoint resolution cannot be set on the asset, so the model is read as written (From File) and every integral output
 * must already use that resolution - true for every fl-* suite, whose models carry the resolution the reference tool
 * ran with.
 */
static lotfi_conformance::compiled_model CompileThroughPlugin(const std::string& ModelText, const lotfi::fll_read_options& Options)
{
	lotfi_conformance::compiled_model Model;
	ELotfiIntegration Mode = ELotfiIntegration::FromFile;
	std::optional<lotfi::integration> Required;
	if (Options.integration_override)
	{
		switch (Options.integration_override->kind)
		{
		case lotfi::integration_kind::exact:
			Mode = ELotfiIntegration::Exact;
			break;
		case lotfi::integration_kind::automatic:
			Mode = ELotfiIntegration::Automatic;
			break;
		case lotfi::integration_kind::midpoint:
			Required = *Options.integration_override;
			break;
		}
	}

	FString Error;
	ULotfiSystem* System = ULotfiSystem::CreateFromString(FromUtf8(ModelText), Mode, Error);
	if (System == nullptr)
	{
		Model.error = ToUtf8(Error);
		return Model;
	}

	auto Owner = std::make_shared<FCompiledOwner>();
	Owner->System.Reset(System);
	Owner->Engine = System->GetEngine();
	if (Required)
	{
		for (const lotfi::output_variable& Output : Owner->Engine->outputs())
		{
			if (!lotfi::is_weighted(Output.defuzzifier) && Output.integration_scheme != *Required)
			{
				Model.error = "output '" + Output.name + "' does not use the suite's midpoint resolution " + std::to_string(Required->resolution)
					+ ", and ULotfiSystem cannot override a resolution";
				return Model;
			}
		}
	}

	Model.system = Owner->Engine.Get();
	Model.evaluate = [System](const double* Inputs, std::size_t InputCount, double* Outputs, std::size_t OutputCount)
	{
		return System->EvaluateIndexed(TConstArrayView<double>(Inputs, static_cast<int32>(InputCount)), TArrayView<double>(Outputs, static_cast<int32>(OutputCount)));
	};
	Model.owner = std::move(Owner);
	return Model;
}
}

struct FDemoConformance::FState
{
	std::vector<lotfi_conformance::deviation> Deviations;
	std::vector<lotfi_conformance::outcome> Outcomes;
};

FDemoConformance::FDemoConformance(const FString& DeviationsPath)
	: State(MakeUnique<FState>())
{
	if (DeviationsPath.IsEmpty())
	{
		return;
	}

	TArray<uint8> Bytes;
	if (!ReadBytes(DeviationsPath, Bytes))
	{
		Problems.Add(FString::Printf(TEXT("Cannot read %s"), *DeviationsPath));
		return;
	}

	std::vector<std::string> Found;
	State->Deviations = lotfi_conformance::load_deviations(std::string(reinterpret_cast<const char*>(Bytes.GetData()), static_cast<std::size_t>(Bytes.Num())), Found);
	for (const std::string& Problem : Found)
	{
		Problems.Add(DemoConformancePrivate::FromUtf8(Problem));
	}
}

FDemoConformance::~FDemoConformance() = default;

bool FDemoConformance::ReadBytes(const FString& Path, TArray<uint8>& OutBytes)
{
	return FFileHelper::LoadFileToArray(OutBytes, *Path, FILEREAD_Silent);
}

bool FDemoConformance::IsReplayedFamily(const FString& FileName)
{
	return lotfi_conformance::is_replayed_family(DemoConformancePrivate::ToUtf8(FileName));
}

FDemoSuiteResult FDemoConformance::Replay(const FString& SuitePath, const TFunction<FString(const FString& ModelPath)>& ModelResolver)
{
	using namespace DemoConformancePrivate;
	FDemoSuiteResult Result;
	Result.Suite = FPaths::GetBaseFilename(SuitePath);
	TArray<uint8> Bytes;
	if (!ReadBytes(SuitePath, Bytes))
	{
		Problems.Add(FString::Printf(TEXT("Cannot read %s"), *SuitePath));
		Result.Skipped = TEXT("unreadable");
		return Result;
	}

	const lotfi_conformance::file_reader ReadModel = [&ModelResolver](const std::string& ModelPath, std::string& Text)
	{
		TArray<uint8> ModelBytes;
		if (!ReadBytes(ModelResolver(FromUtf8(ModelPath)), ModelBytes))
		{
			return false;
		}

		Text.assign(reinterpret_cast<const char*>(ModelBytes.GetData()), static_cast<std::size_t>(ModelBytes.Num()));
		return true;
	};

	std::vector<std::string> Found;
	lotfi_conformance::outcome Outcome = lotfi_conformance::replay(ToUtf8(Result.Suite), std::string(reinterpret_cast<const char*>(Bytes.GetData()),
		static_cast<std::size_t>(Bytes.Num())), ReadModel, State->Deviations, Found, &CompileThroughPlugin);
	for (const std::string& Problem : Found)
	{
		Problems.Add(FromUtf8(Problem));
	}

	Result.Mode = FromUtf8(Outcome.mode);
	Result.Cases = static_cast<int32>(Outcome.cases);
	Result.Values = static_cast<int32>(Outcome.values);
	Result.Passed = static_cast<int32>(Outcome.passed);
	Result.Failed = static_cast<int32>(Outcome.failed);
	Result.Excluded = static_cast<int32>(Outcome.excluded);
	Result.Worst = Outcome.worst;
	Result.bRelative = Outcome.relative;
	Result.Skipped = FromUtf8(Outcome.skipped);
	Result.Actual.Append(Outcome.actual.data(), static_cast<int32>(Outcome.actual.size()));
	for (const std::string& Failure : Outcome.failures)
	{
		Result.Failures.Add(FromUtf8(Failure));
	}

	// Keep only what CheckDeviationsUsed needs: the suite and whether it was replayed.
	Outcome.actual.clear();
	State->Outcomes.push_back(std::move(Outcome));
	return Result;
}

void FDemoConformance::CheckDeviationsUsed()
{
	std::vector<std::string> Found;
	lotfi_conformance::check_deviations_used(State->Deviations, State->Outcomes, Found);
	for (const std::string& Problem : Found)
	{
		Problems.Add(DemoConformancePrivate::FromUtf8(Problem));
	}
}

TArray<FDemoDeviationResult> FDemoConformance::GetDeviations() const
{
	TArray<FDemoDeviationResult> Results;
	for (const lotfi_conformance::deviation& Entry : State->Deviations)
	{
		FDemoDeviationResult& Result = Results.AddDefaulted_GetRef();
		Result.Id = DemoConformancePrivate::FromUtf8(Entry.id);
		Result.Suite = DemoConformancePrivate::FromUtf8(Entry.suite);
		Result.Excluded = static_cast<int32>(Entry.excluded);
		Result.Differing = static_cast<int32>(Entry.differing);
	}

	return Results;
}
