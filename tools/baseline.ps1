# Velora - tools/baseline.ps1 (5.0.3, outside review point C): records Velora's speed and compares it with the first record.
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\baseline.ps1 [-Stress] [-NoUi]
# Runs the existing speed tests on MADE-UP files in %TEMP% (tests\core BenchTests; with -Stress also StressTests,
# 10,200 photos, several minutes) and tools\measure-ui.mjs against the dev server (port 8790, sample folders and test
# tones). Never the installed Velora, never a real folder. Every run is added to docs\performance-baseline.json; the
# first run is the baseline. docs\PERFORMANCE-BASELINE.md is rewritten: a time more than 25% (and 50 ms) slower than the
# baseline is marked SLOWER. Run it on a quiet PC (nothing else heavy running), plugged in.
param([switch]$Stress, [switch]$NoUi, [string]$Base = 'http://127.0.0.1:8790')
$ErrorActionPreference = 'Stop'
$here = Split-Path $PSScriptRoot -Parent
$jsonPath = Join-Path $here 'docs\performance-baseline.json'
$mdPath = Join-Path $here 'docs\PERFORMANCE-BASELINE.md'
$m = [ordered]@{}
function Put([string]$name, $value, [string]$unit = 'ms') { if ($null -ne $value) { $m[$name] = @{ value = [double]$value; unit = $unit } } }

Write-Host 'Core speed tests (made-up files in %TEMP%)...' -ForegroundColor Cyan
$env:VELORA_BENCH = '1'
$core = & powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'test-core.ps1') -Filter Bench 2>&1 | Out-String
Remove-Item env:VELORA_BENCH
if ($core -match 'one password check at 600k: (\d+) ms') { Put 'One password check (600,000 rounds)' $Matches[1] }
if ($core -match '(\d+) files: lock (\d+) ms, hardening \(background\) (\d+) ms, unlock incl\. undoing it (\d+) ms') {
    Put "Lock $($Matches[1]) photos in 45 folders" $Matches[2]; Put "Harden $($Matches[1]) photos (background)" $Matches[3]; Put "Unlock $($Matches[1]) photos (hardened)" $Matches[4]
}
if ($core -match 'plain folder\s+(\d+) files hardened: lock (\d+) ms, hardening (\d+) ms, UNLOCK (\d+) ms') {
    Put "Lock $($Matches[1]) photos in 52 folders" $Matches[2]; Put "Unlock $($Matches[1]) photos (hardened, as you have it)" $Matches[4]
}
foreach ($x in [regex]::Matches($core, '(\d+) photos pasted into 20 muses \(5 of them new\) in (\d+) ms; the gallery showed (\d+) of them after (\d+) ms')) {
    Put "Paste $($x.Groups[1].Value) photos while open, until the gallery shows them" $x.Groups[4].Value
}
if ($core -notmatch '\d+ passed, 0 failed') { Write-Host $core; throw 'a core speed test failed - nothing recorded' }

if ($Stress) {
    Write-Host 'Stress test: 10,200 made-up photos (several minutes)...' -ForegroundColor Cyan
    $env:VELORA_STRESS = '1'
    $st = & powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'test-core.ps1') -Filter Stress 2>&1 | Out-String
    Remove-Item env:VELORA_STRESS
    if ($st -match 'first opening: all (\d+) photos listed after (\d+) ms') { Put "First opening of $($Matches[1]) photos, until all are listed" $Matches[2] }
    if ($st -match 'first opening: while warming up, a photo took (\d+) ms on average') { Put 'A photo while the first opening warms up (average)' $Matches[1] }
    if ($st -match 'first opening: warm-up .* finished after (\d+) s') { Put 'First opening warm-up, until finished' ([int]$Matches[1] * 1000) }
    if ($st -match 'first opening: memory used by the gallery about (\d+) MB') { Put 'Gallery memory after the first opening' $Matches[1] 'MB' }
    if ($st -match 'second opening: all (\d+) photos listed after (\d+) ms') { Put 'Second opening (cache), until all are listed' $Matches[2] }
    if ($st -notmatch '\d+ passed, 0 failed') { Write-Host $st; throw 'a stress test failed - nothing recorded' }
}

