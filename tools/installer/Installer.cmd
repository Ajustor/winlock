@echo off
rem Installe ou met a jour WinLock. Double-cliquez ; Windows demandera votre accord.
if not exist "%~dp0install.ps1" (
    echo Extrayez d'abord toute l'archive ZIP, puis recommencez.
    pause
    exit /b 1
)
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -ExecutionPolicy Bypass -File "%~dp0install.ps1"
