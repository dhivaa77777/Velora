# Velora uninstaller. Needs administrator approval.
# Puts every protected folder's files back FIRST (the running helper does it, as it owns the vaults), then removes the
# tasks, settings, Start menu entry and program. If anything cannot be restored, nothing is removed, so you can try again.
# Each folder may keep a small hidden ".velora" folder (gallery copies and favourites): delete it by hand if you like.
$ErrorActionPreference = 'Continue'
$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) {
    # 7.3.0: "No" at Windows' question used to flash an error and close the window
    try { Start-Process powershell.exe -Verb RunAs -ArgumentList "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`"" }
    catch { Write-Host 'Windows did not give administrator approval, so nothing was changed. Run this again and choose Yes.' -ForegroundColor Yellow; Read-Host 'Press Enter to close'; exit 0 }
    exit
}
. (Join-Path $PSScriptRoot 'places.ps1')
$pf   = Get-VeloraProgramFiles
$pd   = Get-VeloraProgramData
$dst  = Join-Path $pf 'SecureFolder'
$data = Join-Path $pd 'SecureFolder'
if (-not (Test-Path $dst) -and -not (Test-Path $data)) { Write-Host 'Velora is not installed on this PC. Nothing was changed.'; Read-Host 'Press Enter to close'; exit 0 }
Write-Host "Uninstalling Velora..." -ForegroundColor Cyan

# 1. put every protected folder's files back (helper first; if it is not running, directly as administrator)
if (Test-Path "$data\config.dat") {
    Write-Host "  restoring protected folders:"
    $p = Start-Process powershell.exe -ArgumentList "-NoProfile -ExecutionPolicy Bypass -File `"$dst\Velora.ps1`" --restore-all" -NoNewWindow -Wait -PassThru
    if ($p.ExitCode -ne 0) {
        Write-Host "Some folders could not be restored. Nothing else was removed, so you can try again." -ForegroundColor Red
        Read-Host 'Press Enter to close'
        exit 1
    }
}

# 2. stop both parts
Get-ScheduledTask -TaskPath '\SecureFolder\' -ErrorAction SilentlyContinue | Stop-ScheduledTask -ErrorAction SilentlyContinue
Get-CimInstance Win32_Process -Filter "Name='powershell.exe'" |
    Where-Object { ($_.CommandLine -like "*$dst\Velora.ps1*" -or $_.CommandLine -like "*$dst\SecureFolder.ps1*") -and $_.ProcessId -ne $PID } |
    ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
Start-Sleep -Seconds 1

# 3. remove everything else (rollback copies in C:\ProgramData\VeloraRollback are kept)
Get-ScheduledTask -TaskPath '\SecureFolder\' -ErrorAction SilentlyContinue | Unregister-ScheduledTask -Confirm:$false
$menu = Join-Path $pd 'Microsoft\Windows\Start Menu\Programs'
Remove-Item (Join-Path $menu 'Velora.lnk'), (Join-Path $menu 'SecureFolder.lnk') -Force -ErrorAction SilentlyContinue
Get-NetFirewallRule -DisplayName 'SecureFolder Muse - phone (Private networks only)' -ErrorAction SilentlyContinue | Remove-NetFirewallRule
# 6.8.11: the home Wi-Fi door's rule (made by the helper only while that door is open; normally already gone)
Get-NetFirewallRule -DisplayName 'Velora Home Wi-Fi (this network only)' -ErrorAction SilentlyContinue | Remove-NetFirewallRule
Get-NetFirewallRule -DisplayName 'Velora laptop hotspot (own hotspot only)' -ErrorAction SilentlyContinue | Remove-NetFirewallRule
Remove-Item $data -Recurse -Force -ErrorAction SilentlyContinue
Remove-Item $dst -Recurse -Force -ErrorAction SilentlyContinue
$left = @($dst, $data | Where-Object { Test-Path $_ })          # 7.3.0: said, not assumed
if ($left.Count) { Write-Host "Velora is switched off and your folders are normal folders again, but some of its own files are still in use: $($left -join ', '). Restart the PC, then delete them." -ForegroundColor Yellow }
else { Write-Host "Velora has been removed. Your folders are normal folders again." -ForegroundColor Green }
Read-Host 'Press Enter to close'
