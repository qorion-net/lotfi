// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi

#include "SLotfiPlot.h"

#include "Fonts/FontMeasure.h"
#include "Framework/Application/SlateApplication.h"
#include "LotfiEditorLook.h"
#include "LotfiEditorUtilities.h"
#include "Rendering/DrawElements.h"
#include "Rendering/SlateRenderer.h"

namespace LotfiPlotPrivate
{
struct FPlotFrame
{
	float Left = 0.0f;
	float Right = 0.0f;
	float Top = 0.0f;
	float Bottom = 0.0f;
};

static FPlotFrame FrameOf(const FVector2D& Size)
{
	FPlotFrame Frame;
	Frame.Left = LotfiEditorLook::PlotMarginLeft;
	Frame.Right = FMath::Max(Frame.Left + 1.0f, static_cast<float>(Size.X) - LotfiEditorLook::PlotMarginRight);
	Frame.Top = LotfiEditorLook::PlotMarginTop;
	Frame.Bottom = FMath::Max(Frame.Top + 1.0f, static_cast<float>(Size.Y) - LotfiEditorLook::PlotMarginBottom);
	return Frame;
}

static FVector2D MeasureText(const FString& Text, const FSlateFontInfo& Font)
{
	return FSlateApplication::IsInitialized() ? FSlateApplication::Get().GetRenderer()->GetFontMeasureService()->Measure(Text, Font) : FVector2D(7.0 * Text.Len(), 12.0);
}

static void DrawText(FSlateWindowElementList& Elements, int32 Layer, const FGeometry& Geometry, const FString& Text, const FVector2D& TopLeft,
	const FSlateFontInfo& Font, const FLinearColor& Color, ESlateDrawEffect Effect)
{
	const FVector2D Size = MeasureText(Text, Font);
	FSlateDrawElement::MakeText(Elements, Layer, Geometry.ToPaintGeometry(FVector2f(Size), FSlateLayoutTransform(FVector2f(TopLeft))), Text, Font, Effect, Color);
}

static float DistanceToSegment(const FVector2D& Point, const FVector2D& A, const FVector2D& B)
{
	const FVector2D Segment = B - A;
	const double Length = Segment.SizeSquared();
	const double T = Length > 0.0 ? FMath::Clamp(FVector2D::DotProduct(Point - A, Segment) / Length, 0.0, 1.0) : 0.0;
	return static_cast<float>(FVector2D::Distance(Point, A + (T * Segment)));
}
}

void SLotfiPlot::Construct(const FArguments& InArgs)
{
	Data = InArgs._Data;
	Height = InArgs._Height;
	OnCurveClicked = InArgs._OnCurveClicked;
	OnHandleDrag = InArgs._OnHandleDrag;
}

FVector2D SLotfiPlot::ComputeDesiredSize(float LayoutScaleMultiplier) const
{
	return FVector2D(160.0, Height);
}

FVector2D SLotfiPlot::ToLocal(const FLotfiPlotData& Plot, const FVector2D& Size, double X, double Y)
{
	const LotfiPlotPrivate::FPlotFrame Frame = LotfiPlotPrivate::FrameOf(Size);
	const double Span = Plot.MaxX > Plot.MinX ? Plot.MaxX - Plot.MinX : 1.0;
	const double Top = Plot.MaxY > 0.0 ? Plot.MaxY : 1.0;
	return FVector2D(Frame.Left + ((X - Plot.MinX) / Span * (Frame.Right - Frame.Left)), Frame.Bottom - (Y / Top * (Frame.Bottom - Frame.Top)));
}

double SLotfiPlot::ToDataX(const FLotfiPlotData& Plot, const FVector2D& Size, double LocalX)
{
	const LotfiPlotPrivate::FPlotFrame Frame = LotfiPlotPrivate::FrameOf(Size);
	return Plot.MinX + ((LocalX - Frame.Left) / (Frame.Right - Frame.Left) * (Plot.MaxX - Plot.MinX));
}

int32 SLotfiPlot::FindHandle(const FLotfiPlotData& Plot, const FVector2D& Size, const FVector2D& Local)
{
	int32 Best = INDEX_NONE;
	double BestDistance = LotfiEditorLook::HandleHitRadius;
	for (int32 Index = 0; Index < Plot.Handles.Num(); ++Index)
	{
		const double Distance = FVector2D::Distance(Local, ToLocal(Plot, Size, Plot.Handles[Index].x, Plot.Handles[Index].y));
		if (Distance <= BestDistance)
		{
			Best = Index;
			BestDistance = Distance;
		}
	}

	return Best;
}

