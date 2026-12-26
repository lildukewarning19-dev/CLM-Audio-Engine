@echo off
setlocal
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo No se encontro .NET Framework de Windows.
  pause
  exit /b 1
)
if not exist "%~dp0app\Program.cs" (
  echo Extrae TODO el ZIP primero. Faltan archivos fuente.
  pause
  exit /b 1
)
if not exist "%~dp0build" mkdir "%~dp0build"
"%CSC%" /nologo /target:winexe /platform:x64 /codepage:65001 /optimize+ /out:"%~dp0build\CLM-Audio-Engine.exe" /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll "%~dp0app\Program.cs" "%~dp0app\Equalizer.cs" "%~dp0app\NativeControl.cs" > "%~dp0build\CLM-compilacion.log" 2>&1
if errorlevel 1 (
  type "%~dp0build\CLM-compilacion.log"
  pause
  exit /b 1
)
start "" "%~dp0build\CLM-Audio-Engine.exe"
