#Requires -Version 7.3
<#
.SYNOPSIS
    Builds the installable Lotfi Unity package: a staged package folder and an npm-style tarball.

.DESCRIPTION
    1. Verifies the .meta files of the package source (tools/Update-UnityMeta.ps1 -Check).
    2. Builds src/Lotfi for netstandard2.1 in Release (the assembly Unity consumes).
    3. Stages a complete copy of unity/net.qorion.lotfi with Lotfi.dll and Lotfi.xml in Runtime/Plugins, ready to be
       committed to the "upm" branch or copied into a project's Packages folder.
    4. Verifies the staged package: .meta files, build outputs, package.json and its sample paths.
    5. Writes net.qorion.lotfi-<version>.tgz in npm pack layout (every file under "package/"), reproducibly: sorted
       entries, fixed timestamps and permissions.

    Works on Windows, Linux and macOS with PowerShell 7.3+ (System.Formats.Tar needs .NET 7) and the .NET SDK of the
    repository (global.json).

.PARAMETER OutputPath
    Where the staged package (<OutputPath>/net.qorion.lotfi) and the tarball are written. Default: unity/dist.

.PARAMETER ArtifactsPath
    The dotnet --artifacts-path for the core build (keeps bin/obj out of the repository). Default: a folder in the
    system temp directory.

.PARAMETER Configuration
    The build configuration of the core (default Release).

.EXAMPLE
    pwsh unity/build-package.ps1
    pwsh unity/build-package.ps1 -OutputPath ./out -ArtifactsPath ./out/.build
