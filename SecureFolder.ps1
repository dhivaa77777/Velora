# SecureFolder is now Velora. Anything that still starts this file (an old shortcut) is handed to Velora.ps1.
& (Join-Path $PSScriptRoot 'Velora.ps1') @args
exit $LASTEXITCODE
