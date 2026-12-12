// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi

#include "LotfiEditorLook.h"
#include "LotfiEditorUtilities.h"
#include "SLotfiModelEditor.h"
#include "Styling/AppStyle.h"
#include "Widgets/Images/SImage.h"
#include "Widgets/Input/SNumericEntryBox.h"
#include "Widgets/Input/SSlider.h"
#include "Widgets/Layout/SBox.h"
#include "Widgets/Layout/SScrollBox.h"
#include "Widgets/Notifications/SProgressBar.h"
#include "Widgets/SBoxPanel.h"
#include "Widgets/Text/STextBlock.h"

#include <algorithm>

#define LOCTEXT_NAMESPACE "LotfiModelEditor"

using LotfiEditorUtilities::ToUnreal;

namespace LotfiTryItPrivate
{
/** Try-it values: shown rounded (the slider's resolution is far coarser than the exact text), read exactly. */
class FTryNumberInterface final : public INumericTypeInterface<double>
{
public:
	virtual int32 GetMinFractionalDigits() const override
	{
		return 0;
	}

	virtual int32 GetMaxFractionalDigits() const override
	{
		return 4;
	}

	virtual void SetMinFractionalDigits(const TAttribute<TOptional<int32>>& NewValue) override
	{
	}

	virtual void SetMaxFractionalDigits(const TAttribute<TOptional<int32>>& NewValue) override
	{
	}

	virtual FString ToString(const double& Value) const override
	{
		return LotfiEditorUtilities::FormatShort(Value, 4);
	}

	virtual TOptional<double> FromString(const FString& InString, const double& ExistingValue) override
	{
		return LotfiEditorUtilities::ParseNumber(InString);
	}

	virtual bool IsCharacterValid(TCHAR InChar) const override
	{
		return FChar::IsDigit(InChar) || InChar == TEXT('.') || InChar == TEXT('-') || InChar == TEXT('+') || InChar == TEXT('e') || InChar == TEXT('E');
	}
};

TSharedRef<SWidget> Title(const FText& Text)
{
	return SNew(STextBlock).Text(Text).Font(FAppStyle::GetFontStyle("NormalFontBold"));
}
}

void SLotfiTryIt::Construct(const FArguments& InArgs, const TSharedRef<FLotfiModelSession>& InSession)
{
	Session = InSession;
	ChildSlot[SAssignNew(Content, SBox)];
	DocumentHandle = Session->OnDocumentChanged.AddSP(this, &SLotfiTryIt::Rebuild);
	TryItHandle = Session->OnTryItChanged.AddSP(this, &SLotfiTryIt::RebuildRules);
	Rebuild();
}

SLotfiTryIt::~SLotfiTryIt()
{
	Session->OnDocumentChanged.Remove(DocumentHandle);
	Session->OnTryItChanged.Remove(TryItHandle);
}

FString SLotfiTryIt::Signature() const
{
	const lotfi::fuzzy_system* System = Session->GetTrySystem();
	if (System == nullptr)
	{
		return FString();
	}

	FString Text;
	for (const lotfi::input_variable& Input : System->inputs())
	{
		Text += TEXT("i:") + ToUnreal(Input.name) + TEXT(";");
	}

	for (const lotfi::output_variable& Output : System->outputs())
	{
		Text += TEXT("o:") + ToUnreal(Output.name) + TEXT(";");
	}

	return Text;
}

