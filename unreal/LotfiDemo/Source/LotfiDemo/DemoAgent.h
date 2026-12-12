// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi

#pragma once

#include "CoreMinimal.h"
#include "GameFramework/Actor.h"

#include "DemoAgent.generated.h"

class UMaterialInstanceDynamic;
class UMaterialInterface;
class UProceduralMeshComponent;
class UStaticMesh;
class UStaticMeshComponent;
class UTextureCube;

/** The engine content the demo builds its scene from (the project itself holds no assets). */
USTRUCT()
struct FLotfiDemoAssets
{
	GENERATED_BODY()

	UPROPERTY()
	TObjectPtr<UStaticMesh> Cylinder;

	UPROPERTY()
	TObjectPtr<UStaticMesh> Sphere;

	UPROPERTY()
	TObjectPtr<UStaticMesh> Cone;

	UPROPERTY()
	TObjectPtr<UStaticMesh> Plane;

	/** /Engine/BasicShapes/BasicShapeMaterial: a lit material with "Color" and "Roughness" parameters. */
	UPROPERTY()
	TObjectPtr<UMaterialInterface> ColorMaterial;

	/** /Engine/EngineResources/GrayLightTextureCube: a uniform light-grey sky for the sky light. */
	UPROPERTY()
	TObjectPtr<UTextureCube> SkyCubemap;

	/** A matte material instance of ColorMaterial with the given colour. */
	UMaterialInstanceDynamic* MakeMaterial(UObject* Outer, const FLinearColor& Color) const;
};

/**
 * An agent of the arena: a capsule-like body (cylinder and hemisphere) with a cone nose pointing where it faces, and a
 * trail on the ground behind it.
 */
UCLASS(NotBlueprintable)
class ALotfiDemoAgent : public AActor
{
	GENERATED_BODY()

public:
	ALotfiDemoAgent();

	/** Builds the parts in the given colour, the trail at the given height above the ground (call once after spawning). */
	void Setup(const FLotfiDemoAssets& Assets, const FLinearColor& BodyColor, double TrailLiftMetres);

	/** Places the agent on the arena floor: a position in metres (simulation coordinates) and a facing direction. */
	void Place(const FVector2D& PositionMetres, const FVector2D& Facing);

	/** Adds flat rings around the agent on the ground (radii in metres), for example at the distance terms' boundaries. */
	void AddGroundRings(const FLotfiDemoAssets& Assets, const TArray<double>& RadiiMetres, const FLinearColor& Color);

	/** Draws the trail through the given ground points (metres, oldest first), or hides it for fewer than two. */
	void SetTrail(const TArray<FVector2D>& PointsMetres);

	/** The points of the trail as drawn (metres, oldest first; empty when hidden). */
	const TArray<FVector2D>& GetTrail() const { return TrailPoints; }

	/** Converts simulation coordinates (metres; x right, y forward) to the world (centimetres; X forward, Y right, Z up). */
	static FVector ToWorld(const FVector2D& Metres, double HeightMetres = 0.0);

private:
	UPROPERTY()
	TObjectPtr<USceneComponent> Root;

	UPROPERTY()
	TObjectPtr<UStaticMeshComponent> Body;

	UPROPERTY()
	TObjectPtr<UStaticMeshComponent> Head;

	UPROPERTY()
	TObjectPtr<UStaticMeshComponent> Nose;

	UPROPERTY()
	TObjectPtr<UProceduralMeshComponent> Rings;

	/** In world space, not attached to the agent. */
	UPROPERTY()
	TObjectPtr<UProceduralMeshComponent> Trail;

	TArray<FVector2D> TrailPoints;
	double TrailHeight = 0.0;
};

/** Adds a flat ring (annulus) section to a procedural mesh: centred on the component, radii and height in centimetres. */
void LotfiDemoBuildRing(UProceduralMeshComponent& Mesh, int32 Section, double InnerRadius, double OuterRadius, double Height);
