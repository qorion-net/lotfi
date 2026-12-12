// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi
//
// Tests of the demo project that need the repository around it: the golden conformance suites replayed through the
// plugin, the self-check, and the copies of repository files the demo stages. Run them with unreal/run-tests.ps1.

#include "BrainDecisionMaker.h"
#include "DemoConformance.h"
#include "HAL/FileManager.h"
#include "LotfiBrainComponent.h"
#include "LotfiCore.h"
#include "LotfiSystem.h"
#include "Misc/AutomationTest.h"
#include "Misc/FileHelper.h"
#include "Misc/Paths.h"
#include "NpcSimulation.h"
#include "SelfCheck.h"
#include "UObject/Package.h"
#include "UObject/StrongObjectPtr.h"

#if WITH_DEV_AUTOMATION_TESTS

namespace LotfiDemoTestsPrivate
{
// "auto": the flags are an int before Unreal Engine 5.5 and EAutomationTestFlags since.
constexpr auto Flags = EAutomationTestFlags::EditorContext | EAutomationTestFlags::ProductFilter;

/** The repository root: unreal/LotfiDemo/../.. */
FString RepositoryRoot()
{
	return FPaths::ConvertRelativePathToFull(FPaths::Combine(FPaths::ProjectDir(), TEXT(".."), TEXT("..")));
}

FString ConformanceRoot()
{
	return FPaths::Combine(RepositoryRoot(), TEXT("conformance"));
}

/** Where the tests leave their reports for run-tests.ps1. */
FString ReportDirectory()
{
	return FPaths::ConvertRelativePathToFull(FPaths::Combine(FPaths::ProjectSavedDir(), TEXT("Lotfi")));
}

bool SameBytes(FAutomationTestBase& Test, const FString& Copy, const FString& Original)
{
	TArray<uint8> A;
	TArray<uint8> B;
	const bool bRead = FDemoConformance::ReadBytes(Copy, A) && FDemoConformance::ReadBytes(Original, B);
	Test.TestTrue(FString::Printf(TEXT("%s and %s are readable"), *Copy, *Original), bRead);
	const bool bSame = bRead && A == B;
	Test.TestTrue(FString::Printf(TEXT("%s is a byte-for-byte copy of %s"), *Copy, *Original), bSame);
	return bSame;
}
}

IMPLEMENT_SIMPLE_AUTOMATION_TEST(FLotfiDemoGoldenSuitesTest, "LotfiDemo.Conformance.GoldenSuites", LotfiDemoTestsPrivate::Flags)

