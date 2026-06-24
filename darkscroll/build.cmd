@echo off
rem Build darkscroll.dll + DarkScroll.exe (64-bit) using the VS2022 C++ toolchain.
setlocal
set VSDEV="C:\Program Files\Microsoft Visual Studio\2022\Community\VC\Auxiliary\Build\vcvars64.bat"
if not exist %VSDEV% (
    echo Could not find vcvars64.bat. Edit VSDEV in this script to your VS path.
    exit /b 1
)
call %VSDEV% >nul
cd /d "%~dp0"

rem Static CRT (/MT) so the injected DLL has no VC runtime dependency.
cl /nologo /LD /O2 /MT /EHsc darkscroll.cpp /Fe:darkscroll.dll /link uxtheme.lib user32.lib gdi32.lib
if errorlevel 1 ( echo DLL build FAILED & exit /b 1 )

cl /nologo /O2 /MT /EHsc inject.cpp /Fe:DarkScroll.exe /link user32.lib
if errorlevel 1 ( echo EXE build FAILED & exit /b 1 )

del *.obj *.lib *.exp >nul 2>&1
echo.
echo Built darkscroll.dll and DarkScroll.exe
