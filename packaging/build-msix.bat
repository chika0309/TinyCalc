@echo off
setlocal
rem ============================================================
rem  TinyCalc - build the MSIX package for Microsoft Store.
rem
rem  Prerequisites (Windows PC):
rem   - .NET 8 SDK
rem   - Windows SDK (for makeappx.exe) - free, from Microsoft
rem   - Package.appxmanifest: Identity Name/Publisher replaced
rem     with the Partner Center values (see README-store.md)
rem
rem  Output: packaging\Output\TinyCalc-<version>.msix
rem  The Store re-signs the package, so no certificate is
rem  needed for submission. (Installing the .msix locally for
rem  a test DOES need a signing certificate - see README.)
rem ============================================================
cd /d %~dp0

set VERSION=0.1.6

rem 1) Publish the self-contained build (package must not rely on
rem    a separately installed runtime).
set DOTNET=dotnet
%DOTNET% publish ..\app\TinyCalc.csproj -c Release -r win-x64 --self-contained true ^
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true ^
  -p:EnableCompressionInSingleFile=true -o AppxContent
if errorlevel 1 goto :fail

rem 2) Lay out the package content.
copy /y Package.appxmanifest AppxContent\AppxManifest.xml >nul
xcopy /e /i /y Assets AppxContent\Assets >nul

rem 3) Find makeappx.exe in the Windows SDK.
set MAKEAPPX=
for /d %%D in ("%ProgramFiles(x86)%\Windows Kits\10\bin\10.*") do (
  if exist "%%D\x64\makeappx.exe" set MAKEAPPX=%%D\x64\makeappx.exe
)
if not defined MAKEAPPX (
  echo makeappx.exe not found. Install the Windows SDK first.
  goto :fail
)

rem 4) Pack.
if not exist Output mkdir Output
"%MAKEAPPX%" pack /d AppxContent /p Output\TinyCalc-%VERSION%.msix /o
if errorlevel 1 goto :fail

echo.
echo Done: packaging\Output\TinyCalc-%VERSION%.msix
echo Upload this file in Partner Center.
pause
exit /b 0

:fail
echo.
echo BUILD FAILED.
pause
exit /b 1
