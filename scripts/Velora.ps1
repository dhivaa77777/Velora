# Velora launcher.
# Compiles the C# sources in .\src in memory (Smart App Control blocks unsigned .exe files, but allows this) and
# starts the requested part:
#   Velora.ps1 --service      the SYSTEM helper (scheduled task \SecureFolder\Helper, at boot)
#   Velora.ps1 --agent        the part in your session (scheduled task \SecureFolder\Agent, at sign-in)
#   Velora.ps1                opens Velora's window
#   Velora.ps1 --restore-all  used by the uninstaller
#   Velora.ps1 --check        only compiles everything and exits (used by the installer before it changes anything)
#   Velora.ps1 --recover-update <ProgramData>   tests only: the step below on made-up folders (refused in Program Files)
# The WebView2 library Velora's window uses is Microsoft-signed and ships in .\lib\webview2.
$ErrorActionPreference = 'Stop'
$mode = if ($args.Count -gt 0) { [string]$args[0] } else { '' }

# 5.0.3 (outside review, point B): every file of a Velora folder with its SHA-256, the same list update.ps1 keeps in each backup
function Get-VeloraSums([string]$root) {
    $n = $root.TrimEnd('\').Length + 1
    Get-ChildItem $root -Recurse -File -Force | Where-Object { $_.FullName.Substring($n) -notlike 'phone-keys\*' -and $_.FullName.Substring($n) -notlike 'own-data\*' -and $_.Name -ne 'backup.sha256' } |
        Sort-Object FullName | ForEach-Object { (Get-FileHash $_.FullName -Algorithm SHA256).Hash + '  ' + $_.FullName.Substring($n) }
}

# 5.0.3 (outside review, point B): an update cut off half-way (power cut, crash) leaves update-pending.txt behind. The helper
# finishes or undoes it here, before anything is compiled:
#   stage=copying   the new files may be half-copied: the whole backup is put back and every file checked against its list
#   stage=checking  the new files were complete and compiled: only the phone certificate and paired-phones list are checked
# Only SYSTEM and administrators can write the note, the backups and this folder, so nobody else can steer this.
function Repair-Update([string]$pd) {
    $rb = Join-Path $pd 'VeloraRollback'
    $note = Join-Path $rb 'update-pending.txt'
    if (-not (Test-Path $note)) { return }
    $kv = @{}
    foreach ($l in @(Get-Content $note)) { $i = $l.IndexOf('='); if ($i -gt 0) { $kv[$l.Substring(0, $i)] = $l.Substring($i + 1) } }
    if ($kv['dst'] -ne $PSScriptRoot) { return }                                        # a note about another copy of Velora
    # 5.0.4: the update restarts the helper itself (step [3]) while its note is still there. If update.ps1 is still running,
    # nothing was cut off: it checks the phone files itself and removes the note - so nothing is done or logged here.
    # (5.0.3 logged "was cut off" during its own install; harmless, but wrong.)
    $updating = @(Get-CimInstance Win32_Process -Filter "Name='powershell.exe' OR Name='pwsh.exe'" -ErrorAction SilentlyContinue |
        Where-Object { $_.ProcessId -ne $PID -and $_.CommandLine -match '[\\/"]update\.ps1' })
    if ($updating.Count) { return }
    $log =Join-Path $rb ('update-recovery-' + (Get-Date -Format 'yyyy-MM-dd_HHmmss') + '.log')
    $say = { param($t) Add-Content -Path $log -Value ("{0}  {1}" -f (Get-Date -Format s), $t) }
    $back = $kv['backup']
    if (-not $back -or -not $back.StartsWith("$rb\velora-before-update-") -or -not (Test-Path $back)) {
        & $say "the note names no usable backup ($back): nothing was changed"; Move-Item $note "$note.failed" -Force; return
    }
    if ($kv['stage'] -eq 'copying') {
        & $say "an update from $($kv['from']) to $($kv['to']) was cut off while copying: putting $($kv['from']) back from $back"
        $want = @(Get-Content (Join-Path $back 'backup.sha256') -ErrorAction SilentlyContinue)
        if (-not $want.Count -or (Compare-Object @(Get-VeloraSums $back) $want)) {
            & $say 'the backup does not match its fingerprint list: NOT put back'; Move-Item $note "$note.failed" -Force; return
        }
        Get-ChildItem $PSScriptRoot -Force | Remove-Item -Recurse -Force
        Copy-Item "$back\*" $PSScriptRoot -Recurse -Force -Exclude 'phone-keys', 'own-data', 'backup.sha256'
        if (Compare-Object @(Get-VeloraSums $PSScriptRoot) $want) { & $say 'the put-back copy differs from the backup'; Move-Item $note "$note.failed" -Force; return }
        & $say "every file is back ($($want.Count)) and matches the backup"
    }
    else { & $say "an update to $($kv['to']) was cut off after its files were in place: checking the phone files" }
    $ph = $kv['phone']; $keys = Join-Path $back 'phone-keys'
    if ($kv['ca'] -and $ph -and (Test-Path "$keys\ca.dat")) {
        if (-not (Test-Path "$ph\ca.dat") -or (Get-FileHash "$ph\ca.dat" -Algorithm SHA256).Hash -ne $kv['ca']) { Copy-Item "$keys\ca.dat" $ph -Force; & $say 'the phone certificate was put back' }
        if (-not (Test-Path "$ph\devices.dat") -and (Test-Path "$keys\devices.dat")) { Copy-Item "$keys\devices.dat" $ph -Force; & $say 'the paired-phones list was put back' }
    }
    Remove-Item $note -Force
    & $say 'done'
}

if ($mode -eq '--recover-update') {
    # refused in Program Files (VELORA_TEST_REFUSE can only ADD a refused place, so the test can prove the refusal)
    foreach ($no in @($env:ProgramFiles, ${env:ProgramFiles(x86)}, $env:VELORA_TEST_REFUSE)) {
        if ($no -and $PSScriptRoot.StartsWith($no, [StringComparison]::OrdinalIgnoreCase)) { Write-Output 'refused: tests only'; exit 1 }
    }
    Repair-Update ([string]$args[1]); exit 0
}
if ($mode -eq '--service' -and -not $env:SECUREFOLDER_PIPE) {
    # The SYSTEM helper compiles in its own private temp folder, not the shared C:\Windows\Temp.
    $tmp = Join-Path $env:ProgramData 'SecureFolder\tmp'
    New-Item -ItemType Directory -Force $tmp | Out-Null
    $env:TEMP = $tmp; $env:TMP = $tmp
    try { Repair-Update $env:ProgramData }
    catch { Add-Content -Path (Join-Path $env:ProgramData 'SecureFolder\error.log') -Value ("{0}  update repair failed: {1}" -f (Get-Date -Format s), $_.Exception.Message) }
}
elseif ($mode -eq '--agent' -or $mode -eq '') {
    # an interrupted update is being put right by the helper: wait for it (at most 90 s) instead of compiling half-copied files
    $note = Join-Path $env:ProgramData 'VeloraRollback\update-pending.txt'
    for ($i = 0; $i -lt 90 -and (Test-Path $note) -and (@(Get-Content $note -ErrorAction SilentlyContinue) -contains 'stage=copying'); $i++) { Start-Sleep -Seconds 1 }
}
try {
    if (-not ('SecureFolder.Program' -as [type])) {
        $wv = Join-Path $PSScriptRoot 'lib\webview2\Microsoft.Web.WebView2.Core.dll'
        [void][Reflection.Assembly]::LoadFrom($wv)
        $src = Get-ChildItem -Path (Join-Path $PSScriptRoot 'src') -Filter '*.cs' | ForEach-Object { $_.FullName }
        Add-Type -Path $src -ReferencedAssemblies 'System.Windows.Forms', 'System.Drawing', 'System.Security', 'Microsoft.CSharp', 'System.Core', 'PresentationCore', 'WindowsBase', 'System.Xaml', 'System.Management', $wv
    }
    if ($mode -eq '--check') { Write-Output 'compiled ok'; exit 0 }
    exit [SecureFolder.Program]::Run([string[]]$args, $PSCommandPath)
}
catch {
    $dir = if ($mode -eq '--service') { Join-Path $env:ProgramData 'SecureFolder' } else { Join-Path $env:LOCALAPPDATA 'SecureFolder' }
    New-Item -ItemType Directory -Force $dir | Out-Null
    Add-Content -Path (Join-Path $dir 'error.log') -Value ("{0}  {1}" -f (Get-Date -Format s), ($_ | Out-String))
    if ($mode -eq '--check') { Write-Output ('compile failed: ' + $_.Exception.Message); exit 1 }
    if ($mode -ne '--service' -and $mode -ne '--restore-all') {
        Add-Type -AssemblyName System.Windows.Forms
        [void][System.Windows.Forms.MessageBox]::Show("Velora could not start:`n`n$($_.Exception.Message)", 'Velora', 'OK', 'Error')
    }
    exit 1
}
