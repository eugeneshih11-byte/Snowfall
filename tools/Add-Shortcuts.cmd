@echo off
setlocal
set "SNOWFALL_FOLDER=%~dp0"
if not exist "%~dp0Snowfall.exe" exit /b 1
if not exist "%~dp0SnowVolume.dll" exit /b 1
powershell.exe -NoProfile -Command "$ErrorActionPreference='Stop'; $folder=$env:SNOWFALL_FOLDER; $exe=Join-Path $folder 'Snowfall.exe'; $w=New-Object -ComObject WScript.Shell; $menu=[Environment]::GetFolderPath('Programs'); foreach($item in @('Snowfall 3D','Snowfall Toggle')){ $link=$w.CreateShortcut((Join-Path $menu ($item+'.lnk'))); $link.TargetPath=$exe; $link.WorkingDirectory=$folder; $link.IconLocation=$exe+',0'; if($item -eq 'Snowfall Toggle'){ $link.Arguments='toggle'; $link.Hotkey='CTRL+ALT+SHIFT+S' }else{ $link.Arguments='settings' }; $link.Save() }"
if errorlevel 1 exit /b 1
echo Snowfall shortcuts added. Use Ctrl+Alt+Shift+S to toggle desktop snow.
endlocal

