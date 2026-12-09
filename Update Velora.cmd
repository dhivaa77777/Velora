@echo off
rem Velora - double-click to update an installed Velora to the version in this folder.
rem Windows asks once for administrator approval. It runs scripts/update.ps1 (nothing is downloaded).
title Velora update
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\update.ps1"
