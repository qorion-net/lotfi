// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi

#pragma once

#include "CoreMinimal.h"

#if WITH_DEV_AUTOMATION_TESTS

/**
 * Models and expected values for the plugin's automation tests. The tests are self-contained (no repository paths), so
 * the models are embedded. Every expected value comes from the C++ core built on its own (cpp/, MSVC 14.44, /fp:precise,
 * printed with %.17g) and agrees with the C# reference: the NPC brain through the golden suite lotfi-unity-npc-brain, the
 * tipper through the C# outputs in docs/getting-started.md and docs/defuzzification.md.
 */
namespace LotfiTestModels
{
/** unity/net.qorion.lotfi/Samples~/NpcBrain/Resources/npc-brain.fll (the descriptions shortened). */
inline const TCHAR* NpcBrain = TEXT(
	"Engine: npc_brain\n"
	"InputVariable: health\n"
	"  enabled: true\n"
	"  range: 0.000 100.000\n"
	"  lock-range: true\n"
	"  term: critical Trapezoid 0.000 0.000 30.000 50.000\n"
	"  term: hurt Triangle 30.000 55.000 80.000\n"
	"  term: healthy Trapezoid 65.000 90.000 100.000 100.000\n"
	"InputVariable: distance\n"
	"  enabled: true\n"
	"  range: 0.000 30.000\n"
	"  lock-range: true\n"
	"  term: close Trapezoid 0.000 0.000 2.000 6.000\n"
	"  term: near Triangle 3.000 8.000 14.000\n"
	"  term: far Trapezoid 10.000 18.000 30.000 30.000\n"
	"InputVariable: threat\n"
	"  enabled: true\n"
	"  range: 0.000 100.000\n"
	"  lock-range: true\n"
	"  term: weak Trapezoid 0.000 0.000 25.000 45.000\n"
	"  term: even Triangle 30.000 50.000 70.000\n"
	"  term: strong Trapezoid 55.000 75.000 100.000 100.000\n"
	"OutputVariable: aggression\n"
	"  enabled: true\n"
	"  range: 0.000 100.000\n"
	"  lock-range: true\n"
	"  aggregation: Maximum\n"
	"  defuzzifier: Centroid 100\n"
	"  default: 50.000\n"
	"  lock-previous: false\n"
	"  # lotfi: integration Auto\n"
	"  term: flee Trapezoid 0.000 0.000 15.000 40.000\n"
	"  term: cautious Triangle 25.000 50.000 75.000\n"
	"  term: attack Trapezoid 60.000 85.000 100.000 100.000\n"
	"OutputVariable: urgency\n"
	"  enabled: true\n"
	"  range: 0.000 1.000\n"
	"  lock-range: true\n"
	"  aggregation: Maximum\n"
	"  defuzzifier: Centroid 100\n"
	"  default: 0.500\n"
	"  lock-previous: false\n"
	"  # lotfi: integration Auto\n"
	"  term: calm Trapezoid 0.000 0.000 0.150 0.400\n"
	"  term: alert Triangle 0.250 0.500 0.750\n"
	"  term: frantic Trapezoid 0.600 0.850 1.000 1.000\n"
	"RuleBlock: decisions\n"
	"  enabled: true\n"
	"  conjunction: Minimum\n"
	"  disjunction: Maximum\n"
	"  implication: Minimum\n"
	"  activation: General\n"
	"  rule: if health is healthy and threat is not strong then aggression is attack\n"
	"  rule: if health is healthy and threat is strong then aggression is cautious\n"
	"  rule: if health is hurt and threat is weak then aggression is attack\n"
	"  rule: if health is hurt and threat is even then aggression is cautious\n"
	"  rule: if health is hurt and threat is strong then aggression is flee\n"
	"  rule: if health is critical then aggression is flee\n"
	"  rule: if health is critical and distance is not far then urgency is frantic\n"
	"  rule: if health is hurt and threat is strong and distance is not far then urgency is frantic\n"
	"  rule: if threat is strong and distance is close then urgency is frantic\n"
	"  rule: if health is hurt and threat is not strong and distance is not far then urgency is alert\n"
	"  rule: if health is healthy and distance is not close then urgency is alert\n"
	"  rule: if health is healthy and distance is close then urgency is calm\n"
	"  rule: if health is not healthy and distance is far then urgency is calm\n");

/** One row of the NPC table in unreal/README.md. */
struct FNpcRow
{
	double Health;
	double Distance;
	double Threat;
	double Aggression;
	double Urgency;
};

/** The NPC table of unreal/README.md, as computed by the C++ core (the file's directive gives exact centroids). */
inline const FNpcRow NpcTable[] = {
	{90.0, 20.0, 30.0, 85.303030303030297, 0.5},
	{50.0, 5.0, 85.0, 15.555555555555554, 0.84444444444444444},
	{85.0, 25.0, 85.0, 50.0, 0.43248587570621472},
};

/** The NPC brain at 90, 20, 30 with FuzzyLite's 100 midpoint samples (Integration ignored the directive). */
constexpr double NpcFirstRowMidpoint100Aggression = 85.299999999999997;

/** The quick-start tipper of SPEC 2.1 as .fll (cpp/tests/support.hpp, tipper_fll); "%s" is the defuzzifier line. */
inline FString Tipper(const TCHAR* Defuzzifier = TEXT("Centroid"))
{
	return FString::Printf(TEXT(
		"Engine: tipper\n"
		"InputVariable: service\n"
		"  range: 0 10\n"
		"  term: poor Gaussian 0 1.5\n"
		"  term: good Gaussian 5 1.5\n"
		"  term: excellent Gaussian 10 1.5\n"
		"InputVariable: food\n"
		"  range: 0 10\n"
		"  term: rancid Trapezoid 0 0 1 3\n"
		"  term: delicious Trapezoid 7 9 10 10\n"
		"OutputVariable: tip\n"
		"  range: 0 30\n"
		"  aggregation: Maximum\n"
		"  defuzzifier: %s\n"
		"  default: nan\n"
		"  term: cheap Triangle 0 5 10\n"
		"  term: average Triangle 10 15 20\n"
		"  term: generous Triangle 20 25 30\n"
		"RuleBlock: rules\n"
		"  conjunction: Minimum\n"
		"  disjunction: Maximum\n"
		"  implication: Minimum\n"
		"  activation: General\n"
		"  rule: if service is poor or food is rancid then tip is cheap\n"
		"  rule: if service is good then tip is average\n"
		"  rule: if service is excellent or food is delicious then tip is generous\n"),
		Defuzzifier);
}

/** Service 3, food 8, integrated exactly (Automatic or Exact): the README's 18.0059 (C#: 18.005890519277806). */
constexpr double TipperExact = 18.005890519277806;

/** Service 3, food 8 as written with "Centroid" (FuzzyLite's default of 1000 midpoint samples). */
constexpr double TipperMidpoint1000 = 18.005873220122893;

/** Service 3, food 8 as written with "Centroid 100" (C#: 18.0069824498844). */
constexpr double TipperMidpoint100 = 18.006982449884401;

/** The tipper with the misspelt term "excelent" in its third rule (line 26). */
inline FString TipperWithTypo()
{
	return Tipper().Replace(TEXT("if service is excellent or food"), TEXT("if service is excelent or food"));
}

/** The first line of the message for TipperWithTypo, as the core gives it (cpp/tests/fll_tests.cpp). */
inline const TCHAR* TipperTypoMessage = TEXT("line 26, column 23: Rule 3, column 23: unknown term 'excelent' for variable 'service'. Did you mean 'excellent'?");
}

#endif
