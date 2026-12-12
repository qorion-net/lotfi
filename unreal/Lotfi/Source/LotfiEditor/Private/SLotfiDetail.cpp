// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi

#include "EditorFramework/AssetImportData.h"
#include "EditorReimportHandler.h"
#include "Framework/Application/SlateApplication.h"
#include "Framework/MultiBox/MultiBoxBuilder.h"
#include "Framework/Text/BaseTextLayoutMarshaller.h"
#include "Framework/Text/SlateTextRun.h"
#include "Framework/Text/TextLayout.h"
#include "HAL/FileManager.h"
#include "HAL/PlatformProcess.h"
#include "LotfiEditorLook.h"
#include "LotfiEditorUtilities.h"
#include "LotfiSystem.h"
#include "Misc/FileHelper.h"
#include "Misc/Paths.h"
#include "SLotfiModelEditor.h"
#include "Styling/AppStyle.h"
#include "Widgets/Images/SImage.h"
#include "Widgets/Input/SButton.h"
#include "Widgets/Input/SCheckBox.h"
#include "Widgets/Input/SComboButton.h"
#include "Widgets/Input/SEditableTextBox.h"
#include "Widgets/Input/SMultiLineEditableTextBox.h"
#include "Widgets/Input/SNumericEntryBox.h"
#include "Widgets/Layout/SBorder.h"
#include "Widgets/Layout/SBox.h"
#include "Widgets/Layout/SScrollBox.h"
#include "Widgets/Layout/SSeparator.h"
#include "Widgets/Layout/SWrapBox.h"
#include "Widgets/Notifications/SProgressBar.h"
#include "Widgets/SBoxPanel.h"
#include "Widgets/Text/SInlineEditableTextBlock.h"
#include "Widgets/Text/STextBlock.h"
#include "Widgets/Views/SHeaderRow.h"
#include "Widgets/Views/SListView.h"

#define LOCTEXT_NAMESPACE "LotfiModelEditor"

using LotfiEditorUtilities::ToStd;
using LotfiEditorUtilities::ToUnreal;

namespace LotfiDetailPrivate
{
const FName MarkerColumn(TEXT("Marker"));
const FName NameColumn(TEXT("Name"));
const FName TypeColumn(TEXT("Type"));
const FName ParametersColumn(TEXT("Parameters"));
const FName HeightColumn(TEXT("Height"));
const FName RemoveColumn(TEXT("Remove"));

TSharedPtr<INumericTypeInterface<double>> Numbers()
{
	static TSharedPtr<INumericTypeInterface<double>> Interface = MakeShared<LotfiEditorUtilities::FNumberInterface>();
	return Interface;
}

/** A number field that shows and reads numbers like the .fll format (independent of the culture), at a fixed width. */
TSharedRef<SWidget> NumberField(TFunction<double()> Value, TFunction<void(double)> Commit, float Width, const FText& ToolTip = FText::GetEmpty())
{
	return SNew(SHorizontalBox)
		+ SHorizontalBox::Slot()
		.AutoWidth()
		[
			SNew(SBox)
			.WidthOverride(Width)
			[
				SNew(SNumericEntryBox<double>)
				.AllowSpin(false)
				.TypeInterface(Numbers())
				.ToolTipText(ToolTip)
				.Value_Lambda([Value]() { return TOptional<double>(Value()); })
				.OnValueCommitted_Lambda([Value, Commit](double NewValue, ETextCommit::Type) {
					// Bit-level comparison: -0 differs from 0 and NaN equals NaN, as in the .fll text.
					const double Old = Value();
					if (FMemory::Memcmp(&NewValue, &Old, sizeof(double)) != 0 && !(FMath::IsNaN(NewValue) && FMath::IsNaN(Old)))
					{
						Commit(NewValue);
					}
				})
			]
		];
}

/** Rule text with the position of its problem marked: the offending token in the error colour (the text wraps). */
class FRuleTextMarshaller final : public FBaseTextLayoutMarshaller
{
public:
	explicit FRuleTextMarshaller(TFunction<int32()> InErrorColumn)
		: ErrorColumn(MoveTemp(InErrorColumn))
	{
	}

	static const FTextBlockStyle& NormalStyle()
	{
		static const FTextBlockStyle Style = FTextBlockStyle(FAppStyle::Get().GetWidgetStyle<FTextBlockStyle>("NormalText")).SetFont(LotfiEditorLook::RuleFont());
		return Style;
	}

	/** The editor's text box style with the rule font. */
	static const FEditableTextBoxStyle& BoxStyle()
	{
		static const FEditableTextBoxStyle Style = FEditableTextBoxStyle(FAppStyle::Get().GetWidgetStyle<FEditableTextBoxStyle>("NormalEditableTextBox")).SetTextStyle(NormalStyle());
		return Style;
	}

	virtual void SetText(const FString& Source, FTextLayout& Layout) override
	{
		static const FTextBlockStyle Error = FTextBlockStyle(NormalStyle()).SetColorAndOpacity(FStyleColors::Error);

		// The column counts code points of the rule; the text has no characters outside the BMP in practice, and a
		// surrogate pair only shifts the mark.
		int32 Start = ErrorColumn() - 1;
		int32 End = Start;
		if (Start >= 0 && Start < Source.Len())
		{
			// The token at the column: a word, or a single other character.
			const auto IsWord = [&Source](int32 Index) { return FChar::IsAlnum(Source[Index]) || Source[Index] == TEXT('_'); };
			const bool bWord = IsWord(Start);
			End = Start + 1;
			while (bWord && End < Source.Len() && IsWord(End))
			{
				++End;
			}
		}

		TArray<FTextLayout::FNewLineData> Lines;
		int32 LineStart = 0;
		while (LineStart <= Source.Len())
		{
			int32 LineEnd = LineStart;
			while (LineEnd < Source.Len() && Source[LineEnd] != TEXT('\n'))
			{
				++LineEnd;
			}

			TSharedRef<FString> Line = MakeShared<FString>(Source.Mid(LineStart, LineEnd - LineStart));
			TArray<TSharedRef<IRun>> Runs;
			const int32 A = FMath::Clamp(Start - LineStart, 0, Line->Len());
			const int32 B = FMath::Clamp(End - LineStart, 0, Line->Len());
			for (const TTuple<int32, int32, bool>& Piece : {MakeTuple(0, A, false), MakeTuple(A, B, true), MakeTuple(B, Line->Len(), false)})
			{
				if (Piece.Get<1>() > Piece.Get<0>())
				{
					Runs.Add(FSlateTextRun::Create(FRunInfo(), Line, Piece.Get<2>() ? Error : NormalStyle(), FTextRange(Piece.Get<0>(), Piece.Get<1>())));
				}
			}

			if (Runs.Num() == 0)
			{
				Runs.Add(FSlateTextRun::Create(FRunInfo(), Line, NormalStyle(), FTextRange(0, 0)));
			}

			Lines.Emplace(Line, MoveTemp(Runs));
			LineStart = LineEnd + 1;
		}

		Layout.AddLines(Lines);
	}