int32 SLotfiPlot::FindCurve(const FLotfiPlotData& Plot, const FVector2D& Size, const FVector2D& Local)
{
	int32 Best = INDEX_NONE;
	float BestDistance = LotfiEditorLook::CurveHitDistance;
	for (int32 Index = 0; Index < Plot.Curves.Num(); ++Index)
	{
		const FLotfiPlotCurve& Curve = Plot.Curves[Index];
		if (Curve.bSpike && Curve.Points.Num() > 0)
		{
			const float Distance = LotfiPlotPrivate::DistanceToSegment(Local, ToLocal(Plot, Size, Curve.Points[0].X, 0.0), ToLocal(Plot, Size, Curve.Points[0].X, Curve.Points[0].Y));
			if (Distance <= BestDistance)
			{
				Best = Index;
				BestDistance = Distance;
			}

			continue;
		}

		for (int32 Point = 1; Point < Curve.Points.Num(); ++Point)
		{
			const float Distance = LotfiPlotPrivate::DistanceToSegment(Local, ToLocal(Plot, Size, Curve.Points[Point - 1].X, Curve.Points[Point - 1].Y),
				ToLocal(Plot, Size, Curve.Points[Point].X, Curve.Points[Point].Y));
			if (Distance <= BestDistance)
			{
				Best = Index;
				BestDistance = Distance;
			}
		}
	}

	return Best;
}

TArray<double> SLotfiPlot::Ticks(double Minimum, double Maximum, int32 Target)
{
	TArray<double> Values;
	const double Span = Maximum - Minimum;
	if (!(Span > 0.0) || !FMath::IsFinite(Span))
	{
		return Values;
	}

	const double Raw = Span / FMath::Max(1, Target);
	const double Power = FMath::Pow(10.0, FMath::FloorToDouble(FMath::LogX(10.0, Raw)));
	const double Fraction = Raw / Power;
	const double Step = (Fraction <= 1.0 ? 1.0 : Fraction <= 2.0 ? 2.0 : Fraction <= 5.0 ? 5.0 : 10.0) * Power;
	const double First = FMath::CeilToDouble(Minimum / Step);
	for (double K = First; K * Step <= Maximum + (Step * 1e-9) && Values.Num() < 100; K += 1.0)
	{
		// k * step, not a running sum: no accumulated rounding (0.1 + 0.2 ...).
		Values.Add(FMath::Abs(K * Step) < Step * 1e-9 ? 0.0 : K * Step);
	}

	return Values;
}

