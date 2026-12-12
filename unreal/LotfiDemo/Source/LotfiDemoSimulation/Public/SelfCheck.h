// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi

#pragma once

#include "CoreMinimal.h"

/**
 * The demo's self-check: what a packaged build runs with -LotfiSelfCheck=<file>, and what the Editor tests run in
 * process, so the two result files can be compared bit for bit.
 *
 * 1. Loads the NPC brain from the staged Data/npc-brain.fll with ULotfiSystem::CreateFromString.
 * 2. Replays the golden subset staged in Data/SelfCheck (copies of conformance/ files) through ULotfiSystem.
 * 3. Evaluates the three rows of the NPC table of unreal/README.md through ULotfiBrainComponent.
 * 4. Runs the NPC simulation (seed 3, 60 s at 60 steps per second) with decisions from ULotfiBrainComponent.
 *
 * The result file lists every value as the 16 hex digits of its IEEE 754 bits; lines starting with '#' describe the
 * build and are not compared.
 */
namespace DemoSelfCheck
{
/** The golden suites staged in Data/SelfCheck/golden (none of them has an entry in conformance/deviations.json). */
extern LOTFIDEMOSIMULATION_API const TCHAR* const Suites[];
extern LOTFIDEMOSIMULATION_API const int32 SuiteCount;

/** Seed and length of the simulation run. */
constexpr int32 SimulationSeed = 3;
constexpr int32 SimulationSteps = 3600;

/** <ProjectDir>/Data: the staged NPC brain and golden subset (inside the .pak of a packaged build). */
LOTFIDEMOSIMULATION_API FString DataDirectory();

/** <ProjectDir>/Data/npc-brain.fll. */
LOTFIDEMOSIMULATION_API FString BrainPath();

/** Runs the self-check. Returns whether everything passed; OutReport receives the result file's text. */
LOTFIDEMOSIMULATION_API bool Run(FString& OutReport);

/**
 * With -LotfiSelfCheck=<file> on the command line: runs the self-check, writes the result file and terminates the
 * process with exit code 0 (passed) or 1. Without the switch it does nothing.
 */
LOTFIDEMOSIMULATION_API void RunFromCommandLine();
}
