@echo off
setlocal
cd /d "%~dp0"
set "PLUGIN=%APPDATA%\Elgato\StreamDeck\Plugins\com.nox.climatecontrol.sdPlugin"
set "BACKUP=%LOCALAPPDATA%\ClimateControl\StreamDeckPluginBackup_preinstall"
if not exist "%LOCALAPPDATA%\ClimateControl\ClimateControl.exe" (
 echo Installe Climate Control 2.4 avant le plugin.
 pause
 exit /b 1
)
if not exist "%APPDATA%\Elgato\StreamDeck\Plugins" (
 echo Lance le logiciel Stream Deck une premiere fois.
 pause
 exit /b 1
)
tasklist /FI "IMAGENAME eq StreamDeck.exe" /NH | find /I "StreamDeck.exe" >nul
if not errorlevel 1 (
 echo Quitte Stream Deck completement, puis relance ce fichier.
 pause
 exit /b 1
)
choice /M "Installer le plugin Climate Control 1.1"
if errorlevel 2 exit /b 0
if exist "%PLUGIN%\manifest.json" (
 if not exist "%BACKUP%\manifest.json" (
  xcopy "%PLUGIN%\*" "%BACKUP%\" /E /I /Y >nul
  if errorlevel 2 (
   echo Sauvegarde impossible, installation annulee.
   pause
   exit /b 1
  )
 )
)
xcopy "%~dp0com.nox.climatecontrol.sdPlugin\*" "%PLUGIN%\" /E /I /Y >nul
if errorlevel 2 (
 echo Copie incomplete. Si une version existait, sa sauvegarde est dans "%BACKUP%".
 pause
 exit /b 1
)
echo Plugin copie. Relance Stream Deck et cherche Climate Control.
pause
