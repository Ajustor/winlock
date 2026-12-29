@echo off
rem Desinstalle WinLock. Double-cliquez ; Windows demandera votre accord.
if not exist "%~dp0uninstall.ps1" (
    echo Extrayez d'abord toute l'archive ZIP, puis recommencez.
    pause
    exit /b 1
)
rem One line, and another current folder: the installed copy of this file is deleted while it runs.
cd /d "%SystemRoot%" & "%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -ExecutionPolicy Bypass -File "%~dp0uninstall.ps1" & exit
