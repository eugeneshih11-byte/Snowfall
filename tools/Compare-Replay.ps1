[CmdletBinding()]
param(
    [string]$Baseline,
    [Parameter(Mandatory = $true)][string]$Candidate
)
$ErrorActionPreference = 'Stop'
$names = 'desktop-24.bin', 'desktop-60.bin', 'desktop-120.bin', 'volume-fast.bin', 'volume-quality.bin'
$pinned = Get-Content -LiteralPath (Join-Path $PSScriptRoot '../tests/replay-v18.1.0.json') -Raw | ConvertFrom-Json
if ($pinned.commit -cne '55f80b72b4f2a913ceb8d494625f587f1bc1aea6' -or @($pinned.sha256.PSObject.Properties).Count -ne $names.Count) {
    throw 'Invalid v18.1.0 replay manifest.'
}
$changed = foreach ($name in $names) {
    $expected = $pinned.sha256.$name
    if ($expected -notmatch '^[a-f0-9]{64}$') { throw "Invalid pinned hash for $name" }
    $after = Get-Item -LiteralPath (Join-Path $Candidate $name)
    if (!$after.Length -or $after.PSIsContainer) { throw "Empty replay $name" }
    if ($Baseline) {
        $before = Get-Item -LiteralPath (Join-Path $Baseline $name)
        if (!$before.Length -or $before.PSIsContainer) { throw "Empty reference replay $name" }
        if ($before.FullName -eq $after.FullName) { throw 'Choose distinct replay directories.' }
        $expected = (Get-FileHash -LiteralPath $before.FullName -Algorithm SHA256).Hash
    }
    $actual = (Get-FileHash -LiteralPath $after.FullName -Algorithm SHA256).Hash
    if ($expected -ne $actual) {
        Write-Host "Mismatch $name expected $expected got $actual"
        $name
    }
    else { Write-Host "PASS $name ($($after.Length) bytes)" }
}
if ($changed) { throw "Replays differ in $($changed -join ', ')" }
