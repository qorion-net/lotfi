// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi

#include "DemoHud.h"

#include "CanvasItem.h"
#include "CanvasTypes.h"
#include "DemoAgent.h"
#include "DemoGameMode.h"
#include "DemoLook.h"
#include "Engine/Canvas.h"
#include "Engine/Engine.h"
#include "Engine/Font.h"
#include "GameFramework/PlayerController.h"
#include "Kismet/GameplayStatics.h"
#include "LotfiBrainComponent.h"
#include "NpcSimulation.h"
#include "GlobalRenderResources.h"

namespace DemoHudPrivate
{
using namespace LotfiDemoLook;

enum class EAlign : uint8
{
	Left,
	Center,
	Right,
};

/** A canvas text item that can measure itself (FCanvasTextItem keeps GetTextSize protected). */
struct FMeasuredText : FCanvasTextItem
{
	using FCanvasTextItem::FCanvasTextItem;
	using FCanvasTextItem::GetTextSize;
};

/** Draws in the coordinates of a 1280 x 720 frame; everything is scaled to the canvas. */
class FPainter
{
public:
	explicit FPainter(UCanvas& InCanvas)
		: Canvas(InCanvas)
		, Scale(InCanvas.ClipY / ReferenceHeight)
		, Font(GEngine != nullptr ? GEngine->GetMediumFont() : nullptr)
	{
	}

	/** The frame width in reference pixels. */
	float Width() const { return Canvas.ClipX / Scale; }

	/** Canvas pixels per reference pixel. */
	float GetScale() const { return Scale; }

	void Rect(const FVector2D& Position, const FVector2D& Size, const FColor& Color) const
	{
		FCanvasTileItem Tile(Position * Scale, Size * Scale, FLinearColor(Color));
		Tile.BlendMode = SE_BLEND_Opaque;
		Canvas.DrawItem(Tile);
	}

	void Line(const FVector2D& A, const FVector2D& B, const FColor& Color, float Thickness) const
	{
		FCanvasLineItem Item(A * Scale, B * Scale);
		Item.SetColor(FLinearColor(Color));
		Item.LineThickness = Thickness * Scale;
		Canvas.DrawItem(Item);
	}

	/** A filled disc (a fan of triangles). */
	void Disc(const FVector2D& Center, float Radius, const FColor& Color) const
	{
		constexpr int32 Segments = 16;
		TArray<FCanvasUVTri> Triangles;
		for (int32 Index = 0; Index < Segments; ++Index)
		{
			const double A0 = 2.0 * UE_DOUBLE_PI * Index / Segments;
			const double A1 = 2.0 * UE_DOUBLE_PI * (Index + 1) / Segments;
			Triangles.Add(Triangle(Center, Center + (FVector2D(FMath::Cos(A0), FMath::Sin(A0)) * Radius), Center + (FVector2D(FMath::Cos(A1), FMath::Sin(A1)) * Radius), Color));
		}

		DrawTriangles(Triangles);
	}

	/** A polyline with round joins, so that thick segments meet without notches. */
	void Polyline(const TArray<FVector2D>& Points, const FColor& Color, float Thickness) const
	{
		for (int32 Index = 1; Index < Points.Num(); ++Index)
		{
			Line(Points[Index - 1], Points[Index], Color, Thickness);
		}

		for (int32 Index = 1; Index + 1 < Points.Num(); ++Index)
		{
			Disc(Points[Index], 0.5f * Thickness, Color);
		}
	}

	/** Fills the area between a polyline (x ascending) and a horizontal base line. */
	void FillUnder(const TArray<FVector2D>& Points, float BaseY, const FColor& Color) const
	{
		TArray<FCanvasUVTri> Triangles;
		for (int32 Index = 1; Index < Points.Num(); ++Index)
		{
			const FVector2D& A = Points[Index - 1];
			const FVector2D& B = Points[Index];
			Triangles.Add(Triangle(FVector2D(A.X, BaseY), A, B, Color));
			Triangles.Add(Triangle(FVector2D(A.X, BaseY), B, FVector2D(B.X, BaseY), Color));
		}

		DrawTriangles(Triangles);
	}

	FVector2D TextSize(const FString& Text, int32 Points, bool bBold = false) const
	{
		const FMeasuredText Item(FVector2D::ZeroVector, FText::FromString(Text), FontInfo(Points, bBold), FLinearColor::Black);
		return Item.GetTextSize(Canvas.GetDPIScale()) / Scale;
	}

