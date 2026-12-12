#Requires -Version 7.2
<#
.SYNOPSIS
    Generates or verifies the .meta files of the Lotfi Unity package.

.DESCRIPTION
    Packages installed from git or a tarball are read-only, so Unity cannot create .meta files for them: every file and
    folder must ship with one. This script writes and checks them:

      guid  = the GUID of the existing .meta, which never changes: scenes, prefabs and users' projects refer to assets
              by it. Move or rename an asset together with its .meta. An asset without a .meta gets
              MD5("net.qorion.lotfi/" + <path relative to the package root, with forward slashes>), as 32 hex digits
      body  = the importer block for the asset's type (folder, C# script, asmdef, text, scene, DLL, USS style sheet, .fll/.fis model)

    Without -Check it writes missing or outdated .meta files and deletes orphaned ones; running it twice changes nothing.
    With -Check it changes nothing and exits with code 1 if any .meta is missing, outdated or orphaned, if an asset has no
    importer rule, or if a scene or asset references a GUID that no .meta in the package defines.

    Unity ignores names that start with "." or end with "~". Documentation~ therefore has no .meta files. Samples~ is
    different: Unity copies a sample folder into Assets/ when the user imports it, .meta files included, so everything
    inside a sample folder (Samples~/<Sample>/...) has a .meta; Samples~ and the sample folders themselves do not.

    Runtime/Plugins/Lotfi.dll and Lotfi.xml are build output (see build-package.ps1): their .meta files are committed,
    the files themselves are not. They are only required with -RequireBuildOutputs.

.PARAMETER PackagePath
    The package root (the folder that contains package.json). Defaults to ../net.qorion.lotfi next to this script.

.PARAMETER Check
    Verify only; exit with code 1 on any problem.

.PARAMETER RequireBuildOutputs
    Also require the build outputs (Lotfi.dll, Lotfi.xml) to be present, e.g. when checking a staged package.

.EXAMPLE
    pwsh unity/tools/Update-UnityMeta.ps1
    pwsh unity/tools/Update-UnityMeta.ps1 -Check
