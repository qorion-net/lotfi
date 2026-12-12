// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi
//
// Automation tests of what the README promises at run time: thread safety, allocation-free evaluation, garbage
// collection, and the Lotfi Brain component.

#include "Async/ParallelFor.h"
#include "Engine/World.h"
#include "GameFramework/Actor.h"
#include "LotfiBrainComponent.h"
#include "LotfiCore.h"
#include "LotfiSystem.h"
#include "LotfiTestModels.h"
#include "Misc/AutomationTest.h"
#include "UObject/GarbageCollection.h"
#include "UObject/Package.h"
#include "UObject/StrongObjectPtr.h"
#include "UObject/UObjectGlobals.h"

#include <atomic>
#include <vector>

#if WITH_DEV_AUTOMATION_TESTS

#if MALLOC_GT_HOOKS
// Core's allocation hook (HAL/UnrealMemory.cpp): when set, every FMemory allocation, reallocation and free made on the
// game thread calls it with 0, 1 or 2. It is the engine's own instrument for finding allocations.
extern CORE_API TFunction<void(int32)>* GGameThreadMallocHook;
#endif

namespace LotfiRuntimeTestsPrivate
{
// "auto": the flags are an int before Unreal Engine 5.5 and EAutomationTestFlags since.
constexpr auto Flags = EAutomationTestFlags::EditorContext | EAutomationTestFlags::ClientContext | EAutomationTestFlags::EngineFilter;

/** Deterministic input triples over the NPC brain's ranges (and a little outside, where lock-range clamps). */
TArray<double> Inputs(int32 Count)
{
	TArray<double> Values;
	uint64 State = 0x9E3779B97F4A7C15ULL;
	const auto Next = [&State]()
	{
		State = (State * 6364136223846793005ULL) + 1442695040888963407ULL;
		return static_cast<double>(State >> 11) / 9007199254740992.0;
	};

	for (int32 Index = 0; Index < Count; ++Index)
	{
		Values.Add(-5.0 + (110.0 * Next()));
		Values.Add(-1.0 + (32.0 * Next()));
		Values.Add(-5.0 + (110.0 * Next()));
	}

	return Values;
}

TStrongObjectPtr<ULotfiSystem> MakeBrain(FAutomationTestBase& Test)
{
	FString Error;
	TStrongObjectPtr<ULotfiSystem> System(ULotfiSystem::CreateFromString(LotfiTestModels::NpcBrain, ELotfiIntegration::FromFile, Error));
	Test.TestTrue(FString::Printf(TEXT("the NPC brain compiles (%s)"), *Error), System.IsValid());
	return System;
}
}

IMPLEMENT_SIMPLE_AUTOMATION_TEST(FLotfiThreadingTest, "Lotfi.Runtime.ParallelEvaluationMatchesSequential", LotfiRuntimeTestsPrivate::Flags)

