// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi

using UnrealBuildTool;

/// <summary>
/// Editor module: imports and reimports .fll files as ULotfiSystem assets, creates new models, and the Lotfi Model
/// Editor (an asset editor for ULotfiSystem).
/// </summary>
public class LotfiEditor : ModuleRules
{
	public LotfiEditor(ReadOnlyTargetRules Target) : base(Target)
	{
		PCHUsage = PCHUsageMode.UseExplicitOrSharedPCHs;

		// The model editor calls the C++ core directly (the model document, its writer and the compiler), which needs
		// IEEE semantics like the Lotfi module: LotfiCore.h refuses /fp:fast.
		FPSemantics = FPSemanticsMode.Precise;

		PrivateDependencyModuleNames.AddRange(new string[]
		{
			"Core", "CoreUObject", "Engine", "UnrealEd", "AssetTools", "AssetDefinition", "Slate", "SlateCore", "InputCore", "ToolMenus",
			"EditorFramework", "DesktopPlatform", "ApplicationCore", "PropertyEditor", "Lotfi",
		});

	}
}
