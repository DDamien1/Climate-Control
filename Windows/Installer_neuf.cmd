@echo off
setlocal
cd /d "%~dp0"
set "APP=%LOCALAPPDATA%\ClimateControl"
if exist "%APP%\ClimateControl.exe" (
 echo Une installation existe deja. Utilise Installer.cmd pour la mise a jour.
 pause
 exit /b 1
)
call "%~dp0Construire.cmd"
if errorlevel 1 (
 echo La compilation a echoue.
 pause
 exit /b 1
)
if not exist "%APP%" mkdir "%APP%"
if not exist "%APP%" exit /b 1
copy /Y "%~dp0dist\ClimateControl.exe.config" "%APP%\ClimateControl.exe.config" >nul
if errorlevel 1 exit /b 1
copy /Y "%~dp0dist\ClimateControl.exe" "%APP%\ClimateControl.exe" >nul
if errorlevel 1 exit /b 1
echo Climate Control 2.4 installe.
start "" "%APP%\ClimateControl.exe"