bool FLotfiDemoGoldenSuitesTest::RunTest(const FString& Parameters)
{
	using namespace LotfiDemoTestsPrivate;
	const FString Root = ConformanceRoot();
	TArray<FString> Files;
	IFileManager::Get().FindFiles(Files, *FPaths::Combine(Root, TEXT("golden"), TEXT("*.json")), true, false);
	Files.Sort();
	Files.RemoveAll([](const FString& Name) { return !FDemoConformance::IsReplayedFamily(Name); });
	if (!TestTrue(FString::Printf(TEXT("golden suites found under %s"), *Root), Files.Num() > 0))
	{
		return false;
	}

	FDemoConformance Conformance(FPaths::Combine(Root, TEXT("deviations.json")));
	TArray<FString> Report;
	Report.Add(FString::Printf(TEXT("%-30s %-34s %6s %7s %6s %6s %5s  %s"), TEXT("suite"), TEXT("integration"), TEXT("cases"), TEXT("values"), TEXT("pass"),
		TEXT("fail"), TEXT("excl"), TEXT("max |d| of compared")));
	struct FFamily
	{
		const TCHAR* Prefix;
		int32 Suites = 0;
		int32 Passing = 0;
		int32 Cases = 0;
		int32 Values = 0;
		int32 Passed = 0;
		int32 Failed = 0;
		int32 Excluded = 0;
		double Worst = 0.0;
	};

	FFamily Families[] = {{TEXT("fl-")}, {TEXT("lotfi-")}, {TEXT("skctrl-")}};
	for (const FString& File : Files)
	{
		const FDemoSuiteResult Result = Conformance.Replay(FPaths::Combine(Root, TEXT("golden"), File),
			[&Root](const FString& ModelPath) { return FPaths::Combine(Root, ModelPath); });
		for (const FString& Failure : Result.Failures)
		{
			AddError(Failure);
		}

		if (!Result.Skipped.IsEmpty())
		{
			Report.Add(FString::Printf(TEXT("%-30s SKIPPED: %s"), *Result.Suite, *Result.Skipped));
			continue;
		}

		for (FFamily& Family : Families)
		{
			if (Result.Suite.StartsWith(Family.Prefix))
			{
				++Family.Suites;
				Family.Passing += Result.Failed == 0 ? 1 : 0;
				Family.Cases += Result.Cases;
				Family.Values += Result.Values;
				Family.Passed += Result.Passed;
				Family.Failed += Result.Failed;
				Family.Excluded += Result.Excluded;
				Family.Worst = FMath::Max(Family.Worst, Result.bRelative ? 0.0 : Result.Worst);
			}
		}

		Report.Add(FString::Printf(TEXT("%-30s %-34s %6d %7d %6d %6d %5d  %.2g%s%s"), *Result.Suite, *Result.Mode, Result.Cases, Result.Values, Result.Passed,
			Result.Failed, Result.Excluded, Result.Worst, Result.bRelative ? TEXT(" (relative)") : TEXT(""), Result.Failed > 0 ? TEXT("  FAILED") : TEXT("")));
	}

	Conformance.CheckDeviationsUsed();
	Report.Add(TEXT(""));
	for (const FDemoDeviationResult& Deviation : Conformance.GetDeviations())
	{
		Report.Add(FString::Printf(TEXT("deviation %-44s %d value(s) excluded, %d of them differ"), *Deviation.Id, Deviation.Excluded, Deviation.Differing));
	}

	Report.Add(TEXT(""));
	for (const FFamily& Family : Families)
	{
		Report.Add(FString::Printf(TEXT("%-8s %2d suite(s), %2d passing; %5d cases, %6d values: %6d passed, %d failed, %d excluded by the deviation list"),
			Family.Prefix, Family.Suites, Family.Passing, Family.Cases, Family.Values, Family.Passed, Family.Failed, Family.Excluded));
	}

	for (const FString& Line : Report)
	{
		AddInfo(Line);
	}

	FFileHelper::SaveStringToFile(FString::Join(Report, TEXT("\n")) + TEXT("\n"), *FPaths::Combine(ReportDirectory(), TEXT("conformance-editor.txt")),
		FFileHelper::EEncodingOptions::ForceUTF8WithoutBOM);
	for (const FString& Problem : Conformance.GetProblems())
	{
		AddError(Problem);
	}

	TestTrue(TEXT("the fl-, lotfi- and skctrl- families were replayed"), Families[0].Suites > 0 && Families[1].Suites > 0 && Families[2].Suites > 0);
	return true;
}

IMPLEMENT_SIMPLE_AUTOMATION_TEST(FLotfiDemoSelfCheckTest, "LotfiDemo.SelfCheck.Editor", LotfiDemoTestsPrivate::Flags)

bool FLotfiDemoSelfCheckTest::RunTest(const FString& Parameters)
{
	using namespace LotfiDemoTestsPrivate;
	FString Report;
	const bool bPassed = DemoSelfCheck::Run(Report);
	const FString Path = FPaths::Combine(ReportDirectory(), TEXT("selfcheck-editor.txt"));
	TestTrue(TEXT("the self-check report is written"), FFileHelper::SaveStringToFile(Report, *Path, FFileHelper::EEncodingOptions::ForceUTF8WithoutBOM));
	TArray<FString> Lines;
	Report.ParseIntoArrayLines(Lines);
	for (const FString& Line : Lines)
	{
		if (Line.StartsWith(TEXT("problem ")))
		{
			AddError(Line);
		}
		else if (Line.StartsWith(TEXT("suite ")) || Line.StartsWith(TEXT("sim ")) || Line.StartsWith(TEXT("# ")))
		{
			AddInfo(Line);
		}
	}

	TestTrue(TEXT("the self-check passes"), bPassed);
	return true;
}

IMPLEMENT_SIMPLE_AUTOMATION_TEST(FLotfiDemoBrainCopyTest, "LotfiDemo.Files.BrainMatchesUnitySample", LotfiDemoTestsPrivate::Flags)

bool FLotfiDemoBrainCopyTest::RunTest(const FString& Parameters)
{
	using namespace LotfiDemoTestsPrivate;

	// The model is single-sourced in the Unity sample; the demo keeps a copy it can stage. They must not drift apart.
	SameBytes(*this, DemoSelfCheck::BrainPath(),
		FPaths::Combine(RepositoryRoot(), TEXT("unity"), TEXT("net.qorion.lotfi"), TEXT("Samples~"), TEXT("NpcBrain"), TEXT("Resources"), TEXT("npc-brain.fll")));
	return true;
}

