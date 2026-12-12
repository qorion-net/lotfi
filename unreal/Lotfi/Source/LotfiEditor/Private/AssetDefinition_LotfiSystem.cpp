// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi

#include "AssetDefinition_LotfiSystem.h"

#include "LotfiModelEditorToolkit.h"
#include "LotfiSystem.h"

#include UE_INLINE_GENERATED_CPP_BY_NAME(AssetDefinition_LotfiSystem)

#define LOCTEXT_NAMESPACE "LotfiEditor"

FText UAssetDefinition_LotfiSystem::GetAssetDisplayName() const
{
	return LOCTEXT("LotfiSystemAssetName", "Lotfi Fuzzy System");
}

FLinearColor UAssetDefinition_LotfiSystem::GetAssetColor() const
{
	return FLinearColor(FColor(64, 160, 200));
}

TSoftClassPtr<UObject> UAssetDefinition_LotfiSystem::GetAssetClass() const
{
	return ULotfiSystem::StaticClass();
}

TConstArrayView<FAssetCategoryPath> UAssetDefinition_LotfiSystem::GetAssetCategories() const
{
	static const FAssetCategoryPath Categories[] = {FAssetCategoryPath(LOCTEXT("LotfiCategory", "Lotfi"))};
	return Categories;
}

bool UAssetDefinition_LotfiSystem::CanImport() const
{
	return true;
}

EAssetCommandResult UAssetDefinition_LotfiSystem::OpenAssets(const FAssetOpenArgs& OpenArgs) const
{
	for (ULotfiSystem* System : OpenArgs.LoadObjects<ULotfiSystem>())
	{
		FLotfiModelEditorToolkit::Open(System, OpenArgs.GetToolkitMode(), OpenArgs.ToolkitHost);
	}

	return EAssetCommandResult::Handled;
}

#undef LOCTEXT_NAMESPACE
