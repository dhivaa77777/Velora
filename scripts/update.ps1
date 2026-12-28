# Velora updater: puts a newer Velora (this folder) over the installed one. Needs administrator approval (asked once).
# For Velora -> Velora only. The very first install from SecureFolder is install.ps1, and the SecureFolder rollback copy
# it made stays untouched (rollback.ps1 always goes back to SecureFolder, never to an older Velora).
# Nothing inside a protected folder is touched; every folder is locked first and stays locked.
#   0. checks: files present, the new Velora compiles, helper answers, every folder locked (locks them if needed)
#   1. backup of the installed Velora -> C:\ProgramData\VeloraRollback\velora-before-update-<stamp>
#   2. stops Velora, copies the new files, checks the installed copy compiles
#   3. starts the helper (waits for it) and Velora in your session
#   Any failure in 2-3: the backup is put back and Velora started again.
#   5.0.3 (outside review, point B): the backup is checked file by file (SHA-256 list kept in it as backup.sha256); while
#   files are replaced, update-pending.txt in VeloraRollback says so, and the launcher is swapped first, in one step, so
#   that after a power cut the helper (Velora.ps1 --service) finishes or undoes the update as the PC starts.
param([string]$DryRun)
$ErrorActionPreference = 'Stop'
$scripts = $PSScriptRoot                         # 5.2.2: the .ps1 files live in scripts\ (a tidy repo); the rest is one folder up
$here = Split-Path $PSScriptRoot -Parent
$dry = [bool]$DryRun
if (-not $dry) {
    $isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
    if (-not $isAdmin) {
        # 7.3.0: "No" at Windows' question used to flash an error and close the window
        try { Start-Process powershell.exe -Verb RunAs -ArgumentList "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`"" }
        catch { Write-Host 'Windows did not give administrator approval, so nothing was changed. Run this again and choose Yes.' -ForegroundColor Yellow; Read-Host 'Press Enter to close'; exit 0 }
        exit
    }
}

# 7.2.0: a PC is not the owner's PC. PowerShell reads [ ] and ` in a folder name as a pattern ("Velora [1]" means "Velora 1"), so from such a
# folder the files "go missing". The installer then copies itself to a plain folder and runs from there.
if ($here -match '[\[\]`]') {
    $plain = Join-Path $env:TEMP ('velora-setup-' + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Force $plain | Out-Null
    Get-ChildItem -LiteralPath $here -Force | Where-Object { '.git', 'dist', 'tests', 'android' -notcontains $_.Name } | ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination $plain -Recurse -Force }
    $env:VELORA_SETUP_FROM = $here
    $pass = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $plain 'scripts\update.ps1'))
    if ($DryRun) { $pass += '-DryRun'; $pass += $DryRun }
    & powershell.exe $pass
    $code = $LASTEXITCODE
    Remove-Item -LiteralPath $plain -Recurse -Force -ErrorAction SilentlyContinue
    exit $code
}
. (Join-Path $scripts 'places.ps1')                # 7.3.0: Windows' own folders, asked in several ways
$pf   = if ($dry) { Join-Path $DryRun 'Program Files' } else { Get-VeloraProgramFiles }
$pd   = if ($dry) { Join-Path $DryRun 'ProgramData' } else { Get-VeloraProgramData }
$dst  = Join-Path $pf 'SecureFolder'
$stamp = Get-Date -Format 'yyyy-MM-dd_HHmmss'
$back = Join-Path $pd "VeloraRollback\velora-before-update-$stamp"
$pipe = 'SecureFolder.Helper.v3'
$logFile = Join-Path $pd "VeloraRollback\update-$stamp.log"
New-Item -ItemType Directory -Force (Join-Path $pd 'VeloraRollback') | Out-Null
function Say([string]$t, [string]$c = 'Gray') { Write-Host $t -ForegroundColor $c; try { Add-Content -Path $logFile -Value ("{0}  {1}" -f (Get-Date -Format s), $t) } catch {} }
$script:step = 0
function Step([string]$t) { $script:step++; Say ''; Say "Step $($script:step) of 4: $t" Cyan }
function Invoke-Helper([string]$cmd) {
    $rights = [System.IO.Pipes.PipeAccessRights]'ReadData, WriteData, ReadAttributes, WriteAttributes, ReadExtendedAttributes, ReadPermissions, Synchronize'
    $c = New-Object System.IO.Pipes.NamedPipeClientStream('.', $pipe, $rights, [System.IO.Pipes.PipeOptions]::None, [System.Security.Principal.TokenImpersonationLevel]::Impersonation, [System.IO.HandleInheritability]::None)
    try {
        $c.Connect(4000)
        $w = New-Object System.IO.StreamWriter($c, (New-Object System.Text.UTF8Encoding($false))); $w.AutoFlush = $true
        $r = New-Object System.IO.StreamReader($c, (New-Object System.Text.UTF8Encoding($false)))
        $w.WriteLine($cmd)
        $parts = $r.ReadLine().Split("`t")
        $fields = @($parts | Select-Object -Skip 1 | ForEach-Object { [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($_)) })
        if ($parts[0] -ne 'OK') { throw "helper refused $cmd`: $($fields -join ' ')" }
        return ,$fields
    } finally { $c.Dispose() }
}
function Get-Folders {
    $f = Invoke-Helper 'LIST'
    $n = [int]$f[1]; $per = [int](($f.Count - 4) / [Math]::Max(1, $n))
    for ($i = 0; $i -lt $n; $i++) { $b = 4 + $i * $per; [pscustomobject]@{ Path = $f[$b]; Unlocked = $f[$b + 3] -eq '1' } }
}
# same list as Get-VeloraSums in Velora.ps1 (every file + SHA-256; the phone keys and the list itself left out)
function Get-Sums([string]$root) {
    $n = $root.TrimEnd('\').Length + 1
    Get-ChildItem $root -Recurse -File -Force | Where-Object { $_.FullName.Substring($n) -notlike 'phone-keys\*' -and $_.FullName.Substring($n) -notlike 'own-data\*' -and $_.Name -ne 'backup.sha256' } |
        Sort-Object FullName | ForEach-Object { (Get-FileHash $_.FullName -Algorithm SHA256).Hash + '  ' + $_.FullName.Substring($n) }
}
# 6.0 WP-81: Velora's OWN data (settings, logs, window and graphics choices - never a vault, never a photo, never the phone
# keys which have their own copy) is copied into the backup before anything changes, with a SHA-256 list, so a bad upgrade
# can be rolled back to exactly this state (scripts\restore-data.ps1). Files over 64 MB (caches) and the browser cache are
# left out. A file that cannot be read is reported, never ignored silently; this step never deletes anything.
function Get-OwnDataRoots {
    if ($dry) { return [ordered]@{ 'programdata' = (Join-Path $pd 'SecureFolder'); 'local-secure' = (Join-Path $DryRun 'local\SecureFolder'); 'local-velora' = (Join-Path $DryRun 'local\Velora') } }
    return [ordered]@{ 'programdata' = (Join-Path $env:ProgramData 'SecureFolder'); 'local-secure' = (Join-Path $env:LOCALAPPDATA 'SecureFolder'); 'local-velora' = (Join-Path $env:LOCALAPPDATA 'Velora') }
}
function Backup-OwnData([string]$into) {
    $skipDirs = 'WebView', 'EdgeApp', 'tmp', 'phone', 'outbox'
    $lines = @(); $skipped = 0
    $roots = Get-OwnDataRoots
    foreach ($k in $roots.Keys) {
        $src = $roots[$k]; if (-not (Test-Path $src)) { continue }
        $n = $src.TrimEnd('\').Length + 1
        foreach ($f in @(Get-ChildItem $src -Recurse -File -Force -ErrorAction SilentlyContinue)) {
            $rel = $f.FullName.Substring($n)
            if ($skipDirs -contains $rel.Split('\')[0] -or $f.Length -gt 64MB) { $skipped++; continue }
            try {
                $to = Join-Path (Join-Path $into $k) $rel
                New-Item -ItemType Directory -Force (Split-Path $to) | Out-Null
                Copy-Item -LiteralPath $f.FullName $to -Force
                $lines += ((Get-FileHash $to -Algorithm SHA256).Hash + '  ' + $k + '\' + $rel)
            } catch { $skipped++; Say "    could not copy $k\$rel ($($_.Exception.Message))" Yellow }
        }
    }
    if ($lines.Count) { $lines | Set-Content (Join-Path $into 'own-data.sha256') -Encoding UTF8 }
    return [pscustomobject]@{ Files = $lines.Count; Skipped = $skipped }
}
$note = Join-Path $pd 'VeloraRollback\update-pending.txt'
function Set-Note([string]$stage) {
    @("stage=$stage", "dst=$dst", "backup=$back", "phone=$phoneDir", "ca=$caBefore", "list=$([int]$listBefore)", "from=$from", "to=$to", "time=$(Get-Date -Format s)") |
        Set-Content "$note.tmp" -Encoding UTF8
    Move-Item "$note.tmp" $note -Force
}
function Copy-Velora {
    # 5.0.3: the launcher first, swapped in one step (never half-written): from here on a power cut is put right at the next start
    Copy-Item "$scripts\Velora.ps1" "$dst\Velora.ps1.new" -Force
    [IO.File]::Replace("$dst\Velora.ps1.new", "$dst\Velora.ps1", [NullString]::Value)   # [NullString]: PowerShell would pass $null as ""
    foreach ($old in 'src', 'app', 'brand', 'lib') { $p = Join-Path $dst $old; if (Test-Path $p) { Remove-Item $p -Recurse -Force } }
    if ($dry -and $env:VELORA_INSTALL_TEST_CUT -eq 'copying') { Say '  (test: a power cut half-way through the copy - dry run only)' Yellow; exit 9 }
    New-Item -ItemType Directory -Force "$dst\src", "$dst\brand", "$dst\lib" | Out-Null
    Copy-Item "$here\core\*.cs" "$dst\src\" -Force
    Copy-Item "$here\app" "$dst\app" -Recurse -Force
    # 5.0.3 (review problem 10): the one-line package.json only lets the sound tests load these files in Node - not part of the app;
    # README.md is SecureFolder's old one (it still speaks of three passwords) - Velora's own notes are PRIVACY.md
    Remove-Item "$dst\app\js\sound\package.json", "$dst\README.md" -Force -ErrorAction SilentlyContinue
    Copy-Item "$here\assets\brand\*.ico" "$dst\brand\" -Force
    New-Item -ItemType Directory -Force "$dst\brand\png" | Out-Null; Copy-Item "$here\assets\brand\png\icon-96.png" "$dst\brand\png\" -Force   # the Veil mark in the password window (4.5.2)
    Copy-Item "$here\lib\webview2" "$dst\lib\webview2" -Recurse -Force
    Copy-Item "$scripts\SecureFolder.ps1", "$scripts\uninstall.ps1", "$scripts\rollback.ps1", "$scripts\restore-data.ps1", "$scripts\go-back.ps1", "$scripts\update.ps1", "$scripts\places.ps1", "$here\VERSION", "$here\docs\PRIVACY.md" $dst -Force
    # 5.0.5: blocked networks for this PC (private\blocked-words.txt is never published); none here = the installed list stays.
    # This script never writes ports.txt: an update keeps ports.txt as it is, so paired phones keep working.
    if (Test-Path "$here\private\blocked-words.txt") { Copy-Item "$here\private\blocked-words.txt" (Join-Path $dst 'blocked-words.txt') -Force }
    # 5.1: the graphics chip is checked again with every update (a new chip or driver is picked up): gpu.txt (gpu-check.ps1)
    . (Join-Path $scripts 'gpu-check.ps1')
    $gpu = Write-VeloraGpu $dst
    Say "    graphics chip: $(if ($gpu.State -eq 'yes') { 'yes - ' + $gpu.Name } elseif ($gpu.State -eq 'no') { 'none usable - the window draws with the CPU' } else { 'Windows could not say - gpu.txt left as it was' })"
}
function Stop-Velora {
    if ($dry) { return }
    Get-ScheduledTask -TaskPath '\SecureFolder\' -ErrorAction SilentlyContinue | Stop-ScheduledTask -ErrorAction SilentlyContinue
    Get-CimInstance Win32_Process -Filter "Name='powershell.exe'" |
        Where-Object { ($_.CommandLine -like "*$dst\Velora.ps1*" -or $_.CommandLine -like "*$dst\SecureFolder.ps1*") -and $_.ProcessId -ne $PID } |
        ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
    Start-Sleep -Seconds 2
}
function Start-Velora {
    if ($dry) { return }
    # 7.3.0: as the installer does - a slow PC (or an antivirus reading the new files) can need more than 45 s: wait up to 3 minutes
    # while it is still running, and try once more. Before, such a PC had a good update rolled back.
    $ok = $false
    for ($try = 1; $try -le 2 -and -not $ok; $try++) {
        if ($try -eq 2) { Say '    the helper did not start - trying once more' Yellow; Stop-ScheduledTask -TaskPath '\SecureFolder\' -TaskName 'Helper' -ErrorAction SilentlyContinue; Start-Sleep -Seconds 3 }
        Start-ScheduledTask -TaskPath '\SecureFolder\' -TaskName 'Helper'
        for ($i = 0; $i -lt 180 -and -not $ok; $i++) {
            Start-Sleep -Seconds 1; $ok = Test-Path "\\.\pipe\$pipe"
            if (-not $ok -and $i -ge 15 -and (Get-ScheduledTask -TaskPath '\SecureFolder\' -TaskName 'Helper' -ErrorAction SilentlyContinue).State -ne 'Running') { break }
            if (-not $ok -and $i -eq 45) { Say '    the helper is still starting - waiting (up to 3 minutes on a slow PC)' }
        }
    }
    if (-not $ok) { throw "Velora's helper did not start" }
    Start-ScheduledTask -TaskPath '\SecureFolder\' -TaskName 'Agent'
}

try {
    Say "Velora update to $(Get-Content "$here\VERSION") $(if ($dry) { '(DRY RUN)' })" Cyan
    # 5.0.5: a downloaded ZIP marks every file "from the internet" (WebView2 would not load): unmark this folder's own files
    Get-ChildItem -LiteralPath $here -Recurse -File -ErrorAction SilentlyContinue | Unblock-File -ErrorAction SilentlyContinue
    if (-not (Test-Path (Join-Path $dst 'Velora.ps1'))) { throw 'Velora is not installed here yet: double-click "Install Velora.cmd" instead. Nothing was changed.' }
    $from = (Get-Content (Join-Path $dst 'VERSION') -ErrorAction SilentlyContinue | Select-Object -First 1); $to = (Get-Content "$here\VERSION" | Select-Object -First 1)
    $vf = $from -as [version]; $vt = $to -as [version]                  # 7.3.0: an old download must not quietly take Velora backwards
    if ($vf -and $vt -and $vt -lt $vf) { throw "This folder holds an older Velora ($to) than the one on this PC ($from). Download the newest one. Nothing was changed." }
    Step 'Checking the files and this PC'
    if (Test-Path $note) {
        # 5.0.3: an earlier update did not finish and its note is still here (the helper had not started since)
        $whole = & powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$dst\Velora.ps1" --check 2>&1 | Out-String
        if ($whole -notmatch 'compiled ok') { throw 'An earlier update did not finish and the installed Velora is not whole. Restart the PC (Velora puts it right as it starts), then update again. Nothing was changed.' }
        Remove-Item $note -Force
        Say '    a note from an earlier, unfinished update was found; the installed Velora is whole, so the note was cleared' Yellow
    }
    $stage = Join-Path $env:TEMP "velora-stage-$stamp"
    New-Item -ItemType Directory -Force "$stage\src", "$stage\lib" | Out-Null
    Copy-Item "$here\core\*.cs" "$stage\src\"; Copy-Item "$here\lib\webview2" "$stage\lib\webview2" -Recurse; Copy-Item "$scripts\Velora.ps1" $stage
    $check = & powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$stage\Velora.ps1" --check 2>&1 | Out-String
    Remove-Item $stage -Recurse -Force -ErrorAction SilentlyContinue
    if ($check -notmatch 'compiled ok') { throw "the new Velora does not compile, nothing was changed: $check" }
    Say '    the new Velora compiles'
    if (-not $dry) {
        $open = @(Get-Folders | Where-Object Unlocked)
        if ($open.Count) {
            Say "    locking $($open.Count) open folder(s) first"; [void](Invoke-Helper 'LOCKALL')
            # 5.0: a big protected folder takes a while to lock (every item's access rule is rewritten): wait up to 2 minutes
            for ($w = 0; $w -lt 120 -and @(Get-Folders | Where-Object Unlocked).Count; $w++) { Start-Sleep -Seconds 1 }
        }
        if (@(Get-Folders | Where-Object Unlocked).Count) { throw 'A folder is still open, nothing was changed.' }
        Say '    every protected folder is locked'
    }
    Step 'Making a backup of the Velora you have'
    New-Item -ItemType Directory -Force $back | Out-Null
    Copy-Item "$dst\*" $back -Recurse -Force
    if ($dry -and $env:VELORA_INSTALL_TEST_BADBACKUP -eq '1') { Add-Content (Join-Path $back 'VERSION') 'x' }     # test: a damaged backup (dry run only)
    # 5.0.3 (outside review, point B): the backup is proved file by file; its list goes with it for every later put-back
    $sums = @(Get-Sums $dst)
    if (Compare-Object $sums @(Get-Sums $back)) { Remove-Item $back -Recurse -Force; throw 'the backup copy did not match the installed Velora (it was removed). Nothing was changed.' }
    $sums | Set-Content (Join-Path $back 'backup.sha256') -Encoding UTF8
    Say "    backup of the installed Velora: $back ($($sums.Count) files, each checked)"
    $own = Backup-OwnData (Join-Path $back 'own-data')
    Say "    Velora's own data (settings, logs, choices) copied into the backup: $($own.Files) file(s), $($own.Skipped) left out (caches, browser data, phone keys); put back with restore-data.ps1"
    # Paired phones live in the user's own folder (never in Program Files), so an update cannot touch them; this remembers
    # the certificate so the end of the update can PROVE it is the same one.
    # 5.0.3 (review problem 3): a changed certificate is a FAILED update (every phone would have to pair again): the old Velora
    # is put back AND the two phone files are put back from a copy taken here. Both files are encrypted to the owner's Windows
    # account (DPAPI), so the copy in the backup folder is unreadable to anyone else. A dry run uses a made-up phone folder.
    $phoneDir = if ($dry) { Join-Path $DryRun 'phone' } else { Join-Path $env:LOCALAPPDATA 'SecureFolder\phone' }
    $keys = Join-Path $back 'phone-keys'
    $caBefore = if (Test-Path "$phoneDir\ca.dat") { (Get-FileHash "$phoneDir\ca.dat" -Algorithm SHA256).Hash } else { $null }
    $listBefore = Test-Path "$phoneDir\devices.dat"                              # no phone ever paired = no list, and that is fine
    if ($caBefore) {
        New-Item -ItemType Directory -Force $keys | Out-Null
        Copy-Item "$phoneDir\ca.dat" $keys -Force
        if (Test-Path "$phoneDir\devices.dat") { Copy-Item "$phoneDir\devices.dat" $keys -Force }
        Say '    copy of the phone certificate and paired-phones list kept with the backup'
    }
}
catch { Say "Nothing was changed: $($_.Exception.Message)" Red; if (-not $dry) { Read-Host 'Press Enter to close' }; exit 1 }

try {
    Step 'Copying the new files'
    Set-Note 'copying'
    Stop-Velora
    Copy-Velora
    $check = & powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$dst\Velora.ps1" --check 2>&1 | Out-String
    if ($check -notmatch 'compiled ok') { throw "the installed copy does not compile: $check" }
    Say "    new files in place ($((Get-ChildItem $dst -Recurse -File).Count) files), installed copy compiles"
    # 6.0 WP-06: the list of every installed file with its SHA-256 (files.sha256): About / Velora Doctor compare the program against it
    # 6.1 fix: hash EVERYTHING first (@()), then write. Streaming it let Set-Content open files.sha256 while the old copy of that same file was still being hashed -
    # "the process cannot access the file" - so the first update FROM 6.0.0 (which already has the file) failed and was rolled back (found by tools	est-update.ps1).
    $listed = @(Get-Sums $dst | Where-Object { $_ -notlike '*  files.sha256' })
    $listed | Set-Content (Join-Path $dst 'files.sha256') -Encoding ASCII
    Say '    files.sha256 written (the Doctor checks the installed files against it)'
    if ($dry -and $env:VELORA_INSTALL_TEST_FAIL -eq '1') { throw 'test: a failure half-way (dry run only)' }
    Set-Note 'checking'                                                               # every new file is in place and compiles
    Step 'Starting Velora'
    if (-not $dry) {
        # 7.3.0: the ports are kept (paired phones use them). If another program has taken one meanwhile, say so.
        $used = @([Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners() | ForEach-Object { $_.Port })
        foreach ($line in @(Get-Content (Join-Path $dst 'ports.txt') -ErrorAction SilentlyContinue | Where-Object { $_ -match '^\s*(app|phone|home)\s*=\s*\d+' })) {
            $pair = $line.Split('='); if ($used -contains [int]$pair[1].Trim()) { Say "    another program is now using port $($pair[1].Trim()) (Velora's $($pair[0].Trim()) port). Close it, then restart the PC." Yellow }
        }
    }
    Start-Velora
    if (-not $dry) { $all = @(Get-Folders); Say "    Velora is running again: $(if (-not $all.Count) { 'no folders are protected yet' } elseif ($all | Where-Object Unlocked) { "$($all.Count) protected folder(s), one is open" } else { "$($all.Count) protected folder(s), all locked" })" }
    if ($caBefore) {
        if ($dry -and $env:VELORA_INSTALL_TEST_CUT -eq 'checking') { [IO.File]::WriteAllBytes("$phoneDir\ca.dat", [byte[]](1, 2, 3)); Say '  (test: a power cut while checking, the certificate changed - dry run only)' Yellow; exit 9 }
        if ($dry -and $env:VELORA_INSTALL_TEST_CERT -eq '1') { [IO.File]::WriteAllBytes("$phoneDir\ca.dat", [byte[]](1, 2, 3)) }   # test: a changed certificate (dry run only)
        if (-not $dry) { Start-Sleep -Seconds 5 }                                     # the phone door reads (or would remake) it as Velora starts
        $same = (Test-Path "$phoneDir\ca.dat") -and ((Get-FileHash "$phoneDir\ca.dat" -Algorithm SHA256).Hash -eq $caBefore)
        $list = (Test-Path "$phoneDir\devices.dat") -or -not $listBefore
        Say "    paired phones kept: same certificate: $same, paired-phones list present: $list (phones and the phone app update by themselves)" $(if ($same -and $list) { 'Gray' } else { 'Red' })
        if (-not $same -or -not $list) { throw 'the phone certificate or the paired-phones list changed - every phone would have to pair again' }
    }
    # 6.0: a stand-alone copy of the go-back script lives beside the saved versions, so it still works if the program folder is damaged
    Copy-Item "$scripts\go-back.ps1", "$scripts\restore-data.ps1", "$scripts\places.ps1" (Join-Path $pd 'VeloraRollback') -Force
    # 7.2.0: the laptop-hotspot way (a firewall rule for this PC's own hotspot only; nothing is open while that hotspot is off)
    if (-not $dry) {
        try {
            . (Join-Path $scripts 'hotspot-setup.ps1')
            $port = [int]('0' + (((Get-Content (Join-Path $dst 'ports.txt') -ErrorAction SilentlyContinue) | Where-Object { $_ -match '^\s*phone\s*=' } | Select-Object -First 1) -replace '[^0-9]', ''))   # no ports.txt = 0
            if ($port -lt 1024 -or $port -gt 65535) { $port = 8766 }
            Say "    laptop hotspot: $((Set-VeloraHotspot $port).Text)"
        } catch { Say "    laptop hotspot: could not be set up ($($_.Exception.Message)). Everything else is updated." Yellow }
    }
    Say "    to go back to $from later: powershell -ExecutionPolicy Bypass -File `"$(Join-Path $pd 'VeloraRollback\go-back.ps1')`""
    Remove-Item $note -Force -ErrorAction SilentlyContinue                            # the update is complete
    # 5.0.3 (review problem 9): keep the newest 5 Velora backups (this one included); older ones are removed for good. Only folders
    # named velora-before-update-* are looked at: the SecureFolder rollback copy (another name) and the update logs always stay.
    $olderBackups = @(Get-ChildItem (Join-Path $pd 'VeloraRollback') -Directory -Filter 'velora-before-update-*' | Sort-Object Name -Descending | Select-Object -Skip 5)
    foreach ($o in $olderBackups) { Remove-Item $o.FullName -Recurse -Force -ErrorAction SilentlyContinue }
    if ($olderBackups.Count) { Say "    $($olderBackups.Count) older backup(s) removed - the newest 5 are kept" }
    Say ''
    Say 'Velora is updated.' Green
    if (-not $dry) { Read-Host 'Press Enter to close' }
    exit 0
}
catch {
    Say "Update failed: $($_.Exception.Message) - putting the previous Velora back" Red
    try {
        Stop-Velora
        Get-ChildItem $dst -Force | Remove-Item -Recurse -Force
        Copy-Item "$back\*" $dst -Recurse -Force -Exclude 'phone-keys', 'own-data', 'backup.sha256'
        if (Compare-Object @(Get-Sums $dst) @(Get-Content (Join-Path $back 'backup.sha256'))) { throw 'the put-back copy differs from the backup' }
        Say '  every file is back and matches the backup' Yellow
        # 5.0.3: the phone files come back too, but only when they really changed (an untouched file is never rewritten)
        if ($caBefore -and (Test-Path "$keys\ca.dat")) {
            if (-not (Test-Path "$phoneDir\ca.dat") -or (Get-FileHash "$phoneDir\ca.dat" -Algorithm SHA256).Hash -ne $caBefore) { Copy-Item "$keys\ca.dat" $phoneDir -Force; Say '  the phone certificate was put back' Yellow }
            if (-not (Test-Path "$phoneDir\devices.dat") -and (Test-Path "$keys\devices.dat")) { Copy-Item "$keys\devices.dat" $phoneDir -Force; Say '  the paired-phones list was put back' Yellow }
        }
        Remove-Item $note -Force -ErrorAction SilentlyContinue                        # put right here, so the helper has nothing left to do
        Start-Velora
        Say 'The previous Velora is back.' Yellow
    }
    catch { Say "Could not put it back automatically: $($_.Exception.Message). The backup is in $back" Red }
    if (-not $dry) { Read-Host 'Press Enter to close' }
    exit 1
}
