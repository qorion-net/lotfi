// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi

#include "Framework/MultiBox/MultiBoxBuilder.h"
#include "LotfiEditorLook.h"
#include "LotfiEditorUtilities.h"
#include "SLotfiModelEditor.h"
#include "Styling/AppStyle.h"
#include "Widgets/Images/SImage.h"
#include "Widgets/Input/SButton.h"
#include "Widgets/Input/SComboButton.h"
#include "Widgets/Layout/SBorder.h"
#include "Widgets/Layout/SBox.h"
#include "Widgets/SBoxPanel.h"
#include "Widgets/Text/SInlineEditableTextBlock.h"
#include "Widgets/Text/STextBlock.h"

#define LOCTEXT_NAMESPACE "LotfiModelEditor"

using LotfiEditorUtilities::ToStd;
using LotfiEditorUtilities::ToUnreal;

// ---------------------------------------------------------------------------------------------------------------------
// Plot data and shared helpers.
// ---------------------------------------------------------------------------------------------------------------------

namespace LotfiModelEditor
{
/** A curve without its leading and trailing runs of zeros: those would only retrace the x axis. */
static void AddTrimmed(TArray<FVector2D>& Points, const std::vector<double>& X, const std::vector<double>& Y)
{
	std::size_t First = 0;
	std::size_t Last = X.size();
	while (First + 1 < Last && Y[First] == 0.0 && Y[First + 1] == 0.0)
	{
		++First;
	}

	while (Last > First + 1 && Y[Last - 1] == 0.0 && Y[Last - 2] == 0.0)
	{
		--Last;
	}

	for (std::size_t Index = First; Index < Last; ++Index)
	{
		Points.Add(FVector2D(X[Index], Y[Index]));
	}
}

FLotfiPlotData VariablePlot(const FLotfiModelSession& Session, bool bInput, int32 Variable, int32 SelectedTerm)
{
	FLotfiPlotData Plot;
	const lotfi::model_document& Document = Session.GetDocument();
	const std::vector<lotfi::document_variable>& Variables = bInput ? Document.inputs : Document.outputs;
	if (Variable < 0 || static_cast<std::size_t>(Variable) >= Variables.size())
	{
		return Plot;
	}

	const lotfi::document_variable& Owner = Variables[static_cast<std::size_t>(Variable)];
	if (!FMath::IsFinite(Owner.minimum) || !FMath::IsFinite(Owner.maximum) || !(Owner.minimum < Owner.maximum))
	{
		Plot.EmptyText = LOCTEXT("NoRange", "The range is not valid; the terms are drawn once it is.");
		return Plot;
	}

	Plot.MinX = Owner.minimum;
	Plot.MaxX = Owner.maximum;
	double Top = 1.0;
	const std::size_t Inputs = Document.inputs.size();
	for (std::size_t Index = 0; Index < Owner.terms.size(); ++Index)
	{
		const lotfi::document_term& Term = Owner.terms[Index];
		FLotfiPlotCurve Curve;
		Curve.Series = static_cast<int32>(Index);
		Curve.bSelected = static_cast<int32>(Index) == SelectedTerm;
		if (Term.type == lotfi::term_type::constant && Term.parameters.size() == 1 && FMath::IsFinite(Term.parameters[0]))
		{
			Curve.bSpike = true;
			Curve.Points.Add(FVector2D(FMath::Clamp(Term.parameters[0], Owner.minimum, Owner.maximum), 1.0));
		}
		else if (const std::optional<lotfi::piecewise_linear> Shape = lotfi::term_curve(Term, Owner.minimum, Owner.maximum, Inputs))
		{
			AddTrimmed(Curve.Points, Shape->xs(), Shape->ys());
			for (const double Y : Shape->ys())
			{
				Top = FMath::Max(Top, Y);
			}
		}

		Plot.Curves.Add(MoveTemp(Curve));
	}

	Plot.MaxY = Top;
	if (SelectedTerm >= 0 && static_cast<std::size_t>(SelectedTerm) < Owner.terms.size())
	{
		for (const lotfi::term_handle& Handle : lotfi::term_handles(Owner.terms[static_cast<std::size_t>(SelectedTerm)], Owner.minimum, Owner.maximum, Inputs))
		{
			Plot.Handles.Add(Handle);
		}

		Plot.HandleSeries = SelectedTerm;
	}

	// The Try-it value of an input, when Try it evaluates this very variable.
	const lotfi::fuzzy_system* System = Session.GetTrySystem();
	if (bInput && System != nullptr && Session.IsTrySystemCurrent() && static_cast<std::size_t>(Variable) < System->inputs().size()
		&& Session.GetTryInputs().IsValidIndex(Variable))
	{
		Plot.Marker = Session.GetTryInputs()[Variable];
	}

	if (Owner.terms.empty())
	{
		Plot.EmptyText = LOCTEXT("NoTerms", "No terms yet");
	}

	return Plot;
}

FLotfiPlotData OutputPlot(const FLotfiModelSession& Session, int32 Output)
{
	FLotfiPlotData Plot;
	const lotfi::fuzzy_system* System = Session.GetTrySystem();
	const std::optional<lotfi::explanation>& Explained = Session.GetExplanation();
	if (System == nullptr || Output < 0 || static_cast<std::size_t>(Output) >= System->outputs().size())
	{
		return Plot;
	}

	const lotfi::output_variable& Variable = System->outputs()[static_cast<std::size_t>(Output)];
	Plot.MinX = Variable.minimum;
	Plot.MaxX = Variable.maximum;
	double Top = 1.0;

	// Term activations: the rules that conclude a term, combined with the output's aggregation, from 0.
	TArray<double> Activations;
	Activations.Init(0.0, static_cast<int32>(Variable.terms.size()));
	if (Explained)
	{
		for (const lotfi::rule_explanation& Rule : Explained->rules)
		{
			for (const lotfi::consequent_index& Consequent : Rule.consequents)
			{
				if (Consequent.output == static_cast<std::size_t>(Output) && Activations.IsValidIndex(static_cast<int32>(Consequent.term)))
				{
					double& Combined = Activations[static_cast<int32>(Consequent.term)];
					Combined = lotfi::compute(Variable.aggregation, Combined, Rule.activation);
				}
			}
		}
	}

	for (std::size_t Index = 0; Index < Variable.term_functions.size(); ++Index)
	{
		const lotfi::membership_function& Function = Variable.term_functions[Index];
		FLotfiPlotCurve Curve;
		Curve.Series = static_cast<int32>(Index);
		if (Function.is_sugeno_consequent())
		{
			// A Takagi-Sugeno consequent is a value (for Linear: at the current inputs) weighted by its activation.
			if (!Explained)
			{
				continue;
			}

			const double Z = Function.type() == lotfi::term_type::constant ? Function.constant_value() : Function.evaluate_linear(Explained->inputs.data());
			const double Height = Activations[static_cast<int32>(Index)];
			if (FMath::IsFinite(Z) && Height > 0.0)
			{
				Curve.bSpike = true;
				Curve.Points.Add(FVector2D(FMath::Clamp(Z, Variable.minimum, Variable.maximum), Height));
				Top = FMath::Max(Top, Height);
			}
		}
		else
		{
			const lotfi::result<lotfi::piecewise_linear> Shape = Function.to_piecewise_linear(Variable.minimum, Variable.maximum, 256);
			if (Shape)
			{
				AddTrimmed(Curve.Points, Shape.value().xs(), Shape.value().ys());
				for (const double Y : Shape.value().ys())
				{
					Top = FMath::Max(Top, Y);
				}
			}
		}

		if (Curve.Points.Num() > 0)
		{
			Plot.Curves.Add(MoveTemp(Curve));
		}
	}

	if (System->kind() == lotfi::system_kind::mamdani && Session.GetTryInputs().Num() == static_cast<int32>(System->inputs().size()))
	{
		const std::vector<double> Inputs(Session.GetTryInputs().GetData(), Session.GetTryInputs().GetData() + Session.GetTryInputs().Num());
		if (const std::optional<lotfi::piecewise_linear> Set = System->aggregated_set(Inputs, static_cast<std::size_t>(Output)))
		{
			for (std::size_t Point = 0; Point < Set->size(); ++Point)
			{
				Plot.Area.Add(FVector2D(Set->xs()[Point], Set->ys()[Point]));
				Top = FMath::Max(Top, Set->ys()[Point]);
			}
		}
	}

	Plot.MaxY = Top;
	if (Explained && static_cast<std::size_t>(Output) < Explained->outputs.size())
	{
		const double Value = Explained->outputs[static_cast<std::size_t>(Output)];
		Plot.Marker = Value;
		Plot.bMarkerIsResult = true;
		Plot.MarkerLabel = LotfiEditorUtilities::FormatShort(Value);
	}

	return Plot;
}

void DragHandle(FLotfiModelSession& Session, bool bInput, int32 Variable, int32 Term, const lotfi::term_handle& Handle, double X, bool bSnap, ELotfiDragPhase Phase)
{
	if (Phase == ELotfiDragPhase::Begin)
	{
		Session.BeginContinuousEdit(LOCTEXT("DragHandle", "Move Term Parameter"));
		return;
	}

	if (Phase == ELotfiDragPhase::End)
	{
		Session.EndContinuousEdit();
		return;
	}

	Session.ContinuousEdit([&](lotfi::model_document& Document) {
		std::vector<lotfi::document_variable>& Variables = lotfi::variables_of(Document, bInput);
		if (Variable >= 0 && static_cast<std::size_t>(Variable) < Variables.size() && Term >= 0 && static_cast<std::size_t>(Term) < Variables[static_cast<std::size_t>(Variable)].terms.size())
		{
			lotfi::document_variable& Owner = Variables[static_cast<std::size_t>(Variable)];
			lotfi::drag_handle(Owner.terms[static_cast<std::size_t>(Term)], Handle, X, Owner.minimum, Owner.maximum, bSnap);
		}
	});
}

FText StatusText(const FLotfiModelSession& Session)
{
	if (!Session.IsLoaded())
	{
		return LOCTEXT("StatusUnreadable", "Does not parse");
	}

	const int32 Count = Session.GetProblems().Num();
	return Count == 0 ? LOCTEXT("StatusValid", "Valid")
		: Count == 1  ? LOCTEXT("StatusOneProblem", "1 problem")
					  : FText::Format(LOCTEXT("StatusProblems", "{0} problems"), FText::FromString(FString::FromInt(Count)));
}
}

