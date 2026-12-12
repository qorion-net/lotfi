// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi

using UnrealBuildTool;

/// <summary>
/// Runtime module: the header-only C++17 core (Public/lotfi, standard library only, no exceptions or RTTI needed) and
/// the thin Unreal wrappers ULotfiSystem and ULotfiBrainComponent.
/// </summary>
public class Lotfi : ModuleRules
{
	public Lotfi(ReadOnlyTargetRules Target) : base(Target)
	{
		// The core relies on IEEE floating point semantics (NaN propagation, signed zeros, no reassociation) to give
		// the same numbers as the .NET reference. Unreal compiles game targets with MSVC /fp:fast by default (editor
		// targets too before BuildSettingsVersion.V7 of UE 5.8), under which the core's own tests fail, so this module
		// asks for precise semantics. UnrealBuildTool applies it with or without a shared PCH (5.8 builds a matching
		// shared PCH variant); the module uses none, which keeps that true for older engine versions as well.
		FPSemantics = FPSemanticsMode.Precise;
		PCHUsage = PCHUsageMode.NoPCHs;

		PublicDependencyModuleNames.AddRange(new string[] { "Core", "CoreUObject", "Engine" });
	}
}
