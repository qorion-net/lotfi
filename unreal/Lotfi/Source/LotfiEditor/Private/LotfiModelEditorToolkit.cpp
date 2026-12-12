// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi

#include "LotfiModelEditorToolkit.h"

#include "DesktopPlatformModule.h"
#include "Editor.h"
#include "Framework/Application/SlateApplication.h"
#include "Framework/Commands/GenericCommands.h"
#include "Framework/MultiBox/MultiBoxBuilder.h"
#include "Framework/Notifications/NotificationManager.h"
#include "IDesktopPlatform.h"
#include "LotfiEditorLook.h"
#include "LotfiEditorUtilities.h"
#include "LotfiModelSession.h"
#include "LotfiSystem.h"
#include "Misc/MessageDialog.h"
#include "Misc/Paths.h"
#include "SLotfiModelEditor.h"
#include "Styling/AppStyle.h"
#include "Subsystems/AssetEditorSubsystem.h"
#include "Widgets/Docking/SDockTab.h"
#include "Widgets/Layout/SBorder.h"
#include "Widgets/Layout/SBox.h"
#include "Widgets/Layout/SSplitter.h"
#include "Widgets/Notifications/SNotificationList.h"
#include "Widgets/SBoxPanel.h"
#include "Widgets/Text/STextBlock.h"

#define LOCTEXT_NAMESPACE "LotfiModelEditor"

namespace LotfiModelEditorToolkitPrivate
{
const FName AppIdentifier(TEXT("LotfiModelEditorApp"));
const FName OutlineTab(TEXT("LotfiModelEditor_Outline"));
const FName DetailTab(TEXT("LotfiModelEditor_Detail"));
const FName TryItTab(TEXT("LotfiModelEditor_TryIt"));
}

TSharedRef<FLotfiModelEditorToolkit> FLotfiModelEditorToolkit::Open(ULotfiSystem* Asset, EToolkitMode::Type Mode, const TSharedPtr<IToolkitHost>& Host)
{
	TSharedRef<FLotfiModelEditorToolkit> Toolkit = MakeShared<FLotfiModelEditorToolkit>();
	Toolkit->Initialize(Asset, Mode, Host);
	return Toolkit;
}

void FLotfiModelEditorToolkit::Initialize(ULotfiSystem* Asset, EToolkitMode::Type Mode, const TSharedPtr<IToolkitHost>& Host)
{
	using namespace LotfiModelEditorToolkitPrivate;
	Session = MakeShared<FLotfiModelSession>(Asset);
	Outline = SNew(SLotfiOutline, Session.ToSharedRef());
	Detail = SNew(SLotfiDetail, Session.ToSharedRef());

	const TSharedRef<FTabManager::FLayout> Layout = FTabManager::NewLayout("Standalone_LotfiModelEditor_Layout_v1")
		->AddArea
		(
			FTabManager::NewPrimaryArea()
			->SetOrientation(Orient_Horizontal)
			->Split(FTabManager::NewStack()->SetSizeCoefficient(LotfiEditorLook::OutlineShare)->AddTab(OutlineTab, ETabState::OpenedTab)->SetHideTabWell(false))
			->Split(FTabManager::NewStack()->SetSizeCoefficient(LotfiEditorLook::DetailShare)->AddTab(DetailTab, ETabState::OpenedTab))
			->Split(FTabManager::NewStack()->SetSizeCoefficient(LotfiEditorLook::TryItShare)->AddTab(TryItTab, ETabState::OpenedTab))
		);

	InitAssetEditor(Mode, Host, AppIdentifier, Layout, true, true, Asset);

	ToolkitCommands->MapAction(FGenericCommands::Get().Delete, FExecuteAction::CreateSP(this, &FLotfiModelEditorToolkit::DeleteSelected),
		FCanExecuteAction::CreateLambda([this]() { return Session->IsLoaded(); }));
	ToolkitCommands->MapAction(FGenericCommands::Get().Rename, FExecuteAction::CreateSP(this, &FLotfiModelEditorToolkit::RenameSelected),
		FCanExecuteAction::CreateLambda([this]() { return Session->IsLoaded(); }));
	ToolkitCommands->MapAction(FGenericCommands::Get().Undo, FExecuteAction::CreateLambda([]() { GEditor->UndoTransaction(); }));
	ToolkitCommands->MapAction(FGenericCommands::Get().Redo, FExecuteAction::CreateLambda([]() { GEditor->RedoTransaction(); }));

	TSharedPtr<FExtender> Extender = MakeShared<FExtender>();
	Extender->AddToolBarExtension("Asset", EExtensionHook::After, ToolkitCommands, FToolBarExtensionDelegate::CreateLambda([this](FToolBarBuilder& Builder) {
		FillToolbar(Builder, Session.ToSharedRef(), [this]() { ApplyWithConfirmation(); }, [this]() { Session->Revert(); }, [this]() { ExportWithDialog(); });
	}));
	AddToolbarExtender(Extender);
	RegenerateMenusAndToolbars();
}

