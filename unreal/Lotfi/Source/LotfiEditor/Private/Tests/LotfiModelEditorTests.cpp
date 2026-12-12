// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi
//
// Automation tests of the Lotfi Model Editor: the document bridge (FLotfiModelSession) driven through the functions the
// widgets call (the Detail panel's Add term, a handle drag sent to the plot widget as mouse events, a rule edited as
// the rule row commits it), the problem list, Apply into the asset's Source, undo and redo, the asset definition and
// the new-model factory, the error page, opening the editor on an asset, and every page of the editor built and laid
// out headless. Assets live in the transient package and are never saved.

#include "AssetDefinitionRegistry.h"
#include "AssetToolsModule.h"
#include "AssetDefinition_LotfiSystem.h"
#include "Editor.h"
#include "Framework/Application/SlateApplication.h"
#include "IAssetTools.h"
#include "LotfiCore.h"
#include "LotfiEditorUtilities.h"
#include "LotfiModelEditorToolkit.h"
#include "LotfiModelSession.h"
#include "LotfiSystem.h"
#include "LotfiSystemFactory.h"
#include "Misc/AutomationTest.h"
#include "SLotfiModelEditor.h"
#include "SLotfiPlot.h"
#include "Subsystems/AssetEditorSubsystem.h"
#include "UObject/Package.h"

#include <limits>

#if WITH_DEV_AUTOMATION_TESTS

namespace LotfiModelEditorTestsPrivate
{
constexpr auto Flags = EAutomationTestFlags::EditorContext | EAutomationTestFlags::EngineFilter;

/** The NPC brain of the Unity sample as a hand-written file: comments, a description, three-decimal numbers. */
const TCHAR* NpcBrain = TEXT(
	"# NPC brain (hand-written)\n"
	"Engine: npc_brain\n"
	"  description: health, distance and threat to aggression and urgency\n"
	"InputVariable: health\n"
	"  range: 0.000 100.000\n"
	"  lock-range: true\n"
	"  term: critical Trapezoid 0.000 0.000 30.000 50.000\n"
	"  term: hurt Triangle 30.000 55.000 80.000\n"
	"  term: healthy Trapezoid 65.000 90.000 100.000 100.000\n"
	"InputVariable: distance\n"
	"  range: 0.000 30.000\n"
	"  lock-range: true\n"
	"  term: close Trapezoid 0.000 0.000 2.000 6.000\n"
	"  term: near Triangle 3.000 8.000 14.000\n"
	"  term: far Trapezoid 10.000 18.000 30.000 30.000\n"
	"InputVariable: threat\n"
	"  range: 0.000 100.000\n"
	"  lock-range: true\n"
	"  term: weak Trapezoid 0.000 0.000 25.000 45.000\n"
	"  term: even Triangle 30.000 50.000 70.000\n"
	"  term: strong Trapezoid 55.000 75.000 100.000 100.000\n"
	"OutputVariable: aggression\n"
	"  range: 0.000 100.000\n"
	"  lock-range: true\n"
	"  aggregation: Maximum\n"
	"  defuzzifier: Centroid 100\n"
	"  default: 50.000\n"
	"  # lotfi: integration Auto\n"
	"  term: flee Trapezoid 0.000 0.000 15.000 40.000\n"
	"  term: cautious Triangle 25.000 50.000 75.000\n"
	"  term: attack Trapezoid 60.000 85.000 100.000 100.000\n"
	"OutputVariable: urgency\n"
	"  range: 0.000 1.000\n"
	"  lock-range: true\n"
	"  aggregation: Maximum\n"
	"  defuzzifier: Centroid 100\n"
	"  default: 0.500\n"
	"  # lotfi: integration Auto\n"
	"  term: calm Trapezoid 0.000 0.000 0.200 0.450\n"
	"  term: alert Triangle 0.300 0.550 0.800\n"
	"  term: frantic Trapezoid 0.650 0.850 1.000 1.000\n"
	"RuleBlock: rules\n"
	"  conjunction: Minimum\n"
	"  disjunction: Maximum\n"
	"  implication: Minimum\n"
	"  activation: General\n"
	"  rule: if health is healthy and threat is weak then aggression is attack\n"
	"  rule: if health is critical then aggression is flee and urgency is frantic\n"
	"  rule: if health is hurt and threat is strong then aggression is flee\n"
	"  rule: if threat is even then aggression is cautious\n"
	"  rule: if distance is close and health is not critical then urgency is frantic\n"
	"  rule: if distance is near then urgency is alert\n"
	"  rule: if distance is far and threat is weak then urgency is calm with 0.5\n");

ULotfiSystem* NewAsset(const FString& Source)
{
	ULotfiSystem* Asset = NewObject<ULotfiSystem>(GetTransientPackage(), NAME_None, RF_Transactional);
	Asset->SetSource(Source);
	return Asset;
}

FPointerEvent MouseAt(const FVector2D& Position, bool bPressed)
{
	TSet<FKey> Pressed;
	if (bPressed)
	{
		Pressed.Add(EKeys::LeftMouseButton);
	}

	return FPointerEvent(0, Position, Position, Pressed, EKeys::LeftMouseButton, 0.0f, FModifierKeysState());
}

const lotfi::document_term& TermOf(const FLotfiModelSession& Session, bool bInput, int32 Variable, int32 Term)
{
	const std::vector<lotfi::document_variable>& Variables = bInput ? Session.GetDocument().inputs : Session.GetDocument().outputs;
	return Variables[static_cast<std::size_t>(Variable)].terms[static_cast<std::size_t>(Term)];
}

double Evaluate(ULotfiSystem& Asset, std::initializer_list<double> Inputs, int32 Output)
{
	TArray<double> In(Inputs);
	TArray<double> Out;
	Out.Init(0.0, 4);
	return Asset.EvaluateIndexed(In, Out) ? Out[Output] : std::numeric_limits<double>::quiet_NaN();
}
}

