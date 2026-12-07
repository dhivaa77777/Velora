# Velora - tools/engine-map/render.ps1: renders docs\engine-map\*.svg to PNG (2x) with headless Edge (muted), then kills that Edge.
$dir = Join-Path (Split-Path $PSScriptRoot -Parent | Split-Path -Parent) 'docs\engine-map'
$edge = "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe"
$prof = Join-Path $env:TEMP ('velora-ui-map-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
try {
  foreach ($f in Get-ChildItem $dir -Filter *.svg) {
    $t = Get-Content $f.FullName -Raw
    $w = [int]([regex]::Match($t, 'width="(\d+)"').Groups[1].Value); $h = [int]([regex]::Match($t, 'height="(\d+)"').Groups[1].Value)
    $png = Join-Path $dir ($f.BaseName + '.png')
    & $edge --headless=new --disable-gpu --mute-audio --no-first-run --user-data-dir=$prof --force-device-scale-factor=2 --window-size="$w,$h" --screenshot=$png ('file:///' + ($f.FullName -replace '\\', '/')) | Out-Null
    "{0} -> {1} ({2}x{3})" -f $f.Name, (Test-Path $png), $w, $h
  }
} finally {
  Get-CimInstance Win32_Process -Filter "Name='msedge.exe'" | Where-Object { $_.CommandLine -match [regex]::Escape($prof) } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
  Start-Sleep 1; if (Test-Path $prof) { Remove-Item $prof -Recurse -Force -ErrorAction SilentlyContinue }
}