void FLotfiModelEditorToolkit::FillToolbar(FToolBarBuilder& Builder, const TSharedRef<FLotfiModelSession>& Session, TFunction<void()> Apply, TFunction<void()> Revert,
	TFunction<void()> Export)
{
	Builder.BeginSection("LotfiModel");
	Builder.AddWidget(
		SNew(SBox)
		.VAlign(VAlign_Center)
		.Padding(FMargin(6.0f, 0.0f, 10.0f, 0.0f))
		[
			SNew(STextBlock)
			.Font(FAppStyle::GetFontStyle("NormalFontBold"))
			.ToolTipText(LOCTEXT("ModelNameTip", "The model's name (the Engine line of the .fll text); change it in Settings"))
			.Text_Lambda([Session]() {
				// The model's name; while the text cannot be read, the asset's.
				if (!Session->IsLoaded())
				{
					return FText::FromString(Session->GetAsset() != nullptr ? Session->GetAsset()->GetName() : FString());
				}

				const FString Name = LotfiEditorUtilities::ToUnreal(Session->GetDocument().name);
				return Name.IsEmpty() ? LOCTEXT("Unnamed", "(unnamed model)") : FText::FromString(Name);
			})
		]);
	Builder.AddToolBarButton(FUIAction(FExecuteAction::CreateLambda([Apply]() { Apply(); }), FCanExecuteAction::CreateLambda([Session]() { return Session->CanApply(); })),
		NAME_None, LOCTEXT("Apply", "Apply"),
		LOCTEXT("ApplyTip", "Write the model into the asset's Source with the library's .fll writer (marks the asset modified; Save writes it to disk). Unavailable while the model has problems."),
		FSlateIcon(FAppStyle::GetAppStyleSetName(), "Icons.Check"));
	Builder.AddToolBarButton(FUIAction(FExecuteAction::CreateLambda([Revert]() { Revert(); }), FCanExecuteAction::CreateLambda([Session]() { return Session->IsLoaded() && Session->IsDirty(); })),
		NAME_None, LOCTEXT("Revert", "Revert"), LOCTEXT("RevertTip", "Discard the changes and read the asset's model again (undoable)"),
		FSlateIcon(FAppStyle::GetAppStyleSetName(), "Icons.Refresh"));
	Builder.AddToolBarButton(FUIAction(FExecuteAction::CreateLambda([Export]() { Export(); }), FCanExecuteAction::CreateLambda([Session]() { return Session->IsLoaded() && !Session->HasProblems(); })),
		NAME_None, LOCTEXT("Export", "Export .fll..."), LOCTEXT("ExportTip", "Write the model to a .fll file"), FSlateIcon(FAppStyle::GetAppStyleSetName(), "Icons.Export"));
	Builder.AddSeparator();
	Builder.AddWidget(SNew(SBox).VAlign(VAlign_Center).Padding(FMargin(4.0f, 0.0f))[SNew(SLotfiStatus, Session)]);
	Builder.EndSection();
}