// ---------------------------------------------------------------------------------------------------------------------
// The outline.
// ---------------------------------------------------------------------------------------------------------------------

namespace LotfiOutlinePrivate
{
class FVariableDragDrop final : public FDragDropOperation
{
public:
	DRAG_DROP_OPERATOR_TYPE(FVariableDragDrop, FDragDropOperation)

	bool bInput = true;
	int32 Index = INDEX_NONE;
	FText Label;

	static TSharedRef<FVariableDragDrop> New(bool bInInput, int32 InIndex, const FText& InLabel)
	{
		TSharedRef<FVariableDragDrop> Operation = MakeShared<FVariableDragDrop>();
		Operation->bInput = bInInput;
		Operation->Index = InIndex;
		Operation->Label = InLabel;
		Operation->Construct();
		return Operation;
	}

	virtual TSharedPtr<SWidget> GetDefaultDecorator() const override
	{
		return SNew(SBorder).BorderImage(FAppStyle::GetBrush("Menu.Background")).Padding(6.0f)[SNew(STextBlock).Text(Label)];
	}
};
}

void SLotfiOutline::Construct(const FArguments& InArgs, const TSharedRef<FLotfiModelSession>& InSession)
{
	Session = InSession;
	ChildSlot
	[
		SNew(SVerticalBox)
		+ SVerticalBox::Slot()
		.AutoHeight()
		.Padding(LotfiEditorLook::PanelPadding, LotfiEditorLook::PanelPadding, LotfiEditorLook::PanelPadding, LotfiEditorLook::RowGap)
		[
			SNew(SHorizontalBox)
			+ SHorizontalBox::Slot()
			.AutoWidth()
			[
				SNew(SComboButton)
				.ComboButtonStyle(&FAppStyle::Get().GetWidgetStyle<FComboButtonStyle>("SimpleComboButton"))
				.IsEnabled_Lambda([this]() { return Session->IsLoaded(); })
				.ToolTipText(LOCTEXT("AddVariableTip", "Add an input or output variable"))
				.OnGetMenuContent(this, &SLotfiOutline::AddMenu)
				.ButtonContent()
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
						SNew(STextBlock).Text(LOCTEXT("Add", "Add"))
					]
				]
			]
			+ SHorizontalBox::Slot()
			.FillWidth(1.0f)
			+ SHorizontalBox::Slot()
			.AutoWidth()
			[
				SNew(SButton)
				.ButtonStyle(FAppStyle::Get(), "SimpleButton")
				.ToolTipText(LOCTEXT("RemoveVariableTip", "Remove the selected variable (Delete). Rules that use it stay and are marked."))
				.IsEnabled_Lambda([this]() { return Session->IsLoaded() && Session->GetSelection().IsVariablePage(); })
				.OnClicked_Lambda([this]() {
					const FLotfiSelection Selected = Session->GetSelection();
					Session->Edit(LOCTEXT("RemoveVariable", "Remove Variable"), true,
						[&Selected](lotfi::model_document& Document) { lotfi::remove_variable(Document, Selected.IsInput(), static_cast<std::size_t>(Selected.Variable)); });
					return FReply::Handled();
				})
				[
					SNew(SImage).Image(FAppStyle::GetBrush("Icons.Delete")).ColorAndOpacity(FSlateColor::UseForeground())
				]
			]
		]
		+ SVerticalBox::Slot()
		.FillHeight(1.0f)
		[
			SAssignNew(Tree, STreeView<TSharedPtr<FLotfiOutlineItem>>)
			.TreeItemsSource(&Roots)
			.SelectionMode(ESelectionMode::Single)
			.OnGenerateRow(this, &SLotfiOutline::GenerateRow)
			.OnGetChildren(this, &SLotfiOutline::GetItemChildren)
			.OnSelectionChanged(this, &SLotfiOutline::OnSelectionChanged)
			.OnContextMenuOpening(this, &SLotfiOutline::OnContextMenu)
		]
	];

	DocumentHandle = Session->OnDocumentChanged.AddSP(this, &SLotfiOutline::Rebuild);
	SelectionHandle = Session->OnSelectionChanged.AddSP(this, &SLotfiOutline::SyncSelection);
	Rebuild();
}