	/** Draws text whose top edge is at Position.Y, aligned on Position.X. */
	void Text(const FVector2D& Position, const FString& Text, int32 Points, const FColor& Color, EAlign Align = EAlign::Left, bool bBold = false) const
	{
		const float TextWidth = TextSize(Text, Points, bBold).X;
		const float X = Align == EAlign::Left ? Position.X : Align == EAlign::Center ? Position.X - (0.5f * TextWidth) : Position.X - TextWidth;
		FCanvasTextItem Item(FVector2D(X, Position.Y) * Scale, FText::FromString(Text), FontInfo(Points, bBold), FLinearColor(Color));
		Canvas.DrawItem(Item);
	}

	/** Text in a scene: first the backdrop (SceneLabelBackdrop over the letters and a margin around them), then the text. */
	void SceneText(const FVector2D& Position, const FString& String, int32 Points, const FColor& Color, EAlign Align) const
	{
		const FVector2D Size = TextSize(String, Points);
		const double X = Align == EAlign::Left ? Position.X : Align == EAlign::Center ? Position.X - (0.5 * Size.X) : Position.X - Size.X;
		const double Margin = SceneLabelBackdropMargin;
		const double Top = Position.Y + (SceneLabelInkTop * Size.Y) - Margin;
		const double Bottom = Position.Y + (SceneLabelInkBottom * Size.Y) + Margin;
		Rect(FVector2D(X - Margin, Top), FVector2D(Size.X + (2.0 * Margin), Bottom - Top), SceneLabelBackdrop);
		Text(Position, String, Points, Color, Align);
	}

private:
	FSlateFontInfo FontInfo(int32 Points, bool bBold) const
	{
		return FSlateFontInfo(Font, static_cast<float>(Points) * Scale, bBold ? FName(TEXT("Bold")) : FName(TEXT("Regular")));
	}

	static FCanvasUVTri Triangle(const FVector2D& A, const FVector2D& B, const FVector2D& C, const FColor& Color)
	{
		FCanvasUVTri Result;
		Result.V0_Pos = A;
		Result.V1_Pos = B;
		Result.V2_Pos = C;
		Result.V0_Color = Result.V1_Color = Result.V2_Color = FLinearColor(Color);
		return Result;
	}

	void DrawTriangles(TArray<FCanvasUVTri>& Triangles) const
	{
		for (FCanvasUVTri& Item : Triangles)
		{
			Item.V0_Pos *= Scale;
			Item.V1_Pos *= Scale;
			Item.V2_Pos *= Scale;
		}

		FCanvasTriangleItem Item(Triangles, GWhiteTexture);
		Item.BlendMode = SE_BLEND_Opaque;
		Canvas.DrawItem(Item);
	}

	UCanvas& Canvas;
	float Scale;
	const UFont* Font;
};

/** A plot area: x maps [Minimum, Maximum] onto [Left, Right], y maps [0, 1] onto [Bottom, Top]. */
struct FPlot
{
	float Left = 0.0f;
	float Top = 0.0f;
	float Right = 0.0f;
	float Bottom = 0.0f;
	double Minimum = 0.0;
	double Maximum = 1.0;

	FVector2D Map(double X, double Y) const
	{
		const double U = (X - Minimum) / (Maximum - Minimum);
		return FVector2D(Left + (U * (Right - Left)), Bottom - (Y * (Bottom - Top)));
	}