IMPLEMENT_SIMPLE_AUTOMATION_TEST(FLotfiModelSessionTest, "Lotfi.Editor.ModelEditor.EditCheckApplyUndo", LotfiModelEditorTestsPrivate::Flags)

bool FLotfiModelSessionTest::RunTest(const FString& Parameters)
{
	using namespace LotfiModelEditorTestsPrivate;
	ULotfiSystem* Asset = NewAsset(NpcBrain);
	TSharedRef<FLotfiModelSession> Session = MakeShared<FLotfiModelSession>(Asset);
	TestTrue(TEXT("the model is read"), Session->IsLoaded());
	TestEqual(TEXT("no problems"), Session->GetProblems().Num(), 0);
	TestFalse(TEXT("not modified after opening"), Session->IsDirty());
	TestEqual(TEXT("the first input is selected"), Session->GetSelection().Variable, 0);
	TestEqual(TEXT("what applying would drop is announced"), Session->DescribeUnsavedContent().Num(), 2);

	// Add a term the way the Detail panel's "Add term" does: in the widest gap of 'health', selected.
	TSharedRef<SLotfiDetail> Detail = SNew(SLotfiDetail, Session);
	Detail->AddTerm();
	TestEqual(TEXT("health has a fourth term"), static_cast<int32>(Session->GetDocument().inputs[0].terms.size()), 4);
	TestEqual(TEXT("the new term is selected"), Session->GetSelection().Term, 3);
	TestTrue(TEXT("the new term is a triangle in a gap"), TermOf(*Session, true, 0, 3).type == lotfi::term_type::triangle);
	TestTrue(TEXT("modified"), Session->IsDirty());
	TestEqual(TEXT("still no problems"), Session->GetProblems().Num(), 0);

	// Drag the peak of 'hurt' (Triangle 30 55 80) to the right, as mouse events on the plot widget: one transaction.
	FLotfiSelection Selection = Session->GetSelection();
	Selection.Term = 1;
	Session->Select(Selection);
	const FVector2D Size(600.0, 230.0);
	TSharedRef<SLotfiPlot> Plot = SNew(SLotfiPlot)
		.Height(Size.Y)
		.Data_Lambda([Session]() { return LotfiModelEditor::VariablePlot(*Session, true, 0, Session->GetSelection().Term); })
		.OnHandleDrag_Lambda([Session](const lotfi::term_handle& Handle, double X, bool bSnap, ELotfiDragPhase Phase) {
			LotfiModelEditor::DragHandle(*Session, true, 0, Session->GetSelection().Term, Handle, X, bSnap, Phase);
		});
	const FGeometry Geometry = FGeometry::MakeRoot(Size, FSlateLayoutTransform());
	const FLotfiPlotData Data = LotfiModelEditor::VariablePlot(*Session, true, 0, 1);
	TestEqual(TEXT("three handles for the triangle"), Data.Handles.Num(), 3);
	const FVector2D Peak = SLotfiPlot::ToLocal(Data, Size, 55.0, 1.0);
	const FVector2D Target = SLotfiPlot::ToLocal(Data, Size, 90.0, 1.0);
	Plot->OnMouseButtonDown(Geometry, MouseAt(Peak, true));
	Plot->OnMouseMove(Geometry, MouseAt((Peak + Target) * 0.5, true));
	Plot->OnMouseMove(Geometry, MouseAt(Target, true));
	Plot->OnMouseButtonUp(Geometry, MouseAt(Target, false));
	TestEqual(TEXT("the peak stops at the right vertex (a <= b <= c)"), TermOf(*Session, true, 0, 1).parameters[1], 80.0);
	GEditor->UndoTransaction();
	TestEqual(TEXT("one undo restores the peak"), TermOf(*Session, true, 0, 1).parameters[1], 55.0);
	TestEqual(TEXT("the added term is still there"), static_cast<int32>(Session->GetDocument().inputs[0].terms.size()), 4);
	GEditor->RedoTransaction();
	TestEqual(TEXT("redo moves it again"), TermOf(*Session, true, 0, 1).parameters[1], 80.0);

	// A broken rule, entered as the rule row commits it: the problem list has the parser's message at its column.
	Session->Edit(FText::FromString(TEXT("Edit Rule")), false,
		[](lotfi::model_document& Document) { lotfi::set_rule_text(Document, 2, "if health is hurt and threat is strnog then aggression is flee"); });
	TestEqual(TEXT("one problem"), Session->GetProblems().Num(), 1);
	if (Session->GetProblems().Num() == 1)
	{
		const FLotfiProblem& Problem = Session->GetProblems()[0];
		TestTrue(TEXT("at rule 3"), Problem.Where.part == lotfi::document_part::rule && Problem.Where.rule == 2);
		TestEqual(TEXT("at the misspelt term"), Problem.Where.column, 33);
		TestEqual(TEXT("in the library's words"), Problem.Message.ToString(), FString(TEXT("unknown term 'strnog' for variable 'threat'. Did you mean 'strong'?")));
		TestEqual(TEXT("described"), Problem.Location.ToString(), FString(TEXT("Rule 3")));
	}

	TestFalse(TEXT("Apply is unavailable with problems"), Session->CanApply());
	TestFalse(TEXT("Apply refuses"), Session->Apply());
	TestTrue(TEXT("Try it keeps the last valid state"), Session->GetTrySystem() != nullptr && !Session->IsTrySystemCurrent());
	TestEqual(TEXT("the toolbar status"), LotfiModelEditor::StatusText(*Session).ToString(), FString(TEXT("1 problem")));

	Session->Edit(FText::FromString(TEXT("Edit Rule")), false,
		[](lotfi::model_document& Document) { lotfi::set_rule_text(Document, 2, "if health is hurt and threat is strong then aggression is flee"); });
	TestEqual(TEXT("fixed"), Session->GetProblems().Num(), 0);
	TestTrue(TEXT("Try it follows"), Session->IsTrySystemCurrent());

	// Apply: the asset's Source is the library's .fll text of the working copy, and it compiles.
	const FString Original = Asset->Source;
	TestTrue(TEXT("Apply"), Session->Apply());
	TestEqual(TEXT("Source is the written text"), Asset->Source, Session->GetWrittenText());
	TestFalse(TEXT("not modified after Apply"), Session->IsDirty());
	TestTrue(TEXT("the asset compiles"), Asset->IsReady());
	TestTrue(TEXT("the written text has the moved peak"), Asset->Source.Contains(TEXT("term: hurt Triangle 30 80 80")));
	TestTrue(TEXT("and the new term"), Asset->Source.Contains(TEXT("term: term Triangle")));
	const double Applied = Evaluate(*Asset, {50.0, 5.0, 85.0}, 0);
	const std::vector<double> FromSession = Session->GetTrySystem()->evaluate({50.0, 5.0, 85.0});
	TestTrue(TEXT("the asset evaluates like Try it"), FromSession.size() == 2 && FromSession[0] == Applied);

	// Undo of Apply restores the asset; the working copy is then ahead of it again.
	GEditor->UndoTransaction();
	TestEqual(TEXT("undo restores Source"), Asset->Source, Original);
	TestTrue(TEXT("modified again"), Session->IsDirty());
	GEditor->RedoTransaction();
	TestEqual(TEXT("redo applies again"), Asset->Source, Session->GetWrittenText());

	// Revert reads the asset's model (now the applied one) and is undoable.
	Session->Edit(FText::FromString(TEXT("Rename")), true, [](lotfi::model_document& Document) { Document.name = "changed"; });
	TestTrue(TEXT("modified by the rename"), Session->IsDirty());
	Session->Revert();
	TestFalse(TEXT("reverted"), Session->IsDirty());
	GEditor->UndoTransaction();
	TestEqual(TEXT("undo of Revert"), FString(LotfiEditorUtilities::ToUnreal(Session->GetDocument().name)), FString(TEXT("changed")));

	GEditor->ResetTransaction(FText::FromString(TEXT("Lotfi model editor tests")));
	return true;
}