SLotfiOutline::~SLotfiOutline()
{
	Session->OnDocumentChanged.Remove(DocumentHandle);
	Session->OnSelectionChanged.Remove(SelectionHandle);
}

void SLotfiOutline::Rebuild()
{
	if (BuiltVersion == Session->GetStructureVersion())
	{
		return;
	}

	BuiltVersion = Session->GetStructureVersion();
	Roots.Reset();
	NameBlocks.Reset();
	if (Session->IsLoaded())
	{
		for (const bool bInput : {true, false})
		{
			TSharedPtr<FLotfiOutlineItem> Category = MakeShared<FLotfiOutlineItem>();
			Category->Kind = bInput ? FLotfiOutlineItem::EKind::Inputs : FLotfiOutlineItem::EKind::Outputs;
			Category->bInput = bInput;
			const std::size_t Count = (bInput ? Session->GetDocument().inputs : Session->GetDocument().outputs).size();
			for (std::size_t Index = 0; Index < Count; ++Index)
			{
				TSharedPtr<FLotfiOutlineItem> Item = MakeShared<FLotfiOutlineItem>();
				Item->Kind = FLotfiOutlineItem::EKind::Variable;
				Item->bInput = bInput;
				Item->Index = static_cast<int32>(Index);
				Category->Children.Add(Item);
			}

			Roots.Add(Category);
		}

		for (const FLotfiOutlineItem::EKind Kind : {FLotfiOutlineItem::EKind::Rules, FLotfiOutlineItem::EKind::Settings})
		{
			TSharedPtr<FLotfiOutlineItem> Item = MakeShared<FLotfiOutlineItem>();
			Item->Kind = Kind;
			Roots.Add(Item);
		}
	}

	Tree->RequestTreeRefresh();
	for (const TSharedPtr<FLotfiOutlineItem>& Root : Roots)
	{
		Tree->SetItemExpansion(Root, true);
	}

	SyncSelection();
}

