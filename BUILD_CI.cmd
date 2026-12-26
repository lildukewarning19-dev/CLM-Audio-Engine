@echo off
setlocal DisableDelayedExpansion
cd /d "%~dp0"
where cl.exe >nul 2>&1
if errorlevel 1 (
 echo ERROR: usa un entorno de desarrollo de Visual Studio x64 con Windows SDK actualizado.
 exit /b 1
)
if /I not "%VSCMD_ARG_TGT_ARCH%"=="x64" (
 echo ERROR: este build debe realizarse con destino x64.
 exit /b 1
)
if not exist build mkdir build
pushd build
echo Building native APO...
cl /nologo /std:c++17 /EHsc /O2 /MT /LD /DUNICODE /D_UNICODE /D_WIN32_WINNT=0x0A00 ..\native\clm_apo.cpp /link /OUT:ClmApo.dll /EXPORT:DllGetClassObject /EXPORT:DllCanUnloadNow ole32.lib propsys.lib uuid.lib ksuser.lib
if errorlevel 1 goto FAILED
echo Building control bridge...
cl /nologo /std:c++17 /EHsc /O2 /MT /LD /DUNICODE /D_UNICODE /D_WIN32_WINNT=0x0A00 ..\native\clm_control.cpp /link /OUT:ClmControl.dll ole32.lib propsys.lib uuid.lib
if errorlevel 1 goto FAILED
echo Building and running DSP test...
cl /nologo /std:c++17 /EHsc /O2 /MT ..\tests\dsp_test.cpp /Fe:clm-dsp-test.exe
if errorlevel 1 goto FAILED
clm-dsp-test.exe
if errorlevel 1 goto FAILED
echo Building and running synthetic A/B audio test...
cl /nologo /std:c++17 /EHsc /O2 /MT ..\tests\preview_test.cpp /Fe:clm-preview-test.exe
if errorlevel 1 goto FAILED
clm-preview-test.exe
if errorlevel 1 goto FAILED
echo Building and running COM smoke test, without installing...
cl /nologo /std:c++17 /EHsc /O2 /MT /DUNICODE /D_UNICODE ..\tests\apo_smoke.cpp /Fe:apo-smoke.exe /link ole32.lib propsys.lib uuid.lib
if errorlevel 1 goto FAILED
apo-smoke.exe "%CD%\ClmApo.dll"
if errorlevel 1 goto FAILED
echo Building read-only topology probe...
cl /nologo /std:c++17 /EHsc /O2 /MT /DUNICODE /D_UNICODE ..\diagnostic\topology_probe.cpp /Fe:CLM-Topology-Probe.exe /link ole32.lib propsys.lib uuid.lib
if errorlevel 1 goto FAILED
CLM-Topology-Probe.exe
if errorlevel 1 goto FAILED
echo Building control panel...
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" goto FAILED
"%CSC%" /nologo /target:winexe /platform:x64 /codepage:65001 /optimize+ /out:CLM-Audio-Engine.exe /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll ..\app\Program.cs ..\app\Equalizer.cs ..\app\NativeControl.cs
if errorlevel 1 goto FAILED
echo SUCCESS: unsigned developer build only. No APO registered, no audio settings changed.
popd
exit /b 0
:FAILED
popd
echo ERROR: development build failed. No driver was installed.
exit /b 1