int32 SLotfiPlot::OnPaint(const FPaintArgs& Args, const FGeometry& AllottedGeometry, const FSlateRect& MyCullingRect, FSlateWindowElementList& OutDrawElements,
	int32 LayerId, const FWidgetStyle& InWidgetStyle, bool bParentEnabled) const
{
	using namespace LotfiPlotPrivate;
	const FLotfiPlotData Plot = Data.Get();
	const FVector2D Size = AllottedGeometry.GetLocalSize();
	const FPlotFrame Frame = FrameOf(Size);
	const LotfiEditorLook::FPlotPalette& Colors = LotfiEditorLook::Palette();
	const ESlateDrawEffect Effect = ShouldBeEnabled(bParentEnabled) ? ESlateDrawEffect::None : ESlateDrawEffect::DisabledEffect;
	const FPaintGeometry Paint = AllottedGeometry.ToPaintGeometry();
	const FSlateFontInfo TickFont = LotfiEditorLook::TickFont();
	const auto Local = [&Plot, &Size](double X, double Y) { return FVector2f(SLotfiPlot::ToLocal(Plot, Size, X, Y)); };

	// The aggregated set: a flat fill under its outline (custom vertices, two triangles per segment).
	if (Plot.Area.Num() >= 2 && FSlateApplication::IsInitialized())
	{
		const FSlateResourceHandle Resource = FSlateApplication::Get().GetRenderer()->GetResourceHandle(*FAppStyle::GetBrush("WhiteBrush"));
		const FSlateRenderTransform& Transform = AllottedGeometry.GetAccumulatedRenderTransform();
		const FColor Fill = Colors.Fill.ToFColor(true);
		TArray<FSlateVertex> Vertices;
		TArray<SlateIndex> Indices;
		for (int32 Index = 1; Index < Plot.Area.Num(); ++Index)
		{
			const FVector2f A = Local(Plot.Area[Index - 1].X, Plot.Area[Index - 1].Y);
			const FVector2f B = Local(Plot.Area[Index].X, Plot.Area[Index].Y);
			const SlateIndex Base = static_cast<SlateIndex>(Vertices.Num());
			Vertices.Add(FSlateVertex::Make<ESlateVertexRounding::Disabled>(Transform, FVector2f(A.X, Frame.Bottom), FVector2f::ZeroVector, Fill));
			Vertices.Add(FSlateVertex::Make<ESlateVertexRounding::Disabled>(Transform, A, FVector2f::ZeroVector, Fill));
			Vertices.Add(FSlateVertex::Make<ESlateVertexRounding::Disabled>(Transform, B, FVector2f::ZeroVector, Fill));
			Vertices.Add(FSlateVertex::Make<ESlateVertexRounding::Disabled>(Transform, FVector2f(B.X, Frame.Bottom), FVector2f::ZeroVector, Fill));
			Indices.Append({Base, static_cast<SlateIndex>(Base + 1), static_cast<SlateIndex>(Base + 2), Base, static_cast<SlateIndex>(Base + 2), static_cast<SlateIndex>(Base + 3)});
		}

		FSlateDrawElement::MakeCustomVerts(OutDrawElements, LayerId, Resource, Vertices, Indices, nullptr, 0, 0, Effect);
	}

	// Axes: left and bottom spines with outward ticks; x ticks on a 1-2-5 step, the range ends always labelled.
	const int32 AxisLayer = LayerId + 1;
	FSlateDrawElement::MakeLines(OutDrawElements, AxisLayer, Paint, TArray<FVector2f>{FVector2f(Frame.Left, Frame.Top), FVector2f(Frame.Left, Frame.Bottom), FVector2f(Frame.Right, Frame.Bottom)},
		Effect, Colors.Ink, true, LotfiEditorLook::AxisThickness);
	if (Plot.MaxX > Plot.MinX)
	{
		TArray<double> XTicks = Ticks(Plot.MinX, Plot.MaxX, LotfiEditorLook::TargetTickCount);
		TArray<TPair<double, FString>> Labels;
		Labels.Add({Plot.MinX, LotfiEditorUtilities::FormatShort(Plot.MinX)});
		Labels.Add({Plot.MaxX, LotfiEditorUtilities::FormatShort(Plot.MaxX)});
		for (const double Tick : XTicks)
		{
			Labels.Add({Tick, LotfiEditorUtilities::FormatShort(Tick)});
		}

		TArray<FVector2f> Spans;
		for (const TPair<double, FString>& Label : Labels)
		{
			const FVector2f At = Local(Label.Key, 0.0);
			const FVector2D TextSize = MeasureText(Label.Value, TickFont);
			const float TextLeft = FMath::Clamp(At.X - (static_cast<float>(TextSize.X) * 0.5f), 0.0f, static_cast<float>(Size.X - TextSize.X));
			const FVector2f Span(TextLeft - 4.0f, TextLeft + static_cast<float>(TextSize.X) + 4.0f);
			bool bOverlaps = false;
			for (const FVector2f& Other : Spans)
			{
				bOverlaps |= Span.X < Other.Y && Other.X < Span.Y;
			}

			if (bOverlaps)
			{
				continue;
			}

			Spans.Add(Span);
			FSlateDrawElement::MakeLines(OutDrawElements, AxisLayer, Paint, TArray<FVector2f>{FVector2f(At.X, Frame.Bottom), FVector2f(At.X, Frame.Bottom + LotfiEditorLook::TickLength)},
				Effect, Colors.Ink, true, LotfiEditorLook::AxisThickness);
			DrawText(OutDrawElements, AxisLayer, AllottedGeometry, Label.Value, FVector2D(TextLeft, Frame.Bottom + LotfiEditorLook::TickLength + 1.0f), TickFont, Colors.Soft, Effect);
		}

		for (const double Y : {0.0, 0.5 * Plot.MaxY, Plot.MaxY})
		{
			const FVector2f At = Local(Plot.MinX, Y);
			const FString Text = LotfiEditorUtilities::FormatShort(Y, 2);
			const FVector2D TextSize = MeasureText(Text, TickFont);
			FSlateDrawElement::MakeLines(OutDrawElements, AxisLayer, Paint, TArray<FVector2f>{FVector2f(Frame.Left - LotfiEditorLook::TickLength, At.Y), FVector2f(Frame.Left, At.Y)},
				Effect, Colors.Ink, true, LotfiEditorLook::AxisThickness);
			DrawText(OutDrawElements, AxisLayer, AllottedGeometry, Text,
				FVector2D(Frame.Left - LotfiEditorLook::TickLength - 3.0f - TextSize.X, At.Y - (TextSize.Y * 0.5)), TickFont, Colors.Soft, Effect);
		}
	}

	// The outline of the aggregated set, then the terms (the selected one last, on top).
	const int32 CurveLayer = LayerId + 2;
	if (Plot.Area.Num() >= 2)
	{
		TArray<FVector2f> Outline;
		for (const FVector2D& Point : Plot.Area)
		{
			Outline.Add(Local(Point.X, Point.Y));
		}

		FSlateDrawElement::MakeLines(OutDrawElements, CurveLayer, Paint, MoveTemp(Outline), Effect, Colors.Ink, true, LotfiEditorLook::CurveThickness);
	}

	for (int32 Pass = 0; Pass < 2; ++Pass)
	{
		for (const FLotfiPlotCurve& Curve : Plot.Curves)
		{
			if (Curve.bSelected != (Pass == 1) || Curve.Points.Num() == 0)
			{
				continue;
			}

			const FLinearColor Color = LotfiEditorLook::TermColor(Curve.Series);
			const float Thickness = Curve.bSelected ? LotfiEditorLook::SelectedCurveThickness : LotfiEditorLook::CurveThickness;
			TArray<FVector2f> Points;
			if (Curve.bSpike)
			{
				Points = {Local(Curve.Points[0].X, 0.0), Local(Curve.Points[0].X, Curve.Points[0].Y)};
			}
			else
			{
				for (const FVector2D& Point : Curve.Points)
				{
					Points.Add(Local(Point.X, Point.Y));
				}
			}

			if (LotfiEditorLook::IsTermDashed(Curve.Series))
			{
				FSlateDrawElement::MakeDashedLines(OutDrawElements, CurveLayer + Pass, Paint, MoveTemp(Points), Effect, Color, Thickness, LotfiEditorLook::DashLength);
			}
			else
			{
				FSlateDrawElement::MakeLines(OutDrawElements, CurveLayer + Pass, Paint, MoveTemp(Points), Effect, Color, true, Thickness);
			}
		}
	}

	// A crisp value: a vertical line with its value next to it.
	const int32 MarkerLayer = LayerId + 4;
	if (Plot.Marker.IsSet() && FMath::IsFinite(Plot.Marker.GetValue()) && Plot.MaxX > Plot.MinX)
	{
		const double X = FMath::Clamp(Plot.Marker.GetValue(), Plot.MinX, Plot.MaxX);
		const FVector2f Bottom = Local(X, 0.0);
		const FLinearColor Color = Plot.bMarkerIsResult ? Colors.Ink : Colors.Soft;
		FSlateDrawElement::MakeLines(OutDrawElements, MarkerLayer, Paint, TArray<FVector2f>{Bottom, FVector2f(Bottom.X, Frame.Top)}, Effect, Color, true,
			LotfiEditorLook::ValueLineThickness);
		if (!Plot.MarkerLabel.IsEmpty())
		{
			// Above the plot area, centred on the line where it fits: a label never overlaps the curves.
			const FVector2D TextSize = MeasureText(Plot.MarkerLabel, LotfiEditorLook::LabelFont());
			const double Left = FMath::Clamp(Bottom.X - (0.5 * TextSize.X), Frame.Left, FMath::Max(Frame.Left, Frame.Right - TextSize.X));
			DrawText(OutDrawElements, MarkerLayer, AllottedGeometry, Plot.MarkerLabel, FVector2D(Left, Frame.Top - TextSize.Y - 1.0), LotfiEditorLook::LabelFont(), Colors.Ink,
				Effect);
		}
	}

	// Drag handles of the selected term: squares in its colour with an ink outline.
	const int32 HandleLayer = LayerId + 5;
	const FSlateBrush* White = FAppStyle::GetBrush("WhiteBrush");
	for (int32 Index = 0; Index < Plot.Handles.Num(); ++Index)
	{
		const FVector2f At = Local(Plot.Handles[Index].x, Plot.Handles[Index].y);
		const float Half = (LotfiEditorLook::HandleSize * 0.5f) + (Index == HoveredHandle || (Dragged.IsSet() && Dragged->parameter == Plot.Handles[Index].parameter) ? 1.0f : 0.0f);
		FSlateDrawElement::MakeBox(OutDrawElements, HandleLayer, AllottedGeometry.ToPaintGeometry(FVector2f(2.0f * Half + 2.0f), FSlateLayoutTransform(At - FVector2f(Half + 1.0f))),
			White, Effect, Colors.Ink);
		FSlateDrawElement::MakeBox(OutDrawElements, HandleLayer + 1, AllottedGeometry.ToPaintGeometry(FVector2f(2.0f * Half), FSlateLayoutTransform(At - FVector2f(Half))), White,
			Effect, LotfiEditorLook::TermColor(Plot.HandleSeries));
	}

	if (!Plot.EmptyText.IsEmpty())
	{
		const FString Text = Plot.EmptyText.ToString();
		const FVector2D TextSize = MeasureText(Text, LotfiEditorLook::LabelFont());
		DrawText(OutDrawElements, HandleLayer, AllottedGeometry, Text,
			FVector2D(0.5 * (Frame.Left + Frame.Right - TextSize.X), 0.5 * (Frame.Top + Frame.Bottom - TextSize.Y)), LotfiEditorLook::LabelFont(), Colors.Soft, Effect);
	}

	return HandleLayer + 1;
}

