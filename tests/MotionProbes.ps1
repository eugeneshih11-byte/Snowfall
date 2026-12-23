param(
    [Parameter(Mandatory)][string]$Runner,
    [Parameter(Mandatory)][string]$Report,
    [Parameter(Mandatory)][string]$NativeLibrary
)
$ErrorActionPreference='Stop'

# Each case starts a fresh process in its own isolated DLL search directory.
# The test never modifies the installed VC runtime or the distribution.
function Test-MotionFailure([string]$Expected) {
    & .\Snowfall.Tests.exe --motion-error $Expected
    if($LASTEXITCODE){throw "Motion diagnostic failed for $Expected"}
}

$probe=New-Item -ItemType Directory -Path (Join-Path $Report ('motion-'+[guid]::NewGuid().ToString('N')))
Push-Location -LiteralPath $probe.FullName
try {
    Copy-Item -LiteralPath $Runner -Destination .\Snowfall.Tests.exe
    Test-MotionFailure missing

    # The loader should distinguish a bad image, a library without the
    # required exports and a valid library with a missing dependency.
    Set-Content -LiteralPath .\datachannel.dll -Value 'not a native library' -Encoding ascii
    Test-MotionFailure format
    Copy-Item -LiteralPath $NativeLibrary -Destination .\datachannel.dll -Force
    Test-MotionFailure version

    # The native build already selected the x64 MSVC tools. Generate an
    # import library only. There is deliberately no matching dependency DLL.
    @('LIBRARY SnowfallAbsentTestRuntime.dll','EXPORTS','    TestDependency') |
        Set-Content -LiteralPath .\Fixture.def -Encoding ascii
    & lib.exe /nologo /machine:x64 /def:Fixture.def /out:Fixture.lib
    if($LASTEXITCODE){throw 'Cannot create the test import library'}
    $fixture=Join-Path $PSScriptRoot 'MotionDependency.cpp'
    & cl.exe /nologo /LD /MT /Fo:Fixture.obj /Fe:datachannel.dll $fixture Fixture.lib
    if($LASTEXITCODE){throw 'Cannot build the dependency fixture'}
    Test-MotionFailure dependency
} finally {
    Pop-Location
}
# Keep the failure directory for diagnosis if any step above threw.
Get-ChildItem -LiteralPath $probe.FullName -File | Remove-Item
Remove-Item -LiteralPath $probe.FullName
