// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi

#pragma once

#include "CoreMinimal.h"
#include "LotfiModelSession.h"
#include "SLotfiPlot.h"
#include "Widgets/DeclarativeSyntaxSupport.h"
#include "Widgets/SCompoundWidget.h"
#include "Widgets/Views/STableRow.h"
#include "Widgets/Views/STreeView.h"

class ITextLayoutMarshaller;
class SBox;
class SInlineEditableTextBlock;
class SMultiLineEditableTextBox;
template <typename ItemType>
class SListView;

/** The panels of the Lotfi Model Editor; each one shows a part of one FLotfiModelSession and edits it through the session. */
namespace LotfiModelEditor
{
/** The plot of a variable: every term in its series colour, the selected term thicker with its drag handles. */
FLotfiPlotData VariablePlot(const FLotfiModelSession& Session, bool bInput, int32 Variable, int32 SelectedTerm);

/** The Try-it plot of an output: the aggregated set (Mamdani), the term outlines and a line at the result. */
FLotfiPlotData OutputPlot(const FLotfiModelSession& Session, int32 Output);

/** Moves a term's handle as the plot reports a drag (one transaction per drag). */
void DragHandle(FLotfiModelSession& Session, bool bInput, int32 Variable, int32 Term, const lotfi::term_handle& Handle, double X, bool bSnap, ELotfiDragPhase Phase);

/** The text of the toolbar status: "Valid" or "n problem(s)". */
FText StatusText(const FLotfiModelSession& Session);
}

/** An item of the outline: a category (Inputs, Outputs), a variable, the rules or the settings. */
struct FLotfiOutlineItem
{
	enum class EKind : uint8
	{
		Inputs,
		Outputs,
		Variable,
		Rules,
		Settings,
	};

	EKind Kind = EKind::Settings;
	bool bInput = true;
	int32 Index = INDEX_NONE;
	TArray<TSharedPtr<FLotfiOutlineItem>> Children;
};

/** The outline: inputs, outputs, rules and settings; adds, removes, renames (F2) and reorders (drag) variables. */
class SLotfiOutline : public SCompoundWidget
{
public:
	SLATE_BEGIN_ARGS(SLotfiOutline)
	{
	}
	SLATE_END_ARGS()

	void Construct(const FArguments& InArgs, const TSharedRef<FLotfiModelSession>& InSession);
	virtual ~SLotfiOutline() override;

	/** Starts renaming the selected variable. */
	void RenameSelected();

	/** Adds an input or output, selects it and starts renaming it. */
	void AddVariable(bool bInput);

private:
	void Rebuild();
	void SyncSelection();
	TSharedRef<ITableRow> GenerateRow(TSharedPtr<FLotfiOutlineItem> Item, const TSharedRef<STableViewBase>& Owner);
	void GetItemChildren(TSharedPtr<FLotfiOutlineItem> Item, TArray<TSharedPtr<FLotfiOutlineItem>>& OutChildren);
	void OnSelectionChanged(TSharedPtr<FLotfiOutlineItem> Item, ESelectInfo::Type Type);
	TSharedPtr<SWidget> OnContextMenu();
	TSharedRef<SWidget> AddMenu();
	FText LabelOf(const FLotfiOutlineItem& Item) const;

	TSharedPtr<FLotfiModelSession> Session;
	TSharedPtr<STreeView<TSharedPtr<FLotfiOutlineItem>>> Tree;
	TArray<TSharedPtr<FLotfiOutlineItem>> Roots;
	TMap<TSharedPtr<FLotfiOutlineItem>, TWeakPtr<SInlineEditableTextBlock>> NameBlocks;
	int32 BuiltVersion = INDEX_NONE;
	bool bSyncing = false;
	bool bRenameAfterRebuild = false;
	FDelegateHandle DocumentHandle;
	FDelegateHandle SelectionHandle;
};

/** One term row of the terms table. */
struct FLotfiTermItem
{
	int32 Index = INDEX_NONE;
};

/** One rule row of the rules page. */
struct FLotfiRuleItem
{
	int32 Index = INDEX_NONE;
};

/** The Detail panel: the page of the selected outline item (a variable, the rules, the settings), or the error page. */
class SLotfiDetail : public SCompoundWidget
{
public:
	SLATE_BEGIN_ARGS(SLotfiDetail)
	{
	}
	SLATE_END_ARGS()

