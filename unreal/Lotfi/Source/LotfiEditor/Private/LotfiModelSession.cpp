// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi

#include "LotfiModelSession.h"

#include "Editor.h"
#include "LotfiEditorUtilities.h"
#include "LotfiModelEditorState.h"
#include "LotfiSystem.h"
#include "Misc/FileHelper.h"
#include "ScopedTransaction.h"
#include "UObject/Package.h"

#define LOCTEXT_NAMESPACE "LotfiModelSession"

using LotfiEditorUtilities::ToStd;
using LotfiEditorUtilities::ToUnreal;

FLotfiModelSession::FLotfiModelSession(ULotfiSystem* InAsset)
	: Asset(InAsset)
{
	State = NewObject<ULotfiModelEditorState>(GetTransientPackage(), NAME_None, RF_Transient | RF_Transactional);
	Reload();
}

FLotfiModelSession::~FLotfiModelSession()
{
	if (IsInContinuousEdit() && GEditor != nullptr)
	{
		GEditor->EndTransaction();
	}
}

void FLotfiModelSession::Reload()
{
	const ULotfiSystem* System = Asset.Get();
	const FString Source = System != nullptr ? System->Source : FString();
	lotfi::result<lotfi::model_document> Loaded = lotfi::read_document(ToStd(Source));
	bLoaded = Loaded.has_value();
	if (!bLoaded)
	{
		LoadError = ToUnreal(Loaded.error().message);
		LoadErrorLine = Loaded.error().line;
		LoadErrorColumn = Loaded.error().column;
		Document = lotfi::model_document();
		Problems.Reset();
		WrittenText.Reset();
		TrySystem.Reset();
		Explanation.reset();
		++StructureVersion;
		State->StateText.Reset();
		OnDocumentChanged.Broadcast();
		return;
	}

	LoadError.Reset();
	LoadErrorLine = 0;
	LoadErrorColumn = 0;
	State->StateText = ToUnreal(lotfi::save_state(Loaded.value()));
	SetDocument(MoveTemp(Loaded).value(), true);
	if (Selection.Page == ELotfiPage::Settings && Selection.Variable == INDEX_NONE && Document.inputs.size() > 0)
	{
		Selection.Page = ELotfiPage::Input;
		Selection.Variable = 0;
		OnSelectionChanged.Broadcast();
	}
}

FString FLotfiModelSession::GetLoadErrorSourceLine() const
{
	const ULotfiSystem* System = Asset.Get();
	if (System == nullptr || LoadErrorLine <= 0)
	{
		return FString();
	}

	const std::vector<std::string_view> Lines = lotfi::detail::split_lines(ToStd(System->Source));
	const std::size_t Index = static_cast<std::size_t>(LoadErrorLine - 1);
	return Index < Lines.size() ? ToUnreal(Lines[Index]) : FString();
}

TArray<FLotfiProblem> FLotfiModelSession::ProblemsAt(lotfi::document_part Part, bool bInput, int32 Variable, int32 Term, int32 Rule) const
{
	TArray<FLotfiProblem> Found;
	for (const FLotfiProblem& Problem : Problems)
	{
		const lotfi::document_location& Where = Problem.Where;
		if (Where.part != Part)
		{
			continue;
		}

		const bool bMatches = Part == lotfi::document_part::rule ? (Rule == INDEX_NONE || Where.rule == static_cast<std::size_t>(Rule))
			: Part == lotfi::document_part::variable ? Where.input == bInput && Where.variable == static_cast<std::size_t>(Variable)
			: Part == lotfi::document_part::term ? Where.input == bInput && Where.variable == static_cast<std::size_t>(Variable) && (Term == INDEX_NONE || Where.term == static_cast<std::size_t>(Term))
												  : true;
		if (bMatches)
		{
			Found.Add(Problem);
		}
	}

	return Found;
}

const FString& FLotfiModelSession::CanonicalAssetText() const
{
	const ULotfiSystem* System = Asset.Get();
	const FString Source = System != nullptr ? System->Source : FString();
	if (!bAssetCacheValid || Source != CachedAssetSource)
	{
		CachedAssetSource = Source;
		const lotfi::result<lotfi::model_document> Loaded = lotfi::read_document(ToStd(Source));
		CachedAssetCanonical = Loaded ? ToUnreal(lotfi::write_fll(Loaded.value())) : FString();
		bAssetCacheValid = true;
	}

	return CachedAssetCanonical;
}

