// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi

#pragma once

#include "CoreMinimal.h"
#include "Templates/UniquePtr.h"

/**
 * Deterministic frame capture: with -LotfiCapture=<folder> the demo runs at a fixed 30 frames per
 * second of simulated time (two simulation steps per frame, independent of the wall clock), takes a screenshot of
 * every frame through the game viewport, and writes frame_0000.png, frame_0001.png, ... Frames rendered at an integer
 * multiple of 1280 x 720 (for example 2560 x 1440) are averaged down to 1280 x 720, which anti-aliases lines and text.
 * When all frames are written the game quits.
 */
class FDemoCapture
{
public:
	/** The capture the command line asks for, or null. */
	static TUniquePtr<FDemoCapture> FromCommandLine();

	~FDemoCapture();

	/** Simulated seconds to skip before the first frame. */
	double GetStartSeconds() const { return StartSeconds; }

	/** Called once per frame. Returns true when the simulation should advance by one frame (1/30 s) before the frame is drawn. */
	bool BeginFrame();

	/** Requests the screenshot of the frame being drawn and records what it shows in frames.csv (simulated time, the brain's outputs, the behaviour). */
	void RequestFrame(double Time, double Aggression, double Urgency, const TCHAR* Behaviour);

	/** Whether every frame has been written. */
	bool IsDone() const { return FramesWritten >= FramesWanted; }

	/** The fixed frame rate. */
	static constexpr double FramesPerSecond = 30.0;

private:
	FDemoCapture() = default;
	void OnScreenshot(int32 Width, int32 Height, const TArray<FColor>& Colors);

	FString Folder;
	double StartSeconds = 0.0;
	int32 FramesWanted = 0;
	int32 FramesRequested = 0;
	int32 FramesWritten = 0;
	int32 WarmupFramesLeft = 0;
	FDelegateHandle ScreenshotHandle;
	TArray<FString> Rows;
};