	virtual void GetText(FString& Target, const FTextLayout& Layout) override
	{
		Layout.GetAsText(Target);
	}

private:
	TFunction<int32()> ErrorColumn;
};

/** The problems a function finds, as error lines (collapsed when there are none). */
TSharedRef<SWidget> ProblemLine(TFunction<FText()> Message)
{
	return SNew(SHorizontalBox)
		.Visibility_Lambda([Message]() { return Message().IsEmpty() ? EVisibility::Collapsed : EVisibility::Visible; })
		+ SHorizontalBox::Slot()
		.AutoWidth()
		.VAlign(VAlign_Top)
		.Padding(0.0f, 1.0f, 4.0f, 0.0f)
		[
			SNew(SImage).Image(FAppStyle::GetBrush("Icons.ErrorWithColor"))
		]
		+ SHorizontalBox::Slot()
		.FillWidth(1.0f)
		[
			SNew(STextBlock).Text_Lambda([Message]() { return Message(); }).AutoWrapText(true).ColorAndOpacity(FStyleColors::Error)
		];
}

FText JoinMessages(const TArray<FLotfiProblem>& Problems)
{
	FString Text;
	for (const FLotfiProblem& Problem : Problems)
	{
		Text += (Text.IsEmpty() ? TEXT("") : TEXT("\n")) + Problem.Message.ToString();
	}

	return FText::FromString(Text);
}

/** A widget at a fixed width, left-aligned in a wider cell. */
TSharedRef<SWidget> Fixed(float Width, const TSharedRef<SWidget>& Widget)
{
	return SNew(SHorizontalBox) + SHorizontalBox::Slot().AutoWidth()[SNew(SBox).WidthOverride(Width)[Widget]];
}

/** A labelled row of a settings grid, with the problems of its field under it. */
TSharedRef<SWidget> FieldRow(const FText& Label, const TSharedRef<SWidget>& Field, TFunction<FText()> Problems = nullptr)
{
	TSharedRef<SVerticalBox> Box = SNew(SVerticalBox)
		+ SVerticalBox::Slot()
		.AutoHeight()
		[
			SNew(SHorizontalBox)
			+ SHorizontalBox::Slot()
			.AutoWidth()
			.VAlign(VAlign_Center)
			[
				SNew(SBox)
				.WidthOverride(LotfiEditorLook::LabelColumnWidth)
				[
					SNew(STextBlock).Text(Label).ColorAndOpacity(FSlateColor::UseSubduedForeground())
				]
			]
			+ SHorizontalBox::Slot()
			.FillWidth(1.0f)
			.VAlign(VAlign_Center)
			[
				Field
			]
		];
	if (Problems)
	{
		Box->AddSlot().AutoHeight().Padding(LotfiEditorLook::LabelColumnWidth, 2.0f, 0.0f, 0.0f)[ProblemLine(Problems)];
	}

	return SNew(SBox).Padding(FMargin(0.0f, LotfiEditorLook::RowGap * 0.5f))[Box];
}

/** A combo button whose menu lists names; the current one is shown. */
TSharedRef<SWidget> ChoiceField(TFunction<FText()> Current, const TArray<FText>& Names, TFunction<void(int32)> Choose, float Width = 200.0f)
{
	return SNew(SBox)
		.WidthOverride(Width)
		.HAlign(HAlign_Left)
		[
			SNew(SComboButton)
			.OnGetMenuContent_Lambda([Names, Choose]() {
				FMenuBuilder Menu(true, nullptr);
				for (int32 Index = 0; Index < Names.Num(); ++Index)
				{
					Menu.AddMenuEntry(Names[Index], FText::GetEmpty(), FSlateIcon(), FUIAction(FExecuteAction::CreateLambda([Choose, Index]() { Choose(Index); })));
				}

				return Menu.MakeWidget();
			})
			.ButtonContent()
			[
				SNew(STextBlock).Text_Lambda([Current]() { return Current(); })
			]
		];
}

TArray<FText> TNormNames()
{
	TArray<FText> Names;
	for (int32 Index = 0; Index <= static_cast<int32>(lotfi::tnorm::nilpotent_minimum); ++Index)
	{
		Names.Add(FText::FromString(ToUnreal(lotfi::name_of(static_cast<lotfi::tnorm>(Index)))));
	}

	return Names;
}

TArray<FText> SNormNames()
{
	TArray<FText> Names;
	for (int32 Index = 0; Index <= static_cast<int32>(lotfi::snorm::unbounded_sum); ++Index)
	{
		Names.Add(FText::FromString(ToUnreal(lotfi::name_of(static_cast<lotfi::snorm>(Index)))));
	}

	return Names;
}

FText TypeName(lotfi::term_type Type)
{
	return FText::FromString(ToUnreal(lotfi::name_of(Type)));
}

TSharedRef<SWidget> SectionTitle(const FText& Text)
{
	return SNew(STextBlock).Text(Text).Font(FAppStyle::GetFontStyle("NormalFontBold"));
}

/** What a term row shows: one term of one variable of a session. */
struct FTermRowContext
{
	TSharedPtr<FLotfiModelSession> Session;
	bool bInput = true;
	int32 Variable = INDEX_NONE;
	int32 Term = INDEX_NONE;
	TMap<int32, TWeakPtr<SInlineEditableTextBlock>>* Names = nullptr;
};

/** A row of the terms table. */
class SLotfiTermRow : public SMultiColumnTableRow<TSharedPtr<FLotfiTermItem>>
{
public:
	SLATE_BEGIN_ARGS(SLotfiTermRow)
	{
	}
	SLATE_END_ARGS()

	void Construct(const FArguments& InArgs, const TSharedRef<STableViewBase>& Owner, const FTermRowContext& Context)
	{
		Session = Context.Session;
		bInput = Context.bInput;
		Variable = Context.Variable;
		Term = Context.Term;
		Names = Context.Names;
		SMultiColumnTableRow<TSharedPtr<FLotfiTermItem>>::Construct(FSuperRowType::FArguments().Padding(FMargin(0.0f, 2.0f)), Owner);
	}

	virtual TSharedRef<SWidget> GenerateWidgetForColumn(const FName& Column) override
	{
		if (Column == MarkerColumn)
		{
			return SNew(SBox)
				.HAlign(HAlign_Center)
				.VAlign(VAlign_Center)
				[
					SNew(SBox)
					.WidthOverride(LotfiEditorLook::MarkerSize)
					.HeightOverride(LotfiEditorLook::MarkerSize)
					[
						SNew(SImage).Image(FAppStyle::GetBrush("WhiteBrush")).ColorAndOpacity(LotfiEditorLook::TermColor(Term))
					]
				];
		}

		if (Column == NameColumn)
		{
			TSharedPtr<SInlineEditableTextBlock> Name;
			TSharedRef<SWidget> Cell = SNew(SBox)
				.VAlign(VAlign_Center)
				.Padding(FMargin(4.0f, 0.0f))
				[
					SAssignNew(Name, SInlineEditableTextBlock)
					.Text_Lambda([this]() { return FText::FromString(ToUnreal(Get() != nullptr ? Get()->name : std::string())); })
					.IsSelected(this, &SLotfiTermRow::IsSelectedExclusively)
					.OnVerifyTextChanged_Lambda([this](const FText& Text, FText& OutError) {
						const lotfi::document_variable* Owner = Owning();
						const std::string Problem = Owner != nullptr ? lotfi::term_name_problem(*Owner, bInput, static_cast<std::size_t>(Term), ToStd(Text.ToString())) : std::string();
						OutError = FText::FromString(ToUnreal(Problem));
						return Problem.empty();
					})
					.OnTextCommitted_Lambda([this](const FText& Text, ETextCommit::Type) {
						if (Get() != nullptr && ToStd(Text.ToString()) != Get()->name)
						{
							Session->Rename(bInput, Variable, Term, Text.ToString());
						}
					})
				];
			Names->Add(Term, Name);
			return Cell;
		}

		if (Column == TypeColumn)
		{
			TArray<FText> Types;
			for (int32 Index = 0; Index <= static_cast<int32>(lotfi::term_type::linear); ++Index)
			{
				Types.Add(TypeName(static_cast<lotfi::term_type>(Index)));
			}

			return SNew(SBox)
				.VAlign(VAlign_Center)
				.Padding(FMargin(2.0f, 0.0f))
				[
					ChoiceField([this]() { return Get() != nullptr ? TypeName(Get()->type) : FText::GetEmpty(); }, Types,
						[this](int32 Index) {
							const lotfi::term_type Type = static_cast<lotfi::term_type>(Index);
							Session->Edit(LOCTEXT("ChangeTermType", "Change Term Type"), true, [this, Type](lotfi::model_document& Document) {
								lotfi::set_term_type(Document, bInput, static_cast<std::size_t>(Variable), static_cast<std::size_t>(Term), Type);
							});
						},
						138.0f)
				];
		}

		if (Column == ParametersColumn)
		{
			return BuildParameters();
		}

		if (Column == HeightColumn)
		{
			// Every type but Constant and Linear has a height (1 when the text omits it).
			const lotfi::document_term* Current = Get();
			if (Current == nullptr || Current->type == lotfi::term_type::constant || Current->type == lotfi::term_type::linear)
			{
				return SNullWidget::NullWidget;
			}

			return SNew(SBox)
				.VAlign(VAlign_Top)
				.Padding(FMargin(2.0f, 1.0f))
				[
					NumberField(
						[this]() {
							const lotfi::document_term* Now = Get();
							return Now != nullptr ? lotfi::term_height(*Now, Session->GetDocument().inputs.size()) : 1.0;
						},
						[this](double Value) {
							Session->Edit(LOCTEXT("SetHeight", "Set Term Height"), false, [this, Value](lotfi::model_document& Document) {
								lotfi::document_term& Target = lotfi::variables_of(Document, bInput)[static_cast<std::size_t>(Variable)].terms[static_cast<std::size_t>(Term)];
								lotfi::set_term_height(Target, Value, Document.inputs.size());
							});
						},
						LotfiEditorLook::ParameterFieldWidth, LOCTEXT("HeightTip", "The term's height (its largest membership degree)"))
				];
		}

		return SNew(SBox)
			.VAlign(VAlign_Center)
			[
				SNew(SButton)
				.ButtonStyle(FAppStyle::Get(), "SimpleButton")
				.ToolTipText(LOCTEXT("RemoveTermTip", "Remove the term (Delete). Rules that use it stay and are marked."))
				.OnClicked_Lambda([this]() {
					Session->Edit(LOCTEXT("RemoveTerm", "Remove Term"), true, [this](lotfi::model_document& Document) {
						lotfi::remove_term(Document, bInput, static_cast<std::size_t>(Variable), static_cast<std::size_t>(Term));
					});
					return FReply::Handled();
				})
				[
					SNew(SImage).Image(FAppStyle::GetBrush("Icons.Delete")).ColorAndOpacity(FSlateColor::UseForeground())
				]
			];
	}

private:
	const lotfi::document_variable* Owning() const
	{
		const std::vector<lotfi::document_variable>& Variables = bInput ? Session->GetDocument().inputs : Session->GetDocument().outputs;
		return Variable >= 0 && static_cast<std::size_t>(Variable) < Variables.size() ? &Variables[static_cast<std::size_t>(Variable)] : nullptr;
	}