void SLotfiOutline::SyncSelection()
{
	const FLotfiSelection& Selection = Session->GetSelection();
	TSharedPtr<FLotfiOutlineItem> Target;
	for (const TSharedPtr<FLotfiOutlineItem>& Root : Roots)
	{
		if ((Root->Kind == FLotfiOutlineItem::EKind::Rules && Selection.Page == ELotfiPage::Rules)
			|| (Root->Kind == FLotfiOutlineItem::EKind::Settings && Selection.Page == ELotfiPage::Settings))
		{
			Target = Root;
		}

		for (const TSharedPtr<FLotfiOutlineItem>& Child : Root->Children)
		{
			if (Selection.IsVariablePage() && Child->bInput == Selection.IsInput() && Child->Index == Selection.Variable)
			{
				Target = Child;
			}
		}
	}

	TGuardValue<bool> Guard(bSyncing, true);
	if (Target.IsValid())
	{
		if (!Tree->IsItemSelected(Target))
		{
			Tree->SetSelection(Target, ESelectInfo::Direct);
		}
	}
	else
	{
		Tree->ClearSelection();
	}

	if (bRenameAfterRebuild && Target.IsValid())
	{
		bRenameAfterRebuild = false;
		Tree->RequestScrollIntoView(Target);
		RenameSelected();
	}
}

