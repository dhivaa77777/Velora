# Velora - tools/make-policy-pdf.ps1 (5.1.1): makes app/docs/velora-policy.pdf - the Velora policy as a document.
#   powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\make-policy-pdf.ps1
# How: compiles core in memory (as Velora does), takes the rules from AppPolicy (the same ones Settings checks), fills
# tools/policy-pdf/policy.html with them, the version, the date, the app's own font (Roboto Flex, OFL) and the Velora
# mark, and prints it with the Edge already on this PC (headless, muted, its own throwaway profile under %TEMP%, closed
# afterwards). Nothing is downloaded and nothing personal goes in. It also writes app/docs/velora-policy.sum (a code of
# the policy's wording): PolicyTests fails when a rule changes and this script was not run again.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$files = @(Get-ChildItem "$root\core\*.cs") | ForEach-Object { $_.FullName }
$wv = Join-Path $root 'lib\webview2\Microsoft.Web.WebView2.Core.dll'
[void][Reflection.Assembly]::LoadFrom($wv)
$refs = 'System.Windows.Forms', 'System.Drawing', 'System.Security', 'Microsoft.CSharp', 'System.Core', 'PresentationCore', 'WindowsBase', 'System.Xaml', 'System.Management', $wv
$asm = (Add-Type -Path $files -ReferencedAssemblies $refs -PassThru | Select-Object -First 1).Assembly
$pol = $asm.GetType('SecureFolder.AppPolicy', $true)
$json = $pol.GetMethod('Json').Invoke($null, @($false))
$sum = $pol.GetMethod('Fingerprint').Invoke($null, @())
# 7.0.0: the exact numbers are read from the code and written into the policy document between its two markers (a test fails if they differ)
$factsMd = ([string]$pol.GetMethod('FactsMarkdown').Invoke($null, @())).TrimEnd()
$mdPath = Join-Path $root 'docs\VELORA-POLICY.md'
$mdText = [IO.File]::ReadAllText($mdPath)
$crlf = $mdText.Contains("`r`n"); if ($crlf) { $mdText = $mdText.Replace("`r`n", "`n") }
$re = New-Object System.Text.RegularExpressions.Regex('(?s)<!-- facts:start -->.*?<!-- facts:end -->')
if (-not $re.IsMatch($mdText)) { throw 'docs\VELORA-POLICY.md has no facts markers' }
$mdNew = $re.Replace($mdText, { param($m) "<!-- facts:start -->`n$factsMd`n<!-- facts:end -->" }, 1)
if ($crlf) { $mdNew = $mdNew.Replace("`n", "`r`n") }
if ($mdNew -ne $mdText -or $crlf) { [IO.File]::WriteAllText($mdPath, $mdNew, (New-Object System.Text.UTF8Encoding($false))) }

$b64 = { param($p) [Convert]::ToBase64String([IO.File]::ReadAllBytes($p)) }
$version = (Get-Content "$root\VERSION" -Raw).Trim()
$date = (Get-Date).ToString('d MMMM yyyy', [Globalization.CultureInfo]::InvariantCulture)
$page = [IO.File]::ReadAllText("$root\tools\policy-pdf\policy.html")
$page = $page.Replace('/*POLICY*/null', $json).Replace('/*VERSION*/', $version).Replace('/*DATE*/', $date)
$page = $page.Replace('/*FONT*/', (& $b64 "$root\app\fonts\roboto-flex-v1.woff")).Replace('/*LOGO*/', (& $b64 "$root\app\icons\icon.svg"))
# the watermark: the Velora mark alone (the icon without its dark tile)
$svg = [IO.File]::ReadAllText("$root\app\icons\icon.svg")
$mark = $svg.Replace('<rect width="512" height="512" rx="116" fill="url(#bg)"/>', '')
if ($mark -eq $svg) { throw 'The icon changed: the watermark could not take its tile away.' }
$page = $page.Replace('/*MARK*/', [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($mark)))

$work = Join-Path ([IO.Path]::GetTempPath()) ('velora-policy-pdf-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
New-Item -ItemType Directory -Force $work | Out-Null
$html = Join-Path $work 'policy.html'
[IO.File]::WriteAllText($html, $page, (New-Object Text.UTF8Encoding $false))
$out = Join-Path $root 'app\docs\velora-policy.pdf'
New-Item -ItemType Directory -Force (Split-Path $out) | Out-Null
$tmpPdf = Join-Path $work 'policy.pdf'

$edge = @("${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe", "$env:ProgramFiles\Microsoft\Edge\Application\msedge.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $edge) { throw 'Microsoft Edge was not found.' }
$edgeArgs = @('--headless=new', '--disable-gpu', '--mute-audio', '--no-first-run', '--no-default-browser-check', '--disable-extensions', '--disable-background-networking',
          "--user-data-dir=$work\profile", '--no-pdf-header-footer', '--virtual-time-budget=8000', "--print-to-pdf=$tmpPdf", ('file:///' + $html.Replace('\', '/')))
$p = Start-Process $edge -ArgumentList $edgeArgs -PassThru -WindowStyle Hidden
try { if (-not $p.WaitForExit(90000)) { throw 'Edge did not finish printing in 90 s.' } }
finally {
    # never leave a headless Edge behind
    Get-CimInstance Win32_Process -Filter "name='msedge.exe'" | Where-Object { $_.CommandLine -like "*$work*" } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
}
if (-not (Test-Path $tmpPdf) -or (Get-Item $tmpPdf).Length -lt 10000) { throw 'The PDF was not made.' }
Copy-Item $tmpPdf $out -Force
[IO.File]::WriteAllText((Join-Path $root 'app\docs\velora-policy.sum'), $sum + "`n")
# 5.1.2: what Settings > Policy says about the PDF (its version, date and pages), as a tiny script the app imports
$pages = ([regex]::Matches([Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($out)), '/Type\s*/Page[^s]')).Count
$about = "// Made by tools/make-policy-pdf.ps1 together with app/docs/velora-policy.pdf - do not edit by hand.`nexport default { version: '$version', date: '$date', pages: $pages };`n"
[IO.File]::WriteAllText((Join-Path $root 'app\docs\velora-policy.js'), $about, (New-Object Text.UTF8Encoding $false))
Start-Sleep -Milliseconds 500
Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue
Write-Host ('Made ' + $out + ' (' + [Math]::Round((Get-Item $out).Length / 1KB) + ' KB), policy code ' + $sum.Substring(0, 12))