bool FLotfiModelSession::IsDirty() const
{
	return bLoaded && WrittenText != CanonicalAssetText();
}

void FLotfiModelSession::SetDocument(lotfi::model_document&& NewDocument, bool bStructural)
{
	Document = MoveTemp(NewDocument);
	WrittenText = ToUnreal(lotfi::write_fll(Document));
	State->StateText = ToUnreal(lotfi::save_state(Document));
	StructureVersion += bStructural ? 1 : 0;
	Validate();
	ClampSelection();
	OnDocumentChanged.Broadcast();
}

void FLotfiModelSession::Edit(const FText& Description, bool bStructural, TFunctionRef<void(lotfi::model_document&)> Change)
{
	if (!bLoaded)
	{
		return;
	}

	lotfi::model_document Changed = Document;
	Change(Changed);
	if (lotfi::save_state(Changed) == lotfi::save_state(Document))
	{
		return;
	}

	const FScopedTransaction Transaction(Description);
	State->Modify();
	SetDocument(MoveTemp(Changed), bStructural);
}

void FLotfiModelSession::BeginContinuousEdit(const FText& Description)
{
	if (!bLoaded || IsInContinuousEdit() || GEditor == nullptr)
	{
		return;
	}

	ContinuousTransaction = GEditor->BeginTransaction(TEXT("LotfiModelEditor"), Description, State);
	State->Modify();
	ContinuousStart = State->StateText;
}

void FLotfiModelSession::ContinuousEdit(TFunctionRef<void(lotfi::model_document&)> Change)
{
	if (!bLoaded)
	{
		return;
	}

	lotfi::model_document Changed = Document;
	Change(Changed);
	SetDocument(MoveTemp(Changed), false);
}

void FLotfiModelSession::EndContinuousEdit()
{
	if (!IsInContinuousEdit() || GEditor == nullptr)
	{
		return;
	}

	// A click without a move leaves no empty step in the undo history.
	if (State->StateText == ContinuousStart)
	{
		GEditor->CancelTransaction(ContinuousTransaction);
	}
	else
	{
		GEditor->EndTransaction();
	}

	ContinuousTransaction = INDEX_NONE;
}

FText FLotfiModelSession::Rename(bool bInput, int32 Variable, int32 Term, const FString& NewName)
{
	lotfi::model_document Changed = Document;
	const std::string Name = ToStd(NewName);
	const std::string Problem = Term == INDEX_NONE ? lotfi::rename_variable(Changed, bInput, static_cast<std::size_t>(Variable), Name)
												   : lotfi::rename_term(Changed, bInput, static_cast<std::size_t>(Variable), static_cast<std::size_t>(Term), Name);
	if (!Problem.empty())
	{
		return FText::FromString(ToUnreal(Problem));
	}

	Edit(Term == INDEX_NONE ? LOCTEXT("RenameVariable", "Rename Variable") : LOCTEXT("RenameTerm", "Rename Term"), true,
		[&Changed](lotfi::model_document& Target) { Target = Changed; });
	return FText::GetEmpty();
}

bool FLotfiModelSession::CanApply() const
{
	return bLoaded && !HasProblems() && IsDirty() && Asset.IsValid();
}

bool FLotfiModelSession::Apply()
{
	ULotfiSystem* System = Asset.Get();
	if (!CanApply() || System == nullptr)
	{
		return false;
	}

	const FScopedTransaction Transaction(LOCTEXT("ApplyModel", "Apply Lotfi Model"));
	System->Modify();
	System->SetSource(WrittenText);
	System->MarkPackageDirty();
	return true;
}

void FLotfiModelSession::Revert()
{
	const ULotfiSystem* System = Asset.Get();
	lotfi::result<lotfi::model_document> Loaded = lotfi::read_document(ToStd(System != nullptr ? System->Source : FString()));
	if (!Loaded)
	{
		Reload();
		return;
	}

	lotfi::model_document Reverted = MoveTemp(Loaded).value();
	Edit(LOCTEXT("RevertModel", "Revert Lotfi Model"), true, [&Reverted](lotfi::model_document& Target) { Target = Reverted; });
}

