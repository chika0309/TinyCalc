@echo off
rem Build the TinyCalc installer with Inno Setup 6.
rem Prerequisite: Inno Setup 6 installed (free, https://jrsoftware.org/isdl.php)
rem and the framework-dependent publish output in ..\publish
rem (dotnet publish -c Release -r win-x64 --self-contained false -o ..\publish).
setlocal
set ISCC=
if exist "%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe" set ISCC=%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe
if exist "%ProgramFiles%\Inno Setup 6\ISCC.exe" set ISCC=%ProgramFiles%\Inno Setup 6\ISCC.exe
if "%ISCC%"=="" (
  echo Inno Setup 6 was not found. Install it from https://jrsoftware.org/isdl.php
  pause
  exit /b 1
)
if not exist "%~dp0..\publish\TinyCalc.exe" (
  echo ..\publish\TinyCalc.exe was not found. Publish the app first.
  pause
  exit /b 1
)
"%ISCC%" "%~dp0TinyCalc.iss"
echo.
echo Done. The setup exe is in installer\Output.
pause