#>
[CmdletBinding()]
param(
    [string] $PackagePath = (Join-Path $PSScriptRoot '..' 'net.qorion.lotfi'),
    [switch] $Check,
    [switch] $RequireBuildOutputs
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$PackageName = 'net.qorion.lotfi'
$ImporterScript = 'Editor/FuzzyModelImporter.cs'
$BuildOutputs = @('Runtime/Plugins/Lotfi.dll', 'Runtime/Plugins/Lotfi.xml')
$BuiltinGuids = @('0000000000000000e000000000000000', '0000000000000000f000000000000000')
$GuidReferencingExtensions = @('.unity', '.prefab', '.asset', '.mat')

# The GUID of an asset: the one its .meta already has, otherwise a new one derived from the path.
function Get-AssetGuid([string] $relativePath) {
    $metaPath = Join-Path $root ($relativePath + '.meta')
    if (Test-Path -LiteralPath $metaPath) {
        $match = [regex]::Match([System.IO.File]::ReadAllText($metaPath), '(?m)^guid: ([0-9a-f]{32})\s*$')
        if ($match.Success) {
            return $match.Groups[1].Value
        }
    }

    return Get-MetaGuid $relativePath
}

function Get-MetaGuid([string] $relativePath) {
    $bytes = [System.Text.Encoding]::UTF8.GetBytes("$PackageName/$relativePath")
    return [Convert]::ToHexString([System.Security.Cryptography.MD5]::HashData($bytes)).ToLowerInvariant()
}

function Get-ImporterBody([string] $relativePath, [bool] $isFolder) {
    if ($isFolder) {
        return @(
            'folderAsset: yes'
            'DefaultImporter:'
            '  externalObjects: {}'
            '  userData: '
            '  assetBundleName: '
            '  assetBundleVariant: '
        )
    }

    $fileName = [System.IO.Path]::GetFileName($relativePath)
    $extension = [System.IO.Path]::GetExtension($relativePath).ToLowerInvariant()
    switch ($extension) {
        '.cs' {
            return @(
                'MonoImporter:'
                '  externalObjects: {}'
                '  serializedVersion: 2'
                '  defaultReferences: []'
                '  executionOrder: 0'
                '  icon: {instanceID: 0}'
                '  userData: '
                '  assetBundleName: '
                '  assetBundleVariant: '
            )
        }
        '.asmdef' {
            return @(
                'AssemblyDefinitionImporter:'
                '  externalObjects: {}'
                '  userData: '
                '  assetBundleName: '
                '  assetBundleVariant: '
            )
        }
        '.dll' {
            # Managed plugin for any platform, auto-referenced (Unity's default for a managed DLL).
            return @(
                'PluginImporter:'
                '  externalObjects: {}'
                '  serializedVersion: 2'
                '  iconMap: {}'
                '  executionOrder: {}'
                '  defineConstraints: []'
                '  isPreloaded: 0'
                '  isOverridable: 0'
                '  isExplicitlyReferenced: 0'
                '  validateReferences: 1'
                '  platformData:'
                '  - first:'
                '      Any: '
                '    second:'
                '      enabled: 1'
                '      settings: {}'
                '  - first:'
                '      Editor: Editor'
                '    second:'
                '      enabled: 0'
                '      settings:'
                '        DefaultValueInitialized: true'
                '  - first:'
                '      Windows Store Apps: WindowsStoreApps'
                '    second:'
                '      enabled: 0'
                '      settings:'
                '        CPU: AnyCPU'
                '  userData: '
                '  assetBundleName: '
                '  assetBundleVariant: '
            )
        }
        { $_ -in '.fll', '.fis' } {
            # Imported by Lotfi's ScriptedImporter; integrationMode 0 = As Written.
            return @(
                'ScriptedImporter:'
                '  internalIDToNameTable: []'
                '  externalObjects: {}'
                '  serializedVersion: 2'
                '  userData: '
                '  assetBundleName: '
                '  assetBundleVariant: '
                "  script: {fileID: 11500000, guid: $(Get-AssetGuid $ImporterScript), type: 3}"
                '  integrationMode: 0'
            )
        }
        '.uss' {
            # UI Toolkit style sheet, imported by Unity's built-in StyleSheetImporter (script 12385).
            return @(
                'ScriptedImporter:'
                '  internalIDToNameTable: []'
                '  externalObjects: {}'
                '  serializedVersion: 2'
                '  userData: '
                '  assetBundleName: '
                '  assetBundleVariant: '
                '  script: {fileID: 12385, guid: 0000000000000000e000000000000000, type: 0}'
                '  disableValidation: 0'
            )
        }
        '.unity' {
            return @(
                'DefaultImporter:'
                '  externalObjects: {}'
                '  userData: '
                '  assetBundleName: '
                '  assetBundleVariant: '
            )
        }
        { $_ -eq '.json' -and $relativePath -eq 'package.json' } {
            return @(
                'PackageManifestImporter:'
                '  externalObjects: {}'
                '  userData: '
                '  assetBundleName: '
                '  assetBundleVariant: '
            )
        }
        { $_ -in '.md', '.txt', '.xml', '.json', '.bytes' } {
            return @(
                'TextScriptImporter:'
                '  externalObjects: {}'
                '  userData: '
                '  assetBundleName: '
                '  assetBundleVariant: '
            )
        }
        default {
            throw "No importer rule for '$relativePath' ($fileName); add one to $PSCommandPath."
        }
    }
}

function Get-ExpectedMeta([string] $relativePath, [bool] $isFolder) {
    $lines = @('fileFormatVersion: 2', "guid: $(Get-AssetGuid $relativePath)") + (Get-ImporterBody $relativePath $isFolder)
    return ($lines -join "`n") + "`n"
}

# Whether Unity imports the item at this path (relative, forward slashes) and therefore needs a .meta for it.
function Test-NeedsMeta([string] $relativePath) {
    $segments = $relativePath.Split('/')
    foreach ($segment in $segments) {
        if ($segment.StartsWith('.')) {
            return $false
        }
    }

    if ($segments[0] -eq 'Samples~') {
        if ($segments.Count -lt 3) {
            return $false
        }

        $segments = $segments[2..($segments.Count - 1)]
    }

    foreach ($segment in $segments) {
        if ($segment.EndsWith('~')) {
            return $false
        }
    }

    return $true
}

$root = (Resolve-Path -LiteralPath $PackagePath).Path
if (-not (Test-Path -LiteralPath (Join-Path $root 'package.json'))) {
    throw "'$root' is not a package root (no package.json)."
}

$problems = [System.Collections.Generic.List[string]]::new()
$changes = [System.Collections.Generic.List[string]]::new()
$expected = [ordered]@{}   # asset path -> is folder

foreach ($item in Get-ChildItem -LiteralPath $root -Recurse -Force) {
    $relative = [System.IO.Path]::GetRelativePath($root, $item.FullName).Replace('\', '/')
    if ($item.Name.EndsWith('.meta') -and -not $item.PSIsContainer) {
        continue
    }

    if ($relative -eq 'Samples~' -and $item.PSIsContainer) {
        foreach ($sample in Get-ChildItem -LiteralPath $item.FullName -Force -File) {
            $problems.Add("Samples~/$($sample.Name): files directly in Samples~ are not part of any sample; move it into a sample folder.")
        }
    }

    if (Test-NeedsMeta $relative) {
        $expected[$relative] = [bool]$item.PSIsContainer
    }
}

foreach ($output in $BuildOutputs) {
    # The folder of the build outputs exists in the repository only through their committed .meta files.
    $folder = [System.IO.Path]::GetDirectoryName($output).Replace('\', '/')
    if (-not $expected.Contains($folder)) {
        $expected[$folder] = $true
        if (-not $Check) {
            [void][System.IO.Directory]::CreateDirectory((Join-Path $root $folder))
        }
    }

    if (-not $expected.Contains($output)) {
        if ($RequireBuildOutputs) {
            $problems.Add("$output is missing; run build-package.ps1 (it builds the core for netstandard2.1 and copies it here).")
        }

        $expected[$output] = $false
    }
}

$guids = @{}
foreach ($entry in $expected.GetEnumerator()) {
    $relative = $entry.Key
    $metaPath = Join-Path $root ($relative + '.meta')
    try {
        $content = Get-ExpectedMeta $relative $entry.Value
    }
    catch {
        $problems.Add($_.Exception.Message)
        continue
    }

    $guid = Get-AssetGuid $relative
    if ($guids.ContainsKey($guid)) {
        $problems.Add("GUID collision between '$relative' and '$($guids[$guid])'.")
    }

    $guids[$guid] = $relative
    $actual = if (Test-Path -LiteralPath $metaPath) { [System.IO.File]::ReadAllText($metaPath) } else { $null }
    if ($actual -ceq $content) {
        continue
    }

    $reason = if ($null -eq $actual) { 'missing' } else { 'outdated' }
    if ($Check) {
        $problems.Add("$relative.meta is $reason.")
    }
    else {
        [System.IO.File]::WriteAllText($metaPath, $content, [System.Text.UTF8Encoding]::new($false))
        $changes.Add("wrote $relative.meta ($reason)")
    }
}

foreach ($meta in Get-ChildItem -LiteralPath $root -Recurse -Force -Filter '*.meta' -File) {
    $relativeMeta = [System.IO.Path]::GetRelativePath($root, $meta.FullName).Replace('\', '/')
    $asset = $relativeMeta.Substring(0, $relativeMeta.Length - '.meta'.Length)
    if ($expected.Contains($asset)) {
        continue
    }

    $why = if (Test-Path -LiteralPath (Join-Path $root $asset)) { 'Unity does not import its asset' } else { 'its asset does not exist' }
    if ($Check) {
        $problems.Add("$relativeMeta is orphaned: $why.")
    }
    else {
        Remove-Item -LiteralPath $meta.FullName
        $changes.Add("deleted $relativeMeta ($why)")
    }
}

# Every GUID that a scene or asset in the package refers to must be defined by a .meta of the package.
foreach ($entry in $expected.GetEnumerator()) {
    if ($entry.Value -or $GuidReferencingExtensions -notcontains [System.IO.Path]::GetExtension($entry.Key).ToLowerInvariant()) {
        continue
    }

    $text = [System.IO.File]::ReadAllText((Join-Path $root $entry.Key))
    foreach ($match in [regex]::Matches($text, 'guid: ([0-9a-f]{32})')) {
        $guid = $match.Groups[1].Value
        if ($BuiltinGuids -notcontains $guid -and -not $guids.ContainsKey($guid)) {
            $problems.Add("$($entry.Key) references GUID $guid, which no .meta in the package defines.")
        }
    }
}

foreach ($change in $changes) {
    Write-Host $change
}

if ($problems.Count -gt 0) {
    foreach ($problem in $problems) {
        Write-Host "error: $problem"
    }

    $hint = if ($Check) { ' Run unity/tools/Update-UnityMeta.ps1 without -Check to fix generated files.' } else { '' }
    Write-Error "$($problems.Count) problem(s) with the .meta files of $root.$hint" -ErrorAction Continue
    exit 1
}

$mode = if ($Check) { 'verified' } else { 'up to date' }
Write-Host "$($expected.Count) .meta files $mode in $root ($($changes.Count) change(s))."
exit 0