TSharedRef<ITableRow> SLotfiOutline::GenerateRow(TSharedPtr<FLotfiOutlineItem> Item, const TSharedRef<STableViewBase>& Owner)
{
	using namespace LotfiOutlinePrivate;
	const bool bVariable = Item->Kind == FLotfiOutlineItem::EKind::Variable;
	const bool bCategory = Item->Kind == FLotfiOutlineItem::EKind::Inputs || Item->Kind == FLotfiOutlineItem::EKind::Outputs;
	TSharedRef<STableRow<TSharedPtr<FLotfiOutlineItem>>> Row = SNew(STableRow<TSharedPtr<FLotfiOutlineItem>>, Owner)
		.Padding(FMargin(2.0f, 3.0f))
		.OnDragDetected_Lambda([this, Item](const FGeometry&, const FPointerEvent&) {
			if (Item->Kind != FLotfiOutlineItem::EKind::Variable)
			{
				return FReply::Unhandled();
			}

			return FReply::Handled().BeginDragDrop(FVariableDragDrop::New(Item->bInput, Item->Index, LabelOf(*Item)));
		})
		.OnCanAcceptDrop_Lambda([Item](const FDragDropEvent& Event, EItemDropZone Zone, TSharedPtr<FLotfiOutlineItem> Target) -> TOptional<EItemDropZone> {
			const TSharedPtr<FVariableDragDrop> Operation = Event.GetOperationAs<FVariableDragDrop>();
			if (!Operation.IsValid() || Target->Kind != FLotfiOutlineItem::EKind::Variable || Target->bInput != Operation->bInput)
			{
				return TOptional<EItemDropZone>();
			}

			return Zone == EItemDropZone::OntoItem ? EItemDropZone::BelowItem : Zone;
		})
		.OnAcceptDrop_Lambda([this](const FDragDropEvent& Event, EItemDropZone Zone, TSharedPtr<FLotfiOutlineItem> Target) {
			const TSharedPtr<FVariableDragDrop> Operation = Event.GetOperationAs<FVariableDragDrop>();
			if (!Operation.IsValid())
			{
				return FReply::Unhandled();
			}

			int32 To = Target->Index + (Zone == EItemDropZone::BelowItem ? 1 : 0);
			To = To > Operation->Index ? To - 1 : To;
			const bool bInput = Operation->bInput;
			const int32 From = Operation->Index;
			Session->Edit(LOCTEXT("MoveVariable", "Move Variable"), true, [bInput, From, To](lotfi::model_document& Document) {
				lotfi::move_variable(Document, bInput, static_cast<std::size_t>(From), static_cast<std::size_t>(To));
			});
			FLotfiSelection Selection = Session->GetSelection();
			Selection.Page = bInput ? ELotfiPage::Input : ELotfiPage::Output;
			Selection.Variable = To;
			Selection.Term = INDEX_NONE;
			Session->Select(Selection);
			return FReply::Handled();
		});

	TSharedRef<SHorizontalBox> Content = SNew(SHorizontalBox);
	const auto HasProblems = [this, Item]() {
		switch (Item->Kind)
		{
		case FLotfiOutlineItem::EKind::Variable:
			return Session->ProblemsAt(lotfi::document_part::variable, Item->bInput, Item->Index).Num() > 0
				|| Session->ProblemsAt(lotfi::document_part::term, Item->bInput, Item->Index).Num() > 0;
		case FLotfiOutlineItem::EKind::Rules:
			return Session->ProblemsAt(lotfi::document_part::rule).Num() > 0;
		case FLotfiOutlineItem::EKind::Settings:
			return Session->ProblemsAt(lotfi::document_part::settings).Num() > 0 || Session->ProblemsAt(lotfi::document_part::model).Num() > 0;
		default:
			return false;
		}
	};

	if (bVariable)
	{
		TSharedPtr<SInlineEditableTextBlock> Name;
		Content->AddSlot()
			.FillWidth(1.0f)
			.VAlign(VAlign_Center)
			[
				SAssignNew(Name, SInlineEditableTextBlock)
				.Text_Lambda([this, Item]() { return LabelOf(*Item); })
				.IsSelected(Row, &STableRow<TSharedPtr<FLotfiOutlineItem>>::IsSelectedExclusively)
				.OnVerifyTextChanged_Lambda([this, Item](const FText& Text, FText& OutError) {
					const std::string Problem = lotfi::variable_name_problem(Session->GetDocument(), Item->bInput, static_cast<std::size_t>(Item->Index), ToStd(Text.ToString()));
					OutError = FText::FromString(ToUnreal(Problem));
					return Problem.empty();
				})
				.OnTextCommitted_Lambda([this, Item](const FText& Text, ETextCommit::Type) {
					if (Text.ToString() != LabelOf(*Item).ToString())
					{
						Session->Rename(Item->bInput, Item->Index, INDEX_NONE, Text.ToString());
					}
				})
			];
		NameBlocks.Add(Item, Name);
	}
	else
	{
		Content->AddSlot()
			.FillWidth(1.0f)
			.VAlign(VAlign_Center)
			[
				SNew(STextBlock)
				.Text_Lambda([this, Item]() { return LabelOf(*Item); })
				.Font(bCategory ? FAppStyle::GetFontStyle("NormalFontBold") : FAppStyle::GetFontStyle("NormalFont"))
				.ColorAndOpacity(bCategory ? FSlateColor::UseSubduedForeground() : FSlateColor::UseForeground())
			];
	}

	Content->AddSlot()
		.AutoWidth()
		.VAlign(VAlign_Center)
		.Padding(4.0f, 0.0f, 0.0f, 0.0f)
		[
			SNew(SImage)
			.Image(FAppStyle::GetBrush("Icons.ErrorWithColor"))
			.ToolTipText(LOCTEXT("HasProblems", "Has problems; the toolbar's status lists them"))
			.Visibility_Lambda([HasProblems]() { return HasProblems() ? EVisibility::Visible : EVisibility::Collapsed; })
		];

	Row->SetContent(Content);
	return Row;
}

