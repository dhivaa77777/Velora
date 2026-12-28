@echo off
rem Velora - double-click to uninstall. Every locked folder's files are put back FIRST;
rem if any folder cannot be put back, nothing is removed. Windows asks for administrator approval.
title Velora uninstall
rem Double-clicked inside the ZIP, only this file is unpacked: say so instead of closing at once.
if not exist "%~dp0scripts\uninstall.ps1" echo. & echo  Please unpack the ZIP first: right-click it, choose "Extract All", then double-click "Uninstall Velora.cmd" in the new folder. & echo. & pause & exit /b 1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\uninstall.ps1"
if errorlevel 1 pause
