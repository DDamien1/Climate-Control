@echo off
setlocal
set "APP=%LOCALAPPDATA%\ClimateControl"
tasklist /FI "IMAGENAME eq ClimateControl.exe" /NH | find /I "ClimateControl.exe" >nul
if not errorlevel 1 (
 echo Quitte d'abord Climate Control depuis la zone de notification.
 pause
 exit /b 1
)
if not exist "%APP%\ClimateControl.v23backup.exe" (
 echo Aucune sauvegarde de la version precedente.
 pause
 exit /b 1
)
choice /M "Restaurer le programme precedent"
if errorlevel 2 exit /b 0
copy /Y "%APP%\ClimateControl.v23backup.exe" "%APP%\ClimateControl.exe" >nul
if errorlevel 1 (
 echo Restauration impossible.
 pause
 exit /b 1
)
if exist "%APP%\ClimateControl.v23backup.exe.config" (
 copy /Y "%APP%\ClimateControl.v23backup.exe.config" "%APP%\ClimateControl.exe.config" >nul
) else (
 if exist "%APP%\ClimateControl.exe.config" del "%APP%\ClimateControl.exe.config"
)
start "" "%APP%\ClimateControl.exe"