void SLotfiTryIt::Rebuild()
{
	using namespace LotfiTryItPrivate;
	const FString Current = Signature();
	if (bBuilt && Current == BuiltSignature)
	{
		RebuildRules();
		return;
	}

	bBuilt = true;

	BuiltSignature = Current;
	const lotfi::fuzzy_system* System = Session->GetTrySystem();
	if (System == nullptr)
	{
		RulesBox.Reset();
		Content->SetContent(
			SNew(SBox)
			.Padding(LotfiEditorLook::PanelPadding * 2.0f)
			[
				SNew(STextBlock)
				.AutoWrapText(true)
				.ColorAndOpacity(FSlateColor::UseSubduedForeground())
				.Text(Session->IsLoaded() ? LOCTEXT("NoSystem", "Try it evaluates the model once it has no problems.")
										  : LOCTEXT("NoSystemUnreadable", "Try it evaluates the model once its text can be read."))
			]);
		return;
	}

	static const TSharedPtr<INumericTypeInterface<double>> Numbers = MakeShared<FTryNumberInterface>();
	TSharedRef<SVerticalBox> Page = SNew(SVerticalBox);
	Page->AddSlot().AutoHeight().Padding(0.0f, 0.0f, 0.0f, LotfiEditorLook::SectionGap)
	[
		SNew(SHorizontalBox)
		.Visibility_Lambda([this]() { return Session->IsTrySystemCurrent() ? EVisibility::Collapsed : EVisibility::Visible; })
		+ SHorizontalBox::Slot()
		.AutoWidth()
		.VAlign(VAlign_Top)
		.Padding(0.0f, 1.0f, 4.0f, 0.0f)
		[
			SNew(SImage).Image(FAppStyle::GetBrush("Icons.WarningWithColor"))
		]
		+ SHorizontalBox::Slot()
		.FillWidth(1.0f)
		[
			SNew(STextBlock)
			.AutoWrapText(true)
			.Text_Lambda([this]() {
				return Session->GetTryError().IsEmpty() ? LOCTEXT("LastValid", "Showing the last valid state: the working copy has problems.")
														: FText::Format(LOCTEXT("TryError", "With the asset's Integration setting: {0}"), Session->GetTryError());
			})
		]
	];
	Page->AddSlot().AutoHeight().Padding(0.0f, 0.0f, 0.0f, LotfiEditorLook::RowGap)[Title(LOCTEXT("Inputs", "Inputs"))];
	for (int32 Index = 0; Index < static_cast<int32>(System->inputs().size()); ++Index)
	{
		const lotfi::input_variable& Input = System->inputs()[static_cast<std::size_t>(Index)];
		const double Minimum = Input.minimum;
		const double Maximum = Input.maximum;
		Page->AddSlot().AutoHeight().Padding(0.0f, LotfiEditorLook::RowGap * 0.5f)
		[
			SNew(SVerticalBox)
			+ SVerticalBox::Slot()
			.AutoHeight()
			[
				SNew(SHorizontalBox)
				+ SHorizontalBox::Slot()
				.FillWidth(1.0f)
				.VAlign(VAlign_Center)
				[
					SNew(STextBlock).Text(FText::FromString(ToUnreal(Input.name)))
				]
				+ SHorizontalBox::Slot()
				.AutoWidth()
				[
					SNew(SBox)
					.WidthOverride(LotfiEditorLook::NumberFieldWidth)
					[
						SNew(SNumericEntryBox<double>)
						.AllowSpin(false)
						.TypeInterface(Numbers)
						.Value_Lambda([this, Index]() { return Session->GetTryInputs().IsValidIndex(Index) ? TOptional<double>(Session->GetTryInputs()[Index]) : TOptional<double>(); })
						.OnValueCommitted_Lambda([this, Index](double Value, ETextCommit::Type) { Session->SetTryInput(Index, Value); })
					]
				]
			]
			+ SVerticalBox::Slot()
			.AutoHeight()
			[
				SNew(SSlider)
				.ToolTipText(FText::Format(LOCTEXT("SliderTip", "{0} to {1}"), FText::FromString(LotfiEditorUtilities::FormatShort(Minimum)),
					FText::FromString(LotfiEditorUtilities::FormatShort(Maximum))))
				.Value_Lambda([this, Index, Minimum, Maximum]() {
					return Session->GetTryInputs().IsValidIndex(Index) ? static_cast<float>((Session->GetTryInputs()[Index] - Minimum) / (Maximum - Minimum)) : 0.0f;
				})
				.OnValueChanged_Lambda([this, Index, Minimum, Maximum](float Value) {
					Session->SetTryInput(Index, Value <= 0.0f ? Minimum : Value >= 1.0f ? Maximum : Minimum + (static_cast<double>(Value) * (Maximum - Minimum)));
				})
			]
		];
	}

	Page->AddSlot().AutoHeight().Padding(0.0f, LotfiEditorLook::SectionGap, 0.0f, LotfiEditorLook::RowGap)[Title(LOCTEXT("Outputs", "Outputs"))];
	for (int32 Index = 0; Index < static_cast<int32>(System->outputs().size()); ++Index)
	{
		const lotfi::output_variable& Output = System->outputs()[static_cast<std::size_t>(Index)];
		Page->AddSlot().AutoHeight().Padding(0.0f, LotfiEditorLook::RowGap * 0.5f)
		[
			SNew(SVerticalBox)
			+ SVerticalBox::Slot()
			.AutoHeight()
			[
				SNew(SHorizontalBox)
				+ SHorizontalBox::Slot()
				.FillWidth(1.0f)
				.VAlign(VAlign_Center)
				[
					SNew(STextBlock).Text(FText::FromString(ToUnreal(Output.name)))
				]
				+ SHorizontalBox::Slot()
				.AutoWidth()
				.VAlign(VAlign_Center)
				[
					SNew(STextBlock)
					.Font(FAppStyle::GetFontStyle("NormalFontBold"))
					.Text_Lambda([this, Index]() {
						const std::optional<lotfi::explanation>& Explained = Session->GetExplanation();
						if (!Explained || static_cast<std::size_t>(Index) >= Explained->outputs.size())
						{
							return FText::GetEmpty();
						}

						const FString Value = LotfiEditorUtilities::FormatShort(Explained->outputs[static_cast<std::size_t>(Index)]);
						return Explained->defaults[static_cast<std::size_t>(Index)] ? FText::Format(LOCTEXT("DefaultValue", "{0} (default: no rule fired)"), FText::FromString(Value))
																					: FText::FromString(Value);
					})
				]
			]
			+ SVerticalBox::Slot()
			.AutoHeight()
			[
				SNew(SLotfiPlot)
				.Height(LotfiEditorLook::OutputPlotHeight)
				.Data_Lambda([this, Index]() { return LotfiModelEditor::OutputPlot(*Session, Index); })
			]
		];
	}

	Page->AddSlot().AutoHeight().Padding(0.0f, LotfiEditorLook::SectionGap, 0.0f, LotfiEditorLook::RowGap)[Title(LOCTEXT("Firing", "Rules that fire"))];
	Page->AddSlot().AutoHeight()[SAssignNew(RulesBox, SBox)];
	Content->SetContent(SNew(SScrollBox) + SScrollBox::Slot().Padding(LotfiEditorLook::PanelPadding)[Page]);
	RebuildRules();
}