FName FLotfiModelEditorToolkit::GetToolkitFName() const
{
	return FName("LotfiModelEditor");
}

FText FLotfiModelEditorToolkit::GetBaseToolkitName() const
{
	return LOCTEXT("ToolkitName", "Lotfi Model Editor");
}

FString FLotfiModelEditorToolkit::GetWorldCentricTabPrefix() const
{
	return TEXT("Lotfi ");
}

FLinearColor FLotfiModelEditorToolkit::GetWorldCentricTabColorScale() const
{
	return FLinearColor::White;
}

FText FLotfiModelEditorToolkit::GetTabSuffix() const
{
	// Unsaved changes are marked like a modified asset.
	return Session.IsValid() && Session->IsDirty() ? LOCTEXT("Modified", "*") : FAssetEditorToolkit::GetTabSuffix();
}

void FLotfiModelEditorToolkit::RegisterTabSpawners(const TSharedRef<FTabManager>& InTabManager)
{
	using namespace LotfiModelEditorToolkitPrivate;
	WorkspaceMenuCategory = InTabManager->AddLocalWorkspaceMenuCategory(LOCTEXT("WorkspaceMenu", "Lotfi Model Editor"));
	FAssetEditorToolkit::RegisterTabSpawners(InTabManager);
	InTabManager->RegisterTabSpawner(OutlineTab, FOnSpawnTab::CreateLambda([this](const FSpawnTabArgs&) {
		return SNew(SDockTab).Label(LOCTEXT("OutlineTab", "Outline"))[Outline.ToSharedRef()];
	}))
		.SetDisplayName(LOCTEXT("OutlineTab", "Outline"))
		.SetGroup(WorkspaceMenuCategory.ToSharedRef());
	InTabManager->RegisterTabSpawner(DetailTab, FOnSpawnTab::CreateLambda([this](const FSpawnTabArgs&) {
		return SNew(SDockTab).Label(LOCTEXT("DetailTab", "Detail"))[Detail.ToSharedRef()];
	}))
		.SetDisplayName(LOCTEXT("DetailTab", "Detail"))
		.SetGroup(WorkspaceMenuCategory.ToSharedRef());
	InTabManager->RegisterTabSpawner(TryItTab, FOnSpawnTab::CreateLambda([this](const FSpawnTabArgs&) {
		return SNew(SDockTab).Label(LOCTEXT("TryItTab", "Try It"))[SNew(SLotfiTryIt, Session.ToSharedRef())];
	}))
		.SetDisplayName(LOCTEXT("TryItTab", "Try It"))
		.SetGroup(WorkspaceMenuCategory.ToSharedRef());
}

void FLotfiModelEditorToolkit::UnregisterTabSpawners(const TSharedRef<FTabManager>& InTabManager)
{
	using namespace LotfiModelEditorToolkitPrivate;
	FAssetEditorToolkit::UnregisterTabSpawners(InTabManager);
	InTabManager->UnregisterTabSpawner(OutlineTab);
	InTabManager->UnregisterTabSpawner(DetailTab);
	InTabManager->UnregisterTabSpawner(TryItTab);
}

bool FLotfiModelEditorToolkit::ApplyWithConfirmation()
{
	if (!Session->CanApply())
	{
		return false;
	}

	if (!bAnnounced)
	{
		const TArray<FString> Lost = Session->DescribeUnsavedContent();
		if (Lost.Num() > 0)
		{
			const FText Message = FText::Format(LOCTEXT("UnsavedContent",
				"Applying writes the model in the library's .fll format. These parts of the asset's current text are not kept:\n\n{0}\n\nApply anyway?"),
				FText::FromString(FString::Join(Lost, TEXT("\n"))));
			if (FMessageDialog::Open(EAppMsgType::OkCancel, EAppReturnType::Cancel, Message, LOCTEXT("UnsavedContentTitle", "Lotfi Model Editor")) != EAppReturnType::Ok)
			{
				return false;
			}
		}

		bAnnounced = true;
	}

	return Session->Apply();
}

