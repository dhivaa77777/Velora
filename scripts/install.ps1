# Velora installer. Needs administrator approval (Windows asks once). Windows 10 / 11 only.
#
# Two cases (5.0.5):
#   * a NEW PC (no SecureFolder or Velora here yet): steps 0, 3, 4, 5 below; the checks on the old helper and the
#     SecureFolder rollback are skipped (there is nothing to keep). Three free local ports are chosen and written to
#     ports.txt in the program folder (8765 / 8766 / 8767 for the app, the phone hotspot door and the home Wi-Fi door when free, otherwise the next free ones), and a firewall rule lets
#     phones on the same Private network reach the phone port. If anything fails, everything this script added is removed.
#   * replacing SecureFolder in place (the original case): as below; ports 8765 / 8766 are kept so paired phones still work.
#
# NOTHING inside a protected folder is moved, copied, opened or changed by this script. The same places are kept, so
# there is nothing to migrate: program C:\Program Files\SecureFolder, settings C:\ProgramData\SecureFolder, the
# scheduled tasks \SecureFolder\Helper (SYSTEM, at boot) and \SecureFolder\Agent (you, at sign-in), the helper pipe,
# the phone port 8766. Velora's helper moves the settings to Velora by itself on its first start (one approval PIN,
# stronger password hashing as each password is next entered).
#
#   0. checks first, changes nothing: running as administrator, every Velora file present, Velora COMPILES, the
#      SecureFolder helper answers and every protected folder is LOCKED (it locks them if needed)
#   1. rollback copy: the program folder, the settings folder and both scheduled tasks ->
#      C:\ProgramData\VeloraRollback\<date-time>   (SYSTEM + administrators only)
#   2. stops SecureFolder (the folders stay locked: their protection is on disk, not in the running program)
#   3. puts Velora's files in C:\Program Files\SecureFolder (SecureFolder's own files are in the rollback copy)
#   4. points the two tasks at Velora.ps1 (same names, same accounts, same settings); Start menu entry "Velora"
#   5. starts the helper, waits for it, checks it answers; starts Velora in your session
#   Any failure in 2-5: the rollback copy is put back automatically and SecureFolder is started again.
#
#   -DryRun <folder>   test run as you, no administrator: uses <folder>\Program Files, <folder>\ProgramData; no tasks,
#                      no Start menu, no firewall, no stopping or starting anything (used to test this script)
param([string]$User, [string]$DryRun)
$ErrorActionPreference = 'Stop'
$scripts = $PSScriptRoot                         # 5.2.2: the .ps1 files live in scripts\ (a tidy repo); the rest is one folder up
$here = Split-Path $PSScriptRoot -Parent
$dry = [bool]$DryRun

if (-not $dry) {
    $isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
    if (-not $isAdmin) {
        $me = [Security.Principal.WindowsIdentity]::GetCurrent().Name     # Windows' own spelling of the account (work and Microsoft accounts too)
        # 7.3.0: "No" at Windows' question used to flash an error and close the window
        try { Start-Process powershell.exe -Verb RunAs -ArgumentList "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" -User `"$me`"" }
        catch { Write-Host 'Windows did not give administrator approval, so nothing was changed. Run this again and choose Yes.' -ForegroundColor Yellow; Read-Host 'Press Enter to close'; exit 0 }
        exit
    }
}
if (-not $User) { $User = [Security.Principal.WindowsIdentity]::GetCurrent().Name }

# 7.2.0: a PC is not the owner's PC. PowerShell reads [ ] and ` in a folder name as a pattern ("Velora [1]" means "Velora 1"), so from such a
# folder the files "go missing". The installer then copies itself to a plain folder and runs from there.
if ($here -match '[\[\]`]') {
    $plain = Join-Path $env:TEMP ('velora-setup-' + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Force $plain | Out-Null
    Get-ChildItem -LiteralPath $here -Force | Where-Object { '.git', 'dist', 'tests', 'android' -notcontains $_.Name } | ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination $plain -Recurse -Force }
    $env:VELORA_SETUP_FROM = $here
    $pass = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $plain 'scripts\install.ps1')); $pass += '-User'; $pass += $User
    if ($DryRun) { $pass += '-DryRun'; $pass += $DryRun }
    & powershell.exe $pass
    $code = $LASTEXITCODE
    Remove-Item -LiteralPath $plain -Recurse -Force -ErrorAction SilentlyContinue
    exit $code
}

