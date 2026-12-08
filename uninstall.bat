@echo off
cd /d "%~dp0"
set "INST=%LOCALAPPDATA%\Programs\ExplorerTabs\ExplorerTabs.exe"
if exist "%INST%" (
  start /wait "" "%INST%" /uninst
) else if exist "%~dp0bin\ExplorerTabs.exe" (
  start /wait "" "%~dp0bin\ExplorerTabs.exe" /uninst
) else if exist "%~dp0ExplorerTabs.exe" (
  start /wait "" "%~dp0ExplorerTabs.exe" /uninst
) else (
  echo ExplorerTabs.exe not found.
  pause
)
