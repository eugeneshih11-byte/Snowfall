[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Baseline,
    [Parameter(Mandatory = $true)][string]$Candidate
)
$ErrorActionPreference = 'Stop'
$names = 'desktop-24.bin', 'desktop-60.bin', 'desktop-120.bin', 'volume-fast.bin', 'volume-quality.bin'
$changed = foreach ($name in $names) {
    $before = Get-Item -LiteralPath (Join-Path $Baseline $name)
    $after = Get-Item -LiteralPath (Join-Path $Candidate $name)
    if (!$before.Length -or !$after.Length) { throw "Empty replay $name" }
    if ($before.FullName -eq $after.FullName) { throw 'Choose distinct replay directories.' }
    $expected = (Get-FileHash -LiteralPath $before.FullName -Algorithm SHA256).Hash
    $actual = (Get-FileHash -LiteralPath $after.FullName -Algorithm SHA256).Hash
    if ($expected -ne $actual) { $name }
    else { Write-Host "PASS $name ($($before.Length) bytes)" }
}
if ($changed) { throw "Replays differ in $($changed -join ', ')" }
