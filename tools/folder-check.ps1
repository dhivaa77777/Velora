# Velora - tools/folder-check.ps1: proves an install changed nothing inside a protected folder. READ ONLY.
#   folder-check.ps1 -Folder <path> -Save   before the install (the folder must be OPEN): counts every file and records
#                                          its size and SHA-256 in %LOCALAPPDATA%\SecureFolder\install-check\before.tsv
#   folder-check.ps1 -Folder <path>         after the install (open again): the same, compared with before.tsv
# It only reads: nothing is created, renamed, moved or written inside the folder. Velora's own hidden ".velora"
# folder (gallery copies) and the vault are not counted, as they are not your files.
# PRIVATE BY DEFAULT: it prints only numbers and IDENTICAL / DIFFERENT - never a file name (anything printed may end up
# in a chat or a log). -ShowNames lists the differing names, for you to read on this PC only.
# 5.0.3: the record (every file name of the folder) is kept in YOUR account's private AppData, never in the project folder,
# and it is removed by itself once the after-check says IDENTICAL (it was left in the project before: review problem 1).
param([Parameter(Mandatory = $true)][string]$Folder, [switch]$Save, [switch]$ShowNames)
$ErrorActionPreference = 'Stop'
$Folder = (Resolve-Path $Folder).Path.TrimEnd('\')
$out = Join-Path $env:LOCALAPPDATA 'SecureFolder\install-check'
if ($out.StartsWith($Folder + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'SAFETY: the record must be kept outside the folder.' }
New-Item -ItemType Directory -Force $out | Out-Null
if (Test-Path (Join-Path $Folder '.sfvault')) {
    $inVault = @(Get-ChildItem $Folder -Force | Where-Object { $_.Name -notin '.sfvault', '.sfpending', '.velora' })
    if ($inVault.Count -eq 0) { throw 'The folder is LOCKED (everything is in its vault). Open it with its Open password first, then run this again.' }
}
Write-Host "Reading $Folder (read only)..." -ForegroundColor Cyan
$rows = New-Object System.Collections.Generic.List[string]
$bytes = 0L
$stack = New-Object System.Collections.Generic.Stack[string]; $stack.Push($Folder)
while ($stack.Count) {
    $d = $stack.Pop()
    foreach ($e in [IO.Directory]::EnumerateFileSystemEntries($d)) {
        $name = [IO.Path]::GetFileName($e)
        if ($d -eq $Folder -and $name -in '.sfvault', '.sfpending', '.velora') { continue }
        $a = [IO.File]::GetAttributes($e)
        if ($a -band [IO.FileAttributes]::ReparsePoint) { continue }
        if ($a -band [IO.FileAttributes]::Directory) { $stack.Push($e); continue }
        $len = (New-Object IO.FileInfo $e).Length; $bytes += $len
        $fs = [IO.File]::Open($e, 'Open', 'Read', 'ReadWrite')
        try { $h = [BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash($fs)).Replace('-', '') } finally { $fs.Dispose() }
        $rows.Add($e.Substring($Folder.Length + 1) + "`t" + $len + "`t" + $h)
        if ($rows.Count % 250 -eq 0) { Write-Host "  $($rows.Count) files..." }
    }
}
$rows.Sort([StringComparer]::OrdinalIgnoreCase)
Write-Host "$($rows.Count) files, $([Math]::Round($bytes / 1MB, 1)) MB" -ForegroundColor Green
if ($Save) {
    [IO.File]::WriteAllLines((Join-Path $out 'before.tsv'), $rows)
    Write-Host "Recorded in $out\before.tsv. Lock the folder again before installing."
    exit 0
}
$before = [IO.File]::ReadAllLines((Join-Path $out 'before.tsv'))
[IO.File]::WriteAllLines((Join-Path $out 'after.tsv'), $rows)
$diff = Compare-Object $before $rows
if (-not $diff) {
    Write-Host "IDENTICAL: the same $($rows.Count) files, every size and every SHA-256 the same as before the install." -ForegroundColor Green
    Remove-Item (Join-Path $out 'before.tsv'), (Join-Path $out 'after.tsv') -Force -ErrorAction SilentlyContinue   # the list of names has done its job
    Write-Host 'The record of file names was removed.'
    exit 0
}
Write-Host "DIFFERENT: $(@($diff | Where-Object SideIndicator -eq '<=').Count) file(s) before vs $(@($diff | Where-Object SideIndicator -eq '=>').Count) after do not match (count before $($before.Count), now $($rows.Count))" -ForegroundColor Red
if (-not $ShowNames) { Write-Host "  (names not shown; run again with -ShowNames to see them, on this PC only)" }
else { $diff | Select-Object -First 30 | ForEach-Object { Write-Host ("  {0} {1}" -f $(if ($_.SideIndicator -eq '<=') { 'before only:' } else { 'after only: ' }), $_.InputObject.Split("`t")[0]) } }
exit 1