bool FLotfiThreadingTest::RunTest(const FString& Parameters)
{
	using namespace LotfiRuntimeTestsPrivate;
	const TStrongObjectPtr<ULotfiSystem> System = MakeBrain(*this);
	if (!System.IsValid())
	{
		return false;
	}

	constexpr int32 Cases = 20000;
	const TArray<double> In = Inputs(Cases);
	TArray<double> Expected;
	Expected.SetNumZeroed(Cases * 2);
	for (int32 Case = 0; Case < Cases; ++Case)
	{
		System->EvaluateIndexed(TConstArrayView<double>(&In[Case * 3], 3), TArrayView<double>(&Expected[Case * 2], 2));
	}

	// 1. EvaluateIndexed on one asset from many threads at once (serialised by the asset's lock).
	TArray<double> Locked;
	Locked.SetNumZeroed(Cases * 2);
	std::atomic<int32> Failures{0};
	ParallelFor(Cases, [&](int32 Case)
	{
		if (!System->EvaluateIndexed(TConstArrayView<double>(&In[Case * 3], 3), TArrayView<double>(&Locked[Case * 2], 2)))
		{
			++Failures;
		}
	});

	TestEqual(TEXT("failed parallel EvaluateIndexed calls"), Failures.load(), 0);
	TestTrue(TEXT("parallel EvaluateIndexed equals sequential, bit for bit"), FMemory::Memcmp(Locked.GetData(), Expected.GetData(), Expected.Num() * sizeof(double)) == 0);

	// 2. Lock-free: the shared immutable engine with one workspace per thread (here: per batch of cases).
	const TSharedPtr<const lotfi::fuzzy_system, ESPMode::ThreadSafe> Engine = System->GetEngine();
	TArray<double> Free;
	Free.SetNumZeroed(Cases * 2);
	constexpr int32 Batches = 64;
	ParallelFor(Batches, [&](int32 Batch)
	{
		lotfi::workspace Workspace = Engine->create_workspace();
		for (int32 Case = Batch; Case < Cases; Case += Batches)
		{
			if (!Engine->evaluate(&In[Case * 3], 3, &Free[Case * 2], 2, Workspace))
			{
				++Failures;
			}
		}
	});

	TestEqual(TEXT("failed lock-free evaluations"), Failures.load(), 0);
	TestTrue(TEXT("lock-free evaluation equals sequential, bit for bit"), FMemory::Memcmp(Free.GetData(), Expected.GetData(), Expected.Num() * sizeof(double)) == 0);

	// 3. GetEngine itself is safe to call while other threads evaluate.
	ParallelFor(Batches, [&](int32 Batch)
	{
		const TSharedPtr<const lotfi::fuzzy_system, ESPMode::ThreadSafe> Mine = System->GetEngine();
		double Out[2];
		if (Mine != Engine || !System->EvaluateIndexed(TConstArrayView<double>(&In[Batch * 3], 3), Out) || Out[0] != Expected[Batch * 2])
		{
			++Failures;
		}
	});

	TestEqual(TEXT("GetEngine under contention"), Failures.load(), 0);
	return true;
}

IMPLEMENT_SIMPLE_AUTOMATION_TEST(FLotfiAllocationTest, "Lotfi.Runtime.SteadyStateEvaluationAllocatesNothing", LotfiRuntimeTestsPrivate::Flags)

