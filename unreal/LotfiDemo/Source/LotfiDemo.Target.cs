// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi

using UnrealBuildTool;

public class LotfiDemoTarget : TargetRules
{
	public LotfiDemoTarget(TargetInfo Target) : base(Target)
	{
		Type = TargetType.Game;

		// Latest (not a version-specific value) keeps the project buildable with other Unreal Engine 5 versions.
		DefaultBuildSettings = BuildSettingsVersion.Latest;
		IncludeOrderVersion = EngineIncludeOrderVersion.Latest;
		ExtraModuleNames.AddRange(new string[] { "LotfiDemo", "LotfiDemoSimulation" });
	}
}
