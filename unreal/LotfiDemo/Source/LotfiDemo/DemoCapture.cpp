// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi

#include "DemoCapture.h"

#include "Engine/Engine.h"
#include "Engine/GameViewportClient.h"
#include "HAL/FileManager.h"
#include "HAL/PlatformMisc.h"
#include "IImageWrapper.h"
#include "IImageWrapperModule.h"
#include "Misc/App.h"
#include "Misc/CommandLine.h"
#include "Misc/FileHelper.h"
#include "Misc/Parse.h"
#include "Misc/Paths.h"
#include "Modules/ModuleManager.h"
#include "ShaderCompiler.h"
#include "UnrealClient.h"
#include "UnrealEngine.h"

DEFINE_LOG_CATEGORY_STATIC(LogLotfiDemoCapture, Log, All);

namespace DemoCapturePrivate
{
/** The size of the written frames. */
constexpr int32 FrameWidth = 1280;
constexpr int32 FrameHeight = 720;

/** The rendered size: two by two pixels per written pixel. */
constexpr int32 SupersampledWidth = 2 * FrameWidth;
constexpr int32 SupersampledHeight = 2 * FrameHeight;

/** Frames drawn before the first capture, once no shader is compiling any more: lets shadows and the sky light settle. */
constexpr int32 WarmupFrames = 45;

/** Whether the game viewport has reached the supersampled size. */
bool HasCaptureSize()
{
	const UGameViewportClient* Viewport = GEngine != nullptr ? GEngine->GameViewport.Get() : nullptr;
	return Viewport != nullptr && Viewport->Viewport != nullptr && Viewport->Viewport->GetSizeXY() == FIntPoint(SupersampledWidth, SupersampledHeight);
}
}

TUniquePtr<FDemoCapture> FDemoCapture::FromCommandLine()
{
	FString Folder;
	if (!FParse::Value(FCommandLine::Get(), TEXT("-LotfiCapture="), Folder) || Folder.IsEmpty())
	{
		return nullptr;
	}

	TUniquePtr<FDemoCapture> Capture(new FDemoCapture());
	Capture->Folder = FPaths::ConvertRelativePathToFull(Folder);
	double Length = 14.0;
	FParse::Value(FCommandLine::Get(), TEXT("-LotfiCaptureStart="), Capture->StartSeconds);
	FParse::Value(FCommandLine::Get(), TEXT("-LotfiCaptureSeconds="), Length);
	Capture->FramesWanted = FMath::Max(1, FMath::RoundToInt32(Length * FramesPerSecond));
	Capture->WarmupFramesLeft = DemoCapturePrivate::WarmupFrames;
	IFileManager::Get().MakeDirectory(*Capture->Folder, true);

	// Simulated time advances by exactly 1/30 s per frame, however long a frame takes to render and save.
	FApp::SetUseFixedTimeStep(true);
	FApp::SetFixedDeltaTime(1.0 / FramesPerSecond);

	// Render at twice the frame size (OnScreenshot halves it): the window's size from the command line is not reliable
	// in -game mode of an Editor build, so the resolution is requested here and BeginFrame waits for it.
	FSystemResolution::RequestResolutionChange(DemoCapturePrivate::SupersampledWidth, DemoCapturePrivate::SupersampledHeight, EWindowMode::Windowed);
	Capture->ScreenshotHandle = UGameViewportClient::OnScreenshotCaptured().AddRaw(Capture.Get(), &FDemoCapture::OnScreenshot);
	UE_LOG(LogLotfiDemoCapture, Display, TEXT("Capturing %d frames from %.2f s of simulated time to %s"), Capture->FramesWanted, Capture->StartSeconds, *Capture->Folder);
	return Capture;
}

FDemoCapture::~FDemoCapture()
{
	UGameViewportClient::OnScreenshotCaptured().Remove(ScreenshotHandle);
}