bool FLotfiModelEditorToolkit::CanSaveAsset() const
{
	return Session.IsValid() && (!Session->IsDirty() || Session->CanApply());
}

void FLotfiModelEditorToolkit::SaveAsset_Execute()
{
	if (Session->IsDirty() && !ApplyWithConfirmation())
	{
		return;
	}

	FAssetEditorToolkit::SaveAsset_Execute();
}

bool FLotfiModelEditorToolkit::OnRequestClose(EAssetEditorCloseReason InCloseReason)
{
	if (InCloseReason != EAssetEditorCloseReason::AssetEditorHostClosed || !Session->IsDirty())
	{
		return FAssetEditorToolkit::OnRequestClose(InCloseReason);
	}

	if (Session->CanApply())
	{
		const EAppReturnType::Type Answer = FMessageDialog::Open(EAppMsgType::YesNoCancel, EAppReturnType::Cancel,
			LOCTEXT("ApplyOnClose", "The model has changes that are not in the asset yet. Apply them before closing?"), LOCTEXT("ApplyOnCloseTitle", "Lotfi Model Editor"));
		if (Answer == EAppReturnType::Cancel || (Answer == EAppReturnType::Yes && !ApplyWithConfirmation()))
		{
			return false;
		}
	}
	else
	{
		const EAppReturnType::Type Answer = FMessageDialog::Open(EAppMsgType::OkCancel, EAppReturnType::Cancel,
			LOCTEXT("DiscardOnClose", "The model has problems, so its changes cannot be applied. Close and discard them?"), LOCTEXT("DiscardOnCloseTitle", "Lotfi Model Editor"));
		if (Answer != EAppReturnType::Ok)
		{
			return false;
		}
	}

	return FAssetEditorToolkit::OnRequestClose(InCloseReason);
}

void FLotfiModelEditorToolkit::ExportWithDialog()
{
	IDesktopPlatform* Platform = FDesktopPlatformModule::Get();
	ULotfiSystem* Asset = Session->GetAsset();
	if (Platform == nullptr || Asset == nullptr)
	{
		return;
	}

	TArray<FString> Files;
	const void* Parent = FSlateApplication::Get().FindBestParentWindowHandleForDialogs(nullptr);
	if (!Platform->SaveFileDialog(Parent, LOCTEXT("ExportTitle", "Export Lotfi Model").ToString(), FPaths::ProjectDir(), Asset->GetName() + TEXT(".fll"),
			TEXT("FuzzyLite Language (*.fll)|*.fll"), EFileDialogFlags::None, Files)
		|| Files.Num() != 1)
	{
		return;
	}

	FText Error;
	const bool bExported = Session->Export(Files[0], Error);
	FNotificationInfo Info(bExported ? FText::Format(LOCTEXT("Exported", "Exported {0}"), FText::FromString(Files[0])) : Error);
	Info.ExpireDuration = 4.0f;
	FSlateNotificationManager::Get().AddNotification(Info);
}

void FLotfiModelEditorToolkit::DeleteSelected()
{
	const FLotfiSelection Selection = Session->GetSelection();
	if (Selection.Focus == ELotfiFocus::Term && Selection.IsVariablePage() && Selection.Term != INDEX_NONE)
	{
		Session->Edit(LOCTEXT("DeleteTerm", "Remove Term"), true, [&Selection](lotfi::model_document& Document) {
			lotfi::remove_term(Document, Selection.IsInput(), static_cast<std::size_t>(Selection.Variable), static_cast<std::size_t>(Selection.Term));
		});
	}
	else if (Selection.Focus == ELotfiFocus::Rule && Selection.Page == ELotfiPage::Rules && Selection.Rule != INDEX_NONE)
	{
		Session->Edit(LOCTEXT("DeleteRule", "Remove Rule"), true, [&Selection](lotfi::model_document& Document) { lotfi::remove_rule(Document, static_cast<std::size_t>(Selection.Rule)); });
	}
	else if (Selection.IsVariablePage())
	{
		Session->Edit(LOCTEXT("DeleteVariable", "Remove Variable"), true,
			[&Selection](lotfi::model_document& Document) { lotfi::remove_variable(Document, Selection.IsInput(), static_cast<std::size_t>(Selection.Variable)); });
	}
}