	TArray<FVector2D> Curve(const TArray<double>& Xs, const TArray<double>& Ys) const
	{
		TArray<FVector2D> Points;
		for (int32 Index = 0; Index < Xs.Num() && Index < Ys.Num(); ++Index)
		{
			Points.Add(Map(Xs[Index], Ys[Index]));
		}

		return Points;
	}
};

FString Number(double Value, int32 Decimals)
{
	return FMath::IsNaN(Value) ? FString(TEXT("NaN")) : FString::Printf(TEXT("%.*f"), Decimals, Value);
}

/** Axes on the left and bottom only, ticks pointing out, tick labels in the soft grey. */
void DrawAxes(const FPainter& Paint, const FPlot& Plot, const TArray<double>& XTicks, bool bYLabels)
{
	Paint.Line(FVector2D(Plot.Left, Plot.Top), FVector2D(Plot.Left, Plot.Bottom), Ink, LineWidth);
	Paint.Line(FVector2D(Plot.Left - (0.5f * LineWidth), Plot.Bottom), FVector2D(Plot.Right, Plot.Bottom), Ink, LineWidth);
	for (const double Tick : XTicks)
	{
		const FVector2D At = Plot.Map(Tick, 0.0);
		Paint.Line(At, At + FVector2D(0.0, 5.0), Ink, LineWidth);
		Paint.Text(At + FVector2D(0.0, 6.0), Number(Tick, 0), SmallFontPoints, Soft, EAlign::Center);
	}

	if (bYLabels)
	{
		for (const double Tick : {0.0, 1.0})
		{
			const FVector2D At = Plot.Map(Plot.Minimum, Tick);
			Paint.Line(At, At - FVector2D(5.0, 0.0), Ink, LineWidth);
			Paint.Text(At - FVector2D(8.0, 11.0), Number(Tick, 0), SmallFontPoints, Soft, EAlign::Right);
		}
	}
}

/** One input: name and value, the terms as curves with the value marked, and the degree of every term. */
void DrawInput(const FPainter& Paint, float Left, float Right, float Top, const FLotfiVariable& Variable, const FLotfiInputExplanation& Input)
{
	FPlot Plot;
	Plot.Left = Left + 22.0f;
	Plot.Right = Left + 290.0f;
	Plot.Top = Top + 28.0f;
	Plot.Bottom = Top + 72.0f;
	Plot.Minimum = Variable.Minimum;
	Plot.Maximum = Variable.Maximum;
	Paint.Text(FVector2D(Left, Top), Variable.Name.ToString(), LabelFontPoints, Ink);
	Paint.Text(FVector2D(Plot.Right, Top), Number(Input.Value, 1), LabelFontPoints, Ink, EAlign::Right);
	for (int32 Term = 0; Term < Variable.Terms.Num(); ++Term)
	{
		Paint.Polyline(Plot.Curve(Variable.Terms[Term].CurveX, Variable.Terms[Term].CurveY), TermColors[Term % UE_ARRAY_COUNT(TermColors)], LineWidth);
	}

	const FVector2D Base = Plot.Map(Input.Value, 0.0);
	Paint.Line(Base, Plot.Map(Input.Value, 1.0), Ink, LineWidth);
	DrawAxes(Paint, Plot, {Variable.Minimum, Variable.Maximum}, true);
	for (int32 Term = 0; Term < Variable.Terms.Num() && Term < Input.Degrees.Num(); ++Term)
	{
		const FColor& Color = TermColors[Term % UE_ARRAY_COUNT(TermColors)];
		if (Input.Degrees[Term] > 0.0)
		{
			Paint.Disc(Plot.Map(Input.Value, Input.Degrees[Term]), 4.5f, Color);
		}

		// The degrees as a small table: a line in the term's colour, the term name and its degree, all text in ink.
		const float RowTop = Top + 22.0f + (22.0f * Term);
		const float Middle = RowTop + 11.0f;
		Paint.Line(FVector2D(Plot.Right + 26.0f, Middle), FVector2D(Plot.Right + 42.0f, Middle), Color, 3.0f);
		Paint.Text(FVector2D(Plot.Right + 48.0f, RowTop), Variable.Terms[Term].Name.ToString(), SmallFontPoints, Ink);
		Paint.Text(FVector2D(Right, RowTop), Number(Input.Degrees[Term], 2), SmallFontPoints, Ink, EAlign::Right);
	}
}


/**
 * The aggregated set of an output with its exactly computed centroid, over its terms. Three rows, RowPadding apart: the
 * name with the legend, the centroid's label, the plot. Returns the height used, padding below included.
 */
float DrawOutput(const FPainter& Paint, float Left, float Right, float Top, const FLotfiVariable& Variable, const FLotfiOutputExplanation& Output)
{
	const FString Name = Variable.Name.ToString();
	const FString Label = FString::Printf(TEXT("%s %s"), Output.bIsDefault ? TEXT("default") : TEXT("centroid"), *Number(Output.Value, 2));
	const float NameHeight = Paint.TextSize(Name, LabelFontPoints).Y;
	const FVector2D LabelSize = Paint.TextSize(Label, SmallFontPoints);
	const float LabelTop = Top + NameHeight + RowPadding;

	FPlot Plot;
	Plot.Left = Left + 22.0f;
	Plot.Right = Right - 10.0f;
	Plot.Top = LabelTop + LabelSize.Y + RowPadding;
	Plot.Bottom = Plot.Top + OutputPlotHeight;
	Plot.Minimum = Variable.Minimum;
	Plot.Maximum = Variable.Maximum;
	Paint.Text(FVector2D(Left, Top), Name, LabelFontPoints, Ink);

	// Legend: a line in each term's colour followed by the term name in ink, right-aligned on the name's row.
	float LegendX = Right;
	for (int32 Term = Variable.Terms.Num() - 1; Term >= 0; --Term)
	{
		const FString TermName = Variable.Terms[Term].Name.ToString();
		const FVector2D Size = Paint.TextSize(TermName, SmallFontPoints);
		LegendX -= Size.X;
		const float TextTop = Top + 0.5f * (NameHeight - Size.Y);
		Paint.Text(FVector2D(LegendX, TextTop), TermName, SmallFontPoints, Ink);
		Paint.Line(FVector2D(LegendX - 22.0f, TextTop + 0.5f * Size.Y), FVector2D(LegendX - 6.0f, TextTop + 0.5f * Size.Y), TermColors[Term % UE_ARRAY_COUNT(TermColors)], 3.0f);
		LegendX -= 40.0f;
	}

	const TArray<FVector2D> Set = Plot.Curve(Output.SetX, Output.SetY);
	if (Set.Num() > 1)
	{
		Paint.FillUnder(Set, Plot.Bottom, Fill);
	}

	for (int32 Term = 0; Term < Variable.Terms.Num(); ++Term)
	{
		Paint.Polyline(Plot.Curve(Variable.Terms[Term].CurveX, Variable.Terms[Term].CurveY), TermColors[Term % UE_ARRAY_COUNT(TermColors)], LineWidth);
	}

	if (Set.Num() > 1)
	{
		Paint.Polyline(Set, Ink, LineWidth + 1.0f);
	}

	DrawAxes(Paint, Plot, {Variable.Minimum, 0.5 * (Variable.Minimum + Variable.Maximum), Variable.Maximum}, true);

	// The crisp result: a vertical ink line from the axis up to the middle of the label row. The label stands beside the
	// line's top on its own row, 8 px from it: right of the line, or left of it near the end of the range.
	const FVector2D Base = Plot.Map(Output.Value, 0.0);
	Paint.Line(Base, FVector2D(Base.X, LabelTop + 0.5f * LabelSize.Y), Ink, LineWidth);
	const bool bRight = Base.X + 8.0f + LabelSize.X <= Right;
	Paint.Text(FVector2D(bRight ? Base.X + 8.0f : Base.X - 8.0f, LabelTop), Label, SmallFontPoints, Ink, bRight ? EAlign::Left : EAlign::Right);

	// Below the plot: the tick labels (DrawAxes puts them 6 px under the axis), then the padding.
	return Plot.Bottom + 6.0f + Paint.TextSize(TEXT("0"), SmallFontPoints).Y + RowPadding - Top;
}

/** A rule as a short line: "if health is hurt and threat is weak then aggression is attack" becomes "health is hurt and threat is weak -> attack". */
FString ShortRule(const FString& Text, const FString& Conclusion, bool bDropIs)
{
	FString Antecedent = Text;
	if (Antecedent.StartsWith(TEXT("if "), ESearchCase::IgnoreCase))
	{
		Antecedent.RightChopInline(3);
	}

	int32 Then = Antecedent.Find(TEXT(" then "), ESearchCase::IgnoreCase);
	if (Then != INDEX_NONE)
	{
		Antecedent.LeftInline(Then);
	}

	if (bDropIs)
	{
		Antecedent.ReplaceInline(TEXT(" is "), TEXT(" "), ESearchCase::IgnoreCase);
	}

	return Antecedent + TEXT(" → ") + Conclusion;
}

/** The rules that conclude an output and fired the most, each with a bar of its activation. */
void DrawRules(const FPainter& Paint, float Left, float Right, float Top, const FLotfiExplanation& Explanation, int32 OutputIndex, const FLotfiVariable& Output)
{
	struct FFired
	{
		int32 Rule;
		int32 Term;
		double Activation;
	};

	TArray<FFired> Fired;
	for (int32 Rule = 0; Rule < Explanation.Rules.Num(); ++Rule)
	{
		const FLotfiRuleExplanation& Explained = Explanation.Rules[Rule];
		for (const FLotfiConsequent& Consequent : Explained.Consequents)
		{
			if (Consequent.Output == OutputIndex && Explained.Activation >= RuleActivationThreshold)
			{
				Fired.Add({Rule, Consequent.Term, Explained.Activation});
			}
		}
	}

	Fired.StableSort([](const FFired& A, const FFired& B) { return A.Activation > B.Activation; });

	// Each rule: its text on one line (with "is" dropped only if the full text does not fit), below it a bar of its
	// activation in the colour of the term it concludes, and the activation's value at the bar's end.
	const float NumberWidth = Paint.TextSize(TEXT("0.00"), SmallFontPoints).X + 12.0f;
	for (int32 Index = 0; Index < Fired.Num() && Index < MaxRulesShown; ++Index)
	{
		const FFired& Item = Fired[Index];
		const float RowTop = Top + (RuleRowHeight * Index);
		const FString Conclusion = Output.Terms.IsValidIndex(Item.Term) ? Output.Terms[Item.Term].Name.ToString() : FString();
		FString Line = ShortRule(Explanation.Rules[Item.Rule].Text, Conclusion, false);
		if (Paint.TextSize(Line, SmallFontPoints).X > Right - Left)
		{
			Line = ShortRule(Explanation.Rules[Item.Rule].Text, Conclusion, true);
		}

		Paint.Text(FVector2D(Left, RowTop), Line, SmallFontPoints, Ink);
		const float BarTop = RowTop + 30.0f;
		const float BarWidth = Right - Left - NumberWidth;
		Paint.Rect(FVector2D(Left, BarTop), FVector2D(BarWidth, 6.0f), Grid);
		Paint.Rect(FVector2D(Left, BarTop), FVector2D(BarWidth * FMath::Clamp(Item.Activation, 0.0, 1.0), 6.0f), TermColors[Item.Term % UE_ARRAY_COUNT(TermColors)]);
		Paint.Text(FVector2D(Right, BarTop - 9.0f), Number(Item.Activation, 2), SmallFontPoints, Ink, EAlign::Right);
	}
}


/** An axis-aligned rectangle on the screen (reference pixels). */
struct FScreenBox
{
	float MinX = 0.0f;
	float MinY = 0.0f;
	float MaxX = 0.0f;
	float MaxY = 0.0f;

