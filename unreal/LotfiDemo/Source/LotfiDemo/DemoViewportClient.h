// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi

#pragma once

#include "CoreMinimal.h"
#include "Engine/GameViewportClient.h"

#include "DemoViewportClient.generated.h"

class UCanvas;

/**
 * The demo's game viewport: the 3-D view fills the left part of the frame (LotfiDemoLook::SceneWidthFraction), and the
 * overlay (DemoHud) is drawn over the whole frame, its opaque panel on the right. The overlay goes on the scene canvas,
 * which screenshots include (the debug canvas of PostRender is drawn after them).
 */
UCLASS()
class ULotfiDemoViewportClient : public UGameViewportClient
{
	GENERATED_BODY()

public:
	virtual void LayoutPlayers() override;
	virtual void Draw(FViewport* InViewport, FCanvas* SceneCanvas) override;

private:
	UPROPERTY()
	TObjectPtr<UCanvas> HudCanvas;
};
