# Velora - tools/check-outbound.ps1 (6.8.7): a LOOK at the real network traffic of the Velora DEV server and its test browser(s).
# Run it while tools\dev-server.ps1 is running and a UI test is going:
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\check-outbound.ps1 -Seconds 90
# It only READS Windows' connection tables (it sends nothing). It lists every TCP connection of those processes whose other end is not this PC
# or a private address, and every UDP socket they hold that is not on this PC (a UDP socket on a network is how name-discovery and QUIC
# would talk). Expected result: nothing. Exit code 1 when something is found.
# It looks only at processes started by the dev server or the UI tests (command line holds 'dev-server.ps1' or 'velora-ui-'); never at the installed Velora.
# -Installed : look at the REAL Velora window instead (the WebView2 processes of the installed app: command line holds 'Velora\WebView'). Read-only; open the
#              Velora window yourself first. Use it to see what the real window does; it never starts, stops or touches the app.
param([int]$Seconds = 60, [int]$Interval = 2, [switch]$Installed)
$pattern = 'dev-server\.ps1|velora-ui-'; if ($Installed) { $pattern = 'Velora\\WebView' }
$ErrorActionPreference = 'Stop'
function Is-Local([string]$a) {
    if ([string]::IsNullOrEmpty($a) -or $a -eq '0.0.0.0' -or $a -eq '::') { return $true }
    if ($a -eq '::1' -or $a.StartsWith('127.') -or $a.StartsWith('fe80:') -or $a.StartsWith('169.254.')) { return $true }
    if ($a.StartsWith('::ffff:')) { $a = $a.Substring(7) }
    $p = $a.Split('.')
    if ($p.Count -eq 4) {
        $x = [int]$p[0]; $y = [int]$p[1]
        if ($x -eq 10 -or ($x -eq 172 -and $y -ge 16 -and $y -le 31) -or ($x -eq 192 -and $y -eq 168)) { return $true }
    }
    return $false
}
$found = @{}; $seenPids = @{}; $samples = 0; $names = @{}
$end = (Get-Date).AddSeconds($Seconds)
while ((Get-Date) -lt $end) {
    $procs = @(Get-CimInstance Win32_Process | Where-Object { $_.CommandLine -match $pattern -and $_.ProcessId -ne $PID })
    $pids = @($procs | ForEach-Object { $_.ProcessId })
    foreach ($q in $procs) { $k = [string]$q.ProcessId; $seenPids[$k] = $true; $cl = [string]$q.CommandLine; $ty = 'browser'; if ($cl -match '--type=([a-z-]+)') { $ty = $Matches[1] }; $flags = 'local-only flags ' + $(if ($cl -match 'host-resolver-rules') { 'ON' } else { 'OFF' }); $names[$k] = ($q.Name + ' (' + $ty + ', ' + $flags + ') pid ' + $k + ' parent ' + $q.ParentProcessId) }
    if ($pids.Count -gt 0) {
        $samples++
        foreach ($c in @(Get-NetTCPConnection -ErrorAction SilentlyContinue | Where-Object { $pids -contains $_.OwningProcess -and $_.State -ne 'Listen' -and $_.State -ne 'Bound' })) {
            if (-not (Is-Local $c.RemoteAddress)) { $found["TCP $($c.RemoteAddress):$($c.RemotePort) ($($c.State)) $($names[[string]$c.OwningProcess])"] = $true }
        }
        foreach ($u in @(Get-NetUDPEndpoint -ErrorAction SilentlyContinue | Where-Object { $pids -contains $_.OwningProcess })) {
            if (-not (Is-Local $u.LocalAddress)) { $found["UDP socket on $($u.LocalAddress):$($u.LocalPort) $($names[[string]$u.OwningProcess])"] = $true }
        }
    }
    Start-Sleep -Seconds $Interval
}
Write-Host ("Looked {0} times over {1} s at {2} process(es) of the dev server / test browser." -f $samples, $Seconds, $seenPids.Count)
if ($seenPids.Count -eq 0) { Write-Host 'Nothing matching was running: nothing was looked at.' -ForegroundColor Yellow; exit 2 }
# A plain test browser (msedge.exe, the BROWSER process) talks to Microsoft by itself even on a blank page with Velora's flags (measured 15 Dec 2026, docs/INTERNET-AUDIT.md);
# that is Edge's own, not Velora's. So: anything from the engine / dev server (powershell.exe) or a WebView2 window is a FAIL; a test-browser line is only a NOTE.
$edgeOwn = @($found.Keys | Where-Object { $_ -match '^(TCP|UDP).*msedge\.exe \(browser' -and -not $Installed })
$real = @($found.Keys | Where-Object { $edgeOwn -notcontains $_ })
if ($edgeOwn.Count -gt 0) { Write-Host 'NOTE (Edge test browser itself, not Velora; the same happens on a blank page):' -ForegroundColor Yellow; $edgeOwn | Sort-Object | ForEach-Object { Write-Host "  $_" } }
if ($real.Count -eq 0) { Write-Host 'Nothing from Velora (engine, pages, window) reached outside this PC or a private address, and no UDP socket sits on a network.' -ForegroundColor Green; exit 0 }
Write-Host 'FOUND (Velora):' -ForegroundColor Red; $real | Sort-Object | ForEach-Object { Write-Host "  $_" }
exit 1
