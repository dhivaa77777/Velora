# Velora - tools/test-duplicate-report.ps1: tests duplicate-report.ps1 on SCRATCH photos under %TEMP% (never a real folder):
#   identical copies (other name, other folder), a resized / recompressed look-alike, unique photos, a small rename list.
#   Also proves the folder is not changed (every file's SHA-256 and the folder's file list are the same afterwards).
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$t = Join-Path $env:TEMP ('velora-dupreport-' + [guid]::NewGuid().ToString('N').Substring(0, 6))
$folder = Join-Path $t 'Personal_test'; $out = Join-Path $t 'reports'
New-Item -ItemType Directory -Force "$folder\Karina", "$folder\Winter", "$folder\Giselle\2026", $out | Out-Null
Add-Type -AssemblyName System.Drawing
function New-Photo($path, $seed, $w = 600, $h = 800, $quality = 92) {
    $rnd = New-Object Random $seed
    $b = New-Object Drawing.Bitmap $w, $h
    $g = [Drawing.Graphics]::FromImage($b)
    $br = New-Object Drawing.Drawing2D.LinearGradientBrush((New-Object Drawing.Rectangle 0, 0, $w, $h), [Drawing.Color]::FromArgb($rnd.Next(256), $rnd.Next(256), $rnd.Next(256)), [Drawing.Color]::FromArgb($rnd.Next(256), $rnd.Next(256), $rnd.Next(256)), $rnd.Next(360))
    $g.FillRectangle($br, 0, 0, $w, $h)
    for ($i = 0; $i -lt 7; $i++) { $c = New-Object Drawing.SolidBrush([Drawing.Color]::FromArgb(120, $rnd.Next(256), $rnd.Next(256), $rnd.Next(256))); $r = 60 + $rnd.Next(240); $g.FillEllipse($c, $rnd.Next($w), $rnd.Next($h), $r, $r) }
    $codec = [Drawing.Imaging.ImageCodecInfo]::GetImageEncoders() | Where-Object MimeType -eq 'image/jpeg'
    $ep = New-Object Drawing.Imaging.EncoderParameters 1; $ep.Param[0] = New-Object Drawing.Imaging.EncoderParameter([Drawing.Imaging.Encoder]::Quality, [long]$quality)
    $b.Save($path, $codec, $ep); $g.Dispose(); $b.Dispose()
}
New-Photo "$folder\Karina\k1.jpg" 1
New-Photo "$folder\Karina\k2.jpg" 2
New-Photo "$folder\Winter\w1.jpg" 3
New-Photo "$folder\Giselle\2026\g1.jpg" 4
Copy-Item "$folder\Karina\k1.jpg" "$folder\Winter\copy of k1 (saved again).jpg"            # identical, another name, another folder
Copy-Item "$folder\Karina\k1.jpg" "$folder\Giselle\2026\IMG_0001.jpg"                      # identical, a third place
Copy-Item "$folder\Karina\k2.jpg" "$folder\Giselle\k2-copy.jpg"                            # a second identical pair
# a look-alike of k1: the same picture, smaller and recompressed (different bytes)
$src = [Drawing.Image]::FromFile("$folder\Karina\k1.jpg"); $small = New-Object Drawing.Bitmap 300, 400; $gg = [Drawing.Graphics]::FromImage($small); $gg.DrawImage($src, 0, 0, 300, 400); $gg.Dispose(); $src.Dispose()
$codec = [Drawing.Imaging.ImageCodecInfo]::GetImageEncoders() | Where-Object MimeType -eq 'image/jpeg'; $ep = New-Object Drawing.Imaging.EncoderParameters 1; $ep.Param[0] = New-Object Drawing.Imaging.EncoderParameter([Drawing.Imaging.Encoder]::Quality, [long]60)
$small.Save("$folder\Winter\k1 small.jpg", $codec, $ep); $small.Dispose()

# a tiny rename list (.xlsx) in the folder's parent: final_file_name -> original_path
$mk = @'
import zipfile, sys
rows = [['no','round','round_label','person','original_zip','original_path','final_file_name','final_path'],
 ['1','1','R1','Karina','karina_pack.zip','raw/DSC_9001.jpg','k1.jpg','Karina/k1.jpg'],
 ['2','1','R1','Winter','winter_pack.zip','x/winter_001.jpg','copy of k1 (saved again).jpg','Winter/copy of k1 (saved again).jpg'],
 ['3','2','R2','Giselle','giselle.zip','a/IMG_0001.jpg','IMG_0001.jpg','Giselle/2026/IMG_0001.jpg']]
strings = []
def sid(s):
    if s not in strings: strings.append(s)
    return strings.index(s)
cols = 'ABCDEFGH'
sheet = '<?xml version="1.0" encoding="UTF-8"?><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData>'
for r, row in enumerate(rows, 1):
    sheet += '<row r="%d">' % r + ''.join('<c r="%s%d" t="s"><v>%d</v></c>' % (cols[i], r, sid(v)) for i, v in enumerate(row)) + '</row>'