if (-not $NoUi) {
    Write-Host 'On-screen timings (dev server, sample folders, muted headless Edge)...' -ForegroundColor Cyan
    try { $null = Invoke-RestMethod "$Base/api/v1/hello" -TimeoutSec 3 } catch { throw "the dev server is not running at $Base (start tools\dev-server.ps1, or use -NoUi)" }
    # Windows PowerShell turns anything Node writes to stderr (its warnings too) into an error record: let it through here
    $eap = $ErrorActionPreference; $ErrorActionPreference = 'Continue'
    $ui = & node --experimental-websocket (Join-Path $PSScriptRoot 'measure-ui.mjs') $Base 2>&1 | Out-String
    $ErrorActionPreference = $eap
    $line = ($ui -split "`r?`n") | Where-Object { $_ -like 'RESULT *' } | Select-Object -Last 1
    if (-not $line) { Write-Host $ui; throw 'the on-screen timings did not finish' }
    $r = $line.Substring(7) | ConvertFrom-Json
    foreach ($p in $r.PSObject.Properties) { if ($p.Name -like '*(MB)') { Put ($p.Name -replace ' \(MB\)$', '') $p.Value 'MB' } else { Put $p.Name $p.Value } }
}

# ---- record and compare ----
$cpu = (Get-CimInstance Win32_Processor | Select-Object -First 1).Name.Trim()
$ram = [math]::Round((Get-CimInstance Win32_ComputerSystem).TotalPhysicalMemory / 1GB)
$run = [ordered]@{ when = (Get-Date -Format s); version = (Get-Content (Join-Path $here 'VERSION') | Select-Object -First 1); pc = "$cpu, $ram GB"; stress = [bool]$Stress; ui = -not $NoUi; measures = $m }
$runs = @()
if (Test-Path $jsonPath) { $runs = @((Get-Content $jsonPath -Raw | ConvertFrom-Json).runs) }
$runs += [pscustomobject]$run
[ordered]@{ about = 'Velora speed records (tools\baseline.ps1). The first run is the baseline. Made-up data only.'; runs = $runs } | ConvertTo-Json -Depth 6 | Set-Content $jsonPath -Encoding UTF8
$runs = @((Get-Content $jsonPath -Raw | ConvertFrom-Json).runs)                      # read back: every run in the same shape

$first = $runs[0]; $now = $runs[-1]
function Val($runObj, [string]$name) { $x = $runObj.measures.$name; if ($x) { [double]$x.value } else { $null } }
$rows = foreach ($p in $now.measures.PSObject.Properties) {
    $name = $p.Name; $v = [double]$p.Value.value; $u = $p.Value.unit
    $b = $null; foreach ($old in $runs) { $b = Val $old $name; if ($null -ne $b) { break } }   # the first run that has this measure
    $change = if ($null -eq $b -or $b -eq 0) { '-' } else { '{0:+0;-0;0}%' -f (($v - $b) / $b * 100) }
    $flag = if ($null -ne $b -and $b -gt 0 -and $v -gt $b * 1.25 -and ($u -ne 'ms' -or $v - $b -gt 50)) { 'SLOWER' } else { 'ok' }
    [pscustomobject]@{ Name = $name; Now = "$v $u"; Base = $(if ($null -ne $b) { "$b $u" } else { '-' }); Change = $change; Flag = $flag }
}
$md = @(
    '# Velora speed baseline',
    '',
    'Made by `tools\baseline.ps1`. Every number comes from **made-up files in %TEMP%** or the **dev server''s sample folders**, never the installed Velora or a real folder. The first recorded run is the baseline; a time more than 25% (and 50 ms) slower is marked **SLOWER**. Lower is better everywhere.',
    '',
    "* Baseline: $($first.when), version $($first.version), $($first.pc)",
    "* This run: $($now.when), version $($now.version), $($now.pc)$(if (-not $now.stress) { ' (without the 10,200-photo stress test)' })",
    "* Runs recorded: $($runs.Count) (all in ``docs\performance-baseline.json``)",
    '* The real opening time of your own folder is shown in Velora: Activity, "Time to restore".',
    '',
    '| Measure | This run | Baseline | Change | |',
    '|---|---:|---:|---:|---|'
) + ($rows | ForEach-Object { "| $($_.Name) | $($_.Now) | $($_.Base) | $($_.Change) | $(if ($_.Flag -eq 'SLOWER') { '**SLOWER**' } else { 'ok' }) |" })
$md | Set-Content $mdPath -Encoding UTF8
$rows | Format-Table -AutoSize | Out-String | Write-Host
$slow = @($rows | Where-Object Flag -eq 'SLOWER').Count
Write-Host "$($rows.Count) measures recorded; $slow slower than the baseline. See docs\PERFORMANCE-BASELINE.md" -ForegroundColor $(if ($slow) { 'Yellow' } else { 'Green' })
