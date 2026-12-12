#Requires -Version 7.2
<#
.SYNOPSIS
    Compares self-check result files of the Unity test project value by value.

.DESCRIPTION
    The Editor test EditorSelfCheckTests and the players' -lotfiSelfCheck mode write the same result file format (see
    unity/TestProject/Assets/LotfiTestProject/Runtime/Conformance/ResultFile.cs): every golden value ("v" lines) and every
    decision of the NPC demo ("npc" lines) as the bits of a double. This script compares each file with the first one
    and reports how many values are bit-identical and the largest absolute difference. Two NaNs count as identical even
    when their bits differ (Mono gives the x86 default NaN 0xFFF8…, IL2CPP the C++ quiet NaN 0x7FF8…); how many values
    differ only that way is reported separately. It exits with 1 when a file did not pass, lacks values of the reference,
    or differs in any other bit (unless -AllowDifferences).

.EXAMPLE
    pwsh unity/tools/Compare-SelfCheck.ps1 editor.txt mono.txt il2cpp.txt
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory, ValueFromRemainingArguments)] [string[]] $Files,
    [switch] $AllowDifferences
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Read-Result([string] $path) {
    $values = [System.Collections.Generic.Dictionary[string, long]]::new()
    $result = 'missing'
    foreach ($line in [System.IO.File]::ReadLines($path)) {
        $fields = $line.Split("`t")
        switch ($fields[0]) {
            'v' { $values["v $($fields[1]) $($fields[2]) $($fields[3])"] = [Convert]::ToInt64($fields[4], 16) }
            'npc' {
                for ($i = 2; $i -lt $fields.Length; $i++) {
                    $values["npc $($fields[1]) $($i - 2)"] = [Convert]::ToInt64($fields[$i], 16)
                }
            }
            'result' { $result = $fields[1] }
        }
    }

    return [pscustomobject]@{ Path = $path; Values = $values; Result = $result }
}

$results = @($Files | ForEach-Object { Read-Result (Resolve-Path -LiteralPath $_).Path })
$reference = $results[0]
$failed = $false
foreach ($result in $results) {
    if ($result.Result -ne 'PASS') {
        Write-Host "$($result.Path): result $($result.Result)"
        $failed = $true
    }
}

foreach ($other in $results | Select-Object -Skip 1) {
    $identical = 0
    $nanBits = 0
    $different = 0
    $missing = 0
    $maxDelta = 0.0
    $worst = ''
    foreach ($entry in $reference.Values.GetEnumerator()) {
        $bits = 0L
        if (-not $other.Values.TryGetValue($entry.Key, [ref] $bits)) {
            $missing++
            continue
        }

        if ($bits -eq $entry.Value) {
            $identical++
            continue
        }

        $a = [BitConverter]::Int64BitsToDouble($entry.Value)
        $b = [BitConverter]::Int64BitsToDouble($bits)
        if ([double]::IsNaN($a) -and [double]::IsNaN($b)) {
            $identical++
            $nanBits++
            continue
        }

        $different++
        $delta = [Math]::Abs($a - $b)
        if ([double]::IsNaN($delta) -or $delta -gt $maxDelta) {
            $maxDelta = $delta
            $worst = "$($entry.Key): $($a.ToString('R', [cultureinfo]::InvariantCulture)) vs $($b.ToString('R', [cultureinfo]::InvariantCulture))"
        }
    }

    $golden = @($reference.Values.Keys | Where-Object { $_.StartsWith('v ') }).Count
    $npc = $reference.Values.Count - $golden
    $summary = "$([System.IO.Path]::GetFileName($other.Path)) vs $([System.IO.Path]::GetFileName($reference.Path)): $identical of $($reference.Values.Count) values identical ($golden golden, $npc NPC; $nanBits of them NaN with other NaN bits), $different different, $missing missing, max |Δ| $($maxDelta.ToString('R', [cultureinfo]::InvariantCulture))"
    Write-Host $summary
    if ($different -gt 0) {
        Write-Host "  worst: $worst"
    }

    if ($missing -gt 0 -or ($different -gt 0 -and -not $AllowDifferences)) {
        $failed = $true
    }
}

exit ([int]$failed)