	bool Intersects(const FScreenBox& Other, float Clearance) const
	{
		return MinX - Clearance < Other.MaxX && Other.MinX - Clearance < MaxX && MinY - Clearance < Other.MaxY && Other.MinY - Clearance < MaxY;
	}

	bool Inside(const FScreenBox& Area) const
	{
		return MinX >= Area.MinX && MaxX <= Area.MaxX && MinY >= Area.MinY && MaxY <= Area.MaxY;
	}

	/** Whether the segment from A to B passes within Clearance of the box (Liang-Barsky clipping). */
	bool Crosses(const FVector2D& A, const FVector2D& B, float Clearance) const
	{
		const double Delta[] = {-(B.X - A.X), B.X - A.X, -(B.Y - A.Y), B.Y - A.Y};
		const double Room[] = {A.X - (MinX - Clearance), (MaxX + Clearance) - A.X, A.Y - (MinY - Clearance), (MaxY + Clearance) - A.Y};
		double Enter = 0.0;
		double Leave = 1.0;
		for (int32 Side = 0; Side < 4; ++Side)
		{
			if (Delta[Side] == 0.0)
			{
				if (Room[Side] < 0.0)
				{
					return false;
				}

				continue;
			}

			const double At = Room[Side] / Delta[Side];
			if (Delta[Side] < 0.0)
			{
				Enter = FMath::Max(Enter, At);
			}
			else
			{
				Leave = FMath::Min(Leave, At);
			}
		}

		return Enter <= Leave;
	}

