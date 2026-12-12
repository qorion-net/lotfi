// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi

#pragma once

#include "AssetDefinitionDefault.h"
#include "CoreMinimal.h"

#include "AssetDefinition_LotfiSystem.generated.h"

/**
 * Content Browser integration of Lotfi systems: name, colour, the Lotfi category (Add > Lotfi > Fuzzy Model), Reimport
 * (from the source file the asset records), and opening the Lotfi Model Editor on double click.
 */
UCLASS()
class UAssetDefinition_LotfiSystem : public UAssetDefinitionDefault
{
	GENERATED_BODY()

public:
	virtual FText GetAssetDisplayName() const override;
	virtual FLinearColor GetAssetColor() const override;
	virtual TSoftClassPtr<UObject> GetAssetClass() const override;
	virtual TConstArrayView<FAssetCategoryPath> GetAssetCategories() const override;
	virtual bool CanImport() const override;
	virtual EAssetCommandResult OpenAssets(const FAssetOpenArgs& OpenArgs) const override;
};