bool FLotfiAllocationTest::RunTest(const FString& Parameters)
{
#if MALLOC_GT_HOOKS
	using namespace LotfiRuntimeTestsPrivate;
	if (!IsInGameThread())
	{
		AddError(TEXT("the allocation hook only sees the game thread"));
		return false;
	}

	const TStrongObjectPtr<ULotfiSystem> System = MakeBrain(*this);
	TStrongObjectPtr<ULotfiBrainComponent> Brain(NewObject<ULotfiBrainComponent>(GetTransientPackage()));
	if (!System.IsValid())
	{
		return false;
	}

	Brain->System = System.Get();
	const TArray<double> In = Inputs(1000);
	double Out[2];
	const TSharedPtr<const lotfi::fuzzy_system, ESPMode::ThreadSafe> Engine = System->GetEngine();
	lotfi::workspace Workspace = Engine->create_workspace();
	const FName Health(TEXT("health"));
	const FName Distance(TEXT("distance"));
	const FName Threat(TEXT("threat"));
	const FName Aggression(TEXT("aggression"));

	// Warm-up: the first calls may size the asset's scratch and bind the component.
	for (int32 Case = 0; Case < 10; ++Case)
	{
		System->EvaluateIndexed(TConstArrayView<double>(&In[Case * 3], 3), Out);
		Brain->SetInput(Health, In[Case * 3]);
		Brain->SetInput(Distance, In[(Case * 3) + 1]);
		Brain->SetInput(Threat, In[(Case * 3) + 2]);
		Brain->Evaluate();
	}

	int32 Allocations = 0;
	TFunction<void(int32)> Hook = [&Allocations](int32 Kind)
	{
		// 0 = malloc, 1 = realloc, 2 = free. Must not allocate itself.
		Allocations += Kind != 2 ? 1 : 0;
	};

	// The hook must see the allocations the code under test could make: TArray (FMemory) and std::vector (operator
	// new, which modules route to FMemory).
	{
		TGuardValue<TFunction<void(int32)>*> Guard(GGameThreadMallocHook, &Hook);
		TArray<int32> Probe;
		Probe.Reserve(64);
		std::vector<double> Vector(64);
	}

	TestTrue(FString::Printf(TEXT("the hook sees TArray and std::vector allocations (%d seen)"), Allocations), Allocations >= 2);

	const auto Measure = [&Allocations, &Hook](const TFunctionRef<void()> Work)
	{
		Allocations = 0;
		TGuardValue<TFunction<void(int32)>*> Guard(GGameThreadMallocHook, &Hook);
		Work();
		return Allocations;
	};

	double Sum = 0.0;
	const int32 Indexed = Measure([&]()
	{
		for (int32 Case = 0; Case < 1000; ++Case)
		{
			System->EvaluateIndexed(TConstArrayView<double>(&In[Case * 3], 3), Out);
			Sum += Out[0];
		}
	});

	const int32 LockFree = Measure([&]()
	{
		for (int32 Case = 0; Case < 1000; ++Case)
		{
			Engine->evaluate(&In[Case * 3], 3, Out, 2, Workspace);
			Sum += Out[0];
		}
	});

	const int32 Component = Measure([&]()
	{
		for (int32 Case = 0; Case < 1000; ++Case)
		{
			Brain->SetInput(Health, In[Case * 3]);
			Brain->SetInput(Distance, In[(Case * 3) + 1]);
			Brain->SetInput(Threat, In[(Case * 3) + 2]);
			Brain->Evaluate();
			Sum += Brain->GetOutput(Aggression);
		}
	});

	TestEqual(TEXT("allocations in 1000 ULotfiSystem::EvaluateIndexed calls"), Indexed, 0);
	TestEqual(TEXT("allocations in 1000 fuzzy_system::evaluate calls with a workspace"), LockFree, 0);
	TestEqual(TEXT("allocations in 1000 ULotfiBrainComponent SetInput/Evaluate/GetOutput rounds"), Component, 0);
	TestFalse(TEXT("results are finite"), FMath::IsNaN(Sum));
	return true;
#else
	AddWarning(TEXT("This build has no game-thread allocation hook (MALLOC_GT_HOOKS needs STATS); nothing was measured."));
	return true;
#endif
}

IMPLEMENT_SIMPLE_AUTOMATION_TEST(FLotfiGarbageCollectionTest, "Lotfi.Runtime.GarbageCollection", LotfiRuntimeTestsPrivate::Flags)

bool FLotfiGarbageCollectionTest::RunTest(const FString& Parameters)
{
	FString Error;

	// An unreferenced system created at run time is collected (the README: keep it in a variable).
	TWeakObjectPtr<ULotfiSystem> Loose = ULotfiSystem::CreateFromString(LotfiTestModels::NpcBrain, ELotfiIntegration::FromFile, Error);
	if (!TestTrue(TEXT("CreateFromString"), Loose.IsValid()))
	{
		return false;
	}

	const TSharedPtr<const lotfi::fuzzy_system, ESPMode::ThreadSafe> Engine = Loose->GetEngine();
	CollectGarbage(GARBAGE_COLLECTION_KEEPFLAGS);
	TestFalse(TEXT("an unreferenced system is collected"), Loose.IsValid());

	// The engine is shared, not owned by the asset: a copy taken with GetEngine outlives it.
	const double In[3] = {90.0, 20.0, 30.0};
	double Out[2] = {0.0, 0.0};
	lotfi::workspace Workspace = Engine->create_workspace();
	TestTrue(TEXT("the engine evaluates after its asset was collected"), Engine->evaluate(In, 3, Out, 2, Workspace) && Out[0] == LotfiTestModels::NpcTable[0].Aggression);

	// A system referenced by a component's System property stays alive with the component.
	ULotfiBrainComponent* Brain = NewObject<ULotfiBrainComponent>(GetTransientPackage());
	Brain->AddToRoot();
	Brain->System = ULotfiSystem::CreateFromString(LotfiTestModels::NpcBrain, ELotfiIntegration::FromFile, Error);
	const TWeakObjectPtr<ULotfiSystem> Held = Brain->System;
	const TWeakObjectPtr<ULotfiBrainComponent> WeakBrain = Brain;
	CollectGarbage(GARBAGE_COLLECTION_KEEPFLAGS);
	TestTrue(TEXT("the component keeps its system alive"), Held.IsValid());
	TestTrue(TEXT("SetInput after collection"), Brain->SetInput(TEXT("health"), 90.0) && Brain->SetInput(TEXT("distance"), 20.0) && Brain->SetInput(TEXT("threat"), 30.0));
	TestTrue(TEXT("Evaluate after collection"), Brain->Evaluate());
	TestTrue(TEXT("the output"), Brain->GetOutput(TEXT("aggression")) == LotfiTestModels::NpcTable[0].Aggression);

	Brain->RemoveFromRoot();
	CollectGarbage(GARBAGE_COLLECTION_KEEPFLAGS);
	TestFalse(TEXT("the component is collected once unreferenced"), WeakBrain.IsValid());
	TestFalse(TEXT("and so is its system"), Held.IsValid());
	return true;
}