IMPLEMENT_SIMPLE_AUTOMATION_TEST(FLotfiDemoSelfCheckDataTest, "LotfiDemo.Files.SelfCheckDataMatchesConformance", LotfiDemoTestsPrivate::Flags)

bool FLotfiDemoSelfCheckDataTest::RunTest(const FString& Parameters)
{
	using namespace LotfiDemoTestsPrivate;
	const FString Copies = FPaths::Combine(DemoSelfCheck::DataDirectory(), TEXT("SelfCheck"));
	TArray<FString> Expected;
	FString Deviations;
	FFileHelper::LoadFileToString(Deviations, *FPaths::Combine(ConformanceRoot(), TEXT("deviations.json")));
	for (int32 Index = 0; Index < DemoSelfCheck::SuiteCount; ++Index)
	{
		const FString Name = FString(DemoSelfCheck::Suites[Index]) + TEXT(".json");
		const FString Golden = FPaths::Combine(TEXT("golden"), Name);
		Expected.Add(Golden);
		SameBytes(*this, FPaths::Combine(Copies, Golden), FPaths::Combine(ConformanceRoot(), Golden));

		// The self-check compares every value of these suites: none may need the deviation list.
		TestFalse(FString::Printf(TEXT("%s has no entry in deviations.json"), DemoSelfCheck::Suites[Index]),
			Deviations.Contains(FString::Printf(TEXT("\"suite\": \"%s\""), DemoSelfCheck::Suites[Index])));

		FString Text;
		FFileHelper::LoadFileToString(Text, *FPaths::Combine(ConformanceRoot(), Golden));
		const int32 At = Text.Find(TEXT("\"path\": \""));
		if (TestTrue(FString::Printf(TEXT("%s names its model"), *Name), At != INDEX_NONE))
		{
			const int32 Start = At + 9;
			const FString ModelPath = Text.Mid(Start, Text.Find(TEXT("\""), ESearchCase::CaseSensitive, ESearchDir::FromStart, Start) - Start);
			if (!ModelPath.StartsWith(TEXT("../")))
			{
				Expected.Add(ModelPath);
				SameBytes(*this, FPaths::Combine(Copies, ModelPath), FPaths::Combine(ConformanceRoot(), ModelPath));
			}
		}
	}

	// Nothing else is staged: a stale copy would be checked by nobody.
	TArray<FString> Found;
	IFileManager::Get().FindFilesRecursive(Found, *Copies, TEXT("*"), true, false);
	for (FString& Path : Found)
	{
		FPaths::MakePathRelativeTo(Path, *(Copies + TEXT("/")));
	}

	Expected.Sort();
	Found.Sort();
	TestEqual(TEXT("files under Data/SelfCheck"), FString::Join(Found, TEXT(", ")), FString::Join(Expected, TEXT(", ")));
	return true;
}

IMPLEMENT_SIMPLE_AUTOMATION_TEST(FLotfiDemoSimulationTest, "LotfiDemo.Simulation.DeterministicThroughTheBrainComponent", LotfiDemoTestsPrivate::Flags)

bool FLotfiDemoSimulationTest::RunTest(const FString& Parameters)
{
	FString Text;
	FString Error;
	TestTrue(TEXT("the brain is readable"), FFileHelper::LoadFileToString(Text, *DemoSelfCheck::BrainPath()));
	TStrongObjectPtr<ULotfiSystem> Brain(ULotfiSystem::CreateFromString(Text, ELotfiIntegration::FromFile, Error));
	if (!TestTrue(FString::Printf(TEXT("the brain compiles (%s)"), *Error), Brain.IsValid()))
	{
		return false;
	}

	// Two independent runs with the same seed, each with its own component, give the same trajectory bit for bit.
	TArray<double> Runs[2];
	for (TArray<double>& Run : Runs)
	{
		TStrongObjectPtr<ULotfiBrainComponent> Component(NewObject<ULotfiBrainComponent>(GetTransientPackage()));
		Component->System = Brain.Get();
		FBrainDecisionMaker DecisionMaker(Component.Get());
		FNpcBrainSimulation Simulation(DecisionMaker, DemoSelfCheck::SimulationSeed);
		for (int32 Step = 0; Step < 1200; ++Step)
		{
			Simulation.Step();
			Run.Append({Simulation.GetNpc().Position.X, Simulation.GetNpc().Position.Y, Simulation.GetNpcHealth(), Simulation.GetAggression(), Simulation.GetUrgency()});
		}

		TestEqual(TEXT("evaluation failures"), DecisionMaker.GetFailures(), 0);
	}

	TestTrue(TEXT("two runs with the same seed are identical"), Runs[0].Num() == Runs[1].Num()
		&& FMemory::Memcmp(Runs[0].GetData(), Runs[1].GetData(), Runs[0].Num() * sizeof(double)) == 0);
	return true;
}

