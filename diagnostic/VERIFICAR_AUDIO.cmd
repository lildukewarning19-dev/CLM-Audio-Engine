@echo off
setlocal DisableDelayedExpansion
title CLM Audio Engine - Comprobacion nativa multimarca
pushd "%~dp0"
echo CLM Audio Engine - comprobacion de solo lectura en Windows 11.
echo Conecta los audifonos que quieras verificar antes de continuar.
echo No se necesitan permisos de administrador. No se instala nada.
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" (
 echo No se encontro el compilador de .NET Framework x64 de Windows.
 echo Comparte una captura de este mensaje.
 popd
 pause
 exit /b 1
)
set "OUT=%TEMP%\CLM-Compat-%RANDOM%-%RANDOM%"
mkdir "%OUT%" 2>nul
if errorlevel 1 goto FAIL
if not exist "ClmAudioProbe.cs" goto FAIL
"%CSC%" /nologo /target:exe /platform:x64 /optimize+ /out:"%OUT%\ClmAudioProbe.exe" "ClmAudioProbe.cs"
if errorlevel 1 goto FAIL
"%OUT%\ClmAudioProbe.exe" --self-test
if errorlevel 1 goto FAIL
"%OUT%\ClmAudioProbe.exe" "%OUT%\CLM-compatibilidad-multimarca.txt"
if errorlevel 1 goto FAIL
echo.
echo Informe: "%OUT%\CLM-compatibilidad-multimarca.txt"
echo Revisa el informe antes de compartirlo. No se envio informacion.
start "" notepad.exe "%OUT%\CLM-compatibilidad-multimarca.txt"
popd
pause
exit /b 0
:FAIL
echo No se pudo completar la comprobacion. Comparte una captura del error.
popd
pause
exit /b 1
