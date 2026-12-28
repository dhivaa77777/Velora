# Velora -> back to SecureFolder, exactly as it was before Velora was installed. Needs administrator approval.
# Uses the rollback copy the installer made (C:\ProgramData\VeloraRollback\<date-time>; the newest one by default).
# Nothing inside a protected folder is touched: the folders stay locked the whole time.
#   1. stops Velora   2. puts SecureFolder's program files back   3. puts SecureFolder's settings back
#   4. restores both scheduled tasks and the Start menu entry   5. starts SecureFolder again
# Note: settings changed while Velora ran (a new PIN, a new recovery code) are not kept - SecureFolder gets its own
# settings from before the install, so the passwords you had then work again.
param([string]$From, [string]$DryRun, [switch]$Quiet)
$ErrorActionPreference = 'Stop'
$dry = [bool]$DryRun
if (-not $dry) {
    $isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
    if (-not $isAdmin) {
        $a = "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`""; if ($From) { $a += " -From `"$From`"" }
        Start-Process powershell.exe -Verb RunAs -ArgumentList $a
        exit
    }
}
$places = Join-Path $PSScriptRoot 'places.ps1'; if (Test-Path $places) { . $places }      # 7.3.0: Windows' own folders, asked in several ways
$asks = [bool](Get-Command Get-VeloraProgramData -ErrorAction SilentlyContinue)
$pf = if ($dry) { Join-Path $DryRun 'Program Files' } elseif ($asks) { Get-VeloraProgramFiles } else { $env:ProgramFiles }
$pd = if ($dry) { Join-Path $DryRun 'ProgramData' } elseif ($asks) { Get-VeloraProgramData } else { $env:ProgramData }
$dst  = Join-Path $pf 'SecureFolder'
$data = Join-Path $pd 'SecureFolder'
if ($PSScriptRoot -and ((Resolve-Path $PSScriptRoot).Path.TrimEnd('\') -eq $dst.TrimEnd('\'))) {
    # started from the program folder it is about to replace: run from a copy outside it
    $copy = Join-Path $env:TEMP ('velora-rollback-' + [Guid]::NewGuid().ToString('N').Substring(0, 6) + '.ps1')
    Copy-Item $PSCommandPath $copy -Force
    $a = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $copy); if ($From) { $a += @('-From', $From) }; if ($dry) { $a += @('-DryRun', $DryRun) }; if ($Quiet) { $a += '-Quiet' }
    & powershell.exe @a
    exit $LASTEXITCODE
}
try {
    if (-not $From) {
        # the newest copy that holds the real SecureFolder program (never a copy of Velora itself)
        $From = Get-ChildItem (Join-Path $pd 'VeloraRollback') -Directory | Sort-Object Name -Descending |
            Where-Object { (Test-Path (Join-Path $_.FullName 'program\SecureFolder.ps1')) -and -not (Test-Path (Join-Path $_.FullName 'program\Velora.ps1')) } |
            Select-Object -First 1 -ExpandProperty FullName
    }
    if (-not $From -or -not (Test-Path (Join-Path $From 'README.txt'))) { throw 'No rollback copy found. Nothing was changed.' }
    if (-not (Test-Path (Join-Path $From 'program\SecureFolder.ps1')) -or (Test-Path (Join-Path $From 'program\Velora.ps1'))) { throw "The rollback copy $From is not a SecureFolder copy. Nothing was changed." }
    Write-Host "Going back to SecureFolder from $From" -ForegroundColor Cyan

    # 1. stop Velora
    if (-not $dry) {
        Get-ScheduledTask -TaskPath '\SecureFolder\' -ErrorAction SilentlyContinue | Stop-ScheduledTask -ErrorAction SilentlyContinue
        Get-CimInstance Win32_Process -Filter "Name='powershell.exe'" |
            Where-Object { ($_.CommandLine -like "*$dst\Velora.ps1*" -or $_.CommandLine -like "*$dst\SecureFolder.ps1*") -and $_.ProcessId -ne $PID } |
            ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
        Start-Sleep -Seconds 2
    }
    # 2. program files: exactly the old ones (Velora's are removed; the rollback scripts stay outside, in the copy)
    if (Test-Path $dst) { Get-ChildItem $dst -Force | Remove-Item -Recurse -Force }
    New-Item -ItemType Directory -Force $dst | Out-Null
    Copy-Item (Join-Path $From 'program\*') $dst -Recurse -Force
    Write-Host '  SecureFolder program restored'
    # 3. settings: the files SecureFolder had (config.dat, logs); Velora's later changes are kept aside, never deleted
    if (Test-Path (Join-Path $From 'settings')) {
        $aside = Join-Path $From ('velora-settings-' + (Get-Date -Format 'yyyyMMdd_HHmmss'))
        New-Item -ItemType Directory -Force $aside | Out-Null
        if (Test-Path $data) { Get-ChildItem $data -Force | Where-Object { $_.Name -ne 'tmp' } | Copy-Item -Destination $aside -Recurse -Force }
        New-Item -ItemType Directory -Force $data | Out-Null
        Copy-Item (Join-Path $From 'settings\*') $data -Recurse -Force
        Write-Host "  SecureFolder settings restored (Velora's are kept in $aside)"
    }
    if (-not $dry) {
        # 4. tasks + Start menu
        foreach ($t in 'Helper', 'Agent') {
            $x = Join-Path $From "task-$t.xml"
            if (Test-Path $x) { Register-ScheduledTask -TaskPath '\SecureFolder\' -TaskName $t -Xml (Get-Content $x -Raw) -Force | Out-Null }
        }
        $menu = Join-Path $env:ProgramData 'Microsoft\Windows\Start Menu\Programs'
        Remove-Item (Join-Path $menu 'Velora.lnk') -Force -ErrorAction SilentlyContinue
        if (Test-Path (Join-Path $From 'SecureFolder.lnk')) { Copy-Item (Join-Path $From 'SecureFolder.lnk') $menu -Force }
        Write-Host '  tasks and Start menu restored'
        # 5. start SecureFolder
        Start-ScheduledTask -TaskPath '\SecureFolder\' -TaskName 'Helper'
        $ok = $false
        for ($i = 0; $i -lt 45 -and -not $ok; $i++) { Start-Sleep -Seconds 1; $ok = Test-Path '\\.\pipe\SecureFolder.Helper.v3' }
        if (-not $ok) { throw 'SecureFolder''s helper did not start after the rollback (restart the PC; it starts at boot).' }
        Start-ScheduledTask -TaskPath '\SecureFolder\' -TaskName 'Agent'
    }
    Write-Host 'SecureFolder is back.' -ForegroundColor Green
    if (-not $Quiet -and -not $dry) { Start-Sleep -Seconds 5 }
    exit 0
}
catch {
    Write-Host "Rollback problem: $($_.Exception.Message)" -ForegroundColor Red
    if (-not $Quiet -and -not $dry) { Read-Host 'Press Enter to close' }
    exit 1
}
