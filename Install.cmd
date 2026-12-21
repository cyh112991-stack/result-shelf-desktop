@echo off
setlocal
echo DEMO - UNDER TEST. Unofficial and unsigned. Back up your files and avoid sensitive data.
set "CLI="
set "ROOT=%~dp0."
set "PLUGIN=%~dp0plugins\result-shelf-button"
for /f "delims=" %%G in ('where.exe codex.exe 2^>nul') do if not defined CLI set "CLI=%%G"
if not defined CLI (
  for /f "delims=" %%G in ('powershell.exe -NoProfile -NonInteractive -Command "(Get-AppxPackage -Name OpenAI.Codex).InstallLocation" 2^>nul') do if exist "%%G\app\resources\codex.exe" set "CLI=%%G\app\resources\codex.exe"
)
if not defined CLI (
  echo Codex Desktop for Windows is required. See README.md.
  goto failed
)
if not exist "%PLUGIN%\bin\ResultShelfButton.exe" goto build
if not exist "%PLUGIN%\bin\ResultShelfSnapshot.exe" goto build
goto register
:build
call "%PLUGIN%\build.cmd"
if errorlevel 1 goto failed
:register
"%CLI%" plugin marketplace add "%ROOT%"
if errorlevel 1 goto failed
"%CLI%" plugin add result-shelf-button@result-shelf-desktop
if errorlevel 1 goto failed
echo Installed. Restart Codex Desktop. Keep this folder for local marketplace updates.
if /i not "%~1"=="/quiet" pause
exit /b 0
:failed
echo Installation stopped. See README.md for the manual commands.
if /i not "%~1"=="/quiet" pause
exit /b 1
