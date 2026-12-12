// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi

#pragma once

#include "CoreMinimal.h"
#include "EditorUndoClient.h"
#include "LotfiCore.h"
#include "Templates/SharedPointer.h"
#include "UObject/GCObject.h"
#include "UObject/WeakObjectPtr.h"

#include <optional>
#include <vector>

class ULotfiModelEditorState;
class ULotfiSystem;

/** The page the Detail panel shows (what the outline has selected). */
enum class ELotfiPage : uint8
{
	Input,
	Output,
	Rules,
	Settings,
};

/** What Delete and F2 act on: the kind of element the user selected last. */
enum class ELotfiFocus : uint8
{
	Variable,
	Term,
	Rule,
};

/** The editor's selection: a page, and on it a variable, a term or a rule. */
struct FLotfiSelection
{
	ELotfiPage Page = ELotfiPage::Settings;
	int32 Variable = INDEX_NONE;
	int32 Term = INDEX_NONE;
	int32 Rule = INDEX_NONE;
	ELotfiFocus Focus = ELotfiFocus::Variable;

	bool IsVariablePage() const
	{
		return Page == ELotfiPage::Input || Page == ELotfiPage::Output;
	}

	bool IsInput() const
	{
		return Page == ELotfiPage::Input;
	}
};

/** A problem of the working copy, located at its field, in the runtime's words. */
struct FLotfiProblem
{
	lotfi::document_location Where;
	FText Message;

	/** Where it is, in words ("Input 'health', term 'low'", "Rule 3"). */
	FText Location;
};

/**
 * The document bridge of the Lotfi Model Editor: the working copy of one ULotfiSystem as a lotfi::model_document, every
 * edit as an editor transaction, validation by the runtime's own reader and compiler after every change, the Try-it
 * evaluation, and writing the model back into the asset. It has no UI: the editor's widgets and the automation tests
 * call the same functions.
 *
 * The working copy lives in a transient, transactional ULotfiModelEditorState as the core's lossless state text, so
 * the editor's undo and redo restore it (states with problems included); this object follows the state after undo
 * and redo. The asset itself changes only in Apply, as a transaction of its own.
 */
class FLotfiModelSession final : public TSharedFromThis<FLotfiModelSession>, public FGCObject, public FSelfRegisteringEditorUndoClient
{
public:
	explicit FLotfiModelSession(ULotfiSystem* InAsset);
	virtual ~FLotfiModelSession() override;

	// ---- Loading -----------------------------------------------------------------------------------------------------

	/** Reads the asset's Source into the working copy (no transaction). When it does not parse, IsLoaded is false. */
	void Reload();

	/** Whether the asset's Source was read; otherwise the editor shows the error page. */
	bool IsLoaded() const
	{
		return bLoaded;
	}

	/** The reader's message for a Source that does not parse, with its line and column (0 when unknown). */
	const FString& GetLoadError() const
	{
		return LoadError;
	}

	int32 GetLoadErrorLine() const
	{
		return LoadErrorLine;
	}

	int32 GetLoadErrorColumn() const
	{
		return LoadErrorColumn;
	}

	/** The line of Source the load error is on (empty when it has no line). */
	FString GetLoadErrorSourceLine() const;

	ULotfiSystem* GetAsset() const
	{
		return Asset.Get();
	}

	// ---- The working copy ----------------------------------------------------------------------------------------------

	const lotfi::model_document& GetDocument() const
	{
		return Document;
	}

	/** Increases whenever variables, terms or rules are added, removed, reordered, renamed or retyped. */
	int32 GetStructureVersion() const
	{
		return StructureVersion;
	}

	const TArray<FLotfiProblem>& GetProblems() const
	{
		return Problems;
	}

	bool HasProblems() const
	{
		return Problems.Num() > 0;
	}

	/** The problems at one element (a variable's own fields, a term, a rule; the settings or the model). */
	TArray<FLotfiProblem> ProblemsAt(lotfi::document_part Part, bool bInput = true, int32 Variable = INDEX_NONE, int32 Term = INDEX_NONE, int32 Rule = INDEX_NONE) const;

	/** Whether the working copy differs from the model in the asset (compared as written text). */
	bool IsDirty() const;

	/** The working copy as .fll text (the library's writer). */
	const FString& GetWrittenText() const
	{
		return WrittenText;
	}

	// ---- Edits (each one an undoable transaction) ------------------------------------------------------------------------