void SLotfiOutline::GetItemChildren(TSharedPtr<FLotfiOutlineItem> Item, TArray<TSharedPtr<FLotfiOutlineItem>>& OutChildren)
{
	OutChildren = Item->Children;
}

FText SLotfiOutline::LabelOf(const FLotfiOutlineItem& Item) const
{
	const lotfi::model_document& Document = Session->GetDocument();
	switch (Item.Kind)
	{
	case FLotfiOutlineItem::EKind::Inputs:
		return LOCTEXT("Inputs", "Inputs");
	case FLotfiOutlineItem::EKind::Outputs:
		return LOCTEXT("Outputs", "Outputs");
	case FLotfiOutlineItem::EKind::Rules:
		return FText::Format(LOCTEXT("RulesCount", "Rules ({0})"), FText::FromString(FString::FromInt(static_cast<int32>(Document.rules.size()))));
	case FLotfiOutlineItem::EKind::Settings:
		return LOCTEXT("Settings", "Settings");
	case FLotfiOutlineItem::EKind::Variable:
	{
		const std::vector<lotfi::document_variable>& Variables = Item.bInput ? Document.inputs : Document.outputs;
		return Item.Index >= 0 && static_cast<std::size_t>(Item.Index) < Variables.size() ? FText::FromString(ToUnreal(Variables[static_cast<std::size_t>(Item.Index)].name))
																						   : FText::GetEmpty();
	}
	}

	return FText::GetEmpty();
}