	/** A text box of the given size centred horizontally on X with its bottom at Bottom. */
	static FScreenBox Above(float X, float Bottom, const FVector2D& Size)
	{
		const float Width = static_cast<float>(Size.X);
		const float Height = static_cast<float>(Size.Y);
		return {X - (0.5f * Width), Bottom - Height, X + (0.5f * Width), Bottom};
	}
};

/** One agent on the screen: the box around its body and nose, and its label. */
struct FAgentOnScreen
{
	FScreenBox Body;
	FString Label;
	FVector2D LabelSize = FVector2D::ZeroVector;
	FScreenBox LabelBox;
};

/**
 * Labels in the scene. Each agent's name ("NPC" with its behaviour and aggression, "opponent") above it, or, when the
 * labels would overlap each other or an agent, placed by the deterministic fallbacks below. The distance-zone names lie
 * on the ground between the opponent's rings, along the direction that keeps the most of them whole in view and clear
 * of the agents, their labels and the trails. Every label is drawn over a backdrop in the ground's colour.
 */
void DrawSceneLabels(const FPainter& Paint, float SceneRight, const ALotfiDemoGameMode& Mode, APlayerController* Player, double Aggression)
{
	if (Player == nullptr || Mode.GetSimulation() == nullptr)
	{
		return;
	}

	const auto Project = [Player, &Paint](const FVector& World, FVector2D& OutScreen)
	{
		FVector2D Screen;
		if (!UGameplayStatics::ProjectWorldToScreen(Player, World, Screen, false))
		{
			return false;
		}

		OutScreen = Screen / Paint.GetScale();
		return true;
	};

	const FScreenBox Scene{0.0f, 0.0f, SceneRight, ReferenceHeight};
	const FScreenBox LabelArea{8.0f, 4.0f, SceneRight - 8.0f, ReferenceHeight - 4.0f};
	const FNpcBrainSimulation& Simulation = *Mode.GetSimulation();
	const FVector2D NpcAt(Simulation.GetNpc().Position.X, Simulation.GetNpc().Position.Y);
	const FVector2D OpponentAt(Simulation.GetOpponent().Position.X, Simulation.GetOpponent().Position.Y);

	// The screen box of an agent: the projections of a circle around its body and nose, at the ground and at its top.
	const auto Describe = [&Project](const FVector2D& At, const FString& Label, const FPainter& Painter, FAgentOnScreen& Out)
	{
		const double Reach = AgentRadius + NoseLength;
		Out.Body = {TNumericLimits<float>::Max(), TNumericLimits<float>::Max(), TNumericLimits<float>::Lowest(), TNumericLimits<float>::Lowest()};
		for (const double Height : {0.0, AgentHeight})
		{
			for (int32 Point = 0; Point < 8; ++Point)
			{
				const double Angle = UE_DOUBLE_PI * Point / 4.0;
				FVector2D Screen;
				if (!Project(ALotfiDemoAgent::ToWorld(At + (FVector2D(FMath::Cos(Angle), FMath::Sin(Angle)) * Reach), Height), Screen))
				{
					return false;
				}

				Out.Body.MinX = FMath::Min(Out.Body.MinX, static_cast<float>(Screen.X));
				Out.Body.MinY = FMath::Min(Out.Body.MinY, static_cast<float>(Screen.Y));
				Out.Body.MaxX = FMath::Max(Out.Body.MaxX, static_cast<float>(Screen.X));
				Out.Body.MaxY = FMath::Max(Out.Body.MaxY, static_cast<float>(Screen.Y));
			}
		}

		Out.Label = Label;
		Out.LabelSize = Painter.TextSize(Label, SceneLabelFontPoints);
		return true;
	};

	FAgentOnScreen Npc;
	FAgentOnScreen Opponent;
	const FString NpcLabel = FString::Printf(TEXT("NPC · %s %s"), ALotfiDemoGameMode::DescribeBehaviour(Aggression), *Number(Aggression, 1));
	if (!Describe(NpcAt, NpcLabel, Paint, Npc) || !Describe(OpponentAt, TEXT("opponent"), Paint, Opponent))
	{
		return;
	}

	const auto Centre = [](const FScreenBox& Box) { return 0.5f * (Box.MinX + Box.MaxX); };
	const auto Clamp = [&LabelArea](FScreenBox& Box)
	{
		const float Shift = Box.MinX < LabelArea.MinX ? LabelArea.MinX - Box.MinX : Box.MaxX > LabelArea.MaxX ? LabelArea.MaxX - Box.MaxX : 0.0f;
		Box.MinX += Shift;
		Box.MaxX += Shift;
	};

	// Three placements, tried in order; the first without overlaps (labels with each other or with an agent) wins:
	// 1. each label above its own agent;
	// 2. the higher agent's label above it, the lower agent's label below its feet;
	// 3. both above the higher agent, on two lines (the NPC's nearer), each centred over its own agent - nothing can overlap.
	const auto Overlaps = [&Npc, &Opponent, &LabelArea]()
	{
		return Npc.LabelBox.Intersects(Opponent.LabelBox, SceneLabelClearance) || Npc.LabelBox.Intersects(Opponent.Body, SceneLabelClearance)
			|| Opponent.LabelBox.Intersects(Npc.Body, SceneLabelClearance) || !Npc.LabelBox.Inside(LabelArea) || !Opponent.LabelBox.Inside(LabelArea);
	};

	const auto AboveOwnAgent = [&](FAgentOnScreen& Agent)
	{
		Agent.LabelBox = FScreenBox::Above(Centre(Agent.Body), Agent.Body.MinY - SceneLabelGap, Agent.LabelSize);
		Clamp(Agent.LabelBox);
	};

	AboveOwnAgent(Npc);
	AboveOwnAgent(Opponent);
	if (Overlaps())
	{
		FAgentOnScreen& Lower = Npc.Body.MinY > Opponent.Body.MinY ? Npc : Opponent;
		Lower.LabelBox = FScreenBox::Above(Centre(Lower.Body), Lower.Body.MaxY + SceneLabelGap + static_cast<float>(Lower.LabelSize.Y), Lower.LabelSize);
		Clamp(Lower.LabelBox);
	}

	if (Overlaps())
	{
		const float Bottom = FMath::Min(Npc.Body.MinY, Opponent.Body.MinY) - SceneLabelGap;
		Npc.LabelBox = FScreenBox::Above(Centre(Npc.Body), Bottom, Npc.LabelSize);
		Opponent.LabelBox = FScreenBox::Above(Centre(Opponent.Body), Bottom - static_cast<float>(Npc.LabelSize.Y) - SceneLabelSpacing, Opponent.LabelSize);
		Clamp(Npc.LabelBox);
		Clamp(Opponent.LabelBox);
	}

	for (const FAgentOnScreen* Agent : {&Npc, &Opponent})
	{
		if (Agent->LabelBox.Intersects(Scene, 0.0f))
		{
			Paint.SceneText(FVector2D(Centre(Agent->LabelBox), Agent->LabelBox.MinY), Agent->Label, SceneLabelFontPoints, Ink, EAlign::Center);
		}
	}

	// The distance zones.
	const TArray<double>& Boundaries = Mode.GetDistanceBoundaries();
	const FLotfiVariable* Distance = Mode.GetInputVariables().FindByPredicate([](const FLotfiVariable& Variable) { return Variable.Name == FName(TEXT("distance")); });
	if (Distance == nullptr || Boundaries.Num() + 1 != Distance->Terms.Num())
	{
		return;
	}

	const FScreenBox Obstacles[] = {Npc.Body, Opponent.Body, Npc.LabelBox, Opponent.LabelBox};
	const FScreenBox ZoneLabelArea{ZoneLabelEdgeMargin, ZoneLabelEdgeMargin, SceneRight - ZoneLabelEdgeMargin, ReferenceHeight - ZoneLabelEdgeMargin};

	// The trails on the screen, as the agents drew them (a few millimetres above the ground: projected on it).
	TArray<TArray<FVector2D>> Trails;
	for (const ALotfiDemoAgent* Agent : {Mode.GetNpc(), Mode.GetOpponent()})
	{
		if (Agent == nullptr)
		{
			continue;
		}

		TArray<FVector2D>& Trail = Trails.AddDefaulted_GetRef();
		for (const FVector2D& Point : Agent->GetTrail())
		{
			FVector2D Screen;
			if (Project(ALotfiDemoAgent::ToWorld(Point), Screen))
			{
				Trail.Add(Screen);
			}
		}
	}

	const auto Place = [&](const FVector2D& Direction, int32 Zone, FScreenBox& OutBox)
	{
		const double Inner = Zone == 0 ? 0.0 : Boundaries[Zone - 1];
		const double Radius = Zone == 0 ? InnerZoneLabelFraction * Boundaries[0] : Zone < Boundaries.Num() ? 0.5 * (Inner + Boundaries[Zone]) : Inner + 1.4;
		FVector2D Screen;
		if (!Project(ALotfiDemoAgent::ToWorld(OpponentAt + (Direction * Radius)), Screen))
		{
			return false;
		}

		const FVector2D Size = Paint.TextSize(Distance->Terms[Zone].Name.ToString(), ZoneLabelFontPoints);
		OutBox = FScreenBox::Above(static_cast<float>(Screen.X), static_cast<float>(Screen.Y) + (0.5f * Size.Y), Size);
		if (!OutBox.Inside(ZoneLabelArea))
		{
			return false;
		}

		for (const FScreenBox& Obstacle : Obstacles)
		{
			if (OutBox.Intersects(Obstacle, SceneLabelClearance))
			{
				return false;
			}
		}

		for (const TArray<FVector2D>& Trail : Trails)
		{
			for (int32 Index = 1; Index < Trail.Num(); ++Index)
			{
				if (OutBox.Crosses(Trail[Index - 1], Trail[Index], SceneLabelClearance))
				{
					return false;
				}
			}
		}

		return true;
	};

	// Directions from the opponent, starting away from the NPC and turning alternately left and right by 15 degrees. In
	// each direction the names are placed from the innermost outwards until one does not fit; the first direction that
	// places the most names wins. A name that fits in no direction (usually "far": the frame crops the outer ring) is
	// not drawn, so no name is ever cut by the frame's edge.
	const FVector2D Away = (OpponentAt - NpcAt).Size() > 0.5 ? (OpponentAt - NpcAt).GetSafeNormal() : FVector2D(0.0, -1.0);
	const int32 Zones = Distance->Terms.Num();
	TArray<FScreenBox> Best;
	for (int32 Step = 0; Step < 24 && Best.Num() < Zones; ++Step)
	{
		const double Turn = 15.0 * ((Step + 1) / 2) * (Step % 2 == 0 ? 1.0 : -1.0);
		const FVector2D Direction = Away.GetRotated(Turn);
		TArray<FScreenBox> Placed;
		FScreenBox Box;
		while (Placed.Num() < Zones && Place(Direction, Placed.Num(), Box))
		{
			Placed.Add(Box);
		}

		if (Placed.Num() > Best.Num())
		{
			Best = MoveTemp(Placed);
		}
	}

	for (int32 Zone = 0; Zone < Best.Num(); ++Zone)
	{
		Paint.SceneText(FVector2D(Centre(Best[Zone]), Best[Zone].MinY), Distance->Terms[Zone].Name.ToString(), ZoneLabelFontPoints, Soft, EAlign::Center);
	}
}
}

