// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi

#include "Modules/ModuleManager.h"
#include "SelfCheck.h"

/** The demo's game module. With -LotfiSelfCheck=<file> it runs the self-check at start-up and exits (see SelfCheck.h). */
class FLotfiDemoModule final : public FDefaultGameModuleImpl
{
public:
	virtual void StartupModule() override
	{
		// Before the engine creates a window or loads a map: the self-check needs neither.
		DemoSelfCheck::RunFromCommandLine();
	}
};

IMPLEMENT_PRIMARY_GAME_MODULE(FLotfiDemoModule, LotfiDemo, "LotfiDemo");
