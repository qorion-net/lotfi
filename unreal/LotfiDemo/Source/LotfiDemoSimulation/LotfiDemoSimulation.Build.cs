// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi

using System.IO;
using UnrealBuildTool;

/// <summary>
/// The demo's deterministic code: the NPC simulation, the golden-suite replay and the self-check. They must give the
/// same bits in the Editor and in a packaged Shipping build, and the replay calls the Lotfi core directly (LotfiCore.h
/// requires precise math), so this module asks for precise floating point and, to be safe with every engine version,
/// uses no shared precompiled header.
/// </summary>
public class LotfiDemoSimulation : ModuleRules
{
	public LotfiDemoSimulation(ReadOnlyTargetRules Target) : base(Target)
	{
		FPSemantics = FPSemanticsMode.Precise;
		PCHUsage = PCHUsageMode.NoPCHs;

		PublicDependencyModuleNames.AddRange(new string[] { "Core", "CoreUObject", "Engine", "Lotfi" });

		// The golden-suite replay shared with the standalone C++ tests: cpp/tests/conformance_replay.hpp and json.hpp.
		PrivateIncludePaths.Add(Path.GetFullPath(Path.Combine(ModuleDirectory, "..", "..", "..", "..", "cpp", "tests")));

		// The NPC brain and the self-check's golden subset are text files loaded at run time; they are staged into the
		// .pak like any other non-asset file.
		RuntimeDependencies.Add("$(ProjectDir)/Data/...", StagedFileType.UFS);
	}
}