sheet += '</sheetData></worksheet>'
ss = '<?xml version="1.0" encoding="UTF-8"?><sst xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">' + ''.join('<si><t>%s</t></si>' % s for s in strings) + '</sst>'
z = zipfile.ZipFile(sys.argv[1], 'w'); z.writestr('xl/sharedStrings.xml', ss); z.writestr('xl/worksheets/sheet1.xml', sheet); z.close()
'@
Set-Content -Path "$t\mk.py" -Value $mk -Encoding ascii
# 6.1: the bare "python" on this PC is the Microsoft Store stub (it prints "Python was not found"); the "py" launcher is the real one
if (Get-Command py -ErrorAction SilentlyContinue) { & py -3 "$t\mk.py" "$t\rename_mapping_test.xlsx" } else { & python "$t\mk.py" "$t\rename_mapping_test.xlsx" }

# Velora's fingerprint index for the scratch photos (the gallery makes this when the folder is open)
$wv = Join-Path $root 'lib\webview2\Microsoft.Web.WebView2.Core.dll'; [void][Reflection.Assembly]::LoadFrom($wv)
$files = @(Get-ChildItem "$root\core\*.cs") + @(Get-Item "$root\tools\DuplicateReport.cs") | ForEach-Object { $_.FullName }
$refs = 'System.Windows.Forms', 'System.Drawing', 'System.Security', 'Microsoft.CSharp', 'System.Core', 'PresentationCore', 'WindowsBase', 'System.Xaml', 'System.Management', 'System.IO.Compression', 'System.IO.Compression.FileSystem', 'System.Xml', 'System.Xml.Linq', $wv
Add-Type -Path $files -ReferencedAssemblies $refs
[VeloraTools.DuplicateReport]::BuildIndexForTest($folder)

# fingerprint of the folder BEFORE: names + sizes + SHA-256 of every file (the report must change none of it)
function Snapshot($d) { Get-ChildItem $d -Recurse -Force -File | Where-Object { $_.FullName -notmatch '\\\.velora\\' } | Sort-Object FullName | ForEach-Object { $_.FullName.Substring($d.Length) + '|' + $_.Length + '|' + (Get-FileHash $_.FullName -Algorithm SHA256).Hash }; (Get-ChildItem $d -Recurse -Force -Directory | Measure-Object).Count }
$before = Snapshot $folder
$fails = 0; function Check($ok, $what) { if ($ok) { Write-Host "  OK    $what" } else { Write-Host "  FAIL  $what" -ForegroundColor Red; $script:fails++ } }

& powershell -NoProfile -ExecutionPolicy Bypass -File "$PSScriptRoot\duplicate-report.ps1" -Folder $folder -OutDir $out | Out-Host
$csv = Get-ChildItem $out -Filter *.csv | Select-Object -First 1; $html = Get-ChildItem $out -Filter *.html | Select-Object -First 1
Check ($csv -and $html) 'the report files were written (HTML + CSV)'
$rows = Import-Csv $csv.FullName
$ident = @($rows | Where-Object Kind -eq 'IDENTICAL'); $alike = @($rows | Where-Object Kind -eq 'LOOK-ALIKE')
Check ((($ident | Group-Object Set).Count) -eq 2) 'two identical sets (k1 x3, k2 x2)'
$k1set = ($ident | Where-Object { $_.'File name now' -eq 'k1.jpg' }).Set
$k1 = @($ident | Where-Object Set -eq $k1set)
Check ($k1.Count -eq 3) 'the k1 set has 3 files'
Check ((($k1 | ForEach-Object { $_.'Folder it is in' }) -contains 'Karina') -and (($k1 | ForEach-Object { $_.'Folder it is in' }) -contains 'Winter') -and (($k1 | ForEach-Object { $_.'Folder it is in' }) -contains 'Giselle\2026')) 'it lists the folders they are in (Karina, Winter, Giselle\2026)'
Check (($k1 | Where-Object { $_.'File name now' -eq 'copy of k1 (saved again).jpg' }).'Original name (before renaming)' -eq 'winter_001.jpg') 'the original name comes from the rename list'
Check (($k1 | Where-Object { $_.'File name now' -eq 'k1.jpg' }).'Original zip' -eq 'karina_pack.zip') 'and the zip it came in'
Check (@($alike | Where-Object { $_.'File name now' -eq 'k1 small.jpg' }).Count -eq 1) 'the smaller recompressed copy is reported as a look-alike (not identical)'
Check (-not ($ident | Where-Object { $_.'File name now' -eq 'k1 small.jpg' })) 'and it is NOT listed as identical'
Check (-not ($rows | Where-Object { $_.'File name now' -in 'w1.jpg', 'g1.jpg' })) 'unique photos are not in the report'
$after = Snapshot $folder
Check (($before -join "`n") -eq ($after -join "`n")) 'the folder was not changed: every file and its SHA-256 are the same'
# a report may not be written inside the folder
try { & powershell -NoProfile -ExecutionPolicy Bypass -File "$PSScriptRoot\duplicate-report.ps1" -Folder $folder -OutDir "$folder\reports" 2>&1 | Out-Null; Check (-not (Test-Path "$folder\reports")) 'it refuses to write the report inside the folder' } catch { Check $true 'it refuses to write the report inside the folder' }
if ($env:VELORA_KEEP_TEST -eq '1') { Write-Host "kept: $out" } else { Remove-Item $t -Recurse -Force -ErrorAction SilentlyContinue }
if ($fails) { Write-Host "$fails check(s) FAILED" -ForegroundColor Red; exit 1 } else { Write-Host 'Every check passed' -ForegroundColor Green }
