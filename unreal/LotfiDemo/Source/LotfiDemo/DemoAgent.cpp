// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi

#include "DemoAgent.h"

#include "Components/StaticMeshComponent.h"
#include "DemoLook.h"
#include "Engine/StaticMesh.h"
#include "Materials/MaterialInstanceDynamic.h"
#include "ProceduralMeshComponent.h"

namespace DemoAgentPrivate
{
/** The engine's basic shapes are 100 cm across. */
constexpr double ShapeSize = 100.0;
constexpr double CentimetresPerMetre = 100.0;

static UStaticMeshComponent* MakePart(AActor& Owner, USceneComponent& Parent, UStaticMesh* Mesh, UMaterialInterface* Material, const FVector& Location,
	const FRotator& Rotation, const FVector& Scale)
{
	UStaticMeshComponent* Part = NewObject<UStaticMeshComponent>(&Owner);
	Part->SetStaticMesh(Mesh);
	Part->SetMaterial(0, Material);
	Part->SetCollisionEnabled(ECollisionEnabled::NoCollision);
	Part->SetCastShadow(true);
	Part->SetupAttachment(&Parent);
	Part->SetRelativeLocation(Location);
	Part->SetRelativeRotation(Rotation);
	Part->SetRelativeScale3D(Scale);
	Part->RegisterComponent();
	return Part;
}

static UProceduralMeshComponent* MakeFlatMesh(AActor& Owner, USceneComponent& Parent, bool bAbsolute)
{
	UProceduralMeshComponent* Mesh = NewObject<UProceduralMeshComponent>(&Owner);
	Mesh->SetupAttachment(&Parent);
	Mesh->SetCastShadow(false);
	Mesh->SetCollisionEnabled(ECollisionEnabled::NoCollision);
	Mesh->SetUsingAbsoluteRotation(true);
	Mesh->SetUsingAbsoluteLocation(bAbsolute);
	Mesh->RegisterComponent();
	return Mesh;
}
}

UMaterialInstanceDynamic* FLotfiDemoAssets::MakeMaterial(UObject* Outer, const FLinearColor& Color) const
{
	UMaterialInstanceDynamic* Material = UMaterialInstanceDynamic::Create(ColorMaterial, Outer);
	Material->SetVectorParameterValue(TEXT("Color"), Color);
	Material->SetScalarParameterValue(TEXT("Roughness"), LotfiDemoLook::MaterialRoughness);
	return Material;
}

ALotfiDemoAgent::ALotfiDemoAgent()
{
	PrimaryActorTick.bCanEverTick = false;
	Root = CreateDefaultSubobject<USceneComponent>(TEXT("Root"));
	Root->SetMobility(EComponentMobility::Movable);
	RootComponent = Root;
}

void ALotfiDemoAgent::Setup(const FLotfiDemoAssets& Assets, const FLinearColor& BodyColor, double TrailLiftMetres)
{
	using namespace DemoAgentPrivate;
	using namespace LotfiDemoLook;
	TrailHeight = TrailLiftMetres;
	UMaterialInstanceDynamic* BodyMaterial = Assets.MakeMaterial(this, BodyColor);
	const double Radius = AgentRadius * CentimetresPerMetre;
	const double CylinderHeight = (AgentHeight - AgentRadius) * CentimetresPerMetre;
	const double Diameter = 2.0 * Radius / ShapeSize;
	Body = MakePart(*this, *Root, Assets.Cylinder, BodyMaterial, FVector(0.0, 0.0, CylinderHeight / 2.0), FRotator::ZeroRotator,
		FVector(Diameter, Diameter, CylinderHeight / ShapeSize));
	Head = MakePart(*this, *Root, Assets.Sphere, BodyMaterial, FVector(0.0, 0.0, CylinderHeight), FRotator::ZeroRotator, FVector(Diameter));

	// The nose: the engine's cone points along its local +Z; pitched by -90 degrees it points forward (+X). Its base sits
	// just inside the body, so only the tip shows.
	const double Length = NoseLength * CentimetresPerMetre;
	const double NoseDiameter = 2.0 * NoseRadius * CentimetresPerMetre / ShapeSize;
	Nose = MakePart(*this, *Root, Assets.Cone, BodyMaterial, FVector(Radius - (0.1 * Length) + (0.5 * Length), 0.0, NoseHeight * CentimetresPerMetre),
		FRotator(-90.0, 0.0, 0.0), FVector(NoseDiameter, NoseDiameter, Length / ShapeSize));

	Trail = MakeFlatMesh(*this, *Root, true);
	Trail->SetWorldLocation(FVector::ZeroVector);
	Trail->SetMaterial(0, BodyMaterial);
}

void ALotfiDemoAgent::Place(const FVector2D& PositionMetres, const FVector2D& Facing)
{
	const FVector Forward = ToWorld(Facing);
	SetActorLocationAndRotation(ToWorld(PositionMetres), Forward.IsNearlyZero() ? GetActorRotation() : Forward.Rotation());
}