IMPLEMENT_SIMPLE_AUTOMATION_TEST(FLotfiModelSaveUnchangedTest, "Lotfi.Editor.ModelEditor.UnchangedModelEvaluatesIdentically", LotfiModelEditorTestsPrivate::Flags)

bool FLotfiModelSaveUnchangedTest::RunTest(const FString& Parameters)
{
	using namespace LotfiModelEditorTestsPrivate;

	// The editor's text for a model nobody changed is a different text (layout, comments) for the same model: both
	// evaluate bit for bit alike, with the asset's own integration setting and with exact integration.
	for (const ELotfiIntegration Mode : {ELotfiIntegration::FromFile, ELotfiIntegration::Automatic})
	{
		ULotfiSystem* Original = NewAsset(NpcBrain);
		Original->Integration = Mode;
		Original->Compile();
		TSharedRef<FLotfiModelSession> Session = MakeShared<FLotfiModelSession>(Original);
		TestFalse(TEXT("unchanged"), Session->IsDirty());
		TestFalse(TEXT("nothing to apply"), Session->CanApply());
		ULotfiSystem* Written = NewAsset(Session->GetWrittenText());
		Written->Integration = Mode;
		Written->Compile();
		int32 Compared = 0;
		int32 Different = 0;
		for (double Health = -10.0; Health <= 110.0; Health += 7.5)
		{
			for (double Distance = -2.0; Distance <= 32.0; Distance += 2.25)
			{
				for (double Threat = 0.0; Threat <= 100.0; Threat += 12.5)
				{
					for (int32 Output = 0; Output < 2; ++Output)
					{
						const double A = Evaluate(*Original, {Health, Distance, Threat}, Output);
						const double B = Evaluate(*Written, {Health, Distance, Threat}, Output);
						++Compared;
						Different += FMemory::Memcmp(&A, &B, sizeof(double)) == 0 ? 0 : 1;
					}
				}
			}
		}

		TestEqual(FString::Printf(TEXT("%d outputs compared bit for bit"), Compared), Different, 0);
	}

	return true;
}

