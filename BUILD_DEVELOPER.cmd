@echo off
setlocal
cd /d "%~dp0"
where cl.exe >nul 2>&1
if errorlevel 1 (
 echo Abre x64 Native Tools Command Prompt de Visual Studio con Windows 11 SDK/WDK actualizado.
 pause
 exit /b 1
)
if /I not "%VSCMD_ARG_TGT_ARCH%"=="x64" (
 echo Este paquete de desarrollo requiere el prompt x64 de Visual Studio.
 exit /b 1
)
if not exist build mkdir build
pushd build
cl /nologo /std:c++17 /EHsc /O2 /MT /LD /DUNICODE /D_UNICODE /D_WIN32_WINNT=0x0A00 ..\native\clm_apo.cpp /link /OUT:ClmApo.dll /EXPORT:DllGetClassObject /EXPORT:DllCanUnloadNow ole32.lib propsys.lib uuid.lib ksuser.lib
if errorlevel 1 goto FAILED
cl /nologo /std:c++17 /EHsc /O2 /MT /LD /DUNICODE /D_UNICODE /D_WIN32_WINNT=0x0A00 ..\native\clm_control.cpp /link /OUT:ClmControl.dll ole32.lib propsys.lib uuid.lib
if errorlevel 1 goto FAILED
cl /nologo /std:c++17 /EHsc /O2 /MT ..\tests\dsp_test.cpp /Fe:clm-dsp-test.exe
if errorlevel 1 goto FAILED
clm-dsp-test.exe
if errorlevel 1 goto FAILED
cl /nologo /std:c++17 /EHsc /O2 /MT /DUNICODE /D_UNICODE ..\tests\apo_smoke.cpp /Fe:apo-smoke.exe /link ole32.lib propsys.lib uuid.lib
if errorlevel 1 goto FAILED
apo-smoke.exe "%CD%\ClmApo.dll"
if errorlevel 1 goto FAILED
popd
echo Compilado! Esto NO instala el APO ni firma el componente.
call "%~dp0ABRIR_VISTA_PREVIA.cmd"
exit /b %ERRORLEVEL%
:FAILED
popd
echo Fallo la compilacion nativa. No se instalo ningun componente.
pause
exit /b 1
