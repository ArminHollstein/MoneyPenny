@echo off
rem Startet die Demo ohne Rücksicht auf die PowerShell-Ausführungsrichtlinie. Passwort: test
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Start-Demo.ps1"
timeout /t 3 >nul
