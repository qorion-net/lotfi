// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi

#pragma once

#include "CoreMinimal.h"

/**
 * Every look parameter of the demo in one place: colours, scene, light, exposure, camera and the HUD layout. The style
 * is the repository's "publication figure" (docs/design/BRAND.md): a calm light studio, matte surfaces, flat greys, the
 * NPC in series blue and the opponent in series vermilion, text in ink, no post effects. The Unity sample copies these
 * numbers; change them here only.
 *
 * Scene sizes are metres. HUD sizes are pixels of a 1280 x 720 frame and scale with the viewport height, so a capture
 * rendered at 2560 x 1440 and halved keeps the same proportions; no text is smaller than 18 px and no line thinner than
 * 2 px at 1280 x 720.
 */
namespace LotfiDemoLook
{
// Tokens of docs/design/BRAND.md (sRGB).
inline const FColor Ink(0x1A, 0x1A, 0x1A);
inline const FColor Soft(0x5F, 0x63, 0x68);
inline const FColor Grid(0xE3, 0xE5, 0xE8);
inline const FColor Fill(0xE9, 0xEB, 0xEE);
inline const FColor Series1(0x00, 0x72, 0xB2);
inline const FColor Series2(0xD5, 0x5E, 0x00);
inline const FColor Series3(0x00, 0x9E, 0x73);
inline const FColor PanelBackground(0xFF, 0xFF, 0xFF);

/** Term colours in declaration order (series 1, 2, 3), as in docs/images/inference-light.svg. */
inline const FColor TermColors[] = {Series1, Series2, Series3};

// ---- Scene -------------------------------------------------------------------------------------------------------

/**
 * Material colours (linear; the tone mapper and the fixed exposure below turn the lit ground into a light grey). Every
 * surface is matte: roughness 1 on the engine's basic material, and specular lighting off in the view (no hot spots,
 * no reflections).
 */
inline const FLinearColor GroundAlbedo(0.62f, 0.64f, 0.67f);
inline const FLinearColor NpcAlbedo = FLinearColor(Series1);
inline const FLinearColor OpponentAlbedo = FLinearColor(Series2);
inline const FLinearColor DistanceRingAlbedo = FLinearColor(Soft);
constexpr float MaterialRoughness = 1.0f;
constexpr bool bSpecularLighting = false;

/** Agents: a capsule (cylinder and hemisphere) with a cone "nose" in the body colour pointing where it faces. */
constexpr double AgentRadius = 0.65;
constexpr double AgentHeight = 2.1;
constexpr double NoseLength = 0.5;
constexpr double NoseRadius = 0.22;
constexpr double NoseHeight = 1.25;

/** Ground markings (distance rings): line width and height above the ground (avoids depth fighting). */
constexpr double MarkingWidth = 0.09;
constexpr double MarkingLift = 0.004;

/**
 * Trails: the last seconds of each agent's path, a flat line in its colour on the ground, cut off sharply. The NPC's
 * trail lies above the opponent's, so where the two cross the NPC's is on top in every run (two surfaces at one height
 * fight over the depth test, and the winner can change from run to run).
 */
constexpr double TrailSeconds = 3.0;
constexpr double TrailWidth = 0.08;
constexpr double OpponentTrailLift = 0.007;
constexpr double NpcTrailLift = 0.010;

/**
 * Key light: a soft directional light from the front left (it shines along its rotation: away from the camera and to the
 * right), so the faces in view are lit and each agent's shadow falls beside it, touching its base (degrees and lux; the
 * source angle softens the shadow's edge).
 */
constexpr double KeyLightPitch = -52.0;
constexpr double KeyLightYaw = 50.0;
constexpr float KeyLightIntensity = 3.6f;
constexpr float KeyLightSourceAngle = 8.0f;

/** Fill: a sky light with the engine's uniform light-grey cubemap, strong enough that every side reads as its colour. */
constexpr float SkyLightIntensity = 1.35f;

/** The sky light's lower half: the ground's grey instead of black, a cheap stand-in for light bounced off the floor. */
inline const FLinearColor SkyLowerHemisphereColor(0.45f, 0.46f, 0.48f);

/** Screen-space ambient occlusion: a soft darkening where an agent meets the ground (intensity 0-1, radius in cm). */
constexpr float AmbientOcclusionIntensity = 0.35f;
constexpr float AmbientOcclusionRadius = 35.0f;

/** Manual exposure (EV100 bias with physical camera exposure off): fixed, no adaptation. */
constexpr float ExposureBias = -0.15f;

/**
 * Camera: a fixed three-quarter view (degrees, metres), framed for the agents, not for the rings. It looks at a point
 * CameraTargetForward metres in front of the arena centre (negative: towards the camera) and CameraTargetRight metres to
 * its right. In the README clip (seed 3, 1.5 s to 15.5 s) the box around both agents and their labels over the whole
 * clip is centred in the 3-D view, at least 120 px from its edges; an agent is 42 to 50 px wide at 1280 x 720 (44 px
 * typically); the opponent's inner ("close") ring is always fully in view, the outer ring is cropped by the frame. The
 * field of view is horizontal for the whole 16:9 frame (Unreal keeps it when the view is narrowed to
 * SceneWidthFraction), so the 3-D view sees about 20 degrees vertically: a long lens that keeps proportions calm.
 */
constexpr double CameraPitch = -56.0;
constexpr double CameraYaw = 0.0;
constexpr double CameraDistance = 62.0;
constexpr double CameraTargetForward = -0.2;
constexpr double CameraTargetRight = 0.6;
constexpr float CameraFieldOfView = 35.0f;

/** The 3-D view fills the left part of the frame; the HUD panel the rest. */
constexpr float SceneWidthFraction = 0.6f;

// ---- Labels in the scene (pixels of a 1280 x 720 frame) ----------------------------------------------------------

/** The agents' labels ("NPC · circle 51.1", "opponent") and the distance-zone names on the ground. */
constexpr int32 SceneLabelFontPoints = 15;
constexpr int32 ZoneLabelFontPoints = 14;

/** Gap between an agent's head and its label, and between two stacked labels. */
constexpr float SceneLabelGap = 8.0f;
constexpr float SceneLabelSpacing = 2.0f;

/** Clearance kept around agents, labels and trails when the zone names are placed. */
constexpr float SceneLabelClearance = 6.0f;

/**
 * Behind every label in the scene, the ground's colour as rendered (GroundAlbedo under the lights and the exposure above,
 * measured in the frames: change it with them) is painted over the letters and a margin around them, so a trail or ring
 * passing under a label stops short of it, like a contour line under its label in a printed figure. On the bare ground
 * the backdrop is invisible. The letters lie between SceneLabelInkTop and SceneLabelInkBottom of the text box's height
 * (measured for the engine's Roboto).
 */
inline const FColor SceneLabelBackdrop(0xE3, 0xE4, 0xE5);
constexpr float SceneLabelBackdropMargin = 5.0f;
constexpr double SceneLabelInkTop = 0.1;
constexpr double SceneLabelInkBottom = 0.72;

/** The zone names keep this distance from the edges of the 3-D view; a name that would come closer is not drawn. */
constexpr float ZoneLabelEdgeMargin = 24.0f;

/** Where the innermost zone name sits, as a fraction of its ring's radius (clear of the opponent standing in the middle). */
constexpr double InnerZoneLabelFraction = 0.75;

// ---- HUD panel (pixels of a 1280 x 720 frame) ---------------------------------------------------------------------

constexpr float ReferenceHeight = 720.0f;

/** Margin around the panel's content: the same above the first row and below the last. */
constexpr float PanelMargin = 26.0f;
constexpr float LineWidth = 2.0f;

/** Font sizes in points of the engine's Roboto (pixels = points x 4 / 3): 14 pt = 18.7 px. */
constexpr int32 SmallFontPoints = 14;
constexpr int32 LabelFontPoints = 15;

/** Vertical rhythm: one input plot per row; the aggression block (name and legend, centroid label row, plot). */
constexpr float InputRowHeight = 102.0f;
constexpr float RowPadding = 8.0f;
constexpr float OutputPlotHeight = 88.0f;

/**
 * Rules listed: those that conclude aggression with at least this activation, strongest first. Three rows are reserved:
 * no more than three of the six aggression rules fire at once in the README clip or in the self-check's 60 s run.
 */
constexpr int32 MaxRulesShown = 3;
constexpr float RuleRowHeight = 44.0f;
constexpr double RuleActivationThreshold = 0.01;
}