	const lotfi::document_term* Get() const
	{
		const lotfi::document_variable* Owner = Owning();
		return Owner != nullptr && Term >= 0 && static_cast<std::size_t>(Term) < Owner->terms.size() ? &Owner->terms[static_cast<std::size_t>(Term)] : nullptr;
	}

	TSharedRef<SWidget> BuildParameters()
	{
		TSharedRef<SWrapBox> Fields = SNew(SWrapBox).UseAllottedSize(true).InnerSlotPadding(FVector2D(8.0f, 2.0f));
		const lotfi::document_term* Current = Get();
		if (Current != nullptr)
		{
			// The height has a column of its own.
			const std::size_t Inputs = Session->GetDocument().inputs.size();
			std::vector<std::string> ParameterNames = lotfi::parameter_names(*Current, Inputs);
			if (!ParameterNames.empty() && ParameterNames.back() == "height")
			{
				ParameterNames.pop_back();
			}

			for (std::size_t Index = 0; Index < ParameterNames.size(); ++Index)
			{
				Fields->AddSlot()[Parameter(FText::FromString(ToUnreal(ParameterNames[Index])), [this, Index]() {
					const lotfi::document_term* Now = Get();
					return Now != nullptr && Index < Now->parameters.size() ? Now->parameters[Index] : 0.0;
				},
					[this, Index](double Value) {
						Session->Edit(LOCTEXT("SetParameter", "Set Term Parameter"), false, [this, Index, Value](lotfi::model_document& Document) {
							std::vector<lotfi::document_variable>& Variables = lotfi::variables_of(Document, bInput);
							std::vector<double>& Values = Variables[static_cast<std::size_t>(Variable)].terms[static_cast<std::size_t>(Term)].parameters;
							if (Index < Values.size())
							{
								Values[Index] = Value;
							}
						});
					})];
			}
		}

		return SNew(SVerticalBox)
			+ SVerticalBox::Slot()
			.AutoHeight()
			.Padding(FMargin(4.0f, 1.0f))
			[
				Fields
			]
			+ SVerticalBox::Slot()
			.AutoHeight()
			.Padding(FMargin(4.0f, 2.0f))
			[
				ProblemLine([this]() { return JoinMessages(Session->ProblemsAt(lotfi::document_part::term, bInput, Variable, Term)); })
			];
	}

	TSharedRef<SWidget> Parameter(const FText& Name, TFunction<double()> Value, TFunction<void(double)> Commit)
	{
		return SNew(SHorizontalBox)
			+ SHorizontalBox::Slot()
			.AutoWidth()
			.VAlign(VAlign_Center)
			.Padding(0.0f, 0.0f, 4.0f, 0.0f)
			[
				SNew(STextBlock).Text(Name).Font(FAppStyle::GetFontStyle("SmallFont")).ColorAndOpacity(FSlateColor::UseSubduedForeground())
			]
			+ SHorizontalBox::Slot()
			.AutoWidth()
			[
				NumberField(Value, Commit, LotfiEditorLook::ParameterFieldWidth)
			];
	}

	TSharedPtr<FLotfiModelSession> Session;
	bool bInput = true;
	int32 Variable = INDEX_NONE;
	int32 Term = INDEX_NONE;
	TMap<int32, TWeakPtr<SInlineEditableTextBlock>>* Names = nullptr;
};

class FRuleDragDrop final : public FDragDropOperation
{
public:
	DRAG_DROP_OPERATOR_TYPE(FRuleDragDrop, FDragDropOperation)

	int32 Index = INDEX_NONE;

	static TSharedRef<FRuleDragDrop> New(int32 InIndex)
	{
		TSharedRef<FRuleDragDrop> Operation = MakeShared<FRuleDragDrop>();
		Operation->Index = InIndex;
		Operation->Construct();
		return Operation;
	}

	virtual TSharedPtr<SWidget> GetDefaultDecorator() const override
	{
		return SNew(SBorder).BorderImage(FAppStyle::GetBrush("Menu.Background")).Padding(6.0f)[SNew(STextBlock).Text(FText::Format(LOCTEXT("MoveRuleDecorator", "Rule {0}"), FText::FromString(FString::FromInt(Index + 1))))];
	}
};
}

// ---------------------------------------------------------------------------------------------------------------------

void SLotfiDetail::Construct(const FArguments& InArgs, const TSharedRef<FLotfiModelSession>& InSession)
{
	Session = InSession;
	ChildSlot[SAssignNew(Content, SBox)];
	DocumentHandle = Session->OnDocumentChanged.AddSP(this, &SLotfiDetail::Rebuild);
	SelectionHandle = Session->OnSelectionChanged.AddSP(this, &SLotfiDetail::Rebuild);
	Rebuild();
}

SLotfiDetail::~SLotfiDetail()
{
	Session->OnDocumentChanged.Remove(DocumentHandle);
	Session->OnSelectionChanged.Remove(SelectionHandle);
}

void SLotfiDetail::Rebuild()
{
	const FLotfiSelection& Selection = Session->GetSelection();
	const bool bSamePage = BuiltLoaded == Session->IsLoaded() && BuiltVersion == Session->GetStructureVersion() && BuiltPage == Selection.Page
		&& (!Selection.IsVariablePage() || BuiltVariable == Selection.Variable);
	if (bSamePage)
	{
		// Values or problems changed (the fields follow by themselves; the rule texts' marks are laid out again), or only
		// the selected term or rule: follow it in the lists.
		for (const TWeakPtr<ITextLayoutMarshaller>& Marshaller : RuleMarshallers)
		{
			if (const TSharedPtr<ITextLayoutMarshaller> Pinned = Marshaller.Pin())
			{
				Pinned->MakeDirty();
			}
		}

		TGuardValue<bool> Guard(bSyncing, true);
		if (TermList.IsValid() && Selection.IsVariablePage())
		{
			if (TermItems.IsValidIndex(Selection.Term))
			{
				TermList->SetSelection(TermItems[Selection.Term], ESelectInfo::Direct);
			}
			else
			{
				TermList->ClearSelection();
			}
		}

		if (RuleList.IsValid() && Selection.Page == ELotfiPage::Rules && RuleItems.IsValidIndex(Selection.Rule))
		{
			RuleList->SetSelection(RuleItems[Selection.Rule], ESelectInfo::Direct);
			RuleList->RequestScrollIntoView(RuleItems[Selection.Rule]);
		}

		return;
	}

	BuiltLoaded = Session->IsLoaded();
	BuiltVersion = Session->GetStructureVersion();
	BuiltPage = Selection.Page;
	BuiltVariable = Selection.Variable;
	TermList.Reset();
	RuleList.Reset();
	TermNames.Reset();
	RuleTexts.Reset();
	RuleMarshallers.Reset();

	TSharedRef<SWidget> Page = !Session->IsLoaded() ? BuildErrorPage()
		: Selection.IsVariablePage()				 ? BuildVariablePage(Selection.IsInput(), Selection.Variable)
		: Selection.Page == ELotfiPage::Rules		 ? BuildRulesPage()
													 : BuildSettingsPage();
	Content->SetContent(Page);
	RegisterActiveTimer(0.0f, FWidgetActiveTimerDelegate::CreateLambda([this](double, float) {
		ApplyPendingFocus();
		return EActiveTimerReturnType::Stop;
	}));
}

void SLotfiDetail::ApplyPendingFocus()
{
	if (PendingTermRename != INDEX_NONE)
	{
		if (const TWeakPtr<SInlineEditableTextBlock>* Name = TermNames.Find(PendingTermRename))
		{
			if (TSharedPtr<SInlineEditableTextBlock> Block = Name->Pin())
			{
				Block->EnterEditingMode();
				PendingTermRename = INDEX_NONE;
			}
		}
	}

	if (PendingRuleFocus != INDEX_NONE)
	{
		if (const TWeakPtr<SMultiLineEditableTextBox>* Text = RuleTexts.Find(PendingRuleFocus))
		{
			if (TSharedPtr<SMultiLineEditableTextBox> Box = Text->Pin())
			{
				FSlateApplication::Get().SetKeyboardFocus(Box, EFocusCause::SetDirectly);
				PendingRuleFocus = INDEX_NONE;
			}
		}
	}
}