void ALotfiDemoAgent::AddGroundRings(const FLotfiDemoAssets& Assets, const TArray<double>& RadiiMetres, const FLinearColor& Color)
{
	using namespace DemoAgentPrivate;
	using namespace LotfiDemoLook;

	// Rings follow the agent's position but not its heading.
	Rings = MakeFlatMesh(*this, *Root, false);
	UMaterialInstanceDynamic* Material = Assets.MakeMaterial(this, Color);
	for (int32 Index = 0; Index < RadiiMetres.Num(); ++Index)
	{
		const double Radius = RadiiMetres[Index] * CentimetresPerMetre;
		const double HalfWidth = 0.5 * MarkingWidth * CentimetresPerMetre;
		LotfiDemoBuildRing(*Rings, Index, Radius - HalfWidth, Radius + HalfWidth, MarkingLift * CentimetresPerMetre);
		Rings->SetMaterial(Index, Material);
	}
}

void ALotfiDemoAgent::SetTrail(const TArray<FVector2D>& PointsMetres)
{
	using namespace LotfiDemoLook;
	if (Trail == nullptr)
	{
		return;
	}

	// A flat ribbon of constant width along the path: each point is offset sideways along the average direction of its
	// two segments, so the strip has no gaps at bends.
	TArray<FVector2D> Points;
	for (const FVector2D& Point : PointsMetres)
	{
		if (Points.IsEmpty() || FVector2D::Distance(Points.Last(), Point) > 0.01)
		{
			Points.Add(Point);
		}
	}

	if (Points.Num() < 2)
	{
		TrailPoints.Reset();
		Trail->ClearAllMeshSections();
		return;
	}

	TrailPoints = Points;

	TArray<FVector> Vertices;
	TArray<int32> Triangles;
	TArray<FVector> Normals;
	const double HalfWidth = 0.5 * TrailWidth;
	for (int32 Index = 0; Index < Points.Num(); ++Index)
	{
		const FVector2D Before = Points[FMath::Max(Index - 1, 0)];
		const FVector2D After = Points[FMath::Min(Index + 1, Points.Num() - 1)];
		const FVector2D Direction = (After - Before).GetSafeNormal();
		const FVector2D Side(-Direction.Y, Direction.X);
		Vertices.Add(ToWorld(Points[Index] + (Side * HalfWidth), TrailHeight));
		Vertices.Add(ToWorld(Points[Index] - (Side * HalfWidth), TrailHeight));
		Normals.Add(FVector::UpVector);
		Normals.Add(FVector::UpVector);
		if (Index > 0)
		{
			const int32 Base = 2 * (Index - 1);

			// Both windings, so that the strip faces up whichever side the offset points to.
			Triangles.Append({Base, Base + 2, Base + 1, Base + 1, Base + 2, Base + 3});
			Triangles.Append({Base, Base + 1, Base + 2, Base + 1, Base + 3, Base + 2});
		}
	}

	Trail->CreateMeshSection(0, Vertices, Triangles, Normals, TArray<FVector2D>(), TArray<FColor>(), TArray<FProcMeshTangent>(), false);
}

FVector ALotfiDemoAgent::ToWorld(const FVector2D& Metres, double HeightMetres)
{
	using namespace DemoAgentPrivate;
	return FVector(Metres.Y * CentimetresPerMetre, Metres.X * CentimetresPerMetre, HeightMetres * CentimetresPerMetre);
}

void LotfiDemoBuildRing(UProceduralMeshComponent& Mesh, int32 Section, double InnerRadius, double OuterRadius, double Height)
{
	// Enough segments that the ring looks round at any size on screen.
	constexpr int32 Segments = 256;
	TArray<FVector> Vertices;
	TArray<int32> Triangles;
	TArray<FVector> Normals;
	TArray<FVector2D> UV;
	for (int32 Index = 0; Index <= Segments; ++Index)
	{
		const double Angle = 2.0 * UE_DOUBLE_PI * Index / Segments;
		const FVector Direction(FMath::Cos(Angle), FMath::Sin(Angle), 0.0);
		Vertices.Add((Direction * InnerRadius) + FVector(0.0, 0.0, Height));
		Vertices.Add((Direction * OuterRadius) + FVector(0.0, 0.0, Height));
		Normals.Add(FVector::UpVector);
		Normals.Add(FVector::UpVector);
		UV.Add(FVector2D(static_cast<double>(Index) / Segments, 0.0));
		UV.Add(FVector2D(static_cast<double>(Index) / Segments, 1.0));
		if (Index < Segments)
		{
			// This winding faces up (+Z) in Unreal's left-handed frame.
			const int32 Base = 2 * Index;
			Triangles.Append({Base, Base + 2, Base + 1, Base + 1, Base + 2, Base + 3});
		}
	}

	Mesh.CreateMeshSection(Section, Vertices, Triangles, Normals, UV, TArray<FColor>(), TArray<FProcMeshTangent>(), false);
}
