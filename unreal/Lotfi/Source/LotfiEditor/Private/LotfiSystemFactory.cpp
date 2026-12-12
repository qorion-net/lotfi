// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi

#include "LotfiSystemFactory.h"

#include "EditorFramework/AssetImportData.h"
#include "HAL/FileManager.h"
#include "LotfiEditorUtilities.h"
#include "LotfiLog.h"
#include "LotfiSystem.h"
#include "Misc/FeedbackContext.h"
#include "Misc/FileHelper.h"

ULotfiSystemFactory::ULotfiSystemFactory()
{
	SupportedClass = ULotfiSystem::StaticClass();
	bCreateNew = false;
	bEditorImport = true;
	bText = false;
	Formats.Add(TEXT("fll;FuzzyLite Language fuzzy model"));
}

UObject* ULotfiSystemFactory::FactoryCreateFile(UClass* InClass, UObject* InParent, FName InName, EObjectFlags Flags, const FString& Filename,
	const TCHAR* /*Parms*/, FFeedbackContext* Warn, bool& bOutOperationCanceled)
{
	bOutOperationCanceled = false;
	FString Text;
	if (!FFileHelper::LoadFileToString(Text, *Filename))
	{
		Warn->Logf(ELogVerbosity::Error, TEXT("Cannot read the FuzzyLite model '%s'."), *Filename);
		return nullptr;
	}

	ULotfiSystem* System = NewObject<ULotfiSystem>(InParent, InClass, InName, Flags);
	if (!System->SetSource(Text))
	{
		Warn->Logf(ELogVerbosity::Warning, TEXT("Imported '%s' with an error: %s"), *Filename, *System->GetLastError());
	}

	if (System->AssetImportData != nullptr)
	{
		System->AssetImportData->Update(Filename);
	}

	return System;
}

bool ULotfiSystemFactory::CanReimport(UObject* Obj, TArray<FString>& OutFilenames)
{
	const ULotfiSystem* System = Cast<ULotfiSystem>(Obj);
	if (System == nullptr || System->AssetImportData == nullptr)
	{
		return false;
	}

	System->AssetImportData->ExtractFilenames(OutFilenames);
	return true;
}

void ULotfiSystemFactory::SetReimportPaths(UObject* Obj, const TArray<FString>& NewReimportPaths)
{
	ULotfiSystem* System = Cast<ULotfiSystem>(Obj);
	if (System != nullptr && System->AssetImportData != nullptr && NewReimportPaths.Num() == 1)
	{
		System->AssetImportData->UpdateFilenameOnly(NewReimportPaths[0]);
	}
}

EReimportResult::Type ULotfiSystemFactory::Reimport(UObject* Obj)
{
	ULotfiSystem* System = Cast<ULotfiSystem>(Obj);
	if (System == nullptr || System->AssetImportData == nullptr)
	{
		return EReimportResult::Failed;
	}

	const FString Filename = System->AssetImportData->GetFirstFilename();
	FString Text;
	if (Filename.IsEmpty() || IFileManager::Get().FileSize(*Filename) == INDEX_NONE || !FFileHelper::LoadFileToString(Text, *Filename))
	{
		UE_LOG(LogLotfi, Warning, TEXT("Cannot reimport %s: the source file '%s' cannot be read."), *System->GetPathName(), *Filename);
		return EReimportResult::Failed;
	}

	System->Modify();
	if (!System->SetSource(Text))
	{
		UE_LOG(LogLotfi, Warning, TEXT("Reimported %s with an error: %s"), *System->GetPathName(), *System->GetLastError());
	}

	System->AssetImportData->Update(Filename);
	System->MarkPackageDirty();
	return EReimportResult::Succeeded;
}

int32 ULotfiSystemFactory::GetPriority() const
{
	return ImportPriority;
}

ULotfiSystemNewFactory::ULotfiSystemNewFactory()
{
	SupportedClass = ULotfiSystem::StaticClass();
	bCreateNew = true;
	bEditAfterNew = true;
	bEditorImport = false;
}

UObject* ULotfiSystemNewFactory::FactoryCreateNew(UClass* InClass, UObject* InParent, FName InName, EObjectFlags Flags, UObject* Context, FFeedbackContext* Warn)
{
	ULotfiSystem* System = NewObject<ULotfiSystem>(InParent, InClass, InName, Flags);
	const lotfi::model_document Document = lotfi::new_model_document(LotfiEditorUtilities::ToStd(InName.ToString()));
	System->SetSource(LotfiEditorUtilities::ToUnreal(lotfi::write_fll(Document)));
	return System;
}

FText ULotfiSystemNewFactory::GetDisplayName() const
{
	return NSLOCTEXT("LotfiEditor", "NewFuzzyModel", "Fuzzy Model");
}

FText ULotfiSystemNewFactory::GetToolTip() const
{
	return NSLOCTEXT("LotfiEditor", "NewFuzzyModelTip", "A new Lotfi fuzzy model (one input, one output, one rule), opened in the Lotfi Model Editor");
}

FString ULotfiSystemNewFactory::GetDefaultNewAssetName() const
{
	return TEXT("NewFuzzyModel");
}

bool ULotfiSystemNewFactory::ShouldShowInNewMenu() const
{
	return true;
}
