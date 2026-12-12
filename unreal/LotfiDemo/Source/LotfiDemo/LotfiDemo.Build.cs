// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi

using UnrealBuildTool;

/// <summary>
/// The demo game: scene, agents, overlay and frame capture. It uses the plugin only through ULotfiSystem and
/// ULotfiBrainComponent, so - like a game module - it keeps the engine's default floating-point semantics (MSVC
/// /fp:fast for game targets).
/// </summary>
public class LotfiDemo : ModuleRules
{
	public LotfiDemo(ReadOnlyTargetRules Target) : base(Target)
	{
		PCHUsage = PCHUsageMode.UseExplicitOrSharedPCHs;

		PrivateDependencyModuleNames.AddRange(new string[]
		{
			"Core", "CoreUObject", "Engine", "ImageWrapper", "Lotfi", "LotfiDemoSimulation", "ProceduralMeshComponent", "RenderCore", "SlateCore",
		});
	}
}
