// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi

#pragma once

#include "CoreMinimal.h"
#include "Templates/UniquePtr.h"

/** One replayed golden suite, in Unreal types. */
struct FDemoSuiteResult
{
	FString Suite;
	FString Mode;
	int32 Cases = 0;
	int32 Values = 0;
	int32 Passed = 0;
	int32 Failed = 0;
	int32 Excluded = 0;

	/** The largest |expected - actual| of the compared values. */
	double Worst = 0.0;
	bool bRelative = false;

	/** Why the suite was not replayed (empty when it was). */
	FString Skipped;

	/** Every actual value in case order, for comparing builds bit for bit. */
	TArray<double> Actual;

	/** The first failing cases. */
	TArray<FString> Failures;
};

/** A deviation entry after the replay, with its counters. */
struct FDemoDeviationResult
{
	FString Id;
	FString Suite;
	int32 Excluded = 0;
	int32 Differing = 0;
};

/**
 * Replays golden conformance suites with cpp/tests/conformance_replay.hpp - the replay of the standalone C++ tests -
 * but compiles every model through the plugin's ULotfiSystem (CreateFromString with the suite's integration) and
 * evaluates every case through ULotfiSystem::EvaluateIndexed, so the numbers come from the Lotfi module as compiled by
 * UnrealBuildTool. Files are read through the engine's file system, which serves loose files and .pak contents alike.
 */
class LOTFIDEMOSIMULATION_API FDemoConformance
{
public:
	/** Loads the deviation list from a file; an empty path means no deviation list. Problems are collected. */
	explicit FDemoConformance(const FString& DeviationsPath);
	~FDemoConformance();

	/**
	 * Replays one golden file. ModelResolver maps the model path written in it (relative to conformance/) to a file
	 * path. Failures and unreadable files are collected as problems.
	 */
	FDemoSuiteResult Replay(const FString& SuitePath, const TFunction<FString(const FString& ModelPath)>& ModelResolver);

	/** After all suites: flags deviation entries of replayed suites that excluded nothing that differs. */
	void CheckDeviationsUsed();

	/** Every problem found so far. */
	const TArray<FString>& GetProblems() const { return Problems; }

	/** The deviation entries and how many values each excluded. */
	TArray<FDemoDeviationResult> GetDeviations() const;

	/** Whether the C++ runtime replays a golden file of this name (fl-*, lotfi-*, skctrl-*). */
	static bool IsReplayedFamily(const FString& FileName);

	/** Reads a whole file as bytes (UTF-8 text stays UTF-8). */
	static bool ReadBytes(const FString& Path, TArray<uint8>& OutBytes);

private:
	struct FState;
	TUniquePtr<FState> State;
	TArray<FString> Problems;
};