TSharedRef<SWidget> SLotfiDetail::BuildVariablePage(bool bInput, int32 Variable)
{
	using namespace LotfiDetailPrivate;
	const auto Owner = [this, bInput, Variable]() -> const lotfi::document_variable* {
		const std::vector<lotfi::document_variable>& Variables = bInput ? Session->GetDocument().inputs : Session->GetDocument().outputs;
		return Variable >= 0 && static_cast<std::size_t>(Variable) < Variables.size() ? &Variables[static_cast<std::size_t>(Variable)] : nullptr;
	};
	const auto FieldProblems = [this, bInput, Variable](lotfi::document_field Field) {
		return [this, bInput, Variable, Field]() {
			TArray<FLotfiProblem> Found = Session->ProblemsAt(lotfi::document_part::variable, bInput, Variable);
			Found.RemoveAll([Field](const FLotfiProblem& Problem) { return Problem.Where.field != Field; });
			return JoinMessages(Found);
		};
	};
	const auto SetVariable = [this, bInput, Variable](const FText& Description, TFunction<void(lotfi::document_variable&)> Change) {
		Session->Edit(Description, false, [bInput, Variable, &Change](lotfi::model_document& Document) {
			std::vector<lotfi::document_variable>& Variables = lotfi::variables_of(Document, bInput);
			if (Variable >= 0 && static_cast<std::size_t>(Variable) < Variables.size())
			{
				Change(Variables[static_cast<std::size_t>(Variable)]);
			}
		});
	};

	TSharedRef<SVerticalBox> Fields = SNew(SVerticalBox);
	Fields->AddSlot().AutoHeight().Padding(0.0f, 0.0f, 0.0f, LotfiEditorLook::RowGap)
	[
		SNew(STextBlock)
		.Text(bInput ? LOCTEXT("InputVariable", "Input variable") : LOCTEXT("OutputVariable", "Output variable"))
		.Font(FAppStyle::GetFontStyle("SmallFont"))
		.ColorAndOpacity(FSlateColor::UseSubduedForeground())
	];
	Fields->AddSlot().AutoHeight()
	[
		FieldRow(LOCTEXT("Name", "Name"),
			Fixed(LotfiEditorLook::NameFieldWidth,
				SNew(SEditableTextBox)
				.Text_Lambda([Owner]() { return FText::FromString(ToUnreal(Owner() != nullptr ? Owner()->name : std::string())); })
				.OnVerifyTextChanged_Lambda([this, bInput, Variable](const FText& Text, FText& OutError) {
					const std::string Problem = lotfi::variable_name_problem(Session->GetDocument(), bInput, static_cast<std::size_t>(Variable), ToStd(Text.ToString()));
					OutError = FText::FromString(ToUnreal(Problem));
					return Problem.empty();
				})
				.OnTextCommitted_Lambda([this, bInput, Variable, Owner](const FText& Text, ETextCommit::Type) {
					if (Owner() != nullptr && ToStd(Text.ToString()) != Owner()->name)
					{
						Session->Rename(bInput, Variable, INDEX_NONE, Text.ToString());
					}
				})),
			FieldProblems(lotfi::document_field::name))
	];
	Fields->AddSlot().AutoHeight()
	[
		FieldRow(LOCTEXT("Range", "Range"),
			SNew(SHorizontalBox)
			+ SHorizontalBox::Slot()
			.AutoWidth()
			[
				NumberField([Owner]() { return Owner() != nullptr ? Owner()->minimum : 0.0; },
					[SetVariable](double Value) { SetVariable(LOCTEXT("SetMinimum", "Set Range"), [Value](lotfi::document_variable& Target) { Target.minimum = Value; }); },
					LotfiEditorLook::NumberFieldWidth, LOCTEXT("MinimumTip", "The lower end of the range"))
			]
			+ SHorizontalBox::Slot()
			.AutoWidth()
			.VAlign(VAlign_Center)
			.Padding(6.0f, 0.0f)
			[
				SNew(STextBlock).Text(LOCTEXT("To", "to")).ColorAndOpacity(FSlateColor::UseSubduedForeground())
			]
			+ SHorizontalBox::Slot()
			.AutoWidth()
			[
				NumberField([Owner]() { return Owner() != nullptr ? Owner()->maximum : 1.0; },
					[SetVariable](double Value) { SetVariable(LOCTEXT("SetMaximum", "Set Range"), [Value](lotfi::document_variable& Target) { Target.maximum = Value; }); },
					LotfiEditorLook::NumberFieldWidth, LOCTEXT("MaximumTip", "The upper end of the range"))
			],
			FieldProblems(lotfi::document_field::range))
	];

	if (bInput)
	{
		const TArray<FText> Policies{LOCTEXT("Clamp", "Clamp"), LOCTEXT("Allow", "Allow"), LOCTEXT("Throw", "Throw")};
		Fields->AddSlot().AutoHeight()
		[
			FieldRow(LOCTEXT("OutOfRange", "Out of range"),
				SNew(SHorizontalBox)
				.ToolTipText(LOCTEXT("OutOfRangeTip", "Clamp: values outside the range are clamped (lock-range: true). Allow: used as they are. Throw: the evaluation fails (# lotfi: out-of-range Throw)."))
				+ SHorizontalBox::Slot()
				.AutoWidth()
				[
					ChoiceField([Owner, Policies]() { return Owner() != nullptr ? Policies[static_cast<int32>(Owner()->policy)] : FText::GetEmpty(); }, Policies,
						[SetVariable](int32 Index) {
							SetVariable(LOCTEXT("SetPolicy", "Set Out-of-Range Policy"), [Index](lotfi::document_variable& Target) { Target.policy = static_cast<lotfi::out_of_range_policy>(Index); });
						})
				],
				FieldProblems(lotfi::document_field::policy))
		];
	}
	else
	{
		TArray<FText> Defuzzifiers;
		for (int32 Index = 0; Index <= static_cast<int32>(lotfi::defuzzifier_kind::weighted_sum); ++Index)
		{
			Defuzzifiers.Add(FText::FromString(ToUnreal(lotfi::name_of(static_cast<lotfi::defuzzifier_kind>(Index)))));
		}

		Fields->AddSlot().AutoHeight()
		[
			FieldRow(LOCTEXT("Defuzzifier", "Defuzzifier"),
				ChoiceField([Owner, Defuzzifiers]() { return Owner() != nullptr ? Defuzzifiers[static_cast<int32>(Owner()->defuzzifier)] : FText::GetEmpty(); }, Defuzzifiers,
					[SetVariable](int32 Index) {
						SetVariable(LOCTEXT("SetDefuzzifier", "Set Defuzzifier"), [Index](lotfi::document_variable& Target) { Target.defuzzifier = static_cast<lotfi::defuzzifier_kind>(Index); });
					}),
				FieldProblems(lotfi::document_field::defuzzifier))
		];
		Fields->AddSlot().AutoHeight()
		[
			FieldRow(LOCTEXT("Default", "Default"),
				NumberField([Owner]() { return Owner() != nullptr ? Owner()->default_value : 0.0; },
					[SetVariable](double Value) { SetVariable(LOCTEXT("SetDefault", "Set Default Value"), [Value](lotfi::document_variable& Target) { Target.default_value = Value; }); },
					LotfiEditorLook::NumberFieldWidth, LOCTEXT("DefaultTip", "The value when no rule fires (nan is allowed)")),
				FieldProblems(lotfi::document_field::default_value))
		];
		Fields->AddSlot().AutoHeight()
		[
			FieldRow(LOCTEXT("LockRange", "Lock range"),
				SNew(SCheckBox)
				.ToolTipText(LOCTEXT("LockRangeTip", "Clamp the result (and the default) to the range"))
				.IsChecked_Lambda([Owner]() { return Owner() != nullptr && Owner()->lock_range ? ECheckBoxState::Checked : ECheckBoxState::Unchecked; })
				.OnCheckStateChanged_Lambda([SetVariable](ECheckBoxState State) {
					SetVariable(LOCTEXT("SetLockRange", "Set Lock Range"), [State](lotfi::document_variable& Target) { Target.lock_range = State == ECheckBoxState::Checked; });
				}),
				FieldProblems(lotfi::document_field::lock_range))
		];
	}

	// Problems of the variable as a whole (the compiler's, e.g. a kind that does not fit), under the fields.
	Fields->AddSlot().AutoHeight()[ProblemLine(FieldProblems(lotfi::document_field::none))];

	TermItems.Reset();
	const lotfi::document_variable* Current = Owner();
	for (std::size_t Index = 0; Current != nullptr && Index < Current->terms.size(); ++Index)
	{
		TSharedPtr<FLotfiTermItem> Item = MakeShared<FLotfiTermItem>();
		Item->Index = static_cast<int32>(Index);
		TermItems.Add(Item);
	}

	TSharedRef<SVerticalBox> Page = SNew(SVerticalBox)
		+ SVerticalBox::Slot()
		.AutoHeight()
		[
			Fields
		]
		+ SVerticalBox::Slot()
		.AutoHeight()
		.Padding(0.0f, LotfiEditorLook::SectionGap, 0.0f, 0.0f)
		[
			SNew(SLotfiPlot)
			.Height(LotfiEditorLook::VariablePlotHeight)
			.Data_Lambda([this, bInput, Variable]() { return LotfiModelEditor::VariablePlot(*Session, bInput, Variable, Session->GetSelection().Term); })
			.OnCurveClicked_Lambda([this](int32 Curve) {
				FLotfiSelection Selection = Session->GetSelection();
				Selection.Term = Curve;
				Selection.Focus = ELotfiFocus::Term;
				Session->Select(Selection);
			})
			.OnHandleDrag_Lambda([this, bInput, Variable](const lotfi::term_handle& Handle, double X, bool bSnap, ELotfiDragPhase Phase) {
				LotfiModelEditor::DragHandle(*Session, bInput, Variable, Session->GetSelection().Term, Handle, X, bSnap, Phase);
			})
		]
		+ SVerticalBox::Slot()
		.AutoHeight()
		.Padding(0.0f, LotfiEditorLook::SectionGap, 0.0f, LotfiEditorLook::RowGap)
		[
			SectionTitle(LOCTEXT("Terms", "Terms"))
		]
		+ SVerticalBox::Slot()
		.AutoHeight()
		[
			SAssignNew(TermList, SListView<TSharedPtr<FLotfiTermItem>>)
			.ListItemsSource(&TermItems)
			.SelectionMode(ESelectionMode::Single)
			.OnGenerateRow(this, &SLotfiDetail::GenerateTermRow)
			.OnSelectionChanged_Lambda([this](TSharedPtr<FLotfiTermItem> Item, ESelectInfo::Type) {
				if (bSyncing || !Item.IsValid())
				{
					return;
				}

				FLotfiSelection Selection = Session->GetSelection();
				Selection.Term = Item->Index;
				Selection.Focus = ELotfiFocus::Term;
				Session->Select(Selection);
			})
			.HeaderRow
			(
				SNew(SHeaderRow)
				+ SHeaderRow::Column(MarkerColumn).DefaultLabel(FText::GetEmpty()).FixedWidth(22.0f)
				+ SHeaderRow::Column(NameColumn).DefaultLabel(LOCTEXT("TermName", "Name")).FillWidth(0.2f)
				+ SHeaderRow::Column(TypeColumn).DefaultLabel(LOCTEXT("TermType", "Type")).FixedWidth(146.0f)
				+ SHeaderRow::Column(ParametersColumn).DefaultLabel(LOCTEXT("TermParameters", "Parameters")).FillWidth(0.8f)
				+ SHeaderRow::Column(HeightColumn).DefaultLabel(LOCTEXT("TermHeight", "Height")).FixedWidth(LotfiEditorLook::ParameterFieldWidth + 12.0f)
				+ SHeaderRow::Column(RemoveColumn).DefaultLabel(FText::GetEmpty()).FixedWidth(LotfiEditorLook::RemoveButtonWidth + 2.0f)
			)
		]
		+ SVerticalBox::Slot()
		.AutoHeight()
		.HAlign(HAlign_Left)
		.Padding(0.0f, LotfiEditorLook::RowGap, 0.0f, 0.0f)
		[
			SNew(SButton)
			.ButtonStyle(FAppStyle::Get(), "SimpleButton")
			.ToolTipText(LOCTEXT("AddTermTip", "Add a term in the widest gap of the range"))
			.OnClicked_Lambda([this]() {
				AddTerm();
				return FReply::Handled();
			})
			[
				SNew(SHorizontalBox)
				+ SHorizontalBox::Slot()
				.AutoWidth()
				.VAlign(VAlign_Center)
				[
					SNew(SImage).Image(FAppStyle::GetBrush("Icons.Plus")).ColorAndOpacity(FStyleColors::AccentGreen)
				]
				+ SHorizontalBox::Slot()
				.AutoWidth()
				.VAlign(VAlign_Center)
				.Padding(4.0f, 0.0f, 0.0f, 0.0f)
				[
					SNew(STextBlock).Text(LOCTEXT("AddTerm", "Add term"))
				]
			]
		];

	TGuardValue<bool> Guard(bSyncing, true);
	if (TermItems.IsValidIndex(Session->GetSelection().Term))
	{
		TermList->SetSelection(TermItems[Session->GetSelection().Term], ESelectInfo::Direct);
	}

	return SNew(SScrollBox) + SScrollBox::Slot().Padding(LotfiEditorLook::PanelPadding)[Page];
}