FReply SLotfiPlot::OnMouseButtonDown(const FGeometry& MyGeometry, const FPointerEvent& MouseEvent)
{
	if (MouseEvent.GetEffectingButton() != EKeys::LeftMouseButton)
	{
		return FReply::Unhandled();
	}

	const FLotfiPlotData Plot = Data.Get();
	const FVector2D Size = MyGeometry.GetLocalSize();
	const FVector2D Local = MyGeometry.AbsoluteToLocal(MouseEvent.GetScreenSpacePosition());
	const int32 Handle = FindHandle(Plot, Size, Local);
	if (Handle != INDEX_NONE && OnHandleDrag.IsBound())
	{
		Dragged = Plot.Handles[Handle];
		GrabOffset = ToDataX(Plot, Size, Local.X) - Plot.Handles[Handle].x;
		OnHandleDrag.Execute(Dragged.GetValue(), Plot.Handles[Handle].x, false, ELotfiDragPhase::Begin);
		return FReply::Handled().CaptureMouse(SharedThis(this));
	}

	const int32 Curve = FindCurve(Plot, Size, Local);
	if (Curve != INDEX_NONE)
	{
		OnCurveClicked.ExecuteIfBound(Curve);
		return FReply::Handled();
	}

	return FReply::Unhandled();
}

