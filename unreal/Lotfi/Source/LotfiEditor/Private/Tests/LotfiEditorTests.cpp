// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi
//
// Automation tests of the editor integration: importing .fll files (the path a file dragged into the Content Browser
// takes), reimporting after the file changed, importing a broken file, creating the asset as a Data Asset, and the
// Content Browser's asset actions. Imports go into transient packages under /Temp and are never saved.

#include "AssetToolsModule.h"
#include "EditorFramework/AssetImportData.h"
#include "EditorReimportHandler.h"
#include "Factories/DataAssetFactory.h"
#include "Factories/Factory.h"
#include "HAL/FileManager.h"
#include "IAssetTools.h"
#include "IAssetTypeActions.h"
#include "LotfiSystem.h"
#include "LotfiSystemFactory.h"
#include "Misc/AutomationTest.h"
#include "Misc/FileHelper.h"
#include "Misc/Paths.h"
#include "UObject/AssetRegistryTagsContext.h"
#include "UObject/Package.h"

#include <limits>

#if WITH_DEV_AUTOMATION_TESTS

namespace LotfiEditorTestsPrivate
{
// "auto": the flags are an int before Unreal Engine 5.5 and EAutomationTestFlags since.
constexpr auto Flags = EAutomationTestFlags::EditorContext | EAutomationTestFlags::EngineFilter;

/** A small Sugeno model whose output is the constant of its single term: easy to change and to check. */
FString Model(double Constant)
{
	return FString::Printf(TEXT(
		"Engine: probe\n"
		"InputVariable: x\n"
		"  range: 0 1\n"
		"  term: on Ramp 0 1\n"
		"OutputVariable: y\n"
		"  range: 0 100\n"
		"  aggregation: none\n"
		"  defuzzifier: WeightedAverage\n"
		"  default: nan\n"
		"  term: value Constant %g\n"
		"RuleBlock: rules\n"
		"  conjunction: Minimum\n"
		"  disjunction: Maximum\n"
		"  implication: none\n"
		"  activation: General\n"
		"  rule: if x is on then y is value\n"),
		Constant);
}

/** The model with a misspelt term in its rule (line 16, column 17). */
FString BrokenModel()
{
	return Model(1.0).Replace(TEXT("if x is on then"), TEXT("if x is onn then"));
}

FString TestDirectory()
{
	return FPaths::ConvertRelativePathToFull(FPaths::Combine(FPaths::AutomationTransientDir(), TEXT("Lotfi")));
}

double EvaluateAt(ULotfiSystem& System, double X)
{
	double Out[1] = {0.0};
	const double In[1] = {X};
	return System.EvaluateIndexed(In, Out) ? Out[0] : std::numeric_limits<double>::quiet_NaN();
}

/** Imports a file into a new transient package under /Temp the way the editor imports a dropped file: the factory is found by extension. */
ULotfiSystem* Import(FAutomationTestBase& Test, const FString& File, const TCHAR* Name)
{
	UPackage* Package = CreatePackage(*FString::Printf(TEXT("/Temp/LotfiTests/%s"), Name));
	Package->SetFlags(RF_Transient);
	bool bCanceled = false;
	UObject* Imported = UFactory::StaticImportObject(ULotfiSystem::StaticClass(), Package, Name, RF_Public | RF_Transactional, bCanceled, *File);
	Test.TestFalse(TEXT("import not canceled"), bCanceled);
	return Cast<ULotfiSystem>(Imported);
}

void Discard(UObject* Object)
{
	if (Object != nullptr)
	{
		Object->ClearFlags(RF_Public | RF_Standalone);
		Object->MarkAsGarbage();
	}
}
}

IMPLEMENT_SIMPLE_AUTOMATION_TEST(FLotfiImportTest, "Lotfi.Editor.ImportAndReimport", LotfiEditorTestsPrivate::Flags)

