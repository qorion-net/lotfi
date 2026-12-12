// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi

#include "LotfiEditorUtilities.h"

#define LOCTEXT_NAMESPACE "LotfiEditorUtilities"

namespace LotfiEditorUtilities
{
FString FormatShort(double Value, int32 Decimals)
{
	if (!FMath::IsFinite(Value))
	{
		return FormatExact(Value);
	}

	// Fixed decimals from the exact text: snprintf would follow the C locale's decimal separator.
	char Buffer[96];
	const int32 Written = std::snprintf(Buffer, sizeof Buffer, "%.*f", FMath::Clamp(Decimals, 0, 12), Value);
	FString Text;
	for (int32 Index = 0; Index < Written && Index < static_cast<int32>(sizeof Buffer); ++Index)
	{
		const char Character = Buffer[Index];
		Text.AppendChar(Character >= '0' && Character <= '9' ? static_cast<TCHAR>(Character) : Character == '-' ? TEXT('-') : TEXT('.'));
	}

	if (Text.Contains(TEXT(".")))
	{
		while (Text.EndsWith(TEXT("0")))
		{
			Text.LeftChopInline(1);
		}

		if (Text.EndsWith(TEXT(".")))
		{
			Text.LeftChopInline(1);
		}
	}

	return Text == TEXT("-0") ? FString(TEXT("0")) : Text;
}

TOptional<double> ParseNumber(const FString& Text)
{
	const std::optional<double> Parsed = lotfi::parse_number(ToStd(Text.TrimStartAndEnd()));
	return Parsed ? TOptional<double>(*Parsed) : TOptional<double>();
}

FText DescribeLocation(const lotfi::model_document& Document, const lotfi::document_location& Where)
{
	switch (Where.part)
	{
	case lotfi::document_part::variable:
	case lotfi::document_part::term:
	{
		const std::vector<lotfi::document_variable>& Variables = Where.input ? Document.inputs : Document.outputs;
		const FString Name = Where.variable < Variables.size() ? ToUnreal(Variables[Where.variable].name) : FString();
		const FText Variable = FText::Format(Where.input ? LOCTEXT("Input", "Input '{0}'") : LOCTEXT("Output", "Output '{0}'"), FText::FromString(Name));
		if (Where.part == lotfi::document_part::variable || Where.variable >= Variables.size() || Where.term >= Variables[Where.variable].terms.size())
		{
			return Variable;
		}

		return FText::Format(LOCTEXT("Term", "{0}, term '{1}'"), Variable, FText::FromString(ToUnreal(Variables[Where.variable].terms[Where.term].name)));
	}
	case lotfi::document_part::rule:
		return Where.rule == lotfi::no_index ? LOCTEXT("Rules", "Rules") : FText::Format(LOCTEXT("Rule", "Rule {0}"), FText::FromString(FString::FromInt(static_cast<int32>(Where.rule) + 1)));
	case lotfi::document_part::settings:
		return LOCTEXT("Settings", "Settings");
	case lotfi::document_part::model:
		return LOCTEXT("Model", "Model");
	}

	return FText::GetEmpty();
}
}

#undef LOCTEXT_NAMESPACE