FReply SLotfiPlot::OnMouseMove(const FGeometry& MyGeometry, const FPointerEvent& MouseEvent)
{
	const FLotfiPlotData Plot = Data.Get();
	const FVector2D Local = MyGeometry.AbsoluteToLocal(MouseEvent.GetScreenSpacePosition());
	// The drag ends on button up or when the capture is lost (OnMouseCaptureLost).
	if (Dragged.IsSet())
	{
		OnHandleDrag.ExecuteIfBound(Dragged.GetValue(), ToDataX(Plot, MyGeometry.GetLocalSize(), Local.X) - GrabOffset, MouseEvent.IsControlDown(), ELotfiDragPhase::Update);
		return FReply::Handled();
	}

	HoveredHandle = FindHandle(Plot, MyGeometry.GetLocalSize(), Local);
	return FReply::Unhandled();
}

FReply SLotfiPlot::OnMouseButtonUp(const FGeometry& MyGeometry, const FPointerEvent& MouseEvent)
{
	if (MouseEvent.GetEffectingButton() == EKeys::LeftMouseButton && Dragged.IsSet())
	{
		const lotfi::term_handle Handle = Dragged.GetValue();
		Dragged.Reset();
		OnHandleDrag.ExecuteIfBound(Handle, Handle.x, false, ELotfiDragPhase::End);
		return FReply::Handled().ReleaseMouseCapture();
	}

	return FReply::Unhandled();
}

void SLotfiPlot::OnMouseCaptureLost(const FCaptureLostEvent& CaptureLostEvent)
{
	if (Dragged.IsSet())
	{
		const lotfi::term_handle Handle = Dragged.GetValue();
		Dragged.Reset();
		OnHandleDrag.ExecuteIfBound(Handle, Handle.x, false, ELotfiDragPhase::End);
	}
}

void SLotfiPlot::OnMouseLeave(const FPointerEvent& MouseEvent)
{
	HoveredHandle = INDEX_NONE;
}

FCursorReply SLotfiPlot::OnCursorQuery(const FGeometry& MyGeometry, const FPointerEvent& CursorEvent) const
{
	return Dragged.IsSet() || HoveredHandle != INDEX_NONE ? FCursorReply::Cursor(EMouseCursor::ResizeLeftRight) : FCursorReply::Unhandled();
}
