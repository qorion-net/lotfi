// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi

#pragma once

#include "CoreMinimal.h"

class ALotfiDemoGameMode;
class APlayerController;
class UCanvas;

/**
 * Draws the demo's overlay with the canvas, from what the library computes for the current decision: the opaque panel
 * on the right (the three inputs with their terms and degrees, the aggregated aggression set with its exact centroid,
 * the strongest rules, urgency), the agents' labels, and the names of the distance zones around the opponent.
 * Every curve and number comes from ULotfiSystem::GetInputVariables / GetOutputVariables and
 * ULotfiBrainComponent::Explain; nothing is drawn from hard-coded shapes.
 */
namespace DemoHud
{
void Draw(UCanvas& Canvas, const ALotfiDemoGameMode& Mode, APlayerController* Player);
}
