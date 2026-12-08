@echo off
cd /d "%~dp0"
set "INST=%LOCALAPPDATA%\Programs\ExplorerTabs\ExplorerTabs.exe"
if exist "%INST%" (
  start /wait "" "%INST%" /uninst
) else (
  start /wait "" "%~dp0ExplorerTabs.exe" /uninst
)