void SLotfiOutline::OnSelectionChanged(TSharedPtr<FLotfiOutlineItem> Item, ESelectInfo::Type Type)
{
	if (bSyncing || !Item.IsValid())
	{
		return;
	}

	FLotfiSelection Selection;
	switch (Item->Kind)
	{
	case FLotfiOutlineItem::EKind::Variable:
		Selection.Page = Item->bInput ? ELotfiPage::Input : ELotfiPage::Output;
		Selection.Variable = Item->Index;
		Selection.Term = Session->GetSelection().Page == Selection.Page && Session->GetSelection().Variable == Item->Index ? Session->GetSelection().Term : INDEX_NONE;
		Selection.Focus = ELotfiFocus::Variable;
		break;
	case FLotfiOutlineItem::EKind::Rules:
		Selection.Page = ELotfiPage::Rules;
		Selection.Rule = Session->GetSelection().Rule;
		Selection.Focus = ELotfiFocus::Rule;
		break;
	case FLotfiOutlineItem::EKind::Settings:
		Selection.Page = ELotfiPage::Settings;
		break;
	default:
		// A category: keep the selection on what was selected.
		SyncSelection();
		return;
	}

	Session->Select(Selection);
}

TSharedRef<SWidget> SLotfiOutline::AddMenu()
{
	FMenuBuilder Menu(true, nullptr);
	Menu.AddMenuEntry(LOCTEXT("AddInput", "Input Variable"), LOCTEXT("AddInputTip", "Add an input variable with two terms"), FSlateIcon(),
		FUIAction(FExecuteAction::CreateSP(this, &SLotfiOutline::AddVariable, true)));
	Menu.AddMenuEntry(LOCTEXT("AddOutput", "Output Variable"), LOCTEXT("AddOutputTip", "Add an output variable with two terms"), FSlateIcon(),
		FUIAction(FExecuteAction::CreateSP(this, &SLotfiOutline::AddVariable, false)));
	return Menu.MakeWidget();
}

void SLotfiOutline::AddVariable(bool bInput)
{
	int32 Added = INDEX_NONE;
	Session->Edit(bInput ? LOCTEXT("AddInputTransaction", "Add Input Variable") : LOCTEXT("AddOutputTransaction", "Add Output Variable"), true,
		[bInput, &Added](lotfi::model_document& Document) { Added = static_cast<int32>(lotfi::add_variable(Document, bInput)); });
	FLotfiSelection Selection;
	Selection.Page = bInput ? ELotfiPage::Input : ELotfiPage::Output;
	Selection.Variable = Added;
	bRenameAfterRebuild = true;
	Session->Select(Selection);
}

void SLotfiOutline::RenameSelected()
{
	TArray<TSharedPtr<FLotfiOutlineItem>> Selected = Tree->GetSelectedItems();
	if (Selected.Num() == 1)
	{
		if (const TWeakPtr<SInlineEditableTextBlock>* Name = NameBlocks.Find(Selected[0]))
		{
			if (TSharedPtr<SInlineEditableTextBlock> Block = Name->Pin())
			{
				Block->EnterEditingMode();
			}
		}
	}
}