void DemoHud::Draw(UCanvas& Canvas, const ALotfiDemoGameMode& Mode, APlayerController* Player)
{
	using namespace DemoHudPrivate;
	const FPainter Paint(Canvas);
	const float SceneRight = Paint.Width() * SceneWidthFraction;
	Paint.Rect(FVector2D(SceneRight, 0.0), FVector2D(Paint.Width() - SceneRight, ReferenceHeight), PanelBackground);
	const float Left = SceneRight + PanelMargin;
	const float Right = Paint.Width() - PanelMargin;
	if (!Mode.GetProblem().IsEmpty())
	{
		Paint.Text(FVector2D(Left, PanelMargin), Mode.GetProblem().Left(40), SmallFontPoints, Ink);
		return;
	}

	ULotfiBrainComponent* Brain = Mode.GetBrain();
	FLotfiExplanation Explanation;
	if (Brain == nullptr || !Brain->Explain(Explanation))
	{
		return;
	}

	// From the top: the inputs, then the aggression block and its rules. From the bottom, with the same margin as at the
	// top: urgency (and any further output) as a number.
	const TArray<FLotfiVariable>& Inputs = Mode.GetInputVariables();
	const TArray<FLotfiVariable>& Outputs = Mode.GetOutputVariables();
	float Top = PanelMargin;
	for (int32 Index = 0; Index < Inputs.Num() && Index < Explanation.Inputs.Num(); ++Index)
	{
		DrawInput(Paint, Left, Right, Top, Inputs[Index], Explanation.Inputs[Index]);
		Top += InputRowHeight;
	}

	double Aggression = 0.0;
	float Bottom = ReferenceHeight - PanelMargin;
	for (int32 Index = Outputs.Num() - 1; Index >= 0; --Index)
	{
		if (!Explanation.Outputs.IsValidIndex(Index))
		{
			continue;
		}

		const FLotfiOutputExplanation& Output = Explanation.Outputs[Index];
		if (Index == 0)
		{
			Aggression = Output.Value;
			Top += DrawOutput(Paint, Left, Right, Top, Outputs[Index], Output);
			DrawRules(Paint, Left, Right, Top, Explanation, Index, Outputs[Index]);
		}
		else
		{
			const FString Name = Outputs[Index].Name.ToString();
			Bottom -= Paint.TextSize(Name, LabelFontPoints).Y;
			Paint.Text(FVector2D(Left, Bottom), Name, LabelFontPoints, Ink);
			Paint.Text(FVector2D(Right, Bottom), Number(Output.Value, 2), LabelFontPoints, Ink, EAlign::Right);
			Bottom -= RowPadding;
		}
	}

	DrawSceneLabels(Paint, SceneRight, Mode, Player, Aggression);
}