void FLotfiModelEditorToolkit::RenameSelected()
{
	const FLotfiSelection Selection = Session->GetSelection();
	if (Selection.Focus == ELotfiFocus::Term && Selection.Term != INDEX_NONE)
	{
		Detail->RenameSelectedTerm();
	}
	else if (Selection.Page == ELotfiPage::Rules)
	{
		Detail->FocusSelectedRule();
	}
	else
	{
		Outline->RenameSelected();
	}
}

// ---------------------------------------------------------------------------------------------------------------------
// The whole editor as one widget (tests and images).
// ---------------------------------------------------------------------------------------------------------------------

namespace LotfiModelEditorPreviewPrivate
{
TSharedRef<SWidget> Panel(const FText& Title, const TSharedRef<SWidget>& Content)
{
	return SNew(SVerticalBox)
		+ SVerticalBox::Slot()
		.AutoHeight()
		[
			SNew(SBorder)
			.BorderImage(FAppStyle::GetBrush("Brushes.Header"))
			.Padding(FMargin(10.0f, 5.0f))
			[
				SNew(STextBlock).Text(Title)
			]
		]
		+ SVerticalBox::Slot()
		.FillHeight(1.0f)
		[
			SNew(SBorder)
			.BorderImage(FAppStyle::GetBrush("Brushes.Panel"))
			.Padding(0.0f)
			[
				Content
			]
		];
}
}

void SLotfiModelEditorPreview::Construct(const FArguments& InArgs, const TSharedRef<FLotfiModelSession>& InSession)
{
	using namespace LotfiModelEditorPreviewPrivate;
	FSlimHorizontalToolBarBuilder Toolbar(MakeShared<FUICommandList>(), FMultiBoxCustomization::None);
	FLotfiModelEditorToolkit::FillToolbar(Toolbar, InSession, [InSession]() { InSession->Apply(); }, [InSession]() { InSession->Revert(); }, []() {});
	ChildSlot
	[
		SNew(SBorder)
		.BorderImage(FAppStyle::GetBrush("Brushes.Background"))
		.Padding(0.0f)
		[
			SNew(SVerticalBox)
			+ SVerticalBox::Slot()
			.AutoHeight()
			[
				SNew(SBorder)
				.BorderImage(FAppStyle::GetBrush("Brushes.Panel"))
				.Padding(FMargin(4.0f, 2.0f))
				[
					Toolbar.MakeWidget()
				]
			]
			+ SVerticalBox::Slot()
			.FillHeight(1.0f)
			.Padding(0.0f, 2.0f, 0.0f, 0.0f)
			[
				SNew(SSplitter)
				.Orientation(Orient_Horizontal)
				+ SSplitter::Slot().Value(LotfiEditorLook::OutlineShare)[Panel(LOCTEXT("OutlineTab", "Outline"), SNew(SLotfiOutline, InSession))]
				+ SSplitter::Slot().Value(LotfiEditorLook::DetailShare)[Panel(LOCTEXT("DetailTab", "Detail"), SNew(SLotfiDetail, InSession))]
				+ SSplitter::Slot().Value(LotfiEditorLook::TryItShare)[Panel(LOCTEXT("TryItTab", "Try It"), SNew(SLotfiTryIt, InSession))]
			]
		]
	];
}

#undef LOCTEXT_NAMESPACE
