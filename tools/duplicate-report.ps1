# Velora - tools/duplicate-report.ps1: makes a REPORT of duplicate photos in an OPEN protected folder (or any folder).
#   .\tools\duplicate-report.ps1 -Folder "D:\Photos\Holiday"
# READ ONLY: nothing in the folder is written, moved or deleted. The report (HTML + CSV) goes to -OutDir (default: Downloads).
# Names of photos are only in the report files, never printed here. The folder must be OPEN in Velora (locked = unreadable).
param(
    [Parameter(Mandatory = $true)][string]$Folder,
    [string]$OutDir = (Join-Path $env:USERPROFILE 'Downloads'),
    [string]$Mapping = ''
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
if (-not $Mapping) {                       # the rename list lives next to the folder
    $parent = Split-Path ((Resolve-Path $Folder).Path.TrimEnd('\'))
    $m = Get-ChildItem $parent -Filter 'rename_mapping*.xlsx' -File -ErrorAction SilentlyContinue | Where-Object { $_.Name -notlike '~$*' } | Select-Object -First 1
    if ($m) { $Mapping = $m.FullName }
}
$wv = Join-Path $root 'lib\webview2\Microsoft.Web.WebView2.Core.dll'
[void][Reflection.Assembly]::LoadFrom($wv)
$files = @(Get-ChildItem "$root\core\*.cs") + @(Get-Item "$root\tools\DuplicateReport.cs") | ForEach-Object { $_.FullName }
$refs = 'System.Windows.Forms', 'System.Drawing', 'System.Security', 'Microsoft.CSharp', 'System.Core', 'PresentationCore', 'WindowsBase', 'System.Xaml', 'System.Management', 'System.IO.Compression', 'System.IO.Compression.FileSystem', 'System.Xml', 'System.Xml.Linq', $wv
Add-Type -Path $files -ReferencedAssemblies $refs
if ($Mapping) { Write-Host "Rename list: $(Split-Path $Mapping -Leaf)" } else { Write-Host 'No rename list found: original names will be left empty.' }
[void][VeloraTools.DuplicateReport]::Run($Folder, $OutDir, $Mapping)
