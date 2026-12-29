@echo off
setlocal
rem ============================================================
rem  TinyCalc - pack the prepared content into an .msix.
rem  Prerequisite: Windows SDK (for makeappx.exe) - free.
rem  If makeappx is missing, install "Windows SDK" from
rem  Microsoft (the Desktop development tools include it).
rem  Output: TinyCalc-0.1.6.msix in this folder.
rem  No certificate is needed: the Store signs the package.
rem ============================================================
cd /d %~dp0

set MAKEAPPX=
for /d %%D in ("%ProgramFiles(x86)%\Windows Kits\10\bin\10.*") do (
  if exist "%%D\x64\makeappx.exe" set MAKEAPPX=%%D\x64\makeappx.exe
)
if not defined MAKEAPPX (
  echo makeappx.exe not found.
  echo Install the Windows SDK first, then run this again.
  pause
  exit /b 1
)

"%MAKEAPPX%" pack /d content /p TinyCalc-0.1.6.msix /o
if errorlevel 1 (
  echo PACK FAILED.
  pause
  exit /b 1
)

echo.
echo Done: TinyCalc-0.1.6.msix
echo Upload this file in Partner Center (Packages page).
pause