IMPLEMENT_SIMPLE_AUTOMATION_TEST(FLotfiModelEditorAssetTest, "Lotfi.Editor.ModelEditor.NewModelAndAssetDefinition", LotfiModelEditorTestsPrivate::Flags)

bool FLotfiModelEditorAssetTest::RunTest(const FString& Parameters)
{
	// Content Browser > Add > Lotfi > Fuzzy Model: the factory makes the minimal model, named after the asset.
	ULotfiSystemNewFactory* Factory = NewObject<ULotfiSystemNewFactory>();
	TestTrue(TEXT("creates new assets and opens them"), Factory->ShouldShowInNewMenu() && Factory->CanCreateNew() && Factory->bEditAfterNew);
	TestEqual(TEXT("menu name"), Factory->GetDisplayName().ToString(), FString(TEXT("Fuzzy Model")));
	UPackage* Package = CreatePackage(TEXT("/Temp/LotfiTests/NewModel"));
	Package->SetFlags(RF_Transient);
	ULotfiSystem* Created = Cast<ULotfiSystem>(Factory->FactoryCreateNew(ULotfiSystem::StaticClass(), Package, TEXT("Brain"), RF_Public | RF_Transactional, nullptr, GWarn));
	if (!TestNotNull(TEXT("created"), Created))
	{
		return false;
	}

	TestTrue(TEXT("the new model compiles"), Created->IsReady());
	TestTrue(TEXT("named after the asset"), Created->Source.StartsWith(TEXT("Engine: Brain\n")));
	TestEqual(TEXT("one input"), Created->GetInputNames().Num(), 1);
	TestEqual(TEXT("one output"), Created->GetOutputNames().Num(), 1);
	TSharedRef<FLotfiModelSession> Session = MakeShared<FLotfiModelSession>(Created);
	TestTrue(TEXT("opens without problems"), Session->IsLoaded() && !Session->HasProblems() && !Session->IsDirty());

	// The menu category: the asset definition's "Lotfi" category, which the factory's menu entry follows.
	const UAssetDefinition* Definition = UAssetDefinitionRegistry::Get()->GetAssetDefinitionForClass(ULotfiSystem::StaticClass());
	TestTrue(TEXT("the asset definition is registered"), Definition != nullptr && Definition->IsA<UAssetDefinition_LotfiSystem>());
	if (Definition != nullptr)
	{
		TestEqual(TEXT("display name"), Definition->GetAssetDisplayName().ToString(), FString(TEXT("Lotfi Fuzzy System")));
		TestTrue(TEXT("imported (Reimport)"), Definition->CanImport());
		TestEqual(TEXT("category"), Definition->GetAssetCategories().Num() > 0 ? Definition->GetAssetCategories()[0].GetCategoryText().ToString() : FString(), FString(TEXT("Lotfi")));
	}

	// (The category is registered when the menu first asks the factory for its categories.)
	const uint32 MenuCategories = Factory->GetMenuCategories();
	const EAssetTypeCategories::Type Lotfi = FAssetToolsModule::GetModule().Get().FindAdvancedAssetCategory(FName(TEXT("Lotfi")));
	TestTrue(TEXT("Add > Lotfi"), Lotfi != EAssetTypeCategories::Misc && (MenuCategories & Lotfi) != 0);

	// Double click: the asset editor subsystem opens the Lotfi Model Editor.
	UAssetEditorSubsystem* Editors = GEditor->GetEditorSubsystem<UAssetEditorSubsystem>();
	TestTrue(TEXT("opens"), Editors->OpenEditorForAsset(Created));
	IAssetEditorInstance* Instance = Editors->FindEditorForAsset(Created, false);
	TestTrue(TEXT("the Lotfi Model Editor"), Instance != nullptr && Instance->GetEditorName() == FName(TEXT("LotfiModelEditor")));
	Editors->CloseAllEditorsForAsset(Created);
	TestNull(TEXT("closed"), Editors->FindEditorForAsset(Created, false));
	Created->ClearFlags(RF_Public | RF_Standalone);
	Created->MarkAsGarbage();
	return true;
}

