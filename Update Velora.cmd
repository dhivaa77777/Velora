@echo off
rem Velora - double-click to update an installed Velora to the version in this folder.
rem Windows asks once for administrator approval. It runs scripts/update.ps1 (nothing is downloaded).
title Velora update
rem Double-clicked inside the ZIP, only this file is unpacked: say so instead of closing at once.
if not exist "%~dp0scripts\update.ps1" echo. & echo  Please unpack the ZIP first: right-click it, choose "Extract All", then double-click "Update Velora.cmd" in the new folder. & echo. & pause & exit /b 1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\update.ps1"
if errorlevel 1 pause