bool FLotfiImportTest::RunTest(const FString& Parameters)
{
	using namespace LotfiEditorTestsPrivate;
	const FString File = FPaths::Combine(TestDirectory(), TEXT("probe.fll"));
	TestTrue(TEXT("write the model"), FFileHelper::SaveStringToFile(Model(7.0), *File, FFileHelper::EEncodingOptions::ForceUTF8WithoutBOM));

	ULotfiSystem* System = Import(*this, File, TEXT("Probe"));
	if (!TestNotNull(TEXT("a .fll file imports as a Lotfi system"), System))
	{
		return false;
	}

	TestEqual(TEXT("Source is the file's text"), System->Source, Model(7.0));
	TestTrue(TEXT("the import compiles"), System->IsReady());
	TestTrue(TEXT("y = 7"), EvaluateAt(*System, 1.0) == 7.0);
	TestNotNull(TEXT("AssetImportData"), System->AssetImportData.Get());
	TestEqual(TEXT("the source file is recorded"), System->AssetImportData != nullptr ? FPaths::ConvertRelativePathToFull(System->AssetImportData->GetFirstFilename()) : FString(),
		File);

	// The Content Browser offers Reimport when the source file is in the asset registry tags.
	FAssetRegistryTagsContextData TagsData(System, EAssetRegistryTagsCaller::Uncategorized);
	System->GetAssetRegistryTags(FAssetRegistryTagsContext(TagsData));
	const UObject::FAssetRegistryTag* SourceTag = TagsData.Tags.Find(UObject::SourceFileTagName());
	TestTrue(TEXT("the source file tag names the file"), SourceTag != nullptr && SourceTag->Value.Contains(TEXT("probe.fll")));

	TArray<FString> Sources;
	TestTrue(TEXT("CanReimport"), FReimportManager::Instance()->CanReimport(System, &Sources));

	// Change the file and reimport through the editor's reimport manager, without a notification.
	TestTrue(TEXT("change the file"), FFileHelper::SaveStringToFile(Model(42.0), *File, FFileHelper::EEncodingOptions::ForceUTF8WithoutBOM));
	TestTrue(TEXT("Reimport"), FReimportManager::Instance()->Reimport(System, false, false, TEXT(""), nullptr, INDEX_NONE, false, true));
	TestEqual(TEXT("Source after reimport"), System->Source, Model(42.0));
	TestTrue(TEXT("y = 42 after reimport"), EvaluateAt(*System, 1.0) == 42.0);

	// A missing source file fails the reimport and keeps the asset as it was.
	IFileManager::Get().Delete(*File);
	AddExpectedMessage(TEXT("cannot be read"), ELogVerbosity::Warning, EAutomationExpectedMessageFlags::Contains, 0, false);
	AddExpectedMessage(TEXT("Reimport"), ELogVerbosity::Warning, EAutomationExpectedMessageFlags::Contains, -1, false);
	TestFalse(TEXT("Reimport of a deleted file"), FReimportManager::Instance()->Reimport(System, false, false, TEXT(""), nullptr, INDEX_NONE, false, true));
	TestTrue(TEXT("the asset keeps its model"), EvaluateAt(*System, 1.0) == 42.0);
	Discard(System);
	return true;
}

IMPLEMENT_SIMPLE_AUTOMATION_TEST(FLotfiImportBrokenTest, "Lotfi.Editor.ImportBrokenFile", LotfiEditorTestsPrivate::Flags)

