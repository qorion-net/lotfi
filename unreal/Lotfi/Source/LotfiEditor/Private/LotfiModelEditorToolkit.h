// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi

#pragma once

#include "CoreMinimal.h"
#include "Toolkits/AssetEditorToolkit.h"

class FLotfiModelSession;
class FToolBarBuilder;
class SLotfiDetail;
class SLotfiOutline;
class ULotfiSystem;

/**
 * The Lotfi Model Editor: an asset editor for ULotfiSystem with three tabs (Outline, Detail, Try it) and a toolbar with
 * the model's name, Apply, Revert, Export .fll... and the validation status. The working copy and every edit live in an
 * FLotfiModelSession; the asset's Source changes only on Apply, or on Save (which applies first).
 */
class FLotfiModelEditorToolkit final : public FAssetEditorToolkit
{
public:
	/** Opens the editor for an asset (or brings an open one to front). */
	static TSharedRef<FLotfiModelEditorToolkit> Open(ULotfiSystem* Asset, EToolkitMode::Type Mode = EToolkitMode::Standalone,
		const TSharedPtr<IToolkitHost>& Host = TSharedPtr<IToolkitHost>());

	/** The toolbar's model section; the preview widget builds the same toolbar. */
	static void FillToolbar(FToolBarBuilder& Builder, const TSharedRef<FLotfiModelSession>& Session, TFunction<void()> Apply, TFunction<void()> Revert, TFunction<void()> Export);

	TSharedPtr<FLotfiModelSession> GetSession() const
	{
		return Session;
	}

	// IToolkit
	virtual FName GetToolkitFName() const override;
	virtual FText GetBaseToolkitName() const override;
	virtual FString GetWorldCentricTabPrefix() const override;
	virtual FLinearColor GetWorldCentricTabColorScale() const override;
	virtual void RegisterTabSpawners(const TSharedRef<FTabManager>& InTabManager) override;
	virtual void UnregisterTabSpawners(const TSharedRef<FTabManager>& InTabManager) override;
	virtual FText GetTabSuffix() const override;

	/** Applies the working copy (after announcing what the rewrite drops, the first time) and saves the asset. */
	virtual void SaveAsset_Execute() override;

	/** Writes the working copy into the asset; false when it has problems or the user cancels. */
	bool ApplyWithConfirmation();

protected:
	virtual bool CanSaveAsset() const override;
	virtual bool OnRequestClose(EAssetEditorCloseReason InCloseReason) override;

private:
	void Initialize(ULotfiSystem* Asset, EToolkitMode::Type Mode, const TSharedPtr<IToolkitHost>& Host);
	void ExportWithDialog();
	void DeleteSelected();
	void RenameSelected();

	TSharedPtr<FLotfiModelSession> Session;
	TSharedPtr<SLotfiOutline> Outline;
	TSharedPtr<SLotfiDetail> Detail;

	/** Whether the user was told, in this editor, what applying drops from the current text. */
	bool bAnnounced = false;
};
