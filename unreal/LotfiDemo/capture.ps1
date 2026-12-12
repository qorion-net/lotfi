#requires -Version 7.0
<#
.SYNOPSIS
    Records the NPC demo: PNG frames, an MP4, a palette-optimised GIF and a few stills.

.DESCRIPTION
    Runs the demo with -game -RenderOffscreen (no window) in its deterministic capture mode: a fixed 30 frames per second
    of simulated time, rendered at 2560 x 1440 and averaged down to 1280 x 720 PNG frames. Then assembles, with ffmpeg:
      demo.mp4   H.264, 1280 x 720, 30 fps
      demo.gif   760 px wide, 15 fps, one palette for the whole clip (palettegen / paletteuse)
      stills\    one PNG per behaviour shown (attack, circle, flee), plus the first and the last frame
    The same seed and start time always give the same frames.

.PARAMETER EnginePath
    The Unreal Engine installation. Default: the launcher's UE 5.8.

.PARAMETER OutDir
    The output folder (frames\, stills\, demo.mp4, demo.gif, capture.log). Default: lotfi-demo-capture in the temp folder.

.PARAMETER Start
    Simulated seconds skipped before the first frame. With seed 3, 1.5 s to 15.5 s shows attack, circle and flee.

.PARAMETER Seconds
    Length of the clip in simulated seconds.

.EXAMPLE
    pwsh unreal/LotfiDemo/capture.ps1
    pwsh unreal/LotfiDemo/capture.ps1 -Seed 7 -Start 0 -Seconds 20 -OutDir D:\captures\seed7
#>
param(
    [string]$EnginePath = "C:\Program Files\Epic Games\UE_5.8",
    [string]$OutDir = (Join-Path ([System.IO.Path]::GetTempPath()) "lotfi-demo-capture"),
    [int]$Seed = 3,
    [double]$Start = 1.5,
    [double]$Seconds = 14.0,
    [int]$GifWidth = 760,
    [int]$GifFps = 15,
    [switch]$SkipBuild
)

$ErrorActionPreference = "Stop"
$Project = Join-Path $PSScriptRoot "LotfiDemo.uproject"
$Editor = Join-Path $EnginePath "Engine\Binaries\Win64\UnrealEditor-Cmd.exe"
$BuildBat = Join-Path $EnginePath "Engine\Build\BatchFiles\Build.bat"
if (-not (Get-Command ffmpeg -ErrorAction SilentlyContinue)) { throw "ffmpeg is not on PATH" }
$OutDir = [System.IO.Path]::GetFullPath($OutDir)
$Frames = Join-Path $OutDir "frames"
$Stills = Join-Path $OutDir "stills"
Remove-Item -Recurse -Force $Frames, $Stills -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force $Frames, $Stills | Out-Null
$Invariant = [System.Globalization.CultureInfo]::InvariantCulture

function Invoke-Logged([string]$Program, [string]$Arguments, [string]$Log) {
    $Process = Start-Process -FilePath $Program -ArgumentList $Arguments -NoNewWindow -PassThru -RedirectStandardOutput $Log -RedirectStandardError "$Log.stderr"
    $Process.WaitForExit()
    return $Process.ExitCode
}

if (-not $SkipBuild) {
    $Code = Invoke-Logged $BuildBat "LotfiDemoEditor Win64 Development `"-Project=$Project`" -WaitMutex -NoHotReload" (Join-Path $OutDir "build.log")
    if ($Code -ne 0) { throw "The build failed (exit code $Code); see $(Join-Path $OutDir 'build.log')" }
}

# 1. Frames. -RenderOffscreen renders without creating a visible window.
$StartText = $Start.ToString($Invariant)
$SecondsText = $Seconds.ToString($Invariant)
$Arguments = "`"$Project`" -game -RenderOffscreen -windowed -ResX=2560 -ResY=1440 -LotfiCapture=`"$Frames`" -LotfiCaptureStart=$StartText -LotfiCaptureSeconds=$SecondsText -LotfiSeed=$Seed -unattended -nosplash -nopause -NoSound -stdout -ABSLOG=`"$(Join-Path $OutDir 'capture.log')`""
$Code = Invoke-Logged $Editor $Arguments (Join-Path $OutDir "capture.stdout.txt")
$Written = @(Get-ChildItem $Frames -Filter "frame_*.png")
$Expected = [int][Math]::Round($Seconds * 30)
if ($Code -ne 0 -or $Written.Count -ne $Expected) { throw "Capture failed: exit code $Code, $($Written.Count) of $Expected frames; see $(Join-Path $OutDir 'capture.log')" }

# 2. MP4 and GIF.
$Mp4 = Join-Path $OutDir "demo.mp4"
$Gif = Join-Path $OutDir "demo.gif"
$Palette = Join-Path $OutDir "palette.png"
$Pattern = Join-Path $Frames "frame_%04d.png"
& ffmpeg -hide_banner -loglevel error -y -framerate 30 -i $Pattern -c:v libx264 -preset slow -crf 16 -pix_fmt yuv420p -movflags +faststart $Mp4
$Filters = "fps=$GifFps,scale=${GifWidth}:-1:flags=lanczos"
& ffmpeg -hide_banner -loglevel error -y -framerate 30 -i $Pattern -vf "$Filters,palettegen=max_colors=128:stats_mode=full" $Palette
& ffmpeg -hide_banner -loglevel error -y -framerate 30 -i $Pattern -i $Palette -lavfi "$Filters [x]; [x][1:v] paletteuse=dither=none:diff_mode=rectangle" -loop 0 $Gif
Remove-Item -Force $Palette

# 3. Stills: the first and last frame, and the middle of the longest stretch of each behaviour (frames.csv).
$Rows = @(Import-Csv (Join-Path $Frames "frames.csv"))
$Picks = [ordered]@{ "start" = 0; "end" = $Rows.Count - 1 }
foreach ($Behaviour in @("attack", "circle", "flee")) {
    $Best = $null
    $RunStart = -1
    for ($Index = 0; $Index -le $Rows.Count; $Index++) {
        $Inside = $Index -lt $Rows.Count -and $Rows[$Index].behaviour -eq $Behaviour
        if ($Inside -and $RunStart -lt 0) { $RunStart = $Index }
        if (-not $Inside -and $RunStart -ge 0) {
            if ($null -eq $Best -or ($Index - $RunStart) -gt ($Best[1] - $Best[0])) { $Best = @($RunStart, $Index) }
            $RunStart = -1
        }
    }

    if ($null -ne $Best) { $Picks[$Behaviour] = [int](($Best[0] + $Best[1] - 1) / 2) }
}

foreach ($Name in $Picks.Keys) {
    $Frame = $Picks[$Name]
    Copy-Item (Join-Path $Frames ("frame_{0:D4}.png" -f $Frame)) (Join-Path $Stills ("{0}-frame{1:D4}.png" -f $Name, $Frame))
}

Write-Host "Frames: $Frames ($($Written.Count))"
Write-Host ("MP4:    {0} ({1:N1} MB)" -f $Mp4, ((Get-Item $Mp4).Length / 1MB))
Write-Host ("GIF:    {0} ({1:N1} MB)" -f $Gif, ((Get-Item $Gif).Length / 1MB))
Write-Host "Stills: $Stills"
Get-ChildItem $Stills | ForEach-Object { Write-Host "        $($_.Name)" }