IMPLEMENT_SIMPLE_AUTOMATION_TEST(FLotfiModelEditorErrorPageTest, "Lotfi.Editor.ModelEditor.ErrorPage", LotfiModelEditorTestsPrivate::Flags)

bool FLotfiModelEditorErrorPageTest::RunTest(const FString& Parameters)
{
	using namespace LotfiModelEditorTestsPrivate;
	AddExpectedMessage(TEXT("must be finite with min < max"), ELogVerbosity::Warning, EAutomationExpectedMessageFlags::Contains, 0, false);
	ULotfiSystem* Asset = NewAsset(TEXT("Engine: broken\nInputVariable: x\n  range: 1 0\n  term: t Triangle 0 1 2\n"));
	TSharedRef<FLotfiModelSession> Session = MakeShared<FLotfiModelSession>(Asset);
	TestFalse(TEXT("does not read"), Session->IsLoaded());
	TestEqual(TEXT("line"), Session->GetLoadErrorLine(), 3);
	TestEqual(TEXT("the offending line"), Session->GetLoadErrorSourceLine(), FString(TEXT("  range: 1 0")));
	TestTrue(TEXT("the reader's message"), Session->GetLoadError().Contains(TEXT("the range of input variable 'x' must be finite with min < max")));
	TestEqual(TEXT("status"), LotfiModelEditor::StatusText(*Session).ToString(), FString(TEXT("Does not parse")));

	// The editor shows the error page and nothing to edit; edits are ignored.
	TSharedRef<SLotfiModelEditorPreview> Editor = SNew(SLotfiModelEditorPreview, Session);
	Editor->SlatePrepass(1.0f);
	Session->Edit(FText::FromString(TEXT("Nothing")), true, [](lotfi::model_document& Document) { Document.name = "x"; });
	TestTrue(TEXT("no working copy"), Session->GetDocument().inputs.empty() && !Session->CanApply());

	// After the text is fixed (a reimport), Reload opens it.
	Asset->SetSource(TEXT("Engine: fixed\nInputVariable: x\n  range: 0 1\n  term: t Triangle 0 1 2\n"
						  "OutputVariable: y\n  range: 0 1\n  defuzzifier: WeightedAverage\n  term: c Constant 1\n"
						  "RuleBlock: r\n  rule: if x is t then y is c\n"));
	Session->Reload();
	TestTrue(TEXT("reads after the fix"), Session->IsLoaded() && !Session->HasProblems());

	// A rule that does not parse does not need the error page: it is kept and reported.
	AddExpectedMessage(TEXT("expected a term name after 'x is'"), ELogVerbosity::Warning, EAutomationExpectedMessageFlags::Contains, 0, false);
	Asset->SetSource(Asset->Source + TEXT("  rule: if x is then y is c\n"));
	Session->Reload();
	TestTrue(TEXT("opens with the broken rule"), Session->IsLoaded() && Session->GetProblems().Num() == 1);
	return true;
}

