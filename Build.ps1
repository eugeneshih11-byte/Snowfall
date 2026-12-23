param([switch]$Test,[switch]$NativeTest)
$ErrorActionPreference='Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    if($NativeTest){ & .\native\Native.ps1; Set-Location -LiteralPath $PSScriptRoot }
    & .\native\Native.ps1 dll
    Set-Location -LiteralPath $PSScriptRoot
    $out=New-Item -ItemType Directory -Force -Path .\dist
    $metaRoot=Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\UnionMetadata'
    $winmd=Get-ChildItem -LiteralPath $metaRoot -Directory | Where-Object {$_.Name -match '^\d+\.\d+\.\d+\.\d+$'} | Sort-Object {[version]$_.Name} -Descending | ForEach-Object {Join-Path $_.FullName 'Windows.winmd'} | Where-Object {Test-Path -LiteralPath $_} | Select-Object -First 1
    if(!$winmd){throw 'The Windows 10 or 11 SDK is required.'}
    $dll='vendor\Aether.Physics2D.dll'
    if((Get-FileHash -LiteralPath $dll -Algorithm SHA256).Hash -ne '56F511BAADEF2C521D7DE983418813B075B3C2194825C7E17C06B59F267F2A78'){
        throw 'Aether.Physics2D 2.2.0 does not match the selected net40 build.'
    }
    if((Get-FileHash -LiteralPath 'vendor\QRCoder.dll' -Algorithm SHA256).Hash -ne '1FCB252A5F758D5F8AF8581A9250BC2114420E15B7FEE61DF22289D8627FADCD'){
        throw 'QRCoder 1.7.0 does not match the selected net40 build.'
    }
    if((Get-FileHash -LiteralPath 'vendor\libdatachannel\datachannel.dll' -Algorithm SHA256).Hash -ne '2C80EDAF1900E09D62A8CC71C5495F91C2A2B4606565A49B4C0C248DDF5BF2BC'){
        throw 'Unexpected libdatachannel 0.25.0 x64 binary'
    }
    Copy-Item -LiteralPath vendor\libdatachannel\datachannel.dll -Destination $out.FullName -Force
    $notices=Get-ChildItem -LiteralPath vendor\libdatachannel -Filter '*.txt' -File | Sort-Object Name | ForEach-Object {Get-Content -LiteralPath $_.FullName -Raw}
    $sourceNote='libdatachannel 0.25.0 (unmodified). Source: https://github.com/paullouisageneau/libdatachannel/tree/v0.25.0'
    (@($sourceNote)+$notices) -join ([Environment]::NewLine*2) | Set-Content -LiteralPath (Join-Path $out.FullName 'WebRTC-Notices.txt') -Encoding utf8
    function Build-DesktopProject([string]$project) {
        & dotnet build $project -c Release "-p:WindowsMetadata=$winmd" --nologo
        if($LASTEXITCODE){throw "Build failed for $project"}
    }
    Build-DesktopProject 'src\Snowfall.csproj'
    Copy-Item -LiteralPath src\bin\Release\net48\Snowfall.exe -Destination $out.FullName -Force
    Copy-Item -LiteralPath native\SnowVolume.dll,vendor\Aether-Notice.txt,vendor\QRCoder-Notice.txt,tools\Stop-Snowfall.cmd,tools\Add-Shortcuts.cmd,QuickStart.txt,LICENSE -Destination $out.FullName -Force
    if($Test){
        Build-DesktopProject 'tests\Snowfall.Tests.csproj'
        $testDir='tests\bin\Release\net48'
        Copy-Item -LiteralPath dist\SnowVolume.dll,dist\datachannel.dll -Destination $testDir -Force
        $runner=(Resolve-Path -LiteralPath "$testDir\Snowfall.Tests.exe").Path
        & $runner --package (Join-Path $out.FullName 'Snowfall.exe')
        if($LASTEXITCODE){throw 'Production executable failed its smoke test'}
        $report=New-Item -ItemType Directory -Path .\validation -Force
        # Each probe has its own DLL search directory. Never change the installation.
        $probe=New-Item -ItemType Directory -Path (Join-Path $report.FullName ('motion-'+[guid]::NewGuid().ToString('N')))
        Copy-Item -LiteralPath $runner -Destination $probe.FullName
        Set-Location -LiteralPath $probe.FullName
        & ./Snowfall.Tests.exe --motion-error missing
        if($LASTEXITCODE){throw 'Missing WebRTC DLL diagnostic failed'}
        # An unrelated native module has no WebRTC exports and must be rejected.
        Copy-Item -LiteralPath (Join-Path $out.FullName 'SnowVolume.dll') -Destination ./datachannel.dll
        & ./Snowfall.Tests.exe --motion-error version
        if($LASTEXITCODE){throw 'Incompatible WebRTC DLL diagnostic failed'}
        Set-Location -LiteralPath $report.FullName
        Remove-Item -LiteralPath (Join-Path $probe.FullName 'Snowfall.Tests.exe'),(Join-Path $probe.FullName 'datachannel.dll')
        Remove-Item -LiteralPath $probe.FullName
        $log=(& $runner | Out-String)
        $log | Set-Content -LiteralPath .\desktop.log -Encoding utf8
        $log
        if($LASTEXITCODE -ne 0 -or $log -notmatch '(?m)^PASS complete\s*$'){throw 'Desktop tests failed'}
    }
} finally { Pop-Location }