bool FLotfiImportBrokenTest::RunTest(const FString& Parameters)
{
	using namespace LotfiEditorTestsPrivate;
	const FString File = FPaths::Combine(TestDirectory(), TEXT("broken.fll"));
	TestTrue(TEXT("write the model"), FFileHelper::SaveStringToFile(BrokenModel(), *File, FFileHelper::EEncodingOptions::ForceUTF8WithoutBOM));

	// As the README says: the asset is created, and a warning names the line and column.
	AddExpectedMessage(TEXT("line 16, column 17: Rule 1, column 17: unknown term 'onn' for variable 'x'"), ELogVerbosity::Warning, EAutomationExpectedMessageFlags::Contains, 0, false);
	ULotfiSystem* System = Import(*this, File, TEXT("Broken"));
	if (!TestNotNull(TEXT("a broken model still imports"), System))
	{
		return false;
	}

	TestFalse(TEXT("it does not compile"), System->IsReady());
	TestTrue(TEXT("GetLastError names line and column: ") + System->GetLastError(), System->GetLastError().StartsWith(TEXT("line 16, column 17:")));

	// Fix the file and reimport: the asset works.
	TestTrue(TEXT("fix the file"), FFileHelper::SaveStringToFile(Model(3.0), *File, FFileHelper::EEncodingOptions::ForceUTF8WithoutBOM));
	TestTrue(TEXT("Reimport"), FReimportManager::Instance()->Reimport(System, false, false, TEXT(""), nullptr, INDEX_NONE, false, true));
	TestTrue(TEXT("ready after the fix"), System->IsReady());
	TestEqual(TEXT("GetLastError after the fix"), System->GetLastError(), FString());
	TestTrue(TEXT("y = 3"), EvaluateAt(*System, 1.0) == 3.0);
	Discard(System);
	IFileManager::Get().Delete(*File);
	return true;
}

IMPLEMENT_SIMPLE_AUTOMATION_TEST(FLotfiAssetCreationTest, "Lotfi.Editor.DataAssetAndAssetActions", LotfiEditorTestsPrivate::Flags)

bool FLotfiAssetCreationTest::RunTest(const FString& Parameters)
{
	using namespace LotfiEditorTestsPrivate;

	// Miscellaneous > Data Asset > Lotfi System: the data asset factory creates the class, which is not abstract.
	TestFalse(TEXT("ULotfiSystem is not abstract"), ULotfiSystem::StaticClass()->HasAnyClassFlags(CLASS_Abstract | CLASS_Deprecated));
	UDataAssetFactory* Factory = NewObject<UDataAssetFactory>();
	Factory->DataAssetClass = ULotfiSystem::StaticClass();
	UPackage* Package = CreatePackage(TEXT("/Temp/LotfiTests/ByHand"));
	Package->SetFlags(RF_Transient);
	ULotfiSystem* System = Cast<ULotfiSystem>(Factory->FactoryCreateNew(ULotfiSystem::StaticClass(), Package, TEXT("ByHand"), RF_Public | RF_Transactional, nullptr, GWarn));
	if (!TestNotNull(TEXT("the data asset factory creates a Lotfi system"), System))
	{
		return false;
	}

	// Pasting a model into Source (a property change in the Details panel) compiles it.
	System->Source = Model(5.0);
	FProperty* SourceProperty = ULotfiSystem::StaticClass()->FindPropertyByName(GET_MEMBER_NAME_CHECKED(ULotfiSystem, Source));
	FPropertyChangedEvent Changed(SourceProperty);
	System->PostEditChangeProperty(Changed);
	TestTrue(TEXT("y = 5 after editing Source"), EvaluateAt(*System, 1.0) == 5.0);

	// Undo/redo calls PostEditChange without a property: the model is recompiled lazily.
	System->Source = Model(6.0);
	FPropertyChangedEvent Anything(nullptr);
	System->PostEditChangeProperty(Anything);
	TestTrue(TEXT("y = 6 after a general change"), EvaluateAt(*System, 1.0) == 6.0);
	Discard(System);

	// The factory for .fll files and the Content Browser entry.
	ULotfiSystemFactory* Importer = GetMutableDefault<ULotfiSystemFactory>();
	TestTrue(TEXT("the importer handles .fll"), Importer->FactoryCanImport(TEXT("model.fll")) && !Importer->FactoryCanImport(TEXT("model.fis")));
	const TSharedPtr<IAssetTypeActions> Actions = FAssetToolsModule::GetModule().Get().GetAssetTypeActionsForClass(ULotfiSystem::StaticClass()).Pin();
	TestTrue(TEXT("asset type actions are registered"), Actions.IsValid());
	if (Actions.IsValid())
	{
		TestEqual(TEXT("asset name in the Content Browser"), Actions->GetName().ToString(), FString(TEXT("Lotfi Fuzzy System")));
		TestTrue(TEXT("shown as an imported asset (Reimport menu)"), Actions->IsImportedAsset());
	}

	return true;
}

#endif
