# Velora go-back.ps1 (6.0) - puts the PREVIOUS Velora back (the one an update saved in VeloraRollback\velora-before-update-<stamp>).
# Use it when a new version misbehaves and it cannot be fixed. It only swaps the PROGRAM; it never deletes your photos, vaults,
# marks, passwords or the phone keys (ca.dat, devices.dat are never touched). Nothing is thrown away either: the version you are
# leaving is first copied to VeloraRollback\velora-before-goback-<stamp>, so going back can itself be undone.
#   go-back.ps1                  the newest saved Velora (what the last update replaced)
#   go-back.ps1 -List            only shows the saved versions and says whether each one is whole
#   go-back.ps1 -From <folder>   a named saved folder
#   go-back.ps1 -WithData        also puts Velora's own settings back from that save (restore-data.ps1; the current ones are kept aside)
# Needs administrator approval (asked once). Every protected folder is locked first and stays locked.
# A power cut half-way is put right by the helper at the next start (the same note an update uses, pointing at the saved version).
param([string]$From, [switch]$List, [switch]$WithData, [string]$DryRun)
$ErrorActionPreference = 'Stop'
$scripts = $PSScriptRoot
$dry = [bool]$DryRun
if (-not $dry -and -not $List) {
    $isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
    if (-not $isAdmin) {
        $a = "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`""; if ($From) { $a += " -From `"$From`"" }; if ($WithData) { $a += ' -WithData' }
        Start-Process powershell.exe -Verb RunAs -ArgumentList $a; exit
    }
}
$places = Join-Path $PSScriptRoot 'places.ps1'; if (Test-Path $places) { . $places }      # 7.3.0: Windows' own folders, asked in several ways
$asks = [bool](Get-Command Get-VeloraProgramData -ErrorAction SilentlyContinue)
$pf = if ($dry) { Join-Path $DryRun 'Program Files' } elseif ($asks) { Get-VeloraProgramFiles } else { $env:ProgramFiles }
$pd = if ($dry) { Join-Path $DryRun 'ProgramData' } elseif ($asks) { Get-VeloraProgramData } else { $env:ProgramData }
$dst = Join-Path $pf 'SecureFolder'
$rb = Join-Path $pd 'VeloraRollback'
$stamp = Get-Date -Format 'yyyy-MM-dd_HHmmss'
$aside = Join-Path $rb "velora-before-goback-$stamp"
$logFile = Join-Path $rb "goback-$stamp.log"
$pipe = 'SecureFolder.Helper.v3'
New-Item -ItemType Directory -Force $rb | Out-Null
function Say([string]$t, [string]$c = 'Gray') { Write-Host $t -ForegroundColor $c; try { Add-Content -Path $logFile -Value ("{0}  {1}" -f (Get-Date -Format s), $t) } catch {} }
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
# same list as update.ps1 / Velora.ps1 (every file + SHA-256; phone keys, own data and the list itself left out)
function Get-Sums([string]$root) {
    $n = $root.TrimEnd('\').Length + 1
    Get-ChildItem $root -Recurse -File -Force | Where-Object { $_.FullName.Substring($n) -notlike 'phone-keys\*' -and $_.FullName.Substring($n) -notlike 'own-data\*' -and $_.Name -ne 'backup.sha256' } |
        Sort-Object FullName | ForEach-Object { (Get-FileHash $_.FullName -Algorithm SHA256).Hash + '  ' + $_.FullName.Substring($n) }
}
function Test-Save([string]$dir) {          # true when the saved folder is whole (every file matches its list)
    $list = Join-Path $dir 'backup.sha256'
    if (-not (Test-Path $list)) { return $false }
    return -not (Compare-Object @(Get-Sums $dir) @(Get-Content $list))
}
function Get-Version([string]$dir) { $v = Get-Content (Join-Path $dir 'VERSION') -ErrorAction SilentlyContinue | Select-Object -First 1; if ($v) { $v } else { '?' } }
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
    Start-ScheduledTask -TaskPath '\SecureFolder\' -TaskName 'Helper'
    $ok = $false
    for ($i = 0; $i -lt 45 -and -not $ok; $i++) { Start-Sleep -Seconds 1; $ok = Test-Path "\\.\pipe\$pipe" }
    if (-not $ok) { throw "Velora's helper did not start" }
    Start-ScheduledTask -TaskPath '\SecureFolder\' -TaskName 'Agent'
}
function Set-Note([string]$stage, [string]$save, [string]$from, [string]$to) {
    $note = Join-Path $rb 'update-pending.txt'
    @("stage=$stage", "dst=$dst", "backup=$save", "phone=", "ca=", "list=", "from=$from", "to=$to", "time=$(Get-Date -Format s)") | Set-Content "$note.tmp" -Encoding UTF8
    Move-Item "$note.tmp" $note -Force
}