TSharedRef<ITableRow> SLotfiDetail::GenerateTermRow(TSharedPtr<FLotfiTermItem> Item, const TSharedRef<STableViewBase>& Owner)
{
	const FLotfiSelection& Selection = Session->GetSelection();
	LotfiDetailPrivate::FTermRowContext Context;
	Context.Session = Session;
	Context.bInput = Selection.IsInput();
	Context.Variable = Selection.Variable;
	Context.Term = Item->Index;
	Context.Names = &TermNames;
	return SNew(LotfiDetailPrivate::SLotfiTermRow, Owner, Context);
}

void SLotfiDetail::AddTerm()
{
	const FLotfiSelection Selection = Session->GetSelection();
	if (!Selection.IsVariablePage())
	{
		return;
	}

	int32 Added = INDEX_NONE;
	Session->Edit(LOCTEXT("AddTermTransaction", "Add Term"), true, [&Selection, &Added](lotfi::model_document& Document) {
		Added = static_cast<int32>(lotfi::add_term(Document, Selection.IsInput(), static_cast<std::size_t>(Selection.Variable)));
	});
	FLotfiSelection Next = Session->GetSelection();
	Next.Term = Added;
	Next.Focus = ELotfiFocus::Term;
	PendingTermRename = Added;
	Session->Select(Next);
}

void SLotfiDetail::RenameSelectedTerm()
{
	PendingTermRename = Session->GetSelection().Term;
	ApplyPendingFocus();
}

TSharedRef<SWidget> SLotfiDetail::BuildRulesPage()
{
	using namespace LotfiDetailPrivate;
	RuleItems.Reset();
	for (std::size_t Index = 0; Index < Session->GetDocument().rules.size(); ++Index)
	{
		TSharedPtr<FLotfiRuleItem> Item = MakeShared<FLotfiRuleItem>();
		Item->Index = static_cast<int32>(Index);
		RuleItems.Add(Item);
	}

	TSharedRef<SVerticalBox> Page = SNew(SVerticalBox)
		+ SVerticalBox::Slot()
		.AutoHeight()
		.Padding(0.0f, 0.0f, 0.0f, LotfiEditorLook::RowGap)
		[
			SNew(STextBlock)
			.Text(LOCTEXT("RulesHelp", "One rule per row, in the rule language: if <input> is [hedges] <term> (and|or ...) then <output> is <term> (and ...)"))
			.Font(FAppStyle::GetFontStyle("SmallFont"))
			.ColorAndOpacity(FSlateColor::UseSubduedForeground())
			.AutoWrapText(true)
		]
		+ SVerticalBox::Slot()
		.AutoHeight()
		[
			ProblemLine([this]() {
				TArray<FLotfiProblem> Found = Session->ProblemsAt(lotfi::document_part::rule);
				Found.RemoveAll([](const FLotfiProblem& Problem) { return Problem.Where.rule != lotfi::no_index; });
				return JoinMessages(Found);
			})
		]
		+ SVerticalBox::Slot()
		.AutoHeight()
		[
			// The same column widths as the rows (GenerateRuleRow).
			SNew(SHorizontalBox)
			+ SHorizontalBox::Slot()
			.AutoWidth()
			[
				SNew(SBox).WidthOverride(LotfiEditorLook::RuleLeadWidth + LotfiEditorLook::RuleGap + 4.0f)
			]
			+ SHorizontalBox::Slot()
			.FillWidth(1.0f)
			[
				SNew(STextBlock).Text(LOCTEXT("RuleColumn", "Rule")).Font(FAppStyle::GetFontStyle("SmallFont")).ColorAndOpacity(FSlateColor::UseSubduedForeground())
			]
			+ SHorizontalBox::Slot()
			.AutoWidth()
			.Padding(LotfiEditorLook::RuleGap, 0.0f, 0.0f, 0.0f)
			[
				SNew(SBox)
				.WidthOverride(LotfiEditorLook::WeightFieldWidth)
				[
					SNew(STextBlock).Text(LOCTEXT("WeightColumn", "Weight")).Font(FAppStyle::GetFontStyle("SmallFont")).ColorAndOpacity(FSlateColor::UseSubduedForeground())
				]
			]
			+ SHorizontalBox::Slot()
			.AutoWidth()
			.Padding(LotfiEditorLook::RuleGap, 0.0f, 0.0f, 0.0f)
			[
				SNew(SBox)
				.WidthOverride(LotfiEditorLook::ActivationBarWidth + LotfiEditorLook::RuleGap + LotfiEditorLook::ActivationValueWidth)
				[
					SNew(STextBlock).Text(LOCTEXT("ActivationColumn", "Activation")).Font(FAppStyle::GetFontStyle("SmallFont")).ColorAndOpacity(FSlateColor::UseSubduedForeground())
				]
			]
			+ SHorizontalBox::Slot()
			.AutoWidth()
			[
				SNew(SBox).WidthOverride(LotfiEditorLook::RemoveButtonWidth)
			]
		]
		+ SVerticalBox::Slot()
		.AutoHeight()
		[
			SAssignNew(RuleList, SListView<TSharedPtr<FLotfiRuleItem>>)
			.ListItemsSource(&RuleItems)
			.SelectionMode(ESelectionMode::Single)
			.OnGenerateRow(this, &SLotfiDetail::GenerateRuleRow)
			.OnSelectionChanged_Lambda([this](TSharedPtr<FLotfiRuleItem> Item, ESelectInfo::Type) {
				if (bSyncing || !Item.IsValid())
				{
					return;
				}

				FLotfiSelection Selection = Session->GetSelection();
				Selection.Rule = Item->Index;
				Selection.Focus = ELotfiFocus::Rule;
				Session->Select(Selection);
			})
		]
		+ SVerticalBox::Slot()
		.AutoHeight()
		.HAlign(HAlign_Left)
		.Padding(0.0f, LotfiEditorLook::RowGap, 0.0f, 0.0f)
		[
			SNew(SButton)
			.ButtonStyle(FAppStyle::Get(), "SimpleButton")
			.ToolTipText(LOCTEXT("AddRuleTip", "Add an empty rule after the selected one (Enter in the last rule does the same)"))
			.OnClicked_Lambda([this]() {
				AddRule();
				return FReply::Handled();
			})
			[
				SNew(SHorizontalBox)
				+ SHorizontalBox::Slot()
				.AutoWidth()
				.VAlign(VAlign_Center)
				[
					SNew(SImage).Image(FAppStyle::GetBrush("Icons.Plus")).ColorAndOpacity(FStyleColors::AccentGreen)
				]
				+ SHorizontalBox::Slot()
				.AutoWidth()
				.VAlign(VAlign_Center)
				.Padding(4.0f, 0.0f, 0.0f, 0.0f)
				[
					SNew(STextBlock).Text(LOCTEXT("AddRule", "Add rule"))
				]
			]
		];

	TGuardValue<bool> Guard(bSyncing, true);
	if (RuleItems.IsValidIndex(Session->GetSelection().Rule))
	{
		RuleList->SetSelection(RuleItems[Session->GetSelection().Rule], ESelectInfo::Direct);
	}

	return SNew(SScrollBox) + SScrollBox::Slot().Padding(LotfiEditorLook::PanelPadding)[Page];
}

