@echo off
rem Velora - double-click to install. Windows asks once for administrator approval.
rem It runs scripts/install.ps1 (nothing is downloaded). See HOW-TO-USE.md.
title Velora installer
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\install.ps1"
