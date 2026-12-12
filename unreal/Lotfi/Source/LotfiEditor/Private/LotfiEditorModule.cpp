// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi

#include "DetailCategoryBuilder.h"
#include "DetailLayoutBuilder.h"
#include "DetailWidgetRow.h"
#include "Editor.h"
#include "IDetailCustomization.h"
#include "LotfiSystem.h"
#include "Modules/ModuleManager.h"
#include "PropertyEditorModule.h"
#include "Subsystems/AssetEditorSubsystem.h"
#include "Widgets/Input/SButton.h"

#define LOCTEXT_NAMESPACE "LotfiEditor"

namespace LotfiEditorModulePrivate
{
/** The details panel of a Lotfi system: a button that opens the Lotfi Model Editor above the Source text. */
class FLotfiSystemDetails final : public IDetailCustomization
{
public:
	static TSharedRef<IDetailCustomization> MakeInstance()
	{
		return MakeShared<FLotfiSystemDetails>();
	}

	virtual void CustomizeDetails(IDetailLayoutBuilder& Builder) override
	{
		TArray<TWeakObjectPtr<UObject>> Objects;
		Builder.GetObjectsBeingCustomized(Objects);
		Builder.EditCategory("Lotfi")
			.AddCustomRow(LOCTEXT("OpenEditorFilter", "Open in Lotfi Model Editor"))
			.WholeRowContent()
			.HAlign(HAlign_Left)
			[
				SNew(SButton)
				.Text(LOCTEXT("OpenEditor", "Open in Lotfi Model Editor"))
				.ToolTipText(LOCTEXT("OpenEditorTip", "Edit the model in the Lotfi Model Editor: variables, terms and rules, checked as you type, with a live evaluation"))
				.OnClicked_Lambda([Objects]() {
					TArray<UObject*> Assets;
					for (const TWeakObjectPtr<UObject>& Object : Objects)
					{
						if (Object.IsValid())
						{
							Assets.Add(Object.Get());
						}
					}

					if (GEditor != nullptr && Assets.Num() > 0)
					{
						GEditor->GetEditorSubsystem<UAssetEditorSubsystem>()->OpenEditorForAssets(Assets);
					}

					return FReply::Handled();
				})
			];
	}
};
}

/**
 * The editor module of Lotfi: the .fll importer and the new-model factory (UFactory classes), the Content Browser
 * definition of Lotfi systems (UAssetDefinition_LotfiSystem, registered automatically), the Lotfi Model Editor, and the
 * details panel button that opens it.
 */
class FLotfiEditorModule final : public IModuleInterface
{
public:
	virtual void StartupModule() override
	{
		FPropertyEditorModule& PropertyEditor = FModuleManager::LoadModuleChecked<FPropertyEditorModule>("PropertyEditor");
		PropertyEditor.RegisterCustomClassLayout(FName(TEXT("LotfiSystem")),
			FOnGetDetailCustomizationInstance::CreateStatic(&LotfiEditorModulePrivate::FLotfiSystemDetails::MakeInstance));
	}

	virtual void ShutdownModule() override
	{
		if (FModuleManager::Get().IsModuleLoaded("PropertyEditor"))
		{
			FModuleManager::GetModuleChecked<FPropertyEditorModule>("PropertyEditor").UnregisterCustomClassLayout(FName(TEXT("LotfiSystem")));
		}
	}
};

IMPLEMENT_MODULE(FLotfiEditorModule, LotfiEditor)

#undef LOCTEXT_NAMESPACE