. (Join-Path $scripts 'places.ps1')                # 7.3.0: Windows' own folders, asked in several ways
$pf    = if ($dry) { Join-Path $DryRun 'Program Files' } else { Get-VeloraProgramFiles }
$pd    = if ($dry) { Join-Path $DryRun 'ProgramData' } else { Get-VeloraProgramData }
$dst   = Join-Path $pf 'SecureFolder'
$data  = Join-Path $pd 'SecureFolder'
$stamp = Get-Date -Format 'yyyy-MM-dd_HHmmss'
$back  = Join-Path $pd "VeloraRollback\$stamp"
$pipe  = 'SecureFolder.Helper.v3'
$logFile = Join-Path $pd "VeloraRollback\install-$stamp.log"

function Say([string]$t, [string]$c = 'Gray') { Write-Host $t -ForegroundColor $c; try { Add-Content -Path $logFile -Value ("{0}  {1}" -f (Get-Date -Format s), $t) } catch {} }
# 7.3.0: "Step 2 of 5: ..." - the old [0] [3] [4] jumped on a new PC and looked as if steps had failed
$script:step = 0
function Step([string]$t) { $script:step++; Say ''; Say "Step $($script:step) of $($script:steps): $t" Cyan }

# The helper's own protocol (one request per connection: COMMAND <tab> base64 args; reply OK|ERR <tab> base64 fields)
function Invoke-Helper([string]$cmd) {
    # exactly the rights the helper grants ordinary accounts (HelperService.ClientRights); InOut would also ask for
    # "write extended attributes", which the helper's pipe refuses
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
# 7.3.0: ports another program has been given in Windows Firewall count as taken, even while that program is not running
function Get-ClaimedPorts {
    try {
        foreach ($r in (New-Object -ComObject HNetCfg.FwPolicy2).Rules) {
            if ($r.Direction -ne 1 -or -not $r.Enabled -or $r.Protocol -ne 6 -or $r.Name -match '^(Velora|SecureFolder)') { continue }
            foreach ($part in "$($r.LocalPorts)".Split(',')) {
                if ($part -match '^(\d+)-(\d+)$') { $a = [int]$Matches[1]; $b = [int]$Matches[2]; if ($b - $a -le 1000) { $a..$b } }
                elseif ($part -match '^\d+$') { [int]$part }
            }
        }
    } catch { }                                                                   # no firewall to ask: the listening check below still holds
}
# A port nothing is listening on and that Windows lets a program open (some ranges are reserved, e.g. by Hyper-V).
# Checked on 127.0.0.1 only, so the check itself never opens anything to the network (and Windows asks nothing).
function Find-FreePort([int]$start, [int[]]$skip) {
    $busy = @([Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners() | ForEach-Object { $_.Port }) + @(Get-ClaimedPorts)
    for ($p = $start; $p -lt [Math]::Min($start + 500, 65536); $p++) {
        if ($skip -contains $p -or $busy -contains $p) { continue }
        $l = $null
        try { $l = New-Object Net.Sockets.TcpListener([Net.IPAddress]::Loopback, $p); $l.ExclusiveAddressUse = $true; $l.Start(); return $p }
        catch { } finally { if ($l) { $l.Stop() } }
    }
    throw "no free local port found from $start"
}
function Get-Folders {
    $f = Invoke-Helper 'LIST'
    $n = [int]$f[1]; $per = [int](($f.Count - 4) / [Math]::Max(1, $n))
    for ($i = 0; $i -lt $n; $i++) { $b = 4 + $i * $per; [pscustomobject]@{ Path = $f[$b]; Unlocked = $f[$b + 3] -eq '1' } }
}

New-Item -ItemType Directory -Force (Join-Path $pd 'VeloraRollback') | Out-Null
try {
    Say "Velora installer $(if ($dry) { '(DRY RUN in ' + $DryRun + ')' })" Cyan
    # 5.0.5: a ZIP downloaded from GitHub marks every file "from the internet"; Windows would then refuse to load the WebView2
    # files. Only this folder's own files are unmarked (Unblock-File removes that mark and changes nothing else).
    Get-ChildItem -LiteralPath $here -Recurse -File -ErrorAction SilentlyContinue | Unblock-File -ErrorAction SilentlyContinue

    # 7.3.0: Velora already on this PC = this is an update, done by the updater (folders, ports and phones are kept). An install that
    # stopped half-way (files there, no helper task, no protected folders) is simply done again.
    $hasHelper = $dry -or [bool](Get-ScheduledTask -TaskPath '\SecureFolder\' -TaskName 'Helper' -ErrorAction SilentlyContinue)
    $halfDone = -not $hasHelper -and (Test-Path (Join-Path $dst 'src\Program.cs')) -and -not (Test-Path (Join-Path $data 'config.dat'))
    if (-not $halfDone -and (Test-Path (Join-Path $dst 'Velora.ps1'))) {
        Say 'Velora is already on this PC, so this updates it instead. Your folders, settings and phones are kept.' Cyan
        $go = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $scripts 'update.ps1')); if ($dry) { $go += '-DryRun'; $go += $DryRun }
        & powershell.exe $go
        exit $LASTEXITCODE
    }
    if ($halfDone) { Say 'An earlier install did not finish. Starting again.' Yellow; Remove-Item -LiteralPath $dst -Recurse -Force }
    $hadInstall = Test-Path (Join-Path $dst 'SecureFolder.ps1')
    $fresh = -not $hadInstall -and -not (Test-Path (Join-Path $dst 'Velora.ps1'))
    $script:steps = if ($fresh) { 5 } else { 7 }
    Step 'Checking the files and this PC'

    # ---------- 0. checks (nothing changed yet) ----------
    foreach ($need in 'scripts\Velora.ps1', 'scripts\SecureFolder.ps1', 'scripts\uninstall.ps1', 'scripts\rollback.ps1', 'scripts\gpu-check.ps1', 'scripts\hotspot-setup.ps1', 'scripts\places.ps1', 'VERSION', 'core', 'app\index.html', 'assets\brand\velora.ico', 'lib\webview2\Microsoft.Web.WebView2.Core.dll', 'lib\webview2\WebView2Loader.dll') {
        if (-not (Test-Path (Join-Path $here $need))) { throw "Velora file missing: $need. If you opened the download as a ZIP, first right-click it, choose Extract All, and run the installer from the extracted folder." }
    }
    Say '    every Velora file is present'
    $stage = Join-Path $env:TEMP "velora-stage-$stamp"
    if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
    New-Item -ItemType Directory -Force "$stage\src", "$stage\lib" | Out-Null
    Copy-Item "$here\core\*.cs" "$stage\src\"; Copy-Item "$here\lib\webview2" "$stage\lib\webview2" -Recurse
    Copy-Item "$scripts\Velora.ps1" $stage
    $check = & powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$stage\Velora.ps1" --check 2>&1 | Out-String
    Remove-Item $stage -Recurse -Force -ErrorAction SilentlyContinue
    if ($check -notmatch 'compiled ok') { throw "Velora does not compile, nothing was changed: $check" }
    Say '    Velora compiles'
    if ($fresh) { Say '    a new install: no earlier SecureFolder or Velora on this PC, nothing to lock or keep' }
    elseif (-not $hadInstall) { throw "Something is already in $dst but it is not SecureFolder or Velora. Nothing was changed." }
    if (-not $dry -and -not $fresh) {
        if (-not (Test-Path "\\.\pipe\$pipe")) { throw 'The SecureFolder helper is not running, so it cannot be checked that every folder is locked. Nothing was changed.' }
        $open = @(Get-Folders | Where-Object Unlocked)
        if ($open.Count) { Say "    locking $($open.Count) open folder(s) first"; [void](Invoke-Helper 'LOCKALL'); Start-Sleep -Seconds 2 }
        $still = @(Get-Folders | Where-Object Unlocked)
        if ($still.Count) { throw "These folders are still open, nothing was changed: $($still.Path -join ', ')" }
        Say "    every protected folder is locked ($(@(Get-Folders).Count) folder(s))"
    }

    # ---------- 1. rollback copy (only when replacing SecureFolder: a new PC has nothing to go back to) ----------
    if (-not $fresh) {
    Step 'Keeping a copy of SecureFolder, to go back to'
    New-Item -ItemType Directory -Force $back | Out-Null
    if (-not $dry) { & icacls.exe $back /inheritance:r /grant:r '*S-1-5-18:(OI)(CI)F' '*S-1-5-32-544:(OI)(CI)F' | Out-Null }
    if ($hadInstall) { Copy-Item $dst (Join-Path $back 'program') -Recurse -Force }
    if (Test-Path $data) {
        New-Item -ItemType Directory -Force (Join-Path $back 'settings') | Out-Null
        Get-ChildItem $data -Force | Where-Object { $_.Name -ne 'tmp' } | Copy-Item -Destination (Join-Path $back 'settings') -Recurse -Force
    }
    if (-not $dry) {
        foreach ($t in 'Helper', 'Agent') {
            $x = Export-ScheduledTask -TaskPath '\SecureFolder\' -TaskName $t -ErrorAction SilentlyContinue
            if ($x) { Set-Content -Path (Join-Path $back "task-$t.xml") -Value $x -Encoding Unicode }
        }
        if (Test-Path (Join-Path $env:ProgramData 'Microsoft\Windows\Start Menu\Programs\SecureFolder.lnk')) { Copy-Item (Join-Path $env:ProgramData 'Microsoft\Windows\Start Menu\Programs\SecureFolder.lnk') $back }
    }
    $sum = Get-ChildItem $back -Recurse -File | Measure-Object Length -Sum
    Set-Content (Join-Path $back 'README.txt') "Rollback copy made by the Velora installer on $stamp.`r`nTo go back to SecureFolder exactly as it was: run rollback.ps1 (in C:\Program Files\SecureFolder) as administrator.`r`nContains: program\ (SecureFolder program), settings\ (C:\ProgramData\SecureFolder), task-*.xml, SecureFolder.lnk. No protected file is in here."
    Say "    rollback copy: $back ($($sum.Count) files, $([int]($sum.Sum / 1KB)) KB)"
    }
}
catch {
    Say "Nothing was changed: $($_.Exception.Message)" Red
    if (-not $dry) { Read-Host 'Press Enter to close' }
    exit 1
}

# A new PC: what this script added is taken away again (nothing was there before, so nothing needs putting back)
function Undo-Fresh {
    if (-not $dry) {
        Get-ScheduledTask -TaskPath '\SecureFolder\' -ErrorAction SilentlyContinue | Stop-ScheduledTask -ErrorAction SilentlyContinue
        Get-CimInstance Win32_Process -Filter "Name='powershell.exe'" |
            Where-Object { $_.CommandLine -like "*$dst\Velora.ps1*" -and $_.ProcessId -ne $PID } |
            ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
        foreach ($t in 'Helper', 'Agent') { Unregister-ScheduledTask -TaskPath '\SecureFolder\' -TaskName $t -Confirm:$false -ErrorAction SilentlyContinue }
        Remove-Item (Join-Path $env:ProgramData 'Microsoft\Windows\Start Menu\Programs\Velora.lnk') -Force -ErrorAction SilentlyContinue
        if ($script:madeRule) { Get-NetFirewallRule -DisplayName $fwName -ErrorAction SilentlyContinue | Remove-NetFirewallRule -ErrorAction SilentlyContinue }
        if ($script:madeHotspotRule) { Remove-VeloraHotspotRule }
    }
    if (Test-Path $dst) { Remove-Item $dst -Recurse -Force -ErrorAction SilentlyContinue }
}
# 7.1.1: why the helper did not start, written where the person can find it and send it (read before anything is taken away again)
function Save-HelperReport {
    $report = Join-Path $(if ($env:VELORA_SETUP_FROM) { $env:VELORA_SETUP_FROM } else { $here }) 'velora-install-problem.txt'
    try {
        $lines = @("Velora install problem - $(Get-Date -Format s)", "Windows: $([Environment]::OSVersion.Version)   PowerShell: $($PSVersionTable.PSVersion)", "Program folder: $dst")
        $t = Get-ScheduledTask -TaskPath '\SecureFolder\' -TaskName 'Helper' -ErrorAction SilentlyContinue
        if ($t) { $lines += "Helper task: $($t.State), last result $((Get-ScheduledTaskInfo -InputObject $t -ErrorAction SilentlyContinue).LastTaskResult)" }
        $av = @(Get-CimInstance -Namespace root\SecurityCenter2 -ClassName AntiVirusProduct -ErrorAction SilentlyContinue | ForEach-Object { $_.displayName })
        if ($av.Count) { $lines += "Antivirus: $($av -join ', ')" }
        foreach ($log in 'error.log', 'helper.log') {
            $p = Join-Path $data $log
            $lines += ''; $lines += "--- $log ---"
            if (Test-Path $p) { $lines += @(Get-Content $p -Tail 30) } else { $lines += '(not written)' }
        }
        Set-Content -LiteralPath $report -Value $lines -Encoding UTF8
        return "The reason was written to $report - please send that file."
    } catch { return "See $data\helper.log and $data\error.log" }
}
$fwName = 'SecureFolder Muse - phone (Private networks only)'
$script:madeRule = $false
$script:madeHotspotRule = $false
$changed = $false
try {
    # ---------- 2. stop SecureFolder ----------
    if (-not $fresh) { Step 'Stopping SecureFolder (your folders stay locked)' }
    if (-not $dry -and -not $fresh) {
        Get-ScheduledTask -TaskPath '\SecureFolder\' -ErrorAction SilentlyContinue | Stop-ScheduledTask -ErrorAction SilentlyContinue
        Get-CimInstance Win32_Process -Filter "Name='powershell.exe'" |
            Where-Object { ($_.CommandLine -like "*$dst\SecureFolder.ps1*" -or $_.CommandLine -like "*$dst\Velora.ps1*") -and $_.ProcessId -ne $PID } |
            ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
        Start-Sleep -Seconds 2
        Say '    SecureFolder stopped (the folders stay locked)'
    }
    $changed = $true

    # ---------- 3. Velora's files ----------
    Step "Copying Velora's files to $dst"
    New-Item -ItemType Directory -Force $dst | Out-Null
    foreach ($old in 'src', 'muse', 'app', 'brand', 'lib') { $p = Join-Path $dst $old; if (Test-Path $p) { Remove-Item $p -Recurse -Force } }
    New-Item -ItemType Directory -Force "$dst\src", "$dst\brand", "$dst\lib" | Out-Null
    Copy-Item "$here\core\*.cs" "$dst\src\" -Force
    Copy-Item "$here\app" "$dst\app" -Recurse -Force
    Copy-Item "$here\assets\brand\*.ico" "$dst\brand\" -Force
    New-Item -ItemType Directory -Force "$dst\brand\png" | Out-Null; Copy-Item "$here\assets\brand\png\icon-96.png" "$dst\brand\png\" -Force   # the Veil mark in the password window (4.5.2)
    Copy-Item "$here\lib\webview2" "$dst\lib\webview2" -Recurse -Force
    Copy-Item "$scripts\Velora.ps1", "$scripts\SecureFolder.ps1", "$scripts\uninstall.ps1", "$scripts\rollback.ps1", "$scripts\restore-data.ps1", "$scripts\places.ps1", "$here\VERSION" $dst -Force
    if (Test-Path "$here\README.md") { Copy-Item "$here\README.md" $dst -Force }
    Copy-Item "$here\docs\PRIVACY.md" $dst -Force                     # the local-only policy, next to the program
    if (Test-Path "$here\private\blocked-words.txt") { Copy-Item "$here\private\blocked-words.txt" (Join-Path $dst 'blocked-words.txt') -Force }   # networks never used (NetGuard.cs; private, never published)
    $n = (Get-ChildItem $dst -Recurse -File).Count
    Say "    $n files copied"
    if ($dry -and $env:VELORA_INSTALL_TEST_FAIL -eq '1') { throw 'test: a failure half-way (dry run only)' }
    $check = & powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$dst\Velora.ps1" --check 2>&1 | Out-String
    if ($check -notmatch 'compiled ok') { throw "the installed copy does not compile: $check" }
    Say '    the installed copy compiles'

    Step 'Choosing ports and checking the graphics chip'
    # ports.txt (5.0.5): kept as it is when there is one; 8765 / 8766 when replacing SecureFolder (paired phones keep
    # working); on a new PC two free ports (Core: Ports.cs). Only an administrator can change this file later.
    $portsFile = Join-Path $dst 'ports.txt'
    if (Test-Path $portsFile) { Say "    ports kept: $((Get-Content $portsFile | Where-Object { $_ -match '=' }) -join ', ')" }
    else {
        if ($fresh) { $appPort = Find-FreePort 8765 @(); $phonePort = Find-FreePort 8766 @($appPort); $homePort = Find-FreePort 8767 @($appPort, $phonePort) } else { $appPort = 8765; $phonePort = 8766; $homePort = 8767 }
        Set-Content -Path $portsFile -Value @("# Velora's local ports, chosen by the installer on $stamp. Changing them breaks paired phones.", "app=$appPort", "phone=$phonePort", "home=$homePort") -Encoding ASCII
        Say "    ports: app $appPort (127.0.0.1 only), phone $phonePort, home Wi-Fi $homePort (used only when you switch the home Wi-Fi way on)"
    }
    # gpu.txt (5.1): does this PC have a graphics chip the window may draw with (gpu-check.ps1, the GPU support engine core\GpuEngine.cs)
    . (Join-Path $scripts 'gpu-check.ps1')
    $gpu = Write-VeloraGpu $dst
    Say "    graphics chip: $(if ($gpu.State -eq 'yes') { 'yes - ' + $gpu.Name } elseif ($gpu.State -eq 'no') { 'none usable - the window draws with the CPU' + $(if ($gpu.Name) { ' (' + $gpu.Name + ')' }) } else { 'Windows could not say - the window decides by itself' })"
    $phonePort = [int](((Get-Content $portsFile) | Where-Object { $_ -match '^\s*phone\s*=' } | Select-Object -First 1) -replace '[^0-9]', '')
    if ($phonePort -lt 1024 -or $phonePort -gt 65535) { $phonePort = 8766 }
    # 7.3.0: the list of installed files with their fingerprints (Velora Doctor compares the program against it; an update writes it too)
    $cut = $dst.TrimEnd('\').Length + 1
    @(Get-ChildItem $dst -Recurse -File -Force | Where-Object { $_.Name -ne 'files.sha256' } | Sort-Object FullName | ForEach-Object { (Get-FileHash $_.FullName -Algorithm SHA256).Hash + '  ' + $_.FullName.Substring($cut) }) |
        Set-Content (Join-Path $dst 'files.sha256') -Encoding ASCII

    if (-not $dry) {
        # ---------- 4. tasks + Start menu ----------
        Step 'Setting up Windows (start at sign-in, Start menu, firewall)'
        $ps = "$env:WINDIR\System32\WindowsPowerShell\v1.0\powershell.exe"
        $launcher = "`"$dst\Velora.ps1`""
        $common = '-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File'
        $hAction   = New-ScheduledTaskAction -Execute $ps -Argument "$common $launcher --service"
        $hTrigger  = New-ScheduledTaskTrigger -AtStartup
        $hPrin     = New-ScheduledTaskPrincipal -UserId 'S-1-5-18' -LogonType ServiceAccount -RunLevel Highest
        $hSettings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit ([TimeSpan]::Zero) `
                        -RestartCount 999 -RestartInterval (New-TimeSpan -Minutes 1) -MultipleInstances IgnoreNew -StartWhenAvailable
        Register-ScheduledTask -TaskPath '\SecureFolder\' -TaskName 'Helper' -Action $hAction -Trigger $hTrigger -Principal $hPrin -Settings $hSettings -Force | Out-Null
        $aAction   = New-ScheduledTaskAction -Execute "$env:WINDIR\System32\conhost.exe" -Argument "--headless $ps $common $launcher --agent"
        $aTrigger  = New-ScheduledTaskTrigger -AtLogOn -User $User
        $aPrin     = New-ScheduledTaskPrincipal -UserId $User -LogonType Interactive -RunLevel Limited
        $aSettings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit ([TimeSpan]::Zero) -MultipleInstances IgnoreNew
        Register-ScheduledTask -TaskPath '\SecureFolder\' -TaskName 'Agent' -Action $aAction -Trigger $aTrigger -Principal $aPrin -Settings $aSettings -Force | Out-Null
        Say "    tasks point at Velora (\SecureFolder\Helper as SYSTEM, \SecureFolder\Agent as $User)"
        $menu = Join-Path $env:ProgramData 'Microsoft\Windows\Start Menu\Programs'
        Remove-Item (Join-Path $menu 'SecureFolder.lnk') -Force -ErrorAction SilentlyContinue
        # a security program may refuse the shortcut or keep the firewall to itself: that must not undo the whole install
        try {
            $sh = New-Object -ComObject WScript.Shell
            $lnk = $sh.CreateShortcut((Join-Path $menu 'Velora.lnk'))
            $lnk.TargetPath = "$env:WINDIR\System32\conhost.exe"
            $lnk.Arguments = "--headless $ps $common $launcher"
            $lnk.IconLocation = "$dst\brand\velora.ico,0"
            $lnk.Description = 'Velora'
            $lnk.Save()
            Say '    Start menu: Velora'
        } catch { Say "    no Start menu entry could be made ($($_.Exception.Message))" Yellow }
        # the phone door (off until you switch Phones on in Velora): Private networks only, devices on the same network only
        try {
            if (-not (Get-NetFirewallRule -DisplayName $fwName -ErrorAction SilentlyContinue)) {
                New-NetFirewallRule -DisplayName $fwName -Direction Inbound -Action Allow -Protocol TCP -LocalPort $phonePort -Profile Private -RemoteAddress LocalSubnet | Out-Null
                $script:madeRule = $true
                Say "    firewall: phone port $phonePort open on Private networks, same network only"
            }
        } catch { Say "    Windows Firewall could not be set (another security program may be in charge of it). Velora works on this PC; for phones, allow port $phonePort there." Yellow }
        # 7.2.0: can this PC make its own hotspot (for routers that keep Wi-Fi devices apart)? Said here; only then is it offered
        . (Join-Path $scripts 'hotspot-setup.ps1')
        $hot = Set-VeloraHotspot $phonePort
        $script:madeHotspotRule = $hot.Made
        Say "    laptop hotspot: $($hot.Text)"

        # ---------- 5. start ----------
        Step 'Starting Velora'
        $ok = $false
        # 7.1.1: a slow PC (or an antivirus reading every file) can take longer than 45 s to build the helper the first time: wait up to
        # 3 minutes while it is still running, and stop early when it has already ended. 7.2.0: and then try once more - an antivirus that
        # held it the first time has usually finished reading the files by then.
        for ($try = 1; $try -le 2 -and -not $ok; $try++) {
            if ($try -eq 2) {
                Say '    the helper did not start - trying once more' Yellow
                Stop-ScheduledTask -TaskPath '\SecureFolder\' -TaskName 'Helper' -ErrorAction SilentlyContinue; Start-Sleep -Seconds 3
            }
            Start-ScheduledTask -TaskPath '\SecureFolder\' -TaskName 'Helper'
            for ($i = 0; $i -lt 180 -and -not $ok; $i++) {
                Start-Sleep -Seconds 1; $ok = Test-Path "\\.\pipe\$pipe"
                if (-not $ok -and $i -ge 15 -and (Get-ScheduledTask -TaskPath '\SecureFolder\' -TaskName 'Helper' -ErrorAction SilentlyContinue).State -ne 'Running') { break }
                if (-not $ok -and $i -eq 45) { Say '    the helper is still starting - waiting (up to 3 minutes on a slow PC)' }
            }
        }
        if (-not $ok) { throw "Velora's helper did not start. $(Save-HelperReport)" }
        $folders = @(Get-Folders)
        Say "    Velora's helper is running and answers: $(if (-not $folders.Count) { 'no folders are protected yet' } elseif ($folders | Where-Object Unlocked) { "$($folders.Count) protected folder(s), one is open" } else { "$($folders.Count) protected folder(s), all locked" })"
        Start-ScheduledTask -TaskPath '\SecureFolder\' -TaskName 'Agent'
        Say '    Velora started in your session'
    }
    if ($dry) { Step 'Setting up Windows'; Say '    (test run: skipped)'; Step 'Starting Velora'; Say '    (test run: skipped)' }
    Say ''
    Say "Velora is installed.$(if (-not $fresh) { " Rollback copy: $back" })" Green
    if (-not $dry) { Read-Host 'Press Enter to close' }
    exit 0
}
catch {
    Say "Install failed: $($_.Exception.Message)" Red
    if ($fresh) {
        Say 'Removing what was added...' Yellow
        Undo-Fresh
        Say 'Nothing of Velora is left on this PC.' Yellow
    }
    elseif ($changed) {
        Say 'Putting SecureFolder back from the rollback copy...' Yellow
        & (Join-Path $scripts 'rollback.ps1') -From $back -DryRun $DryRun -Quiet
        Say 'SecureFolder is back exactly as it was.' Yellow
    }
    if (-not $dry) { Read-Host 'Press Enter to close' }
    exit 1
}
