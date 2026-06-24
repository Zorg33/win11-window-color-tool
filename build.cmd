@echo off
rem Build DarkFrame.exe using the in-box .NET Framework compiler. No SDK needed.
setlocal
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe

"%CSC%" /nologo /target:winexe /optimize+ /out:DarkFrame.exe ^
    /reference:System.Windows.Forms.dll ^
    /reference:System.Drawing.dll ^
    DarkFrame.cs

if errorlevel 1 (
    echo.
    echo Build FAILED.
    exit /b 1
)
echo Built DarkFrame.exe
