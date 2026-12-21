@echo off
setlocal
cd /d "%~dp0"
set "APP=%LOCALAPPDATA%\ClimateControl"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
 echo Compilateur .NET Framework introuvable. Contacte Nox.
 pause
 exit /b 1
)
if not exist "%APP%\ClimateControl.exe" (
 echo Cette mise a jour necessite Climate Control deja installe.
 pause
 exit /b 1
)
tasklist /FI "IMAGENAME eq ClimateControl.exe" /NH | find /I "ClimateControl.exe" >nul
if not errorlevel 1 (
 echo Quitte Climate Control depuis la zone de notification, puis relance.
 pause
 exit /b 1
)
echo Compilation de Climate Control V2.4 - HD...
"%CSC%" /nologo /target:winexe /optimize+ /codepage:65001 /win32icon:"%~dp0ClimateControl.ico" /win32manifest:"%~dp0ClimateControl.manifest" /out:"%APP%\ClimateControl.new.exe" /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Net.Http.dll /reference:System.Web.Extensions.dll /reference:System.Security.dll "%~dp0ClimateControl.cs" "%~dp0Visuals.cs" "%~dp0AssemblyInfo.cs"
if errorlevel 1 (
 echo La compilation a echoue. La version actuelle est intacte.
 pause
 exit /b 1
)
if not exist "%APP%\ClimateControl.v23backup.exe" (
 copy /Y "%APP%\ClimateControl.exe" "%APP%\ClimateControl.v23backup.exe" >nul
 if errorlevel 1 (
  echo Sauvegarde impossible. Installation annulee.
  pause
  exit /b 1
 )
 if exist "%APP%\ClimateControl.exe.config" copy /Y "%APP%\ClimateControl.exe.config" "%APP%\ClimateControl.v23backup.exe.config" >nul
)
copy /Y "%~dp0ClimateControl.exe.config" "%APP%\ClimateControl.new.exe.config" >nul
if errorlevel 1 (
 echo Configuration DPI impossible. Installation annulee.
 pause
 exit /b 1
)
move /Y "%APP%\ClimateControl.new.exe" "%APP%\ClimateControl.exe" >nul
if errorlevel 1 (
 echo Mise a jour impossible. Verifie que Climate Control est ferme.
 pause
 exit /b 1
)
move /Y "%APP%\ClimateControl.new.exe.config" "%APP%\ClimateControl.exe.config" >nul
if errorlevel 1 (
 echo La configuration DPI n'a pas pu etre appliquee. Lance Revenir_V23.cmd si besoin.
 pause
 exit /b 1
)
echo Mise a jour V2.4 terminee. Stream Deck et tes donnees sont intacts.
start "" "%APP%\ClimateControl.exe"
