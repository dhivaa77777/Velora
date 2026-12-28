# Velora 6.0 WP-81 - restore-data.ps1: puts Velora's OWN data (settings, logs, window / graphics choices) back from the copy an
# update made (VeloraRollback\velora-before-update-<stamp>\own-data). It never touches a vault, a protected folder, a photo or the
# phone keys (ca.dat, devices.dat). It never deletes: a file is only overwritten with the saved one, and the current copy of
# every file it replaces is first put in VeloraRollback\data-before-restore-<stamp>. Files are checked against own-data.sha256.
#   restore-data.ps1                 the newest backup that holds own-data
#   restore-data.ps1 -From <folder>  a named backup folder
#   restore-data.ps1 -List           only shows what would be restored
# Needs administrator approval when it has to write to C:\ProgramData. Run it with Velora closed or locked.
param([string]$From, [switch]$List, [string]$DryRun)
$ErrorActionPreference = 'Stop'
$dry = [bool]$DryRun
$places = Join-Path $PSScriptRoot 'places.ps1'; if (Test-Path $places) { . $places }      # 7.3.0: Windows' own folders, asked in several ways
$asks = [bool](Get-Command Get-VeloraProgramData -ErrorAction SilentlyContinue)
$pd = if ($dry) { Join-Path $DryRun 'ProgramData' } elseif ($asks) { Get-VeloraProgramData } else { $env:ProgramData }
$roots = if ($dry) { @{ 'programdata' = (Join-Path $pd 'SecureFolder'); 'local-secure' = (Join-Path $DryRun 'local\SecureFolder'); 'local-velora' = (Join-Path $DryRun 'local\Velora') } }
         else { @{ 'programdata' = (Join-Path $pd 'SecureFolder'); 'local-secure' = (Join-Path $env:LOCALAPPDATA 'SecureFolder'); 'local-velora' = (Join-Path $env:LOCALAPPDATA 'Velora') } }
if (-not $dry -and -not $List) {
    $isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
    if (-not $isAdmin) {
        $a = "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`""; if ($From) { $a += " -From `"$From`"" }
        Start-Process powershell.exe -Verb RunAs -ArgumentList $a; exit
    }
}
try {
    if (-not $From) {
        $From = Get-ChildItem (Join-Path $pd 'VeloraRollback') -Directory -Filter 'velora-before-update-*' -ErrorAction SilentlyContinue | Sort-Object Name -Descending |
            Where-Object { Test-Path (Join-Path $_.FullName 'own-data\own-data.sha256') } | Select-Object -First 1 -ExpandProperty FullName
    }
    if (-not $From -or -not (Test-Path (Join-Path $From 'own-data\own-data.sha256'))) { throw 'No backup with Velora''s own data was found. Nothing was changed.' }
    $own = Join-Path $From 'own-data'
    $list = @(Get-Content (Join-Path $own 'own-data.sha256'))
    Write-Host "Backup: $From ($($list.Count) files)" -ForegroundColor Cyan
    # every saved file must still match its checksum before anything is written
    foreach ($line in $list) {
        $hash = $line.Substring(0, 64); $rel = $line.Substring(66)
        $f = Join-Path $own $rel
        if (-not (Test-Path $f) -or (Get-FileHash $f -Algorithm SHA256).Hash -ne $hash) { throw "The saved copy of $rel is damaged or missing. Nothing was changed." }
    }
    if ($List) { $list | ForEach-Object { Write-Host ('  ' + $_.Substring(66)) }; exit 0 }
    $aside = Join-Path $pd ('VeloraRollback\data-before-restore-' + (Get-Date -Format 'yyyy-MM-dd_HHmmss'))
    $n = 0
    foreach ($line in $list) {
        $rel = $line.Substring(66); $k = $rel.Split('\')[0]; $sub = $rel.Substring($k.Length + 1)
        $to = Join-Path $roots[$k] $sub
        if (Test-Path $to) { $keep = Join-Path $aside $rel; New-Item -ItemType Directory -Force (Split-Path $keep) | Out-Null; Copy-Item -LiteralPath $to $keep -Force }
        New-Item -ItemType Directory -Force (Split-Path $to) | Out-Null
        Copy-Item -LiteralPath (Join-Path $own $rel) $to -Force
        $n++
    }
    Write-Host "$n file(s) put back. What they replaced is kept in $aside" -ForegroundColor Green
    exit 0
}
catch { Write-Host "Not restored: $($_.Exception.Message)" -ForegroundColor Red; exit 1 }