TSharedPtr<SWidget> SLotfiOutline::OnContextMenu()
{
	if (!Session->IsLoaded())
	{
		return nullptr;
	}

	FMenuBuilder Menu(true, nullptr);
	Menu.AddMenuEntry(LOCTEXT("ContextAddInput", "Add Input Variable"), FText::GetEmpty(), FSlateIcon(FAppStyle::GetAppStyleSetName(), "Icons.Plus"),
		FUIAction(FExecuteAction::CreateSP(this, &SLotfiOutline::AddVariable, true)));
	Menu.AddMenuEntry(LOCTEXT("ContextAddOutput", "Add Output Variable"), FText::GetEmpty(), FSlateIcon(FAppStyle::GetAppStyleSetName(), "Icons.Plus"),
		FUIAction(FExecuteAction::CreateSP(this, &SLotfiOutline::AddVariable, false)));
	const FLotfiSelection Selection = Session->GetSelection();
	if (Selection.IsVariablePage())
	{
		Menu.AddSeparator();
		Menu.AddMenuEntry(LOCTEXT("ContextRename", "Rename"), FText::GetEmpty(), FSlateIcon(FAppStyle::GetAppStyleSetName(), "Icons.Edit"),
			FUIAction(FExecuteAction::CreateSP(this, &SLotfiOutline::RenameSelected)));
		Menu.AddMenuEntry(LOCTEXT("ContextRemove", "Remove"), FText::GetEmpty(), FSlateIcon(FAppStyle::GetAppStyleSetName(), "Icons.Delete"),
			FUIAction(FExecuteAction::CreateLambda([this, Selection]() {
				Session->Edit(LOCTEXT("RemoveVariable", "Remove Variable"), true,
					[Selection](lotfi::model_document& Document) { lotfi::remove_variable(Document, Selection.IsInput(), static_cast<std::size_t>(Selection.Variable)); });
			})));
	}

	return Menu.MakeWidget();
}

// ---------------------------------------------------------------------------------------------------------------------
// The toolbar status.
// ---------------------------------------------------------------------------------------------------------------------

void SLotfiStatus::Construct(const FArguments& InArgs, const TSharedRef<FLotfiModelSession>& InSession)
{
	Session = InSession;
	ChildSlot
	[
		SNew(SComboButton)
		.ComboButtonStyle(&FAppStyle::Get().GetWidgetStyle<FComboButtonStyle>("SimpleComboButton"))
		.HasDownArrow(true)
		.IsEnabled_Lambda([this]() { return Session->HasProblems(); })
		.OnGetMenuContent(this, &SLotfiStatus::ProblemMenu)
		.ToolTipText(LOCTEXT("StatusTip", "Every change is checked by the runtime's reader and compiler. Click to list the problems."))
		.ButtonContent()
		[
			SNew(SHorizontalBox)
			+ SHorizontalBox::Slot()
			.AutoWidth()
			.VAlign(VAlign_Center)
			[
				SNew(SImage).Image_Lambda([this]() {
					return FAppStyle::GetBrush(Session->IsLoaded() && !Session->HasProblems() ? "Icons.SuccessWithColor" : "Icons.ErrorWithColor");
				})
			]
			+ SHorizontalBox::Slot()
			.AutoWidth()
			.VAlign(VAlign_Center)
			.Padding(4.0f, 0.0f, 0.0f, 0.0f)
			[
				SNew(STextBlock).Text_Lambda([this]() { return LotfiModelEditor::StatusText(*Session); })
			]
		]
	];
}

TSharedRef<SWidget> SLotfiStatus::ProblemMenu()
{
	FMenuBuilder Menu(true, nullptr);
	for (const FLotfiProblem& Problem : Session->GetProblems())
	{
		Menu.AddMenuEntry(FText::Format(LOCTEXT("ProblemEntry", "{0}: {1}"), Problem.Location, Problem.Message), LOCTEXT("ProblemTip", "Select the field"),
			FSlateIcon(FAppStyle::GetAppStyleSetName(), "Icons.ErrorWithColor"),
			FUIAction(FExecuteAction::CreateLambda([this, Problem]() { Session->SelectProblem(Problem); })));
	}

	return Menu.MakeWidget();
}

#undef LOCTEXT_NAMESPACE
