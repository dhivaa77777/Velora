@echo off
rem Velora - double-click to install. Windows asks once for administrator approval.
rem It runs scripts/install.ps1 (nothing is downloaded). See HOW-TO-USE.md.
title Velora installer
rem Double-clicked inside the ZIP, only this file is unpacked: say so instead of closing at once.
if not exist "%~dp0scripts\install.ps1" echo. & echo  Please unpack the ZIP first: right-click it, choose "Extract All", then double-click "Install Velora.cmd" in the new folder. & echo. & pause & exit /b 1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\install.ps1"
if errorlevel 1 pause
