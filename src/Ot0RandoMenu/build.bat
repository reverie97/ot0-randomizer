@echo off
rem builds build\DSOUND.dll with the Visual Studio C++ tools (found through vswhere)
setlocal
set "VSWHERE=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe"
for /f "usebackq delims=" %%i in (`"%VSWHERE%" -latest -property installationPath`) do set "VS=%%i"
if not defined VS (
    echo Visual Studio with the C++ tools wasn't found.
    exit /b 1
)
call "%VS%\VC\Auxiliary\Build\vcvars64.bat" >nul 2>&1 || exit /b 1

cd /d "%~dp0"
if not exist build mkdir build
cl /nologo /O2 /W4 /WX /std:c++20 /EHa /MT /LD *.cpp /Fo:build\ /Fe:build\DSOUND.dll /link /NOLOGO /IGNORE:4104 user32.lib shell32.lib ole32.lib || exit /b 1
del build\*.obj build\*.exp build\*.lib 2>nul
echo Built build\DSOUND.dll
