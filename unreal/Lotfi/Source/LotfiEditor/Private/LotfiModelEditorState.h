// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi

#pragma once

#include "CoreMinimal.h"
#include "UObject/Object.h"

#include "LotfiModelEditorState.generated.h"

/**
 * The working copy of a model in the Lotfi Model Editor, as the lossless state text of the C++ core (lotfi::save_state).
 * It is a transient, transactional object: every edit modifies it inside a transaction, so the editor's undo and redo
 * restore the working copy, including states that are not valid models yet.
 */
UCLASS(Transient)
class ULotfiModelEditorState : public UObject
{
	GENERATED_BODY()

public:
	UPROPERTY()
	FString StateText;
};
