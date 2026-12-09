# Velora - tools/test-update.ps1: every update.ps1 case, as DRY RUNS on made-up folders in %TEMP%.
# Each case gets a fresh copy of the installed Velora (read only: C:\Program Files\SecureFolder is only copied FROM),
# a made-up phone folder (random bytes standing in for ca.dat and devices.dat) and its own ProgramData. Nothing real
# is started, stopped or changed. 5.0.3 (outside review, point B) added the backup check and the two power-cut cases.
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\test-update.ps1 [-Only <name pattern>]
param([string]$Only)
$ErrorActionPreference = 'Stop'
$here = Split-Path $PSScriptRoot -Parent
$installed = Join-Path $env:ProgramFiles 'SecureFolder'
$root = Join-Path $env:TEMP 'velora-update-tests'
$script:failed = 0; $script:passed = 0
function Check([bool]$ok, [string]$t) { if ($ok) { Write-Host "    ok    $t" } else { Write-Host "    FAIL  $t" -ForegroundColor Red; $script:failed++ } }
function Hash([string]$f) { if (Test-Path $f) { (Get-FileHash $f -Algorithm SHA256).Hash } else { '' } }
function Get-Sums([string]$r) {
    $n = $r.TrimEnd('\').Length + 1
    Get-ChildItem $r -Recurse -File -Force | Where-Object { $_.FullName.Substring($n) -notlike 'phone-keys\*' -and $_.Name -ne 'backup.sha256' } |
        Sort-Object FullName | ForEach-Object { (Get-FileHash $_.FullName -Algorithm SHA256).Hash + '  ' + $_.FullName.Substring($n) }
}
function New-Dry([string]$name, [switch]$NoPhone) {
    $d = Join-Path $root $name
    if (Test-Path $d) { Remove-Item $d -Recurse -Force }
    $dst = Join-Path $d 'Program Files\SecureFolder'
    New-Item -ItemType Directory -Force $dst, (Join-Path $d 'ProgramData') | Out-Null
    Copy-Item "$installed\*" $dst -Recurse -Force
    if (-not $NoPhone) {
        New-Item -ItemType Directory -Force (Join-Path $d 'phone') | Out-Null
        $b = New-Object byte[] 512; (New-Object Random).NextBytes($b)
        [IO.File]::WriteAllBytes((Join-Path $d 'phone\ca.dat'), $b); [IO.File]::WriteAllBytes((Join-Path $d 'phone\devices.dat'), $b[0..99])
    }
    return $d
}
function Invoke-Update([string]$d, [hashtable]$envs) {
    foreach ($k in 'VELORA_INSTALL_TEST_FAIL', 'VELORA_INSTALL_TEST_CERT', 'VELORA_INSTALL_TEST_CUT', 'VELORA_INSTALL_TEST_BADBACKUP') { Remove-Item "env:$k" -ErrorAction SilentlyContinue }
    if ($envs) { foreach ($k in $envs.Keys) { Set-Item "env:$k" $envs[$k] } }
    $out = & powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $here 'scripts\update.ps1') -DryRun $d 2>&1 | Out-String
    $code = $LASTEXITCODE
    if ($envs) { foreach ($k in $envs.Keys) { Remove-Item "env:$k" -ErrorAction SilentlyContinue } }
    return @{ Out = $out; Code = $code }
}
function Backups([string]$d) { @(Get-ChildItem (Join-Path $d 'ProgramData\VeloraRollback') -Directory -Filter 'velora-before-update-*' -ErrorAction SilentlyContinue) }
function Note([string]$d) { Join-Path $d 'ProgramData\VeloraRollback\update-pending.txt' }
$newLauncher = Hash (Join-Path $here 'scripts\Velora.ps1')