IMPLEMENT_SIMPLE_AUTOMATION_TEST(FLotfiBrainComponentTest, "Lotfi.BrainComponent.Flow", LotfiRuntimeTestsPrivate::Flags)

bool FLotfiBrainComponentTest::RunTest(const FString& Parameters)
{
	using namespace LotfiRuntimeTestsPrivate;
	const TStrongObjectPtr<ULotfiSystem> System = MakeBrain(*this);
	if (!System.IsValid())
	{
		return false;
	}

	// A registered component on an actor in a world, as a game uses it.
	UWorld* World = UWorld::CreateWorld(EWorldType::Game, false, TEXT("LotfiBrainComponentTest"));
	AActor* Npc = World->SpawnActor<AActor>();
	ULotfiBrainComponent* Brain = NewObject<ULotfiBrainComponent>(Npc, TEXT("Brain"));
	Brain->RegisterComponent();
	TestFalse(TEXT("the component does not tick"), Brain->PrimaryComponentTick.bCanEverTick);

	// A failure repeated on every call (as in a Tick graph) is logged once; GetLastError reports it every time.
	AddExpectedMessage(TEXT("No Lotfi system is assigned."), ELogVerbosity::Warning, EAutomationExpectedMessageFlags::Contains, 1, false);
	TestFalse(TEXT("SetInput without a system"), Brain->SetInput(TEXT("health"), 90.0));
	TestFalse(TEXT("Evaluate without a system"), Brain->Evaluate());
	TestFalse(TEXT("Evaluate without a system, again"), Brain->Evaluate());
	TestEqual(TEXT("GetLastError"), Brain->GetLastError(), FString(TEXT("No Lotfi system is assigned.")));

	Brain->System = System.Get();
	AddExpectedMessage(TEXT("Input 'threat' has no value; call SetInput for every input before Evaluate."), ELogVerbosity::Warning, EAutomationExpectedMessageFlags::Contains, 1,
		false);
	TestTrue(TEXT("SetInput(health)"), Brain->SetInput(TEXT("health"), 90.0));
	TestTrue(TEXT("SetInput(Distance), any case"), Brain->SetInput(TEXT("Distance"), 20.0));
	TestFalse(TEXT("Evaluate with an input missing"), Brain->Evaluate());

	AddExpectedMessage(TEXT("Unknown input 'speed'"), ELogVerbosity::Warning, EAutomationExpectedMessageFlags::Contains, 1, false);
	TestFalse(TEXT("SetInput with an unknown name"), Brain->SetInput(TEXT("speed"), 1.0));

	for (const LotfiTestModels::FNpcRow& Row : LotfiTestModels::NpcTable)
	{
		TestTrue(TEXT("SetInput"), Brain->SetInput(TEXT("health"), Row.Health) && Brain->SetInput(TEXT("distance"), Row.Distance) && Brain->SetInput(TEXT("threat"), Row.Threat));
		TestTrue(TEXT("Evaluate"), Brain->Evaluate());
		TestEqual(TEXT("GetLastError is cleared by a successful Evaluate"), Brain->GetLastError(), FString());
		TestTrue(FString::Printf(TEXT("aggression %.17g"), Brain->GetOutput(TEXT("aggression"))),
			FMath::Abs(Brain->GetOutput(TEXT("aggression")) - Row.Aggression) <= 1e-12 * FMath::Abs(Row.Aggression));
		TestTrue(FString::Printf(TEXT("urgency %.17g"), Brain->GetOutput(TEXT("urgency"))), FMath::Abs(Brain->GetOutput(TEXT("urgency")) - Row.Urgency) <= 1e-12);
	}

	// Inputs keep their values: change only threat, from the last row (85, 25, 85) back to the first row's 30.
	TestTrue(TEXT("SetInput(threat)"), Brain->SetInput(TEXT("threat"), 30.0));
	TestTrue(TEXT("Evaluate"), Brain->Evaluate());
	double Out[2];
	const double Kept[3] = {85.0, 25.0, 30.0};
	TestTrue(TEXT("EvaluateIndexed"), System->EvaluateIndexed(Kept, Out));
	TestTrue(TEXT("the other inputs kept their values"), Brain->GetOutput(TEXT("aggression")) == Out[0] && Brain->GetOutput(TEXT("Urgency")) == Out[1]);

	AddExpectedMessage(TEXT("Unknown output 'speed'"), ELogVerbosity::Warning, EAutomationExpectedMessageFlags::Contains, 1, false);
	TestTrue(TEXT("GetOutput of an unknown name is 0"), Brain->GetOutput(TEXT("speed")) == 0.0);

	// Explain describes what Evaluate computed, without changing the outputs.
	FLotfiExplanation Explanation;
	TestTrue(TEXT("Explain"), Brain->Explain(Explanation));
	TestTrue(TEXT("Explain agrees with Evaluate"), Explanation.Outputs.Num() == 2 && Explanation.Outputs[0].Value == Out[0] && Explanation.Inputs[2].Value == 30.0);
	TestTrue(TEXT("the outputs are unchanged"), Brain->GetOutput(TEXT("aggression")) == Out[0]);

	// When the asset's model changes, the component follows it and asks for the new inputs.
	TestTrue(TEXT("SetSource"), System->SetSource(LotfiTestModels::Tipper()));
	AddExpectedMessage(TEXT("Input 'service' has no value"), ELogVerbosity::Warning, EAutomationExpectedMessageFlags::Contains, 1, false);
	TestFalse(TEXT("Evaluate after the model changed"), Brain->Evaluate());
	TestTrue(TEXT("SetInput(service)"), Brain->SetInput(TEXT("service"), 3.0) && Brain->SetInput(TEXT("food"), 8.0));
	TestTrue(TEXT("Evaluate the new model"), Brain->Evaluate());
	TestTrue(TEXT("tip"), FMath::Abs(Brain->GetOutput(TEXT("tip")) - LotfiTestModels::TipperMidpoint1000) <= 1e-12 * LotfiTestModels::TipperMidpoint1000);

	// An invalid model: the component reports the model's error.
	AddExpectedMessage(TEXT("unknown term 'excelent'"), ELogVerbosity::Warning, EAutomationExpectedMessageFlags::Contains, 2, false);
	TestFalse(TEXT("SetSource with an error"), System->SetSource(LotfiTestModels::TipperWithTypo()));
	TestFalse(TEXT("Evaluate with an invalid model"), Brain->Evaluate());
	TestTrue(TEXT("the component reports the model's error"), Brain->GetLastError().StartsWith(LotfiTestModels::TipperTypoMessage));

	World->DestroyWorld(false);
	return true;
}

#endif
