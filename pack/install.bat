@echo off
cd /d "%~dp0"
echo Installing ExplorerTabs ...
start /wait "" "%~dp0ExplorerTabs.exe" /setup
if errorlevel 1 (
  echo Install failed.
  pause
)
