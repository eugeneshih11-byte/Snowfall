param([switch]$Test,[switch]$NativeTest)
$ErrorActionPreference='Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    if($NativeTest){ & .\native\Native.ps1; Set-Location -LiteralPath $PSScriptRoot }
    & .\native\Native.ps1 dll
    Set-Location -LiteralPath $PSScriptRoot
    $out=New-Item -ItemType Directory -Force -Path .\dist
    $fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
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
    & "$fx\csc.exe" /nologo /platform:x64 /optimize+ /win32icon:src\Snowfall.ico /main:Boot /r:vendor\QRCoder.dll /resource:vendor\QRCoder.dll,QRCoder.dll /resource:phone\index.html,Snowfall.Phone.html /r:vendor\Aether.Physics2D.dll /resource:vendor\Aether.Physics2D.dll,Aether.Physics2D.dll /target:winexe /out:dist\Snowfall.exe /lib:"$fx\WPF" /r:"$winmd" /r:System.Runtime.dll,System.Runtime.WindowsRuntime.dll,System.Runtime.InteropServices.WindowsRuntime.dll /r:UIAutomationClient.dll,UIAutomationTypes.dll,WindowsBase.dll,PresentationFramework.dll,PresentationCore.dll,System.Xaml.dll,System.Windows.Forms.dll,System.Drawing.dll src\*.cs
    if($LASTEXITCODE){throw 'Desktop build failed'}
    Copy-Item -LiteralPath native\SnowVolume.dll,vendor\Aether-Notice.txt,vendor\QRCoder-Notice.txt,tools\Stop-Snowfall.cmd,tools\Add-Shortcuts.cmd,QuickStart.txt -Destination $out.FullName -Force
    if($Test){
        $report=New-Item -ItemType Directory -Path .\validation -Force
        Set-Location -LiteralPath $report.FullName
        $log=(& ..\dist\Snowfall.exe test | Out-String)
        $log | Set-Content -LiteralPath .\desktop.log -Encoding utf8
        $log
        if($LASTEXITCODE -ne 0 -or $log -notmatch '(?m)^PASS complete\s*$'){throw 'Desktop tests failed'}
    }
} finally { Pop-Location }