	void Construct(const FArguments& InArgs, const TSharedRef<FLotfiModelSession>& InSession);
	virtual ~SLotfiDetail() override;

	/** Starts renaming the selected term. */
	void RenameSelectedTerm();

	/** Puts the keyboard focus into the selected rule's text. */
	void FocusSelectedRule();

	/** Adds a term in the widest gap of the selected variable and starts renaming it. */
	void AddTerm();

	/** Adds an empty rule after the selected one (at the end without a selection) and puts the cursor in it. */
	void AddRule();

private:
	void Rebuild();
	TSharedRef<SWidget> BuildVariablePage(bool bInput, int32 Variable);
	TSharedRef<SWidget> BuildRulesPage();
	TSharedRef<SWidget> BuildSettingsPage();
	TSharedRef<SWidget> BuildErrorPage();
	TSharedRef<ITableRow> GenerateTermRow(TSharedPtr<FLotfiTermItem> Item, const TSharedRef<STableViewBase>& Owner);
	TSharedRef<ITableRow> GenerateRuleRow(TSharedPtr<FLotfiRuleItem> Item, const TSharedRef<STableViewBase>& Owner);
	void ApplyPendingFocus();

	TSharedPtr<FLotfiModelSession> Session;
	TSharedPtr<SBox> Content;
	TArray<TSharedPtr<FLotfiTermItem>> TermItems;
	TArray<TSharedPtr<FLotfiRuleItem>> RuleItems;
	TSharedPtr<SListView<TSharedPtr<FLotfiTermItem>>> TermList;
	TSharedPtr<SListView<TSharedPtr<FLotfiRuleItem>>> RuleList;
	TMap<int32, TWeakPtr<SInlineEditableTextBlock>> TermNames;
	TMap<int32, TWeakPtr<SMultiLineEditableTextBox>> RuleTexts;

	/** The rule texts' layouts, refreshed when the problems change (they mark the offending token). */
	TArray<TWeakPtr<ITextLayoutMarshaller>> RuleMarshallers;
	ELotfiPage BuiltPage = ELotfiPage::Settings;
	int32 BuiltVariable = INDEX_NONE;
	int32 BuiltVersion = INDEX_NONE;
	bool BuiltLoaded = true;
	int32 PendingTermRename = INDEX_NONE;
	int32 PendingRuleFocus = INDEX_NONE;
	bool bSyncing = false;
	FDelegateHandle DocumentHandle;
	FDelegateHandle SelectionHandle;
};

/** Try it: sliders for the inputs, every output's value and aggregated set, the rules that fire. */
class SLotfiTryIt : public SCompoundWidget
{
public:
	SLATE_BEGIN_ARGS(SLotfiTryIt)
	{
	}
	SLATE_END_ARGS()

	void Construct(const FArguments& InArgs, const TSharedRef<FLotfiModelSession>& InSession);
	virtual ~SLotfiTryIt() override;

private:
	void Rebuild();
	void RebuildRules();
	FString Signature() const;

	TSharedPtr<FLotfiModelSession> Session;
	TSharedPtr<SBox> Content;
	TSharedPtr<SBox> RulesBox;
	FString BuiltSignature;
	bool bBuilt = false;
	FDelegateHandle DocumentHandle;
	FDelegateHandle TryItHandle;
};

/** The toolbar's status: "Valid" or the number of problems; its menu lists them, and a click selects the field. */
class SLotfiStatus : public SCompoundWidget
{
public:
	SLATE_BEGIN_ARGS(SLotfiStatus)
	{
	}
	SLATE_END_ARGS()

	void Construct(const FArguments& InArgs, const TSharedRef<FLotfiModelSession>& InSession);

private:
	TSharedRef<SWidget> ProblemMenu();
	TSharedPtr<FLotfiModelSession> Session;
};

/**
 * The whole editor in one widget, laid out like the asset editor window (toolbar row, outline, detail, Try it with
 * splitters). The asset editor itself hosts the three panels in dockable tabs; this composite is for tests and for
 * rendering the editor to images.
 */
class SLotfiModelEditorPreview : public SCompoundWidget
{
public:
	SLATE_BEGIN_ARGS(SLotfiModelEditorPreview)
	{
	}
	SLATE_END_ARGS()

	void Construct(const FArguments& InArgs, const TSharedRef<FLotfiModelSession>& InSession);
};
