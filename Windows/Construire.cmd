@echo off
setlocal
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
 echo Compilateur .NET Framework introuvable.
 exit /b 1
)
if not exist "dist" mkdir "dist"
if not exist "dist" exit /b 1
"%CSC%" /nologo /target:winexe /optimize+ /codepage:65001 /win32icon:"%~dp0ClimateControl.ico" /win32manifest:"%~dp0ClimateControl.manifest" /out:"%~dp0dist\ClimateControl.exe" /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Net.Http.dll /reference:System.Web.Extensions.dll /reference:System.Security.dll "%~dp0ClimateControl.cs" "%~dp0Visuals.cs" "%~dp0AssemblyInfo.cs"
if errorlevel 1 exit /b 1
copy /Y "%~dp0ClimateControl.exe.config" "%~dp0dist\ClimateControl.exe.config" >nul
if errorlevel 1 exit /b 1
echo Compilation terminee : "%~dp0dist"
exit /b 0
