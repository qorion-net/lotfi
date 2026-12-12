// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi

#pragma once

#include "CoreMinimal.h"
#include "LotfiCore.h"
#include "Widgets/SLeafWidget.h"

/** A curve of a plot: a term's membership function as a polyline in data coordinates. */
struct FLotfiPlotCurve
{
	TArray<FVector2D> Points;

	/** The term's position: its colour (series 1 to 3, then the secondary ink with dashes). */
	int32 Series = 0;

	/** Drawn thicker (the selected term). */
	bool bSelected = false;

	/** A Takagi-Sugeno constant: a vertical line at Points[0].X up to Points[0].Y. */
	bool bSpike = false;
};

/** What a plot shows. */
struct FLotfiPlotData
{
	double MinX = 0.0;
	double MaxX = 1.0;
	double MaxY = 1.0;
	TArray<FLotfiPlotCurve> Curves;

	/** An aggregated set: a flat fill with an outline in ink, drawn under the curves. */
	TArray<FVector2D> Area;

	/** A vertical line: the crisp result of an output (in ink, labelled) or the Try-it value of an input (secondary ink). */
	TOptional<double> Marker;
	FString MarkerLabel;
	bool bMarkerIsResult = false;

	/** The drag handles of the selected term (data coordinates) and its series. */
	TArray<lotfi::term_handle> Handles;
	int32 HandleSeries = 0;

	/** Shown in the plot area when there is nothing to draw. */
	FText EmptyText;
};

/** The phase of a handle drag. */
enum class ELotfiDragPhase : uint8
{
	Begin,
	Update,
	End,
};

DECLARE_DELEGATE_OneParam(FOnLotfiCurveClicked, int32 /*Curve*/);
DECLARE_DELEGATE_FourParams(FOnLotfiHandleDrag, const lotfi::term_handle& /*Handle*/, double /*X*/, bool /*bSnap*/, ELotfiDragPhase /*Phase*/);

/**
 * A plot in the publication style of docs/design/BRAND.md: left and bottom axes with outward ticks, terms as
 * anti-aliased polylines in their series colours, the selected one thicker with square drag handles. Clicking a curve
 * selects its term; dragging a handle moves its parameter horizontally (Ctrl snaps to 1/100 of the range).
 */
class SLotfiPlot : public SLeafWidget
{
public:
	SLATE_BEGIN_ARGS(SLotfiPlot)
		: _Height(200.0f)
	{
	}
	SLATE_ATTRIBUTE(FLotfiPlotData, Data)
	SLATE_ARGUMENT(float, Height)
	SLATE_EVENT(FOnLotfiCurveClicked, OnCurveClicked)
	SLATE_EVENT(FOnLotfiHandleDrag, OnHandleDrag)
	SLATE_END_ARGS()

	void Construct(const FArguments& InArgs);

	virtual int32 OnPaint(const FPaintArgs& Args, const FGeometry& AllottedGeometry, const FSlateRect& MyCullingRect, FSlateWindowElementList& OutDrawElements,
		int32 LayerId, const FWidgetStyle& InWidgetStyle, bool bParentEnabled) const override;
	virtual FVector2D ComputeDesiredSize(float LayoutScaleMultiplier) const override;
	virtual FReply OnMouseButtonDown(const FGeometry& MyGeometry, const FPointerEvent& MouseEvent) override;
	virtual FReply OnMouseButtonUp(const FGeometry& MyGeometry, const FPointerEvent& MouseEvent) override;
	virtual FReply OnMouseMove(const FGeometry& MyGeometry, const FPointerEvent& MouseEvent) override;
	virtual void OnMouseLeave(const FPointerEvent& MouseEvent) override;
	virtual FCursorReply OnCursorQuery(const FGeometry& MyGeometry, const FPointerEvent& CursorEvent) const override;
	virtual void OnMouseCaptureLost(const FCaptureLostEvent& CaptureLostEvent) override;

	/** Data to pixel coordinates within a widget of the given size (for tests and hit testing). */
	static FVector2D ToLocal(const FLotfiPlotData& Data, const FVector2D& Size, double X, double Y);
	static double ToDataX(const FLotfiPlotData& Data, const FVector2D& Size, double LocalX);

	/** The handle at a local position, or INDEX_NONE. */
	static int32 FindHandle(const FLotfiPlotData& Data, const FVector2D& Size, const FVector2D& Local);

	/** The curve nearest to a local position within the hit distance, or INDEX_NONE. */
	static int32 FindCurve(const FLotfiPlotData& Data, const FVector2D& Size, const FVector2D& Local);

	/** Tick positions with a 1-2-5 step for [Minimum, Maximum]. */
	static TArray<double> Ticks(double Minimum, double Maximum, int32 Target);

private:
	TAttribute<FLotfiPlotData> Data;
	float Height = 200.0f;
	FOnLotfiCurveClicked OnCurveClicked;
	FOnLotfiHandleDrag OnHandleDrag;
	TOptional<lotfi::term_handle> Dragged;

	/** Where the handle was grabbed, relative to its centre (data units): a click does not move it. */
	double GrabOffset = 0.0;
	int32 HoveredHandle = INDEX_NONE;
};
