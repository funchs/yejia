@echo off
cd /d "%~dp0"
if exist "%~dp0bin\ExplorerTabs.exe" (
  start /wait "" "%~dp0bin\ExplorerTabs.exe" /setup
) else if exist "%~dp0ExplorerTabs.exe" (
  start /wait "" "%~dp0ExplorerTabs.exe" /setup
) else (
  echo ExplorerTabs.exe not found. Run pack.ps1 first.
  pause
)