bool FDemoCapture::BeginFrame()
{
	if (WarmupFramesLeft > 0)
	{
		// Wait for the resolution change and for shaders compiled on demand (an Editor build running -game compiles them
		// on first use).
		if (DemoCapturePrivate::HasCaptureSize() && (GShaderCompilingManager == nullptr || !GShaderCompilingManager->IsCompiling()))
		{
			--WarmupFramesLeft;
		}

		return false;
	}

	// The first captured frame shows the start state; every later one is 1/30 s further on.
	return FramesRequested > 0 && FramesRequested < FramesWanted;
}

void FDemoCapture::RequestFrame(double Time, double Aggression, double Urgency, const TCHAR* Behaviour)
{
	if (WarmupFramesLeft > 0 || FramesRequested >= FramesWanted)
	{
		return;
	}

	if (Rows.IsEmpty())
	{
		Rows.Add(TEXT("frame,time,aggression,urgency,behaviour"));
	}

	Rows.Add(FString::Printf(TEXT("%d,%.4f,%.6f,%.6f,%s"), FramesRequested, Time, Aggression, Urgency, Behaviour));
	++FramesRequested;
	FScreenshotRequest::RequestScreenshot(false);
}

void FDemoCapture::OnScreenshot(int32 Width, int32 Height, const TArray<FColor>& Colors)
{
	using namespace DemoCapturePrivate;
	const int32 Factor = Width % FrameWidth == 0 && Height % FrameHeight == 0 && Width / FrameWidth == Height / FrameHeight ? Width / FrameWidth : 1;
	const int32 OutWidth = Width / Factor;
	const int32 OutHeight = Height / Factor;
	TArray<FColor> Frame;
	Frame.SetNumUninitialized(OutWidth * OutHeight);
	for (int32 Y = 0; Y < OutHeight; ++Y)
	{
		for (int32 X = 0; X < OutWidth; ++X)
		{
			// A box filter in display (sRGB) space, as image editors average when they halve an image.
			uint32 Sum[3] = {0, 0, 0};
			for (int32 SubY = 0; SubY < Factor; ++SubY)
			{
				for (int32 SubX = 0; SubX < Factor; ++SubX)
				{
					const FColor& Pixel = Colors[((Y * Factor) + SubY) * Width + (X * Factor) + SubX];
					Sum[0] += Pixel.R;
					Sum[1] += Pixel.G;
					Sum[2] += Pixel.B;
				}
			}

			const uint32 Count = static_cast<uint32>(Factor * Factor);
			Frame[Y * OutWidth + X] = FColor(static_cast<uint8>((Sum[0] + Count / 2) / Count), static_cast<uint8>((Sum[1] + Count / 2) / Count),
				static_cast<uint8>((Sum[2] + Count / 2) / Count), 255);
		}
	}

	IImageWrapperModule& ImageWrapperModule = FModuleManager::LoadModuleChecked<IImageWrapperModule>(TEXT("ImageWrapper"));
	const TSharedPtr<IImageWrapper> Png = ImageWrapperModule.CreateImageWrapper(EImageFormat::PNG);
	const FString Path = FPaths::Combine(Folder, FString::Printf(TEXT("frame_%04d.png"), FramesWritten));
	if (!Png.IsValid() || !Png->SetRaw(Frame.GetData(), Frame.Num() * sizeof(FColor), OutWidth, OutHeight, ERGBFormat::BGRA, 8)
		|| !FFileHelper::SaveArrayToFile(Png->GetCompressed(), *Path))
	{
		UE_LOG(LogLotfiDemoCapture, Error, TEXT("Cannot write %s"), *Path);
	}

	++FramesWritten;
	if (IsDone())
	{
		FFileHelper::SaveStringToFile(FString::Join(Rows, TEXT("\n")) + TEXT("\n"), *FPaths::Combine(Folder, TEXT("frames.csv")),
			FFileHelper::EEncodingOptions::ForceUTF8WithoutBOM);
		UE_LOG(LogLotfiDemoCapture, Display, TEXT("Wrote %d frames (%d x %d) to %s"), FramesWritten, OutWidth, OutHeight, *Folder);
		FPlatformMisc::RequestExit(false, TEXT("LotfiDemo capture complete"));
	}
}
