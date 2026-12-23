param([Parameter(Mandatory=$true)][string]$Destination)
$ErrorActionPreference='Stop'
$source = Join-Path (Split-Path -Parent $PSScriptRoot) 'dist'
$expected = @(
    'Snowfall.exe','SnowVolume.dll','datachannel.dll','QuickStart.txt','LICENSE',
    'Add-Shortcuts.cmd','Stop-Snowfall.cmd','Aether-Notice.txt','QRCoder-Notice.txt','WebRTC-Notices.txt'
)
$files=Get-ChildItem -LiteralPath $source -Force
$diff=Compare-Object -ReferenceObject $expected -DifferenceObject $files.Name
if ($diff -or ($files | Where-Object { $_.PSIsContainer -or $_.Length -eq 0 })) {
    throw "Unexpected distribution contents. Use a clean dist folder. $($diff.InputObject)"
}
$binary = [IO.File]::ReadAllBytes((Join-Path $source 'Snowfall.exe'))
$metadata = [Text.Encoding]::ASCII.GetString($binary)
if ($metadata -match 'Snowfall\.pdb' -or $metadata.Contains((Split-Path -Parent $PSScriptRoot) + '\')) {
    throw 'Build paths must not be present in the portable executable.'
}
$destinationPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Destination)
if ([IO.Path]::GetExtension($destinationPath) -ne '.zip') { throw 'A .zip destination is required.' }
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory($source,$destinationPath)
$archive=[IO.Compression.ZipFile]::OpenRead($destinationPath)
try {
    if (Compare-Object -ReferenceObject $expected -DifferenceObject $archive.Entries.FullName) {
        throw 'ZIP file list mismatch'
    }
    foreach ($entry in $archive.Entries) {
        $stream=$entry.Open()
        try {
            $hash=(Get-FileHash -InputStream $stream -Algorithm SHA256).Hash
            if ($hash -ne (Get-FileHash -LiteralPath (Join-Path $source $entry.FullName)).Hash) {
                throw "Archived bytes differ for $($entry.Name)"
            }
        } finally { $stream.Dispose() }
    }
} finally { $archive.Dispose() }
Get-FileHash -LiteralPath $destinationPath -Algorithm SHA256