try {
    $saves = @(Get-ChildItem $rb -Directory -Filter 'velora-before-update-*' -ErrorAction SilentlyContinue | Sort-Object Name -Descending)
    if ($List) {
        if (-not $saves.Count) { Write-Host 'No saved Velora was found (an update saves the one it replaces).' }
        foreach ($s in $saves) { Write-Host ("  {0}  Velora {1}  {2}" -f $s.Name, (Get-Version $s.FullName), $(if (Test-Save $s.FullName) { 'whole' } else { 'DAMAGED or without a fingerprint list' })) }
        exit 0
    }
    if (-not (Test-Path (Join-Path $dst 'Velora.ps1'))) { throw 'Velora is not installed here. Nothing was changed.' }
    if ($From) { if (-not (Test-Path $From)) { throw "No such folder: $From" } $save = (Resolve-Path $From).Path }
    else { if (-not $saves.Count) { throw 'No saved Velora was found. Nothing was changed.' } $save = $saves[0].FullName }
    # the put-back note (and the helper that reads it after a power cut) accepts only a save made by an update
    if (-not (Split-Path $save -Leaf).StartsWith('velora-before-update-') -or (Split-Path $save -Parent) -ne $rb) { throw "Only a folder saved by an update (in $rb) can be put back. Nothing was changed." }
    $now = Get-Version $dst; $then = Get-Version $save
    Say "Velora go-back: from $now back to $then ($save)" Cyan
    if (-not (Test-Save $save)) { throw 'The saved Velora does not match its fingerprint list, so it is NOT put back. Nothing was changed.' }
    Say "  [0] the saved Velora $then is whole (every file checked)"
    if (-not $dry) {
        $open = @(Get-Folders | Where-Object Unlocked)
        if ($open.Count) {
            Say "  [0] locking $($open.Count) open folder(s) first"; [void](Invoke-Helper 'LOCKALL')
            for ($w = 0; $w -lt 120 -and @(Get-Folders | Where-Object Unlocked).Count; $w++) { Start-Sleep -Seconds 1 }
        }
        if (@(Get-Folders | Where-Object Unlocked).Count) { throw 'A folder is still open, nothing was changed.' }
        Say '  [0] every protected folder is locked'
    }
    # the version being left is kept (so going back can be undone), and proved the same way
    New-Item -ItemType Directory -Force $aside | Out-Null
    Copy-Item "$dst\*" $aside -Recurse -Force
    $sums = @(Get-Sums $dst)
    if (Compare-Object $sums @(Get-Sums $aside)) { Remove-Item $aside -Recurse -Force; throw 'the copy of the current Velora did not match (it was removed). Nothing was changed.' }
    $sums | Set-Content (Join-Path $aside 'backup.sha256') -Encoding UTF8
    Say "  [1] the current Velora $now is kept in $aside ($($sums.Count) files, each checked)"
}
catch { Say "Nothing was changed: $($_.Exception.Message)" Red; if (-not $dry) { Read-Host 'Press Enter to close' }; exit 1 }

try {
    Set-Note 'copying' $save $now $then
    Stop-Velora
    Get-ChildItem $dst -Force | Remove-Item -Recurse -Force
    Copy-Item "$save\*" $dst -Recurse -Force -Exclude 'phone-keys', 'own-data', 'backup.sha256'
    if ($dry -and $env:VELORA_GOBACK_TEST_FAIL -eq '1') { throw 'test: a failure half-way (dry run only)' }
    if (Compare-Object @(Get-Sums $dst) @(Get-Content (Join-Path $save 'backup.sha256'))) { throw 'the put-back copy differs from the saved one' }
    Say "  [2] Velora $then is back in place, every file matches the saved list"
    if ($WithData) {
        $a = @{ From = $save }; if ($dry) { $a.DryRun = $DryRun }
        & (Join-Path $scripts 'restore-data.ps1') @a
        Say '  [2b] Velora''s own settings were put back from the same save (the current ones are kept in data-before-restore-*)'
    }
    Remove-Item (Join-Path $rb 'update-pending.txt') -Force -ErrorAction SilentlyContinue
    Start-Velora
    Say "Velora $then is back and running. The version you left is kept in $aside; update.ps1 (from the source folder) moves forward again." Green
    if (-not $dry) { Start-Sleep -Seconds 5 }
    exit 0
}
catch {
    Say "Going back failed: $($_.Exception.Message) - putting the version you had back" Red
    try {
        Stop-Velora
        Get-ChildItem $dst -Force | Remove-Item -Recurse -Force
        Copy-Item "$aside\*" $dst -Recurse -Force -Exclude 'phone-keys', 'own-data', 'backup.sha256'
        if (Compare-Object @(Get-Sums $dst) @(Get-Content (Join-Path $aside 'backup.sha256'))) { throw 'the put-back copy differs from the kept one' }
        Remove-Item (Join-Path $rb 'update-pending.txt') -Force -ErrorAction SilentlyContinue
        Start-Velora
        Say "Velora $now is back as it was." Yellow
    }
    catch { Say "Could not put it back automatically: $($_.Exception.Message). It is kept in $aside" Red }
    if (-not $dry) { Read-Host 'Press Enter to close' }
    exit 1
}