#>
[CmdletBinding()]
param(
    [string] $OutputPath = (Join-Path $PSScriptRoot 'dist'),
    [string] $ArtifactsPath = (Join-Path ([System.IO.Path]::GetTempPath()) 'lotfi-unity-artifacts'),
    [string] $Configuration = 'Release'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$packageName = 'net.qorion.lotfi'
$repository = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$source = Join-Path $PSScriptRoot $packageName
$metaTool = Join-Path $PSScriptRoot 'tools' 'Update-UnityMeta.ps1'
$coreProject = Join-Path $repository 'src' 'Lotfi' 'Lotfi.csproj'
$framework = 'netstandard2.1'

function Invoke-Step([string] $title, [scriptblock] $action) {
    Write-Host "==> $title"
    & $action
}

function Assert-ExitCode([string] $what) {
    if ($LASTEXITCODE -ne 0) {
        throw "$what failed with exit code $LASTEXITCODE."
    }
}

Invoke-Step 'Checking the .meta files of the package source' {
    & $metaTool -PackagePath $source -Check
    Assert-ExitCode 'The .meta check of the package source'
}

$manifest = Get-Content -LiteralPath (Join-Path $source 'package.json') -Raw | ConvertFrom-Json
$version = $manifest.version
if ($manifest.name -ne $packageName -or $version -notmatch '^\d+\.\d+\.\d+([-+][0-9A-Za-z.-]+)?$') {
    throw "package.json must have name '$packageName' and a semantic version, but has '$($manifest.name)' '$version'."
}

$ArtifactsPath = [System.IO.Path]::GetFullPath($ArtifactsPath)
Invoke-Step "Building $coreProject for $framework ($Configuration)" {
    dotnet build $coreProject --configuration $Configuration --framework $framework --artifacts-path $ArtifactsPath -nologo
    Assert-ExitCode 'Building the core library'
}

$builtFolder = Join-Path $ArtifactsPath 'bin' 'Lotfi' "$($Configuration.ToLowerInvariant())_$framework"
$builtFiles = @('Lotfi.dll', 'Lotfi.xml') | ForEach-Object { Join-Path $builtFolder $_ }
foreach ($file in $builtFiles) {
    if (-not (Test-Path -LiteralPath $file)) {
        throw "The build did not produce $file."
    }
}

$assemblyVersion = [System.Reflection.AssemblyName]::GetAssemblyName($builtFiles[0]).Version
if ("$($assemblyVersion.Major).$($assemblyVersion.Minor).$($assemblyVersion.Build)" -ne ($version -replace '[-+].*$', '')) {
    Write-Warning "The core assembly is version $assemblyVersion, but package.json says $version."
}

$OutputPath = [System.IO.Path]::GetFullPath($OutputPath)
$stage = Join-Path $OutputPath $packageName
Invoke-Step "Staging the package in $stage" {
    if (Test-Path -LiteralPath $stage) {
        Remove-Item -LiteralPath $stage -Recurse -Force
    }

    [void][System.IO.Directory]::CreateDirectory($OutputPath)
    Copy-Item -LiteralPath $source -Destination $stage -Recurse
    foreach ($leftover in @('Lotfi.dll', 'Lotfi.xml', 'Lotfi.pdb')) {
        $path = Join-Path $stage 'Runtime' 'Plugins' $leftover
        if (Test-Path -LiteralPath $path) {
            Remove-Item -LiteralPath $path
        }
    }

    foreach ($file in $builtFiles) {
        Copy-Item -LiteralPath $file -Destination (Join-Path $stage 'Runtime' 'Plugins')
    }
}

Invoke-Step 'Checking the staged package' {
    & $metaTool -PackagePath $stage -Check -RequireBuildOutputs
    Assert-ExitCode 'The .meta check of the staged package'

    $staged = Get-Content -LiteralPath (Join-Path $stage 'package.json') -Raw | ConvertFrom-Json
    foreach ($sample in @($staged.samples)) {
        $samplePath = Join-Path $stage $sample.path
        if (-not (Test-Path -LiteralPath $samplePath -PathType Container)) {
            throw "package.json lists the sample '$($sample.displayName)' at '$($sample.path)', which does not exist."
        }
    }
}

$tarball = Join-Path $OutputPath "$packageName-$version.tgz"
Invoke-Step "Writing $tarball" {
    # npm pack layout and conventions: entries under "package/", regular files only, mode 0644, the fixed timestamp
    # npm uses (1985-10-26 08:15:00 UTC), ordinal path order. Identical inputs give an identical archive.
    $timestamp = [DateTimeOffset]::new(1985, 10, 26, 8, 15, 0, [TimeSpan]::Zero)
    $mode = [System.IO.UnixFileMode]'UserRead, UserWrite, GroupRead, OtherRead'
    $names = [System.Collections.Generic.List[string]]::new()
    foreach ($file in Get-ChildItem -LiteralPath $stage -Recurse -File) {
        $names.Add([System.IO.Path]::GetRelativePath($stage, $file.FullName).Replace('\', '/'))
    }

    $names.Sort([System.StringComparer]::Ordinal)

    $stream = [System.IO.File]::Create($tarball)
    try {
        $gzip = [System.IO.Compression.GZipStream]::new($stream, [System.IO.Compression.CompressionLevel]::Optimal)
        try {
            # Ustar entries carry no extended attributes (pax would record access and change times).
            $writer = [System.Formats.Tar.TarWriter]::new($gzip, [System.Formats.Tar.TarEntryFormat]::Ustar, $false)
            try {
                foreach ($name in $names) {
                    $entry = [System.Formats.Tar.UstarTarEntry]::new([System.Formats.Tar.TarEntryType]::RegularFile, "package/$name")
                    $entry.ModificationTime = $timestamp
                    $entry.Mode = $mode
                    $content = [System.IO.File]::OpenRead((Join-Path $stage $name))
                    try {
                        $entry.DataStream = $content
                        $writer.WriteEntry($entry)
                    }
                    finally {
                        $content.Dispose()
                    }
                }
            }
            finally {
                $writer.Dispose()
            }
        }
        finally {
            $gzip.Dispose()
        }
    }
    finally {
        $stream.Dispose()
    }
}

$fileCount = (Get-ChildItem -LiteralPath $stage -Recurse -File).Count
$hash = (Get-FileHash -LiteralPath $tarball -Algorithm SHA256).Hash.ToLowerInvariant()
Write-Host ''
Write-Host "Package  $packageName $version ($fileCount files)"
Write-Host "Staged   $stage"
Write-Host "Tarball  $tarball ($((Get-Item -LiteralPath $tarball).Length) bytes, sha256 $hash)"
