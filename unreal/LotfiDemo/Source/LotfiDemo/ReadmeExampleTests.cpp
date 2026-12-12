// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi
//
// Runs the C++ example of unreal/README.md (NpcCharacter.h/.cpp) on the README's NPC table.

#include "Engine/World.h"
#include "LotfiSystem.h"
#include "Misc/AutomationTest.h"
#include "Misc/FileHelper.h"
#include "NpcCharacter.h"
#include "SelfCheck.h"
#include "UObject/StrongObjectPtr.h"

#if WITH_DEV_AUTOMATION_TESTS

IMPLEMENT_SIMPLE_AUTOMATION_TEST(FLotfiDemoReadmeCppExampleTest, "LotfiDemo.Readme.CppExample", EAutomationTestFlags::EditorContext | EAutomationTestFlags::ProductFilter)

bool FLotfiDemoReadmeCppExampleTest::RunTest(const FString& Parameters)
{
	FString Text;
	FString Error;
	TestTrue(TEXT("the brain is readable"), FFileHelper::LoadFileToString(Text, *DemoSelfCheck::BrainPath()));
	TStrongObjectPtr<ULotfiSystem> Brain(ULotfiSystem::CreateFromString(Text, ELotfiIntegration::FromFile, Error));
	if (!TestTrue(FString::Printf(TEXT("the brain compiles (%s)"), *Error), Brain.IsValid()))
	{
		return false;
	}

	UWorld* World = UWorld::CreateWorld(EWorldType::Game, false, TEXT("LotfiDemoReadmeExample"));
	ANpcCharacter* Npc = World->SpawnActor<ANpcCharacter>();
	if (!TestNotNull(TEXT("ANpcCharacter spawns"), Npc))
	{
		World->DestroyWorld(false);
		return false;
	}

	Npc->Brain = Brain.Get();

	// The table of unreal/README.md, as the C++ core computes it (cpp/, MSVC /fp:precise, %.17g).
	const double Table[3][5] = {
		{90.0, 20.0, 30.0, 85.303030303030297, 0.5},
		{50.0, 5.0, 85.0, 15.555555555555554, 0.84444444444444444},
		{85.0, 25.0, 85.0, 50.0, 0.43248587570621472},
	};

	for (const double* Row : Table)
	{
		double Aggression = 0.0;
		double Urgency = 0.0;
		TestTrue(TEXT("Decide"), Npc->Decide(Row[0], Row[1], Row[2], Aggression, Urgency));
		TestTrue(FString::Printf(TEXT("aggression %.17g (expected %.17g)"), Aggression, Row[3]), FMath::Abs(Aggression - Row[3]) <= 1e-12 * FMath::Abs(Row[3]));
		TestTrue(FString::Printf(TEXT("urgency %.17g (expected %.17g)"), Urgency, Row[4]), FMath::Abs(Urgency - Row[4]) <= 1e-12);
	}

	World->DestroyWorld(false);
	return true;
}

#endif