TSharedRef<ITableRow> SLotfiDetail::GenerateRuleRow(TSharedPtr<FLotfiRuleItem> Item, const TSharedRef<STableViewBase>& Owner)
{
	using namespace LotfiDetailPrivate;
	const int32 Index = Item->Index;
	const auto Rule = [this, Index]() -> const lotfi::document_rule* {
		const std::vector<lotfi::document_rule>& Rules = Session->GetDocument().rules;
		return Index >= 0 && static_cast<std::size_t>(Index) < Rules.size() ? &Rules[static_cast<std::size_t>(Index)] : nullptr;
	};
	const auto Problems = [this, Index]() { return Session->ProblemsAt(lotfi::document_part::rule, true, INDEX_NONE, INDEX_NONE, Index); };
	const auto Activation = [this, Index]() -> TOptional<double> {
		const std::optional<lotfi::explanation>& Explained = Session->GetExplanation();
		if (!Session->IsTrySystemCurrent() || !Explained || Index >= static_cast<int32>(Explained->rules.size()))
		{
			return TOptional<double>();
		}

		return Explained->rules[static_cast<std::size_t>(Index)].activation;
	};

	// The offending token is drawn in the error colour (the parser's column); the message is under the text.
	const TSharedRef<FRuleTextMarshaller> Marshaller = MakeShared<FRuleTextMarshaller>([Problems]() {
		const TArray<FLotfiProblem> Found = Problems();
		return Found.Num() > 0 && Found[0].Where.field == lotfi::document_field::text ? Found[0].Where.column : 0;
	});
	RuleMarshallers.Add(Marshaller);

	TSharedPtr<SMultiLineEditableTextBox> Text;
	TSharedRef<STableRow<TSharedPtr<FLotfiRuleItem>>> Row = SNew(STableRow<TSharedPtr<FLotfiRuleItem>>, Owner)
		.Padding(FMargin(0.0f, 2.0f))
		.OnDragDetected_Lambda([Index](const FGeometry&, const FPointerEvent&) {
			return FReply::Handled().BeginDragDrop(FRuleDragDrop::New(Index));
		})
		.OnCanAcceptDrop_Lambda([](const FDragDropEvent& Event, EItemDropZone Zone, TSharedPtr<FLotfiRuleItem>) -> TOptional<EItemDropZone> {
			if (!Event.GetOperationAs<FRuleDragDrop>().IsValid())
			{
				return TOptional<EItemDropZone>();
			}

			return Zone == EItemDropZone::OntoItem ? EItemDropZone::BelowItem : Zone;
		})
		.OnAcceptDrop_Lambda([this](const FDragDropEvent& Event, EItemDropZone Zone, TSharedPtr<FLotfiRuleItem> Target) {
			const TSharedPtr<FRuleDragDrop> Operation = Event.GetOperationAs<FRuleDragDrop>();
			if (!Operation.IsValid())
			{
				return FReply::Unhandled();
			}

			const int32 From = Operation->Index;
			int32 To = Target->Index + (Zone == EItemDropZone::BelowItem ? 1 : 0);
			To = To > From ? To - 1 : To;
			Session->Edit(LOCTEXT("MoveRule", "Move Rule"), true,
				[From, To](lotfi::model_document& Document) { lotfi::move_rule(Document, static_cast<std::size_t>(From), static_cast<std::size_t>(To)); });
			FLotfiSelection Selection = Session->GetSelection();
			Selection.Rule = To;
			Session->Select(Selection);
			return FReply::Handled();
		})
		[
			SNew(SHorizontalBox)
			+ SHorizontalBox::Slot()
			.AutoWidth()
			.VAlign(VAlign_Top)
			[
				SNew(SBox)
				.WidthOverride(LotfiEditorLook::RuleLeadWidth)
				.Padding(FMargin(0.0f, 4.0f, 0.0f, 0.0f))
				[
					SNew(SHorizontalBox)
					+ SHorizontalBox::Slot()
					.AutoWidth()
					[
						SNew(SImage).Image(FAppStyle::GetBrush("Icons.DragHandle")).ColorAndOpacity(FSlateColor::UseSubduedForeground())
						.ToolTipText(LOCTEXT("DragRuleTip", "Drag to reorder the rules"))
					]
					+ SHorizontalBox::Slot()
					.FillWidth(1.0f)
					[
						SNew(STextBlock)
						.Text(FText::FromString(FString::FromInt(Index + 1)))
						.Justification(ETextJustify::Right)
						.ColorAndOpacity(FSlateColor::UseSubduedForeground())
					]
				]
			]
			+ SHorizontalBox::Slot()
			.FillWidth(1.0f)
			.Padding(LotfiEditorLook::RuleGap, 0.0f, 0.0f, 0.0f)
			[
				SNew(SVerticalBox)
				+ SVerticalBox::Slot()
				.AutoHeight()
				[
					SAssignNew(Text, SMultiLineEditableTextBox)
					.Marshaller(Marshaller)
					.Style(&FRuleTextMarshaller::BoxStyle())
					.AutoWrapText(true)
					.ModiferKeyForNewLine(EModifierKey::Shift)
					.HintText(LOCTEXT("RuleHint", "if ... then ..."))
					.Text_Lambda([Rule]() { return FText::FromString(ToUnreal(Rule() != nullptr ? Rule()->text : std::string())); })
					.OnTextCommitted_Lambda([this, Index, Rule](const FText& NewText, ETextCommit::Type Commit) {
						if (Rule() != nullptr && ToStd(NewText.ToString()) != Rule()->text)
						{
							const std::string Typed = ToStd(NewText.ToString());
							Session->Edit(LOCTEXT("EditRule", "Edit Rule"), false,
								[Index, &Typed](lotfi::model_document& Document) { lotfi::set_rule_text(Document, static_cast<std::size_t>(Index), Typed); });
						}

						if (Commit == ETextCommit::OnEnter && Index == static_cast<int32>(Session->GetDocument().rules.size()) - 1)
						{
							FLotfiSelection Selection = Session->GetSelection();
							Selection.Rule = Index;
							Session->Select(Selection);
							AddRule();
						}
					})
				]
				+ SVerticalBox::Slot()
				.AutoHeight()
				.Padding(0.0f, 2.0f, 0.0f, 2.0f)
				[
					ProblemLine([Problems]() { return JoinMessages(Problems()); })
				]
			]
			+ SHorizontalBox::Slot()
			.AutoWidth()
			.VAlign(VAlign_Top)
			.Padding(LotfiEditorLook::RuleGap, 0.0f, 0.0f, 0.0f)
			[
				NumberField([Rule]() { return Rule() != nullptr ? Rule()->weight : 1.0; },
					[this, Index](double Value) {
						Session->Edit(LOCTEXT("SetWeight", "Set Rule Weight"), false,
							[Index, Value](lotfi::model_document& Document) { lotfi::set_rule_weight(Document, static_cast<std::size_t>(Index), Value); });
					},
					LotfiEditorLook::WeightFieldWidth, LOCTEXT("WeightTip", "The rule weight, from 0 to 1"))
			]
			+ SHorizontalBox::Slot()
			.AutoWidth()
			.VAlign(VAlign_Top)
			.Padding(LotfiEditorLook::RuleGap, 9.0f, 0.0f, 0.0f)
			[
				SNew(SBox)
				.WidthOverride(LotfiEditorLook::ActivationBarWidth)
				.HeightOverride(LotfiEditorLook::ActivationBarHeight)
				.ToolTipText(LOCTEXT("ActivationTip", "The rule's activation for the Try-it inputs (shown while the model has no problems)"))
				[
					SNew(SProgressBar)
					.Percent_Lambda([Activation]() { return Activation().IsSet() ? TOptional<float>(static_cast<float>(FMath::Clamp(Activation().GetValue(), 0.0, 1.0))) : TOptional<float>(0.0f); })
					.Visibility_Lambda([Activation]() { return Activation().IsSet() ? EVisibility::Visible : EVisibility::Hidden; })
				]
			]
			+ SHorizontalBox::Slot()
			.AutoWidth()
			.VAlign(VAlign_Top)
			.Padding(LotfiEditorLook::RuleGap, 4.0f, 0.0f, 0.0f)
			[
				SNew(SBox)
				.WidthOverride(LotfiEditorLook::ActivationValueWidth)
				[
					SNew(STextBlock)
					.Font(FAppStyle::GetFontStyle("SmallFont"))
					.ColorAndOpacity(FSlateColor::UseSubduedForeground())
					.Text_Lambda([Activation]() { return Activation().IsSet() ? FText::FromString(LotfiEditorUtilities::FormatShort(Activation().GetValue(), 2)) : FText::GetEmpty(); })
				]
			]
			+ SHorizontalBox::Slot()
			.AutoWidth()
			.VAlign(VAlign_Top)
			[
				SNew(SBox)
				.WidthOverride(LotfiEditorLook::RemoveButtonWidth)
				.HAlign(HAlign_Right)
				[
					SNew(SButton)
					.ButtonStyle(FAppStyle::Get(), "SimpleButton")
					.ToolTipText(LOCTEXT("RemoveRuleTip", "Remove the rule (Delete)"))
					.OnClicked_Lambda([this, Index]() {
						Session->Edit(LOCTEXT("RemoveRule", "Remove Rule"), true, [Index](lotfi::model_document& Document) { lotfi::remove_rule(Document, static_cast<std::size_t>(Index)); });
						return FReply::Handled();
					})
					[
						SNew(SImage).Image(FAppStyle::GetBrush("Icons.Delete")).ColorAndOpacity(FSlateColor::UseForeground())
					]
				]
			]
		];

	RuleTexts.Add(Index, Text);
	return Row;
}

