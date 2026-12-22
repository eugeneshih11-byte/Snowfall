param([switch]$Test,[switch]$NativeTest)
$ErrorActionPreference='Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    if($NativeTest){ & .\native\Native.ps1; Set-Location -LiteralPath $PSScriptRoot }
    & .\native\Native.ps1 dll
    Set-Location -LiteralPath $PSScriptRoot
    $out=New-Item -ItemType Directory -Force -Path .\dist
    $fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
    $dll='vendor\Aether.Physics2D.dll'
    if((Get-FileHash -LiteralPath $dll -Algorithm SHA256).Hash -ne '56F511BAADEF2C521D7DE983418813B075B3C2194825C7E17C06B59F267F2A78'){
        throw 'Aether.Physics2D 2.2.0 does not match the selected net40 build.'
    }
    & "$fx\csc.exe" /nologo /platform:x64 /optimize+ /win32icon:src\Snowfall.ico /main:Boot /r:vendor\Aether.Physics2D.dll /resource:vendor\Aether.Physics2D.dll,Aether.Physics2D.dll /target:winexe /out:dist\Snowfall.exe /lib:"$fx\WPF" /r:UIAutomationClient.dll,UIAutomationTypes.dll,WindowsBase.dll,PresentationFramework.dll,PresentationCore.dll,System.Xaml.dll,System.Windows.Forms.dll,System.Drawing.dll src\Snowfall.cs src\SnowLink.cs src\LinkTcp.cs src\LinkDesk.cs src\LinkChecks.cs
    if($LASTEXITCODE){throw 'Desktop build failed'}
    Copy-Item -LiteralPath native\SnowVolume.dll,vendor\Aether-Notice.txt,tools\Stop-Snowfall.cmd,tools\Add-Shortcuts.cmd,QuickStart.txt -Destination $out.FullName -Force
    if($Test){
        $report=New-Item -ItemType Directory -Path .\validation -Force
        Set-Location -LiteralPath $report.FullName
        $log=(& ..\dist\Snowfall.exe test | Out-String)
        $log | Set-Content -LiteralPath .\desktop.log -Encoding utf8
        $log
        if($LASTEXITCODE -ne 0 -or $log -notmatch '(?m)^PASS complete\s*$'){throw 'Desktop tests failed'}
    }
} finally { Pop-Location }

