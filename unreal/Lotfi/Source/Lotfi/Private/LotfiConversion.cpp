// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi

#include "LotfiConversion.h"

namespace LotfiConversion
{
/** Smooth terms are drawn through this many uniform segments plus their characteristic points. */
static constexpr int32 SmoothCurveSegments = 256;

FString ToFString(const std::string& Text)
{
	return FString(UTF8_TO_TCHAR(Text.c_str()));
}

FName ToFName(const std::string& Text)
{
	return FName(UTF8_TO_TCHAR(Text.c_str()));
}

void GetVariableNames(const lotfi::fuzzy_system& Engine, bool bOutputs, TArray<FName>& OutNames)
{
	OutNames.Reset();
	if (bOutputs)
	{
		for (const lotfi::output_variable& Variable : Engine.outputs())
		{
			OutNames.Add(ToFName(Variable.name));
		}
	}
	else
	{
		for (const lotfi::input_variable& Variable : Engine.inputs())
		{
			OutNames.Add(ToFName(Variable.name));
		}
	}
}

static FLotfiVariable Describe(const std::string& Name, double Minimum, double Maximum, const std::vector<std::string>& TermNames,
	const std::vector<lotfi::membership_function>& Functions)
{
	FLotfiVariable Variable;
	Variable.Name = ToFName(Name);
	Variable.Minimum = Minimum;
	Variable.Maximum = Maximum;
	for (std::size_t Index = 0; Index < TermNames.size() && Index < Functions.size(); ++Index)
	{
		FLotfiTerm& Term = Variable.Terms.AddDefaulted_GetRef();
		Term.Name = ToFName(TermNames[Index]);

		// Constant and Linear terms are Sugeno consequents, not fuzzy sets: they have no curve. A term that cannot be
		// tabulated on the range (it would not have compiled) is left without one as well.
		if (!Functions[Index].is_sugeno_consequent())
		{
			const lotfi::result<lotfi::piecewise_linear> Curve = Functions[Index].to_piecewise_linear(Minimum, Maximum, SmoothCurveSegments);
			if (Curve)
			{
				Term.CurveX.Append(Curve.value().xs().data(), static_cast<int32>(Curve.value().xs().size()));
				Term.CurveY.Append(Curve.value().ys().data(), static_cast<int32>(Curve.value().ys().size()));
			}
		}
	}

	return Variable;
}

TArray<FLotfiVariable> DescribeVariables(const lotfi::fuzzy_system& Engine, bool bOutputs)
{
	TArray<FLotfiVariable> Variables;
	if (bOutputs)
	{
		for (const lotfi::output_variable& Variable : Engine.outputs())
		{
			Variables.Add(Describe(Variable.name, Variable.minimum, Variable.maximum, Variable.terms, Variable.term_functions));
		}
	}
	else
	{
		for (const lotfi::input_variable& Variable : Engine.inputs())
		{
			Variables.Add(Describe(Variable.name, Variable.minimum, Variable.maximum, Variable.terms, Variable.term_functions));
		}
	}

	return Variables;
}

bool Explain(const lotfi::fuzzy_system& Engine, TConstArrayView<double> InputValues, FLotfiExplanation& OutExplanation)
{
	OutExplanation = FLotfiExplanation();
	const std::vector<double> Values(InputValues.GetData(), InputValues.GetData() + InputValues.Num());
	const std::optional<lotfi::explanation> Explained = Engine.explain(Values);
	if (!Explained)
	{
		return false;
	}

	// As in the C# FuzzySystem.Explain: with a NaN input nothing is evaluated and every degree is NaN.
	bool bAnyNaN = false;
	for (const double Value : Values)
	{
		bAnyNaN |= FMath::IsNaN(Value);
	}

	const double NaN = std::numeric_limits<double>::quiet_NaN();
	for (std::size_t Index = 0; Index < Engine.inputs().size(); ++Index)
	{
		const lotfi::input_variable& Variable = Engine.inputs()[Index];
		FLotfiInputExplanation& Input = OutExplanation.Inputs.AddDefaulted_GetRef();
		Input.Variable = ToFName(Variable.name);
		Input.RawValue = Values[Index];
		Input.Value = Explained->inputs[Index];
		for (const lotfi::membership_function& Function : Variable.term_functions)
		{
			Input.Degrees.Add(bAnyNaN ? NaN : Function.evaluate(Input.Value));
		}
	}

	for (std::size_t Index = 0; Index < Explained->rules.size(); ++Index)
	{
		const lotfi::rule_explanation& Source = Explained->rules[Index];
		FLotfiRuleExplanation& Rule = OutExplanation.Rules.AddDefaulted_GetRef();
		Rule.Text = Index < Engine.rules().size() ? ToFString(Engine.rules()[Index]) : FString();
		Rule.AntecedentDegree = Source.antecedent_degree;
		Rule.Weight = Source.weight;
		Rule.Activation = Source.activation;
		for (const lotfi::consequent_index& Consequent : Source.consequents)
		{
			FLotfiConsequent& Conclusion = Rule.Consequents.AddDefaulted_GetRef();
			Conclusion.Output = static_cast<int32>(Consequent.output);
			Conclusion.Term = static_cast<int32>(Consequent.term);
		}
	}

	for (std::size_t Index = 0; Index < Engine.outputs().size(); ++Index)
	{
		const lotfi::output_variable& Variable = Engine.outputs()[Index];
		FLotfiOutputExplanation& Output = OutExplanation.Outputs.AddDefaulted_GetRef();
		Output.Variable = ToFName(Variable.name);
		Output.Value = Explained->outputs[Index];
		Output.bIsDefault = Explained->defaults[Index];

		// Like the C# OutputExplanation.Activations: the rules that conclude a term, in rule order, combined with the
		// output's aggregation operator, starting from 0.
		Output.TermActivations.Init(bAnyNaN ? NaN : 0.0, static_cast<int32>(Variable.terms.size()));
		if (!bAnyNaN)
		{
			for (const lotfi::rule_explanation& Rule : Explained->rules)
			{
				for (const lotfi::consequent_index& Consequent : Rule.consequents)
				{
					if (Consequent.output == Index)
					{
						double& Combined = Output.TermActivations[static_cast<int32>(Consequent.term)];
						Combined = lotfi::compute(Variable.aggregation, Combined, Rule.activation);
					}
				}
			}

			const std::optional<lotfi::piecewise_linear> Set = Engine.aggregated_set(Values, Index);
			if (Set)
			{
				Output.SetX.Append(Set->xs().data(), static_cast<int32>(Set->xs().size()));
				Output.SetY.Append(Set->ys().data(), static_cast<int32>(Set->ys().size()));
			}
		}
	}

	return true;
}
}