bool FLotfiModelSession::Export(const FString& Path, FText& OutError) const
{
	if (!bLoaded || HasProblems())
	{
		OutError = LOCTEXT("ExportProblems", "The model has problems; fix them before exporting.");
		return false;
	}

	if (!FFileHelper::SaveStringToFile(WrittenText, *Path, FFileHelper::EEncodingOptions::ForceUTF8WithoutBOM))
	{
		OutError = FText::Format(LOCTEXT("ExportFailed", "Cannot write '{0}'."), FText::FromString(Path));
		return false;
	}

	return true;
}

TArray<FString> FLotfiModelSession::DescribeUnsavedContent() const
{
	TArray<FString> Lines;
	const ULotfiSystem* System = Asset.Get();
	if (System == nullptr)
	{
		return Lines;
	}

	for (const lotfi::unsaved_content& Item : lotfi::find_unsaved_content(ToStd(System->Source)))
	{
		const FString Text = ToUnreal(Item.text);
		switch (Item.kind)
		{
		case lotfi::unsaved_kind::comment:
			Lines.Add(FString::Printf(TEXT("line %d: comment \"%s\""), Item.line, *Text));
			break;
		case lotfi::unsaved_kind::description:
			Lines.Add(FString::Printf(TEXT("line %d: description \"%s\""), Item.line, *Text));
			break;
		case lotfi::unsaved_kind::disabled_rule_block:
			Lines.Add(FString::Printf(TEXT("line %d: disabled rule block '%s' with %d rule(s)"), Item.line, *Text, static_cast<int32>(Item.rules)));
			break;
		}
	}

	return Lines;
}

void FLotfiModelSession::Validate()
{
	lotfi::document_check Check = lotfi::check_document(Document);
	Problems.Reset();
	for (const lotfi::document_problem& Problem : Check.problems)
	{
		FLotfiProblem& Converted = Problems.AddDefaulted_GetRef();
		Converted.Where = Problem.where;
		Converted.Message = FText::FromString(ToUnreal(Problem.message));
		Converted.Location = LotfiEditorUtilities::DescribeLocation(Document, Problem.where);
	}

	TryError = FText::GetEmpty();
	bTrySystemCurrent = Check.system.has_value();
	if (Check.system)
	{
		// Try it shows what the game computes: with the asset's Integration setting.
		const ULotfiSystem* System = Asset.Get();
		const ELotfiIntegration Mode = System != nullptr ? System->Integration : ELotfiIntegration::FromFile;
		if (Mode == ELotfiIntegration::FromFile)
		{
			TrySystem = MakeShared<lotfi::fuzzy_system>(MoveTemp(*Check.system));
		}
		else
		{
			lotfi::fll_read_options Options;
			Options.integration_override = Mode == ELotfiIntegration::Exact ? lotfi::integration::exact() : lotfi::integration::automatic();
			lotfi::result<lotfi::fuzzy_system> Compiled = lotfi::compile_document(Document, Options);
			if (Compiled)
			{
				TrySystem = MakeShared<lotfi::fuzzy_system>(MoveTemp(Compiled).value());
			}
			else
			{
				bTrySystemCurrent = false;
				TryError = FText::FromString(ToUnreal(Compiled.error().message));
			}
		}
	}

	Evaluate();
}

void FLotfiModelSession::Evaluate()
{
	Explanation.reset();
	if (!TrySystem.IsValid())
	{
		TryInputs.Reset();
		TryInputNames.Reset();
		OnTryItChanged.Broadcast();
		return;
	}

	// Inputs keep their values by name across edits; a new input starts in the middle of its range.
	TArray<double> Values;
	TArray<FString> Names;
	for (const lotfi::input_variable& Input : TrySystem->inputs())
	{
		const FString Name = ToUnreal(Input.name);
		const int32 Previous = TryInputNames.IndexOfByKey(Name);
		Values.Add(Previous != INDEX_NONE ? FMath::Clamp(TryInputs[Previous], Input.minimum, Input.maximum) : Input.minimum + (0.5 * (Input.maximum - Input.minimum)));
		Names.Add(Name);
	}

	TryInputs = MoveTemp(Values);
	TryInputNames = MoveTemp(Names);
	Explanation = TrySystem->explain(std::vector<double>(TryInputs.GetData(), TryInputs.GetData() + TryInputs.Num()));
	OnTryItChanged.Broadcast();
}