	/** Applies a change to the working copy as one transaction. Structural changes rebuild lists in the UI. */
	void Edit(const FText& Description, bool bStructural, TFunctionRef<void(lotfi::model_document&)> Change);

	/** A change made of many steps (a handle drag): one transaction from Begin to End; nothing is recorded without a change. */
	void BeginContinuousEdit(const FText& Description);
	void ContinuousEdit(TFunctionRef<void(lotfi::model_document&)> Change);
	void EndContinuousEdit();

	bool IsInContinuousEdit() const
	{
		return ContinuousTransaction != INDEX_NONE;
	}

	/** Renames a variable (Term == INDEX_NONE) or a term and rewrites the rules; returns the reason when the name is refused. */
	FText Rename(bool bInput, int32 Variable, int32 Term, const FString& NewName);

	// ---- The asset ---------------------------------------------------------------------------------------------------

	/** Whether Apply would write: the working copy has changes and no problems. */
	bool CanApply() const;

	/** Writes the working copy into the asset's Source (one transaction; marks the package dirty). */
	bool Apply();

	/** Replaces the working copy with the asset's model (undoable). */
	void Revert();

	/** Writes the working copy as a .fll file (UTF-8 without BOM). Refused while there are problems. */
	bool Export(const FString& Path, FText& OutError) const;

	/** What writing would drop from the asset's current Source (free comments, descriptions, disabled rule blocks). */
	TArray<FString> DescribeUnsavedContent() const;

	// ---- Try it ------------------------------------------------------------------------------------------------------

	/** The input values of Try it, one per input of the evaluated system. */
	const TArray<double>& GetTryInputs() const
	{
		return TryInputs;
	}

	void SetTryInput(int32 Index, double Value);

	/** The last valid model, compiled with the asset's Integration setting (null before the first valid state). */
	const lotfi::fuzzy_system* GetTrySystem() const
	{
		return TrySystem.Get();
	}

	/** Whether the evaluated system is the current working copy (false while it has problems). */
	bool IsTrySystemCurrent() const
	{
		return bTrySystemCurrent;
	}

	/** What the last evaluation did (empty when the inputs cannot be evaluated). */
	const std::optional<lotfi::explanation>& GetExplanation() const
	{
		return Explanation;
	}

	/** Why the working copy cannot be evaluated with the asset's Integration setting (e.g. Exact), or empty. */
	const FText& GetTryError() const
	{
		return TryError;
	}

	// ---- Selection ---------------------------------------------------------------------------------------------------

	const FLotfiSelection& GetSelection() const
	{
		return Selection;
	}

	void Select(const FLotfiSelection& NewSelection);

	/** Selects the element a problem is at. */
	void SelectProblem(const FLotfiProblem& Problem);

	/** The document, the problems or the evaluated system changed (after edits, undo and redo). */
	FSimpleMulticastDelegate OnDocumentChanged;
	FSimpleMulticastDelegate OnSelectionChanged;

	/** The Try-it inputs or results changed. */
	FSimpleMulticastDelegate OnTryItChanged;

	// FGCObject
	virtual void AddReferencedObjects(FReferenceCollector& Collector) override;
	virtual FString GetReferencerName() const override;

	// FEditorUndoClient
	virtual void PostUndo(bool bSuccess) override;
	virtual void PostRedo(bool bSuccess) override;

private:
	void SetDocument(lotfi::model_document&& NewDocument, bool bStructural);
	void FollowState();
	void Validate();
	void Evaluate();
	void ClampSelection();
	const FString& CanonicalAssetText() const;

	TWeakObjectPtr<ULotfiSystem> Asset;
	TObjectPtr<ULotfiModelEditorState> State;
	lotfi::model_document Document;
	FString WrittenText;
	bool bLoaded = false;
	FString LoadError;
	int32 LoadErrorLine = 0;
	int32 LoadErrorColumn = 0;
	int32 StructureVersion = 0;
	TArray<FLotfiProblem> Problems;
	int32 ContinuousTransaction = INDEX_NONE;
	FString ContinuousStart;

	/** The asset's Source and its canonical text, recomputed when Source changes (reimport, undo of Apply). */
	mutable FString CachedAssetSource;
	mutable FString CachedAssetCanonical;
	mutable bool bAssetCacheValid = false;

	TSharedPtr<const lotfi::fuzzy_system> TrySystem;
	bool bTrySystemCurrent = false;
	FText TryError;
	TArray<double> TryInputs;
	TArray<FString> TryInputNames;
	std::optional<lotfi::explanation> Explanation;

	FLotfiSelection Selection;
};
