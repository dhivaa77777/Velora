@echo off
rem Velora - double-click to install. Windows asks once for administrator approval.
rem It runs install.ps1 from this folder (nothing is downloaded). See USER-GUIDE.md.
title Velora installer
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0install.ps1"