void FLotfiModelSession::SetTryInput(int32 Index, double Value)
{
	if (TryInputs.IsValidIndex(Index) && TryInputs[Index] != Value)
	{
		TryInputs[Index] = Value;
		Evaluate();
	}
}

void FLotfiModelSession::Select(const FLotfiSelection& NewSelection)
{
	Selection = NewSelection;
	ClampSelection();
	OnSelectionChanged.Broadcast();
}

void FLotfiModelSession::SelectProblem(const FLotfiProblem& Problem)
{
	FLotfiSelection Target;
	const lotfi::document_location& Where = Problem.Where;
	switch (Where.part)
	{
	case lotfi::document_part::variable:
	case lotfi::document_part::term:
		Target.Page = Where.input ? ELotfiPage::Input : ELotfiPage::Output;
		Target.Variable = static_cast<int32>(Where.variable);
		Target.Term = Where.part == lotfi::document_part::term ? static_cast<int32>(Where.term) : INDEX_NONE;
		Target.Focus = Where.part == lotfi::document_part::term ? ELotfiFocus::Term : ELotfiFocus::Variable;
		break;
	case lotfi::document_part::rule:
		Target.Page = ELotfiPage::Rules;
		Target.Rule = Where.rule == lotfi::no_index ? INDEX_NONE : static_cast<int32>(Where.rule);
		Target.Focus = ELotfiFocus::Rule;
		break;
	case lotfi::document_part::model:
	case lotfi::document_part::settings:
		Target.Page = ELotfiPage::Settings;
		break;
	}

	Select(Target);
}

void FLotfiModelSession::ClampSelection()
{
	if (Selection.IsVariablePage())
	{
		const std::size_t Count = Selection.IsInput() ? Document.inputs.size() : Document.outputs.size();
		if (Selection.Variable < 0 || static_cast<std::size_t>(Selection.Variable) >= Count)
		{
			Selection.Variable = Count > 0 ? static_cast<int32>(Count) - 1 : INDEX_NONE;
			Selection.Term = INDEX_NONE;
		}

		if (Selection.Variable == INDEX_NONE)
		{
			Selection.Page = ELotfiPage::Settings;
			Selection.Focus = ELotfiFocus::Variable;
			return;
		}

		const std::size_t Terms = (Selection.IsInput() ? Document.inputs : Document.outputs)[static_cast<std::size_t>(Selection.Variable)].terms.size();
		if (Selection.Term >= 0 && static_cast<std::size_t>(Selection.Term) >= Terms)
		{
			Selection.Term = Terms > 0 ? static_cast<int32>(Terms) - 1 : INDEX_NONE;
		}
	}

	if (Selection.Rule >= 0 && static_cast<std::size_t>(Selection.Rule) >= Document.rules.size())
	{
		Selection.Rule = Document.rules.empty() ? INDEX_NONE : static_cast<int32>(Document.rules.size()) - 1;
	}
}

void FLotfiModelSession::FollowState()
{
	if (State == nullptr || !bLoaded || State->StateText.IsEmpty())
	{
		return;
	}

	if (State->StateText == ToUnreal(lotfi::save_state(Document)))
	{
		// The undone transaction was someone else's; the asset may have changed (undo of Apply).
		bAssetCacheValid = false;
		OnDocumentChanged.Broadcast();
		return;
	}

	lotfi::result<lotfi::model_document> Restored = lotfi::load_state(ToStd(State->StateText));
	if (Restored)
	{
		SetDocument(MoveTemp(Restored).value(), true);
	}
}

void FLotfiModelSession::PostUndo(bool bSuccess)
{
	FollowState();
}

void FLotfiModelSession::PostRedo(bool bSuccess)
{
	FollowState();
}

void FLotfiModelSession::AddReferencedObjects(FReferenceCollector& Collector)
{
	Collector.AddReferencedObject(State);
}

FString FLotfiModelSession::GetReferencerName() const
{
	return TEXT("FLotfiModelSession");
}

#undef LOCTEXT_NAMESPACE
