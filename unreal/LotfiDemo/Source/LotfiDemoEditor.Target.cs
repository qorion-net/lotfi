// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi

using UnrealBuildTool;

public class LotfiDemoEditorTarget : TargetRules
{
	public LotfiDemoEditorTarget(TargetInfo Target) : base(Target)
	{
		Type = TargetType.Editor;

		// Latest (not a version-specific value) keeps the project buildable with other Unreal Engine 5 versions.
		DefaultBuildSettings = BuildSettingsVersion.Latest;
		IncludeOrderVersion = EngineIncludeOrderVersion.Latest;
		ExtraModuleNames.AddRange(new string[] { "LotfiDemo", "LotfiDemoSimulation" });
	}
}
