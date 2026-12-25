@echo off
setlocal
set "SNOWFALL_FOLDER=%~dp0"
if not exist "%~dp0Snowfall.exe" exit /b 1
if not exist "%~dp0SnowVolume.dll" exit /b 1
powershell.exe -NoProfile -Command "$ErrorActionPreference='Stop'; $folder=$env:SNOWFALL_FOLDER; $exe=Join-Path $folder 'Snowfall.exe'; $w=New-Object -ComObject WScript.Shell; $menu=[Environment]::GetFolderPath('Programs'); foreach($item in @('Snowfall 3D','Snowfall Toggle')){ $link=$w.CreateShortcut((Join-Path $menu ($item+'.lnk'))); $link.TargetPath=$exe; $link.WorkingDirectory=$folder; $link.IconLocation=$exe+',0'; if($item -eq 'Snowfall Toggle'){ $link.Arguments='toggle'; if(!$link.Hotkey){$link.Hotkey='CTRL+ALT+SHIFT+S'} }else{ $link.Arguments='settings' }; $link.Save() }"
if errorlevel 1 exit /b 1
powershell.exe -NoProfile -Command "$ErrorActionPreference='Stop'; $folder=$env:SNOWFALL_FOLDER; $exe=Join-Path $folder 'Snowfall.exe'; $desktop=[Environment]::GetFolderPath('DesktopDirectory'); $title='Snowfall '+[char]0x63A7+[char]0x5236+[char]0x4E2D+[char]0x5FC3; $link=(New-Object -ComObject WScript.Shell).CreateShortcut((Join-Path $desktop ($title+'.lnk'))); $link.TargetPath=$exe; $link.Arguments='control'; $link.Description='Snowfall Control Center'; $link.WorkingDirectory=$folder; $link.IconLocation=$exe+',0'; $link.Save()"
if errorlevel 1 exit /b 1
echo Snowfall Control Center added to your desktop. Change the pause shortcut in Control Center.
endlocal

