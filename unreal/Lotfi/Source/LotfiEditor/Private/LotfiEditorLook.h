// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi

#pragma once

#include "CoreMinimal.h"
#include "Fonts/SlateFontInfo.h"
#include "Styling/AppStyle.h"
#include "Styling/CoreStyle.h"
#include "Styling/StyleColors.h"

/**
 * Every look parameter of the Lotfi Model Editor in one place. The editor uses the host's own controls, fonts and
 * colours (FAppStyle, FStyleColors); Lotfi's palette appears only inside plots, as the tokens of docs/design/BRAND.md
 * for the editor's theme (the dark row on a dark panel, the light row on a light one). Sizes are Slate units.
 */
namespace LotfiEditorLook
{
/** BRAND.md tokens for one theme (sRGB hex values). */
struct FPlotPalette
{
	FLinearColor Ink;
	FLinearColor Soft;
	FLinearColor Grid;
	FLinearColor Fill;
	FLinearColor Series[3];
};

inline FLinearColor FromHex(uint32 Rgb)
{
	return FLinearColor(FColor(static_cast<uint8>(Rgb >> 16), static_cast<uint8>(Rgb >> 8), static_cast<uint8>(Rgb)));
}

/** The panel colour the plots are drawn on. */
inline FLinearColor Surface()
{
	return FStyleColors::Panel.GetSpecifiedColor();
}

/** Whether the editor theme is dark (the panel colour's luminance). */
inline bool IsDarkTheme()
{
	return Surface().GetLuminance() < 0.5f;
}

inline const FPlotPalette& Palette()
{
	static const FPlotPalette Dark{FromHex(0xD8DCE1), FromHex(0x8B949E), FromHex(0x262C34), FromHex(0x222830), {FromHex(0x4A9EDB), FromHex(0xE66F3D), FromHex(0x1FAE8C)}};
	static const FPlotPalette Light{FromHex(0x1A1A1A), FromHex(0x5F6368), FromHex(0xE3E5E8), FromHex(0xE9EBEE), {FromHex(0x0072B2), FromHex(0xD55E00), FromHex(0x009E73)}};
	return IsDarkTheme() ? Dark : Light;
}

/** Terms 1 to 3 use the series colours; further terms are drawn in the secondary ink with dashes (BRAND: no fourth colour). */
inline FLinearColor TermColor(int32 Index)
{
	return Index >= 0 && Index < 3 ? Palette().Series[Index] : Palette().Soft;
}

inline bool IsTermDashed(int32 Index)
{
	return Index >= 3;
}

/** A series tint for areas: an opaque mix of 18 % series colour with the surface (BRAND: never opacity). */
inline FLinearColor TermTint(int32 Index)
{
	const FLinearColor Base = Surface();
	return FMath::Lerp(Base, Index >= 0 ? TermColor(Index) : Palette().Fill, 0.18f).CopyWithNewOpacity(1.0f);
}

// ---- Plots --------------------------------------------------------------------------------------------------------------

/** Space for the y tick labels, the x tick labels, a value label above the plot area, and air to the right. */
inline constexpr float PlotMarginLeft = 34.0f;
inline constexpr float PlotMarginRight = 14.0f;
inline constexpr float PlotMarginTop = 16.0f;
inline constexpr float PlotMarginBottom = 22.0f;

/** Axes and ticks (left and bottom spines only, ticks outward). */
inline constexpr float AxisThickness = 1.0f;
inline constexpr float TickLength = 4.0f;

/** Data lines; the selected term is drawn thicker. */
inline constexpr float CurveThickness = 1.5f;
inline constexpr float SelectedCurveThickness = 3.0f;
inline constexpr float DashLength = 5.0f;

/** Crisp results (the Try-it value of an input, an output's result) are 1.25 units in ink. */
inline constexpr float ValueLineThickness = 1.25f;

/** Drag handles: square, in the term colour with an ink outline; the hit area is larger than the drawn square. */
inline constexpr float HandleSize = 8.0f;
inline constexpr float HandleHitRadius = 9.0f;

/** How close (in units) a click must be to a curve to select its term. */
inline constexpr float CurveHitDistance = 6.0f;

/** Plot heights: the variable plot of the Detail panel and the output plots of Try it. */
inline constexpr float VariablePlotHeight = 230.0f;
inline constexpr float OutputPlotHeight = 120.0f;
inline constexpr float InputPlotHeight = 0.0f;

/** The number of x intervals the plot aims for between ticks (a 1-2-5 step is chosen). */
inline constexpr int32 TargetTickCount = 6;

inline FSlateFontInfo TickFont()
{
	return FAppStyle::GetFontStyle("SmallFont");
}

inline FSlateFontInfo LabelFont()
{
	return FAppStyle::GetFontStyle("SmallFont");
}

// ---- Panels -------------------------------------------------------------------------------------------------------------

/** The share of the window width of the three columns (outline, detail, Try it). */
inline constexpr float OutlineShare = 0.17f;
inline constexpr float DetailShare = 0.53f;
inline constexpr float TryItShare = 0.30f;

/** Padding around a panel's content and between its sections. */
inline constexpr float PanelPadding = 8.0f;
inline constexpr float SectionGap = 10.0f;
inline constexpr float RowGap = 4.0f;

/** Field labels in the Detail panel's settings grid. */
inline constexpr float LabelColumnWidth = 110.0f;
inline constexpr float NumberFieldWidth = 96.0f;
inline constexpr float ParameterFieldWidth = 56.0f;
inline constexpr float NameFieldWidth = 260.0f;

/** Rules: the monospace font of the rule text, and the activation bar. */
inline FSlateFontInfo RuleFont()
{
	return FCoreStyle::GetDefaultFontStyle("Mono", 9);
}

inline constexpr float ActivationBarWidth = 64.0f;
inline constexpr float ActivationBarHeight = 6.0f;
inline constexpr float ActivationValueWidth = 30.0f;
inline constexpr float WeightFieldWidth = 56.0f;

/** The rule rows' columns: drag handle and number, the gap between columns, the remove button. */
inline constexpr float RuleLeadWidth = 44.0f;
inline constexpr float RuleGap = 6.0f;
inline constexpr float RemoveButtonWidth = 28.0f;

/** The colour marker of a term in the terms table and the legends. */
inline constexpr float MarkerSize = 10.0f;
}