IMPLEMENT_SIMPLE_AUTOMATION_TEST(FLotfiModelEditorWidgetsTest, "Lotfi.Editor.ModelEditor.EveryPageBuildsAndLaysOut", LotfiModelEditorTestsPrivate::Flags)

bool FLotfiModelEditorWidgetsTest::RunTest(const FString& Parameters)
{
	using namespace LotfiModelEditorTestsPrivate;
	ULotfiSystem* Asset = NewAsset(NpcBrain);
	TSharedRef<FLotfiModelSession> Session = MakeShared<FLotfiModelSession>(Asset);
	TSharedRef<SLotfiModelEditorPreview> Editor = SNew(SLotfiModelEditorPreview, Session);
	const auto LayOut = [this, &Editor](const TCHAR* What) {
		Editor->SlatePrepass(1.0f);
		const FVector2D Desired = Editor->GetDesiredSize();
		TestTrue(FString::Printf(TEXT("%s lays out (%.0f x %.0f)"), What, Desired.X, Desired.Y), Desired.X > 100.0 && Desired.Y > 100.0);
	};

	LayOut(TEXT("input page"));
	FLotfiSelection Selection;
	Selection.Page = ELotfiPage::Output;
	Selection.Variable = 0;
	Selection.Term = 2;
	Session->Select(Selection);
	LayOut(TEXT("output page"));
	Selection.Page = ELotfiPage::Rules;
	Selection.Rule = 1;
	Session->Select(Selection);
	LayOut(TEXT("rules page"));
	Selection.Page = ELotfiPage::Settings;
	Session->Select(Selection);
	LayOut(TEXT("settings page"));

	// The outline's Add menu and the Detail panel's buttons go through the same session functions.
	TSharedRef<SLotfiOutline> Outline = SNew(SLotfiOutline, Session);
	Outline->AddVariable(false);
	TestEqual(TEXT("a third output"), static_cast<int32>(Session->GetDocument().outputs.size()), 3);
	TestTrue(TEXT("named and selected"), Session->GetSelection().Page == ELotfiPage::Output && Session->GetSelection().Variable == 2
		&& Session->GetDocument().outputs[2].name == "output");
	TestEqual(TEXT("still valid"), Session->GetProblems().Num(), 0);
	TSharedRef<SLotfiDetail> Detail = SNew(SLotfiDetail, Session);
	Selection = FLotfiSelection();
	Selection.Page = ELotfiPage::Rules;
	Selection.Rule = static_cast<int32>(Session->GetDocument().rules.size()) - 1;
	Session->Select(Selection);
	Detail->AddRule();
	TestEqual(TEXT("an empty rule at the end"), static_cast<int32>(Session->GetDocument().rules.size()), 8);
	TestEqual(TEXT("reported as empty"), Session->GetProblems().Num() == 1 ? Session->GetProblems()[0].Message.ToString() : FString(),
		FString(TEXT("the rule is empty: expected 'if <antecedent> then <consequent>'.")));
	LayOut(TEXT("rules page with a problem"));

	// Renaming rewrites the rules; a refused name changes nothing.
	TestTrue(TEXT("rename"), Session->Rename(true, 0, INDEX_NONE, TEXT("hp")).IsEmpty());
	TestTrue(TEXT("rules follow"), Session->GetDocument().rules[0].text == "if hp is healthy and threat is weak then aggression is attack");
	TestFalse(TEXT("a keyword is refused"), Session->Rename(true, 0, INDEX_NONE, TEXT("then")).IsEmpty());
	GEditor->ResetTransaction(FText::FromString(TEXT("Lotfi model editor tests")));
	return true;
}

#endif
