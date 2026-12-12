// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi

#pragma once

#include "CoreMinimal.h"
#include "LotfiCore.h"
#include "LotfiTypes.h"

/** Conversions between the C++ core and the Unreal types, shared by ULotfiSystem and ULotfiBrainComponent. */
namespace LotfiConversion
{
/** UTF-8 text of the core as an FString. */
FString ToFString(const std::string& Text);

/** UTF-8 text of the core as an FName. */
FName ToFName(const std::string& Text);

/** The names of the input (or output) variables of an engine, in declared order. */
void GetVariableNames(const lotfi::fuzzy_system& Engine, bool bOutputs, TArray<FName>& OutNames);

/** The input (or output) variables of an engine with their ranges, terms and term curves (allocates). */
TArray<FLotfiVariable> DescribeVariables(const lotfi::fuzzy_system& Engine, bool bOutputs);

/**
 * Evaluates an engine and records every step (allocates). Returns false, leaving OutExplanation empty, when the number
 * of values is wrong or an input with the 'out-of-range Throw' policy is outside its range (no input being NaN).
 */
bool Explain(const lotfi::fuzzy_system& Engine, TConstArrayView<double> InputValues, FLotfiExplanation& OutExplanation);
}
