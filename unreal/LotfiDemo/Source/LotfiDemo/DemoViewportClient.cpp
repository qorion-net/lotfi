// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi

#include "DemoViewportClient.h"

#include "DemoGameMode.h"
#include "DemoHud.h"
#include "DemoLook.h"
#include "Engine/Canvas.h"
#include "Engine/Engine.h"
#include "Engine/LocalPlayer.h"
#include "Engine/World.h"
#include "UnrealClient.h"

void ULotfiDemoViewportClient::LayoutPlayers()
{
	Super::LayoutPlayers();
	for (ULocalPlayer* Player : GetOuterUEngine()->GetGamePlayers(this))
	{
		Player->Origin = FVector2D::ZeroVector;
		Player->Size = FVector2D(LotfiDemoLook::SceneWidthFraction, 1.0);
	}
}

void ULotfiDemoViewportClient::Draw(FViewport* InViewport, FCanvas* SceneCanvas)
{
	Super::Draw(InViewport, SceneCanvas);
	UWorld* CurrentWorld = GetWorld();
	const ALotfiDemoGameMode* Mode = CurrentWorld != nullptr ? CurrentWorld->GetAuthGameMode<ALotfiDemoGameMode>() : nullptr;
	if (InViewport == nullptr || SceneCanvas == nullptr || Mode == nullptr)
	{
		return;
	}

	if (HudCanvas == nullptr)
	{
		HudCanvas = NewObject<UCanvas>(this, TEXT("LotfiDemoHudCanvas"));
	}

	HudCanvas->Init(InViewport->GetSizeXY().X, InViewport->GetSizeXY().Y, nullptr, SceneCanvas);
	DemoHud::Draw(*HudCanvas, *Mode, CurrentWorld->GetFirstPlayerController());
}
