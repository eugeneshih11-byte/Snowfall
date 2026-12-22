$ErrorActionPreference="Stop"
Set-Location -LiteralPath $PSScriptRoot
$vswhere=Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
$vs=& $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if(!$vs){throw 'C++ Build Tools are needed'}
& (Join-Path $vs 'Common7\Tools\Launch-VsDevShell.ps1') -Arch amd64 -HostArch amd64 -SkipAutomaticLocation | Out-Null
$opts='/nologo','/EHsc','/O2','/fp:precise','/MT','/std:c++17','/utf-8','/W3'
if($args -contains 'dll'){
    & cl.exe @opts /LD /Fo:SnowVolume.obj /Fe:SnowVolume.dll Snow3D.cpp /link /DYNAMICBASE /NXCOMPAT
    if($LASTEXITCODE){throw 'native library build failed'}
}else{
    & cl.exe @opts /DSNOW_TEST /Fo:Verify3D.obj /Fe:Verify3D.exe Snow3D.cpp
    if($LASTEXITCODE){throw 'native validation build failed'}
    & .\Verify3D.exe
    if($LASTEXITCODE){throw 'native validation failed'}
}