void SLotfiDetail::AddRule()
{
	const FLotfiSelection Selection = Session->GetSelection();
	const std::size_t At = Selection.Rule >= 0 ? static_cast<std::size_t>(Selection.Rule) + 1 : lotfi::no_index;
	int32 Added = INDEX_NONE;
	Session->Edit(LOCTEXT("AddRuleTransaction", "Add Rule"), true, [At, &Added](lotfi::model_document& Document) { Added = static_cast<int32>(lotfi::add_rule(Document, At)); });
	FLotfiSelection Next;
	Next.Page = ELotfiPage::Rules;
	Next.Rule = Added;
	Next.Focus = ELotfiFocus::Rule;
	PendingRuleFocus = Added;
	Session->Select(Next);
}

void SLotfiDetail::FocusSelectedRule()
{
	PendingRuleFocus = Session->GetSelection().Rule;
	ApplyPendingFocus();
}

TSharedRef<SWidget> SLotfiDetail::BuildSettingsPage()
{
	using namespace LotfiDetailPrivate;
	const auto SettingsProblems = [this](lotfi::document_field Field) {
		return [this, Field]() {
			TArray<FLotfiProblem> Found = Session->ProblemsAt(lotfi::document_part::settings);
			Found.Append(Session->ProblemsAt(lotfi::document_part::model));
			Found.RemoveAll([Field](const FLotfiProblem& Problem) { return Problem.Where.field != Field; });
			return JoinMessages(Found);
		};
	};
	const auto Document = [this]() -> const lotfi::model_document& { return Session->GetDocument(); };
	const TArray<FText> TNorms = TNormNames();
	const TArray<FText> SNorms = SNormNames();
	const TArray<FText> Integrations{LOCTEXT("Automatic", "Automatic (exact when possible)"), LOCTEXT("Exact", "Exact"), LOCTEXT("Midpoint", "Midpoint (FuzzyLite sampling)")};

	TSharedRef<SVerticalBox> Page = SNew(SVerticalBox);
	Page->AddSlot().AutoHeight()
	[
		FieldRow(LOCTEXT("ModelName", "Model name"),
			Fixed(LotfiEditorLook::NameFieldWidth,
				SNew(SEditableTextBox)
				.Text_Lambda([Document]() { return FText::FromString(ToUnreal(Document().name)); })
				.OnTextCommitted_Lambda([this, Document](const FText& Text, ETextCommit::Type) {
					const std::string Name = ToStd(Text.ToString());
					if (Name != Document().name)
					{
						Session->Edit(LOCTEXT("SetName", "Set Model Name"), false, [&Name](lotfi::model_document& Target) { Target.name = Name; });
					}
				})),
			SettingsProblems(lotfi::document_field::name))
	];
	Page->AddSlot().AutoHeight()
	[
		FieldRow(LOCTEXT("Inference", "Inference"),
			SNew(STextBlock).Text_Lambda([Document]() {
				switch (lotfi::infer_kind(Document()))
				{
				case lotfi::system_kind::mamdani:
					return LOCTEXT("Mamdani", "Mamdani (the outputs have integral defuzzifiers)");
				case lotfi::system_kind::sugeno:
					return LOCTEXT("Sugeno", "Takagi-Sugeno (weighted defuzzifiers, Constant and Linear terms)");
				case lotfi::system_kind::tsukamoto:
					return LOCTEXT("Tsukamoto", "Tsukamoto (weighted defuzzifiers, monotonic terms)");
				}

				return FText::GetEmpty();
			}))
	];
	Page->AddSlot().AutoHeight()
	[
		FieldRow(LOCTEXT("Conjunction", "Conjunction (and)"),
			ChoiceField([Document, TNorms]() { return TNorms[static_cast<int32>(Document().conjunction)]; }, TNorms,
				[this](int32 Index) { Session->Edit(LOCTEXT("SetConjunction", "Set Conjunction"), false, [Index](lotfi::model_document& Target) { Target.conjunction = static_cast<lotfi::tnorm>(Index); }); }),
			SettingsProblems(lotfi::document_field::conjunction))
	];
	Page->AddSlot().AutoHeight()
	[
		FieldRow(LOCTEXT("Disjunction", "Disjunction (or)"),
			ChoiceField([Document, SNorms]() { return SNorms[static_cast<int32>(Document().disjunction)]; }, SNorms,
				[this](int32 Index) { Session->Edit(LOCTEXT("SetDisjunction", "Set Disjunction"), false, [Index](lotfi::model_document& Target) { Target.disjunction = static_cast<lotfi::snorm>(Index); }); }),
			SettingsProblems(lotfi::document_field::disjunction))
	];
	Page->AddSlot().AutoHeight()
	[
		FieldRow(LOCTEXT("Implication", "Implication"),
			ChoiceField([Document, TNorms]() { return TNorms[static_cast<int32>(Document().implication)]; }, TNorms,
				[this](int32 Index) { Session->Edit(LOCTEXT("SetImplication", "Set Implication"), false, [Index](lotfi::model_document& Target) { Target.implication = static_cast<lotfi::tnorm>(Index); }); }),
			SettingsProblems(lotfi::document_field::implication))
	];
	Page->AddSlot().AutoHeight()
	[
		FieldRow(LOCTEXT("Aggregation", "Aggregation"),
			ChoiceField(
				[Document, SNorms]() {
					const std::vector<lotfi::document_variable>& Outputs = Document().outputs;
					if (Outputs.empty())
					{
						return FText::GetEmpty();
					}

					for (const lotfi::document_variable& Output : Outputs)
					{
						if (Output.aggregation != Outputs.front().aggregation)
						{
							return LOCTEXT("Mixed", "Mixed");
						}
					}

					return SNorms[static_cast<int32>(Outputs.front().aggregation)];
				},
				SNorms,
				[this](int32 Index) {
					Session->Edit(LOCTEXT("SetAggregation", "Set Aggregation"), false, [Index](lotfi::model_document& Target) {
						for (lotfi::document_variable& Output : Target.outputs)
						{
							Output.aggregation = static_cast<lotfi::snorm>(Index);
						}
					});
				}))
	];
	Page->AddSlot().AutoHeight()
	[
		FieldRow(LOCTEXT("Integration", "Integration"),
			SNew(SHorizontalBox)
			.ToolTipText(LOCTEXT("IntegrationTip", "How the integral defuzzifiers of every output integrate: Automatic and Exact are written as Lotfi directives, Midpoint as the defuzzifier's resolution (FuzzyLite's sampling)."))
			+ SHorizontalBox::Slot()
			.AutoWidth()
			[
				ChoiceField(
					[Document, Integrations]() {
						const lotfi::model_document& Current = Document();
						for (const lotfi::document_variable& Output : Current.outputs)
						{
							if (!lotfi::is_weighted(Output.defuzzifier))
							{
								return Integrations[Output.scheme.kind == lotfi::integration_kind::automatic ? 0 : Output.scheme.kind == lotfi::integration_kind::exact ? 1 : 2];
							}
						}

						return LOCTEXT("NoIntegral", "(no integral defuzzifier)");
					},
					Integrations,
					[this](int32 Index) {
						Session->Edit(LOCTEXT("SetIntegration", "Set Integration"), false, [Index](lotfi::model_document& Target) {
							for (lotfi::document_variable& Output : Target.outputs)
							{
								const int32 Resolution = Output.scheme.kind == lotfi::integration_kind::midpoint ? Output.scheme.resolution : 1000;
								Output.scheme = Index == 0 ? lotfi::integration::automatic() : Index == 1 ? lotfi::integration::exact() : lotfi::integration::midpoint(Resolution);
							}
						});
					},
					240.0f)
			]
			+ SHorizontalBox::Slot()
			.AutoWidth()
			.Padding(8.0f, 0.0f, 0.0f, 0.0f)
			[
				SNew(SHorizontalBox)
				.Visibility_Lambda([Document]() {
					for (const lotfi::document_variable& Output : Document().outputs)
					{
						if (!lotfi::is_weighted(Output.defuzzifier) && Output.scheme.kind == lotfi::integration_kind::midpoint)
						{
							return EVisibility::Visible;
						}
					}

					return EVisibility::Collapsed;
				})
				+ SHorizontalBox::Slot()
				.AutoWidth()
				.VAlign(VAlign_Center)
				.Padding(0.0f, 0.0f, 4.0f, 0.0f)
				[
					SNew(STextBlock).Text(LOCTEXT("Samples", "samples")).ColorAndOpacity(FSlateColor::UseSubduedForeground())
				]
				+ SHorizontalBox::Slot()
				.AutoWidth()
				[
					NumberField(
						[Document]() {
							for (const lotfi::document_variable& Output : Document().outputs)
							{
								if (Output.scheme.kind == lotfi::integration_kind::midpoint)
								{
									return static_cast<double>(Output.scheme.resolution);
								}
							}

							return 1000.0;
						},
						[this](double Value) {
							Session->Edit(LOCTEXT("SetResolution", "Set Resolution"), false, [Value](lotfi::model_document& Target) {
								for (lotfi::document_variable& Output : Target.outputs)
								{
									if (Output.scheme.kind == lotfi::integration_kind::midpoint)
									{
										// Out-of-range values are kept so that the reader reports them at the field.
										Output.scheme.resolution = FMath::IsFinite(Value) ? static_cast<int32>(FMath::Clamp(Value, -2147483647.0, 2147483647.0)) : 0;
									}
								}
							});
						},
						LotfiEditorLook::NumberFieldWidth)
				]
			])
	];
	Page->AddSlot().AutoHeight()
	[
		FieldRow(LOCTEXT("AssetIntegration", "Asset setting"),
			SNew(STextBlock)
			.AutoWrapText(true)
			.ColorAndOpacity(FSlateColor::UseSubduedForeground())
			.Text_Lambda([this]() {
				const ULotfiSystem* System = Session->GetAsset();
				const ELotfiIntegration Mode = System != nullptr ? System->Integration : ELotfiIntegration::FromFile;
				return Mode == ELotfiIntegration::FromFile ? LOCTEXT("AssetFromFile", "The asset's Integration is From File: the game integrates as above; so does Try it.")
					: Mode == ELotfiIntegration::Automatic ? LOCTEXT("AssetAutomatic", "The asset's Integration is Automatic: the game (and Try it) override the setting above.")
														   : LOCTEXT("AssetExact", "The asset's Integration is Exact: the game (and Try it) override the setting above.");
			}))
	];
	Page->AddSlot().AutoHeight()[ProblemLine(SettingsProblems(lotfi::document_field::none))];
	return SNew(SScrollBox) + SScrollBox::Slot().Padding(LotfiEditorLook::PanelPadding)[Page];
}

