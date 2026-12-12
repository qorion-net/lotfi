// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi

#pragma once

#include "CoreMinimal.h"

#include "LotfiTypes.generated.h"

/**
 * A term of a variable: its name and its membership function on the variable's range as a polyline, for plotting.
 * Piecewise-linear terms (Triangle, Trapezoid, Rectangle, Ramp, Discrete, ...) give their exact breakpoints; smooth
 * terms (Gaussian, Bell, Sigmoid, ...) give 256 uniform segments plus their characteristic points. Constant and Linear
 * terms (Sugeno consequents) are not fuzzy sets and have no curve.
 */
USTRUCT(BlueprintType)
struct LOTFI_API FLotfiTerm
{
	GENERATED_BODY()

	/** The term name. */
	UPROPERTY(BlueprintReadOnly, Category = "Lotfi")
	FName Name;

	/** The x coordinates of the curve's points, ascending (a vertical edge repeats an x). */
	UPROPERTY(BlueprintReadOnly, Category = "Lotfi")
	TArray<double> CurveX;

	/** The membership degrees at CurveX. */
	UPROPERTY(BlueprintReadOnly, Category = "Lotfi")
	TArray<double> CurveY;
};

/** An input or output variable of a fuzzy system: its name, range and terms, in declared order. */
USTRUCT(BlueprintType)
struct LOTFI_API FLotfiVariable
{
	GENERATED_BODY()

	/** The variable name. */
	UPROPERTY(BlueprintReadOnly, Category = "Lotfi")
	FName Name;

	/** The lower end of the range. */
	UPROPERTY(BlueprintReadOnly, Category = "Lotfi")
	double Minimum = 0.0;

	/** The upper end of the range. */
	UPROPERTY(BlueprintReadOnly, Category = "Lotfi")
	double Maximum = 1.0;

	/** The terms, in declared order. */
	UPROPERTY(BlueprintReadOnly, Category = "Lotfi")
	TArray<FLotfiTerm> Terms;
};

/** How one input was fuzzified. */
USTRUCT(BlueprintType)
struct LOTFI_API FLotfiInputExplanation
{
	GENERATED_BODY()

	/** The input variable. */
	UPROPERTY(BlueprintReadOnly, Category = "Lotfi")
	FName Variable;

	/** The value as given. */
	UPROPERTY(BlueprintReadOnly, Category = "Lotfi")
	double RawValue = 0.0;

	/** The value after the input's out-of-range policy (lock-range clamps it); as given when an input is NaN. */
	UPROPERTY(BlueprintReadOnly, Category = "Lotfi")
	double Value = 0.0;

	/** The degree of Value in every term of the variable, in declared order (NaN when an input is NaN). */
	UPROPERTY(BlueprintReadOnly, Category = "Lotfi")
	TArray<double> Degrees;
};

/** A conclusion of a rule ("then aggression is attack"): an output and one of its terms, by position. */
USTRUCT(BlueprintType)
struct LOTFI_API FLotfiConsequent
{
	GENERATED_BODY()

	/** The position of the output variable (as in GetOutputNames). */
	UPROPERTY(BlueprintReadOnly, Category = "Lotfi")
	int32 Output = 0;

	/** The position of the term within the output variable. */
	UPROPERTY(BlueprintReadOnly, Category = "Lotfi")
	int32 Term = 0;
};

/** What one rule did. */
USTRUCT(BlueprintType)
struct LOTFI_API FLotfiRuleExplanation
{
	GENERATED_BODY()

	/** The rule as written in the model, without comments. */
	UPROPERTY(BlueprintReadOnly, Category = "Lotfi")
	FString Text;

	/** The degree of the antecedent (the "if" part), before the weight. */
	UPROPERTY(BlueprintReadOnly, Category = "Lotfi")
	double AntecedentDegree = 0.0;

	/** The rule weight ("with w"; 1 by default). */
	UPROPERTY(BlueprintReadOnly, Category = "Lotfi")
	double Weight = 1.0;

	/** The activation: the antecedent degree times the weight. */
	UPROPERTY(BlueprintReadOnly, Category = "Lotfi")
	double Activation = 0.0;

	/** The conclusions, in rule order. */
	UPROPERTY(BlueprintReadOnly, Category = "Lotfi")
	TArray<FLotfiConsequent> Consequents;
};

/** How one output was computed. */
USTRUCT(BlueprintType)
struct LOTFI_API FLotfiOutputExplanation
{
	GENERATED_BODY()

	/** The output variable. */
	UPROPERTY(BlueprintReadOnly, Category = "Lotfi")
	FName Variable;

	/** The crisp value (the same as Evaluate gives). */
	UPROPERTY(BlueprintReadOnly, Category = "Lotfi")
	double Value = 0.0;

	/** Whether Value is the output's default because no rule fired or the aggregated set has no area. */
	UPROPERTY(BlueprintReadOnly, Category = "Lotfi")
	bool bIsDefault = false;

	/**
	 * For every term of the output, in declared order, the activations of the rules that conclude it combined with
	 * the output's aggregation operator (0 when no such rule fired).
	 */
	UPROPERTY(BlueprintReadOnly, Category = "Lotfi")
	TArray<double> TermActivations;

	/**
	 * The x coordinates of the aggregated fuzzy set that was defuzzified (Mamdani outputs): the exact set for exact and
	 * automatic integration, the polygon through the samples for midpoint sampling. Empty for Sugeno and Tsukamoto
	 * outputs, when no rule fired, and when an input is NaN.
	 */
	UPROPERTY(BlueprintReadOnly, Category = "Lotfi")
	TArray<double> SetX;

	/** The membership degrees of the aggregated set at SetX. */
	UPROPERTY(BlueprintReadOnly, Category = "Lotfi")
	TArray<double> SetY;
};

/** What one evaluation did, step by step: for debugging views, tools and teaching. */
USTRUCT(BlueprintType)
struct LOTFI_API FLotfiExplanation
{
	GENERATED_BODY()

	/** Every input, in declared order. */
	UPROPERTY(BlueprintReadOnly, Category = "Lotfi")
	TArray<FLotfiInputExplanation> Inputs;

	/** Every rule, in order. */
	UPROPERTY(BlueprintReadOnly, Category = "Lotfi")
	TArray<FLotfiRuleExplanation> Rules;

	/** Every output, in declared order. */
	UPROPERTY(BlueprintReadOnly, Category = "Lotfi")
	TArray<FLotfiOutputExplanation> Outputs;
};