IMPLEMENT_SIMPLE_AUTOMATION_TEST(FLotfiDemoReadmeCoreExamplesTest, "LotfiDemo.Readme.CoreExamples", LotfiDemoTestsPrivate::Flags)

bool FLotfiDemoReadmeCoreExamplesTest::RunTest(const FString& Parameters)
{
	// The two snippets of unreal/README.md that call the C++ core (this module compiles with precise floating point, as
	// the README requires), with the values the README states in their comments.
	FString Text;
	FString Error;
	TestTrue(TEXT("the brain is readable"), FFileHelper::LoadFileToString(Text, *DemoSelfCheck::BrainPath()));
	TStrongObjectPtr<ULotfiSystem> Brain(ULotfiSystem::CreateFromString(Text, ELotfiIntegration::FromFile, Error));
	if (!TestTrue(FString::Printf(TEXT("the brain compiles (%s)"), *Error), Brain.IsValid()))
	{
		return false;
	}

	// "C++ example": lock-free evaluation with the shared engine and a workspace.
	double LockFree[2] = {0.0, 0.0};
	TSharedPtr<const lotfi::fuzzy_system, ESPMode::ThreadSafe> Engine = Brain->GetEngine();
	if (Engine.IsValid()) // null when the model does not compile
	{
		lotfi::workspace Workspace = Engine->create_workspace(); // one per thread, reused for every evaluation
		double In[3] = {90.0, 20.0, 30.0}; // health, distance, threat: the order of the file
		double Out[2];                     // aggression 85.3030..., urgency 0.5
		Engine->evaluate(In, 3, Out, 2, Workspace); // allocation-free, no lock
		LockFree[0] = Out[0];
		LockFree[1] = Out[1];
	}

	TestTrue(FString::Printf(TEXT("lock-free aggression %.17g"), LockFree[0]), FString::Printf(TEXT("%.4f"), LockFree[0]) == TEXT("85.3030"));
	TestTrue(FString::Printf(TEXT("lock-free urgency %.17g"), LockFree[1]), LockFree[1] == 0.5);

	// "The C++ core": read_fll with exact results.
	const FTCHARToUTF8 Utf8(*Text);
	const std::string text(Utf8.Get(), static_cast<std::size_t>(Utf8.Length()));
	lotfi::fll_read_options options;
	options.integration_override = lotfi::integration::automatic(); // exact results; omit to reproduce FuzzyLite
	lotfi::result<lotfi::fuzzy_system> loaded = lotfi::read_fll(text, options);
	if (!TestTrue(TEXT("read_fll"), static_cast<bool>(loaded)))
	{
		return false;
	}

	const lotfi::fuzzy_system& system = loaded.value(); // e.g. npc-brain.fll from the example above
	lotfi::workspace scratch = system.create_workspace();
	double in[3] = {90.0, 20.0, 30.0}; // health, distance, threat
	double out[2];                     // aggression 85.3030..., urgency 0.5
	system.evaluate(in, 3, out, 2, scratch);
	TestTrue(TEXT("the core gives the asset's numbers"), out[0] == LockFree[0] && out[1] == LockFree[1]);

	// And the error of a broken model: "line 12, column 9: ..." style.
	const lotfi::result<lotfi::fuzzy_system> broken = lotfi::read_fll(
		"InputVariable: x\n range: 0 1\n term: on Ramp 0 1\n"
		"OutputVariable: y\n range: 0 1\n aggregation: none\n defuzzifier: WeightedSum\n default: 0\n term: one Constant 1\n"
		"RuleBlock: r\n conjunction: Minimum\n disjunction: Maximum\n implication: none\n activation: General\n"
		" rule: if x is of then y is one\n");
	TestTrue(TEXT("an error has a line and a column"), !broken && broken.error().line == 15 && broken.error().column > 0
		&& broken.error().to_string().rfind("line 15, column ", 0) == 0);
	return true;
}

#endif