void SLotfiTryIt::RebuildRules()
{
	if (!RulesBox.IsValid())
	{
		return;
	}

	const lotfi::fuzzy_system* System = Session->GetTrySystem();
	const std::optional<lotfi::explanation>& Explained = Session->GetExplanation();
	if (System == nullptr || !Explained)
	{
		RulesBox->SetContent(SNullWidget::NullWidget);
		return;
	}

	// The rules that fire, strongest first (ties in rule order).
	std::vector<std::size_t> Order;
	for (std::size_t Index = 0; Index < Explained->rules.size(); ++Index)
	{
		if (Explained->rules[Index].activation > 0.0)
		{
			Order.push_back(Index);
		}
	}

	std::stable_sort(Order.begin(), Order.end(), [&Explained](std::size_t Left, std::size_t Right) { return Explained->rules[Left].activation > Explained->rules[Right].activation; });
	TSharedRef<SVerticalBox> Rows = SNew(SVerticalBox);
	for (const std::size_t Index : Order)
	{
		const double Activation = Explained->rules[Index].activation;
		Rows->AddSlot().AutoHeight().Padding(0.0f, 2.0f)
		[
			// The bar and the value on the first line of the rule's text.
			SNew(SHorizontalBox)
			+ SHorizontalBox::Slot()
			.AutoWidth()
			.VAlign(VAlign_Top)
			.Padding(0.0f, 5.0f, 0.0f, 0.0f)
			[
				SNew(SBox)
				.WidthOverride(LotfiEditorLook::ActivationBarWidth)
				.HeightOverride(LotfiEditorLook::ActivationBarHeight)
				[
					SNew(SProgressBar).Percent(static_cast<float>(FMath::Clamp(Activation, 0.0, 1.0)))
				]
			]
			+ SHorizontalBox::Slot()
			.AutoWidth()
			.VAlign(VAlign_Top)
			.Padding(LotfiEditorLook::RuleGap, 1.0f, 0.0f, 0.0f)
			[
				SNew(SBox)
				.WidthOverride(LotfiEditorLook::ActivationValueWidth)
				[
					SNew(STextBlock)
					.Font(FAppStyle::GetFontStyle("SmallFont"))
					.ColorAndOpacity(FSlateColor::UseSubduedForeground())
					.Text(FText::FromString(LotfiEditorUtilities::FormatShort(Activation, 2)))
				]
			]
			+ SHorizontalBox::Slot()
			.AutoWidth()
			.VAlign(VAlign_Top)
			[
				SNew(SBox)
				.WidthOverride(20.0f)
				[
					SNew(STextBlock)
					.Justification(ETextJustify::Right)
					.ColorAndOpacity(FSlateColor::UseSubduedForeground())
					.ToolTipText(LOCTEXT("RuleNumberTip", "The rule's number on the Rules page"))
					.Text(FText::FromString(FString::FromInt(static_cast<int32>(Index) + 1)))
				]
			]
			+ SHorizontalBox::Slot()
			.FillWidth(1.0f)
			.VAlign(VAlign_Top)
			.Padding(LotfiEditorLook::RuleGap, 0.0f, 0.0f, 0.0f)
			[
				SNew(STextBlock)
				.Font(LotfiEditorLook::RuleFont())
				.AutoWrapText(true)
				.Text(FText::FromString(Index < System->rules().size() ? ToUnreal(System->rules()[Index]) : FString()))
			]
		];
	}

	if (Order.empty())
	{
		Rows->AddSlot().AutoHeight()
		[
			SNew(STextBlock).Text(LOCTEXT("NoneFire", "No rule fires for these inputs.")).ColorAndOpacity(FSlateColor::UseSubduedForeground())
		];
	}

	RulesBox->SetContent(Rows);
}

#undef LOCTEXT_NAMESPACE