$cases = [ordered]@{}
$cases['normal'] = {
    $d = New-Dry 'normal'; $ca = Hash "$d\phone\ca.dat"
    $r = Invoke-Update $d
    Check ($r.Code -eq 0 -and $r.Out -match 'Velora is updated') "the update finishes (exit $($r.Code))"
    $b = Backups $d
    Check ($b.Count -eq 1 -and (Test-Path "$($b[0].FullName)\backup.sha256")) 'one backup, with its fingerprint list'
    Check ($r.Out -match 'each checked') 'the backup was checked file by file'
    Check (-not (Test-Path (Note $d))) 'no update note is left'
    Check ((Hash "$d\Program Files\SecureFolder\Velora.ps1") -eq $newLauncher) 'the new launcher is installed'
    Check (-not (Test-Path "$d\Program Files\SecureFolder\Velora.ps1.new")) 'no half-made launcher file is left'
    Check ((Hash "$d\phone\ca.dat") -eq $ca) 'the phone certificate is untouched'
}
$cases['failure half-way'] = {
    $d = New-Dry 'fail'; $before = @(Get-Sums "$d\Program Files\SecureFolder")
    $r = Invoke-Update $d @{ VELORA_INSTALL_TEST_FAIL = '1' }
    Check ($r.Code -eq 1 -and $r.Out -match 'The previous Velora is back') 'it fails and puts the previous Velora back'
    Check ($r.Out -match 'matches the backup') 'the put-back is checked against the backup'
    Check (-not (Compare-Object $before @(Get-Sums "$d\Program Files\SecureFolder"))) 'every installed file is exactly as before'
    Check (-not (Test-Path (Note $d))) 'no update note is left'
}
$cases['certificate changed'] = {
    $d = New-Dry 'cert'; $ca = Hash "$d\phone\ca.dat"; $before = @(Get-Sums "$d\Program Files\SecureFolder")
    $r = Invoke-Update $d @{ VELORA_INSTALL_TEST_CERT = '1' }
    Check ($r.Code -eq 1 -and $r.Out -match 'every phone would have to pair again') 'a changed certificate is a failed update'
    Check ((Hash "$d\phone\ca.dat") -eq $ca) 'the phone certificate was put back'
    Check (-not (Compare-Object $before @(Get-Sums "$d\Program Files\SecureFolder"))) 'every installed file is exactly as before'
}
$cases['no phones'] = {
    $d = New-Dry 'nophone' -NoPhone
    $r = Invoke-Update $d
    Check ($r.Code -eq 0) 'with no phone ever paired the update still finishes'
    Check (-not (Test-Path "$((Backups $d)[0].FullName)\phone-keys")) 'no phone-keys copy is made'
}
$cases['old backups pruned'] = {
    $d = New-Dry 'prune'
    1..7 | ForEach-Object { New-Item -ItemType Directory -Force (Join-Path $d "ProgramData\VeloraRollback\velora-before-update-2020-01-0$($_)_000000") | Out-Null }
    New-Item -ItemType Directory -Force (Join-Path $d 'ProgramData\VeloraRollback\2026-11-30_083107') | Out-Null
    $r = Invoke-Update $d
    $b = Backups $d
    Check ($r.Code -eq 0 -and $b.Count -eq 5) "the newest 5 backups are kept ($($b.Count))"
    Check ((Test-Path (Join-Path $d 'ProgramData\VeloraRollback\2026-11-30_083107'))) 'the SecureFolder copy stays'
}
$cases['damaged backup'] = {
    $d = New-Dry 'badbackup'; $before = @(Get-Sums "$d\Program Files\SecureFolder")
    $r = Invoke-Update $d @{ VELORA_INSTALL_TEST_BADBACKUP = '1' }
    Check ($r.Code -eq 1 -and $r.Out -match 'did not match the installed Velora' -and $r.Out -match 'Nothing was changed') 'a damaged backup stops the update before anything changes'
    Check ((Backups $d).Count -eq 0) 'the damaged backup was removed'
    Check (-not (Compare-Object $before @(Get-Sums "$d\Program Files\SecureFolder"))) 'every installed file is exactly as before'
    Check (-not (Test-Path (Note $d))) 'no update note was written'
}
$cases['power cut while copying'] = {
    $d = New-Dry 'cutcopy'; $dst = "$d\Program Files\SecureFolder"; $ca = Hash "$d\phone\ca.dat"
    $r = Invoke-Update $d @{ VELORA_INSTALL_TEST_CUT = 'copying' }
    Check ($r.Code -eq 9 -and (Test-Path (Note $d)) -and (@(Get-Content (Note $d)) -contains 'stage=copying')) 'cut off: the note says "copying"'
    Check (-not (Test-Path "$dst\src") -and (Hash "$dst\Velora.ps1") -eq $newLauncher) 'the files are half-copied, but the new launcher is whole'
    $out = & powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$dst\Velora.ps1" --recover-update "$d\ProgramData" 2>&1 | Out-String
    $want = @(Get-Content "$((Backups $d)[0].FullName)\backup.sha256")
    Check ($LASTEXITCODE -eq 0 -and -not (Compare-Object $want @(Get-Sums $dst))) 'at the next start every file is put back and matches the backup'
    Check (-not (Test-Path (Note $d))) 'the note is gone'
    $log = @(Get-ChildItem "$d\ProgramData\VeloraRollback" -Filter 'update-recovery-*.log')
    Check ($log.Count -eq 1 -and (Get-Content $log[0].FullName -Raw) -match 'cut off while copying') 'what happened is written in a recovery log'
    Check ((Hash "$d\phone\ca.dat") -eq $ca) 'the phone certificate is untouched'
    $chk = & powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$dst\Velora.ps1" --check 2>&1 | Out-String
    Check ($chk -match 'compiled ok') 'the put-back Velora compiles'
}
$cases['power cut while checking'] = {
    $d = New-Dry 'cutcheck'; $dst = "$d\Program Files\SecureFolder"; $ca = Hash "$d\phone\ca.dat"
    $r = Invoke-Update $d @{ VELORA_INSTALL_TEST_CUT = 'checking' }
    Check ($r.Code -eq 9 -and (@(Get-Content (Note $d)) -contains 'stage=checking') -and (Hash "$d\phone\ca.dat") -ne $ca) 'cut off after the copy, with the certificate changed: the note says "checking"'
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$dst\Velora.ps1" --recover-update "$d\ProgramData" 2>&1 | Out-Null
    Check ((Hash "$d\phone\ca.dat") -eq $ca) 'at the next start the phone certificate is put back'
    Check ((Hash "$dst\Velora.ps1") -eq $newLauncher -and (Test-Path "$dst\src")) 'the new files stay (they were complete)'
    Check (-not (Test-Path (Note $d))) 'the note is gone'
}
$cases['helper restarted by the update itself'] = {
    # 5.0.4: while update.ps1 still runs, the helper's start-up check leaves its note alone and writes no "cut off" log
    $d = New-Dry 'during'; $dst = "$d\Program Files\SecureFolder"
    $r = Invoke-Update $d @{ VELORA_INSTALL_TEST_CUT = 'checking' }
    $fake = Start-Process powershell.exe -ArgumentList '-NoProfile', '-Command', "Start-Sleep 30 # $d\update.ps1" -WindowStyle Hidden -PassThru
    Start-Sleep -Seconds 1
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$dst\Velora.ps1" --recover-update "$d\ProgramData" 2>&1 | Out-Null
    $kept = Test-Path (Note $d); $logs = @(Get-ChildItem "$d\ProgramData\VeloraRollback" -Filter 'update-recovery-*.log').Count
    Stop-Process -Id $fake.Id -Force -ErrorAction SilentlyContinue
    Check ($kept -and $logs -eq 0) 'while an update is still running, the start-up check changes nothing and logs nothing'
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$dst\Velora.ps1" --recover-update "$d\ProgramData" 2>&1 | Out-Null
    Check (-not (Test-Path (Note $d))) 'once it has stopped (cut off for real), the next start finishes the check'
}
$cases['damaged backup at the next start'] = {
    $d = New-Dry 'cutbad'; $dst = "$d\Program Files\SecureFolder"
    $r = Invoke-Update $d @{ VELORA_INSTALL_TEST_CUT = 'copying' }
    $b = (Backups $d)[0].FullName; Add-Content "$b\VERSION" 'x'
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$dst\Velora.ps1" --recover-update "$d\ProgramData" 2>&1 | Out-Null
    Check ((Test-Path "$(Note $d).failed") -and -not (Test-Path (Note $d))) 'a backup that no longer matches its list is NOT put back (note kept as .failed)'
}
$cases['note left from before'] = {
    $d = New-Dry 'stale'; New-Item -ItemType Directory -Force "$d\ProgramData\VeloraRollback" | Out-Null
    Set-Content (Note $d) 'stage=copying' -Encoding UTF8
    $r = Invoke-Update $d
    Check ($r.Code -eq 0 -and $r.Out -match 'note was cleared') 'an old note with a whole installed Velora is cleared, and the update runs'
}
$cases['refused when installed'] = {
    $d = New-Dry 'refuse'
    $r = Invoke-Update $d
    # Windows gives every new process the real Program Files path, so the test marks the dry one as refused too
    $env:VELORA_TEST_REFUSE = "$d\Program Files"
    $out = & powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$d\Program Files\SecureFolder\Velora.ps1" --recover-update "$d\ProgramData" 2>&1 | Out-String
    $code = $LASTEXITCODE
    Remove-Item env:VELORA_TEST_REFUSE
    Check ($out -match 'refused' -and $code -eq 1) 'the test-only step is refused inside Program Files'
}

Write-Host "Velora update dry runs (made-up folders in $root)" -ForegroundColor Cyan
foreach ($name in $cases.Keys) {
    if ($Only -and $name -notmatch $Only) { continue }
    Write-Host "  $name"
    $f0 = $script:failed
    try { & $cases[$name] } catch { Check $false "stopped: $($_.Exception.Message)" }
    if ($script:failed -eq $f0) { $script:passed++ }
}
Remove-Item $root -Recurse -Force -ErrorAction SilentlyContinue
Write-Host ''
if ($script:failed) { Write-Host "$($script:failed) check(s) FAILED" -ForegroundColor Red; exit 1 } else { Write-Host "$($script:passed) case(s), every check passed" -ForegroundColor Green }
