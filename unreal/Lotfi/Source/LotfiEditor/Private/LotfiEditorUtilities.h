// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi

#pragma once

#include "CoreMinimal.h"
#include "LotfiCore.h"
#include "Widgets/Input/NumericTypeInterface.h"

#include <string>
#include <string_view>

/** Conversions between the core's UTF-8 strings and numbers and the editor's text, independent of the culture. */
namespace LotfiEditorUtilities
{
inline std::string ToStd(const FString& Text)
{
	const FTCHARToUTF8 Utf8(*Text);
	return std::string(Utf8.Get(), static_cast<std::size_t>(Utf8.Length()));
}

inline FString ToUnreal(std::string_view Text)
{
	const FUTF8ToTCHAR Wide(Text.data(), static_cast<int32>(Text.size()));
	return FString::ConstructFromPtrSize(Wide.Get(), Wide.Length());
}

/** The shortest text that reads back as Value ('.' as the decimal separator, nan, inf, -inf): what the .fll writer writes. */
inline FString FormatExact(double Value)
{
	return ToUnreal(lotfi::detail::format_round_trip(Value));
}

/** At most Decimals decimals without trailing zeros (e.g. 18.0059), '.' as the decimal separator whatever the culture. */
FString FormatShort(double Value, int32 Decimals = 4);

/** Parses a number written with '.' as the decimal separator (also nan, inf, -inf); unset for anything else. */
TOptional<double> ParseNumber(const FString& Text);

/** Where a problem is, in words: "Input 'health', term 'low'", "Rule 3", "Settings", "Model". */
FText DescribeLocation(const lotfi::model_document& Document, const lotfi::document_location& Where);

/** Number fields that show and read numbers like the .fll format (exact, '.' as decimal separator), not like the culture. */
class FNumberInterface final : public INumericTypeInterface<double>
{
public:
	virtual int32 GetMinFractionalDigits() const override
	{
		return 0;
	}

	virtual int32 GetMaxFractionalDigits() const override
	{
		return 17;
	}

	virtual void SetMinFractionalDigits(const TAttribute<TOptional<int32>>& NewValue) override
	{
	}

	virtual void SetMaxFractionalDigits(const TAttribute<TOptional<int32>>& NewValue) override
	{
	}

	virtual FString ToString(const double& Value) const override
	{
		return FormatExact(Value);
	}

	virtual TOptional<double> FromString(const FString& InString, const double& ExistingValue) override
	{
		return ParseNumber(InString);
	}

	virtual bool IsCharacterValid(TCHAR InChar) const override
	{
		return FChar::IsDigit(InChar) || InChar == TEXT('.') || InChar == TEXT('-') || InChar == TEXT('+') || FCString::Strchr(TEXT("eEnNaAiIfF"), InChar) != nullptr;
	}
};
}
