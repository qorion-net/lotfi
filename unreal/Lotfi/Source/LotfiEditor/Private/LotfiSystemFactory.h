// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi

#pragma once

#include "CoreMinimal.h"
#include "EditorReimportHandler.h"
#include "Factories/Factory.h"

#include "LotfiSystemFactory.generated.h"

/**
 * Imports FuzzyLite Language (.fll) files as ULotfiSystem assets (drag a .fll file into the Content Browser) and
 * reimports them when the source file changes. A model with errors is still imported, with a warning, so that it can
 * be fixed and reimported; the asset reports the error (GetLastError) until then.
 */
UCLASS(hidecategories = Object)
class ULotfiSystemFactory : public UFactory, public FReimportHandler
{
	GENERATED_BODY()

public:
	ULotfiSystemFactory();

	virtual UObject* FactoryCreateFile(UClass* InClass, UObject* InParent, FName InName, EObjectFlags Flags, const FString& Filename, const TCHAR* Parms,
		FFeedbackContext* Warn, bool& bOutOperationCanceled) override;

	virtual bool CanReimport(UObject* Obj, TArray<FString>& OutFilenames) override;
	virtual void SetReimportPaths(UObject* Obj, const TArray<FString>& NewReimportPaths) override;
	virtual EReimportResult::Type Reimport(UObject* Obj) override;
	virtual int32 GetPriority() const override;
};

/**
 * Content Browser > Add > Lotfi > Fuzzy Model: a new Lotfi system with the minimal model of the C++ core (one input, one
 * output, two terms each, one rule), named after the asset, opened in the Lotfi Model Editor.
 */
UCLASS(hidecategories = Object)
class ULotfiSystemNewFactory : public UFactory
{
	GENERATED_BODY()

public:
	ULotfiSystemNewFactory();

	virtual UObject* FactoryCreateNew(UClass* InClass, UObject* InParent, FName InName, EObjectFlags Flags, UObject* Context, FFeedbackContext* Warn) override;
	virtual FText GetDisplayName() const override;
	virtual FText GetToolTip() const override;
	virtual FString GetDefaultNewAssetName() const override;
	virtual bool ShouldShowInNewMenu() const override;
};
