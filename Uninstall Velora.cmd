@echo off
rem Velora - double-click to uninstall. Every locked folder's files are put back FIRST;
rem if any folder cannot be put back, nothing is removed. Windows asks for administrator approval.
title Velora uninstall
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\uninstall.ps1"