TSharedRef<SWidget> SLotfiDetail::BuildErrorPage()
{
	using namespace LotfiDetailPrivate;
	const FString Line = Session->GetLoadErrorSourceLine();
	const int32 Column = Session->GetLoadErrorColumn();
	const FString Position = Session->GetLoadErrorLine() > 0
		? (Column > 0 ? FString::Printf(TEXT("Line %d, column %d"), Session->GetLoadErrorLine(), Column) : FString::Printf(TEXT("Line %d"), Session->GetLoadErrorLine()))
		: FString();
	const auto SourceFile = [this]() {
		const ULotfiSystem* System = Session->GetAsset();
		const FString File = System != nullptr && System->AssetImportData != nullptr ? System->AssetImportData->GetFirstFilename() : FString();
		return !File.IsEmpty() && IFileManager::Get().FileExists(*File) ? File : FString();
	};

	TSharedRef<SVerticalBox> Page = SNew(SVerticalBox)
		+ SVerticalBox::Slot()
		.AutoHeight()
		[
			SNew(SHorizontalBox)
			+ SHorizontalBox::Slot()
			.AutoWidth()
			.VAlign(VAlign_Center)
			.Padding(0.0f, 0.0f, 6.0f, 0.0f)
			[
				SNew(SImage).Image(FAppStyle::GetBrush("Icons.ErrorWithColor.Large"))
			]
			+ SHorizontalBox::Slot()
			.FillWidth(1.0f)
			.VAlign(VAlign_Center)
			[
				SNew(STextBlock).Text(LOCTEXT("ErrorTitle", "The model text cannot be read")).Font(FAppStyle::GetFontStyle("Font.Large"))
			]
		]
		+ SVerticalBox::Slot()
		.AutoHeight()
		.Padding(0.0f, LotfiEditorLook::SectionGap, 0.0f, 0.0f)
		[
			SNew(STextBlock)
			.Text(FText::FromString(Position.IsEmpty() ? Session->GetLoadError() : Position + TEXT(": ") + Session->GetLoadError()))
			.AutoWrapText(true)
		]
		+ SVerticalBox::Slot()
		.AutoHeight()
		.Padding(0.0f, LotfiEditorLook::SectionGap, 0.0f, 0.0f)
		[
			SNew(SBorder)
			.BorderImage(FAppStyle::GetBrush("Brushes.Recessed"))
			.Padding(8.0f)
			.Visibility(Line.IsEmpty() ? EVisibility::Collapsed : EVisibility::Visible)
			[
				SNew(SVerticalBox)
				+ SVerticalBox::Slot()
				.AutoHeight()
				[
					SNew(STextBlock).Font(LotfiEditorLook::RuleFont()).Text(FText::FromString(Line.Replace(TEXT("\t"), TEXT(" "))))
				]
				+ SVerticalBox::Slot()
				.AutoHeight()
				[
					SNew(STextBlock)
					.Font(LotfiEditorLook::RuleFont())
					.ColorAndOpacity(FStyleColors::Error)
					.Text(FText::FromString(Column > 0 ? FString::ChrN(Column - 1, TEXT(' ')) + TEXT("^") : FString()))
				]
			]
		]
		+ SVerticalBox::Slot()
		.AutoHeight()
		.Padding(0.0f, LotfiEditorLook::SectionGap, 0.0f, 0.0f)
		[
			SNew(STextBlock)
			.AutoWrapText(true)
			.ColorAndOpacity(FSlateColor::UseSubduedForeground())
			.Text(LOCTEXT("ErrorHelp", "Fix the text and reload it: edit the source file and reimport the asset, or open the asset's text in an external editor."))
		]
		+ SVerticalBox::Slot()
		.AutoHeight()
		.HAlign(HAlign_Left)
		.Padding(0.0f, LotfiEditorLook::SectionGap, 0.0f, 0.0f)
		[
			SNew(SHorizontalBox)
			+ SHorizontalBox::Slot()
			.AutoWidth()
			.Padding(0.0f, 0.0f, 6.0f, 0.0f)
			[
				SNew(SButton)
				.Text(LOCTEXT("OpenText", "Open Text Externally"))
				.ToolTipText(LOCTEXT("OpenTextTip", "Opens the source file the asset was imported from; for an asset without one, writes its text to Saved/Lotfi and makes that the asset's source file, so Reimport reads it back"))
				.OnClicked_Lambda([this, SourceFile]() {
					ULotfiSystem* System = Session->GetAsset();
					FString File = SourceFile();
					if (File.IsEmpty() && System != nullptr)
					{
						File = FPaths::ConvertRelativePathToFull(FPaths::Combine(FPaths::ProjectSavedDir(), TEXT("Lotfi"), System->GetName() + TEXT(".fll")));
						if (FFileHelper::SaveStringToFile(System->Source, *File, FFileHelper::EEncodingOptions::ForceUTF8WithoutBOM) && System->AssetImportData != nullptr)
						{
							System->Modify();
							System->AssetImportData->Update(File);
							System->MarkPackageDirty();
						}
					}

					if (!File.IsEmpty())
					{
						FPlatformProcess::LaunchFileInDefaultExternalApplication(*File, nullptr, ELaunchVerb::Edit);
					}

					return FReply::Handled();
				})
			]
			+ SHorizontalBox::Slot()
			.AutoWidth()
			[
				SNew(SButton)
				.Text(LOCTEXT("Reload", "Reimport and Reload"))
				.ToolTipText(LOCTEXT("ReloadTip", "Reimports the asset from its source file (when it has one) and reads its text again"))
				.OnClicked_Lambda([this, SourceFile]() {
					ULotfiSystem* System = Session->GetAsset();
					if (System != nullptr && !SourceFile().IsEmpty())
					{
						FReimportManager::Instance()->Reimport(System, false, true);
					}

					Session->Reload();
					return FReply::Handled();
				})
			]
		];

	return SNew(SScrollBox) + SScrollBox::Slot().Padding(LotfiEditorLook::PanelPadding * 2.0f)[Page];
}

#undef LOCTEXT_NAMESPACE
