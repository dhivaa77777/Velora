# Velora - tools/powercut-child.ps1: the "laptop" of tests/core/PowerCutTests.cs. Locks, hardens and unlocks ONE scratch folder
# in a loop until the test kills it (a power cut). It refuses any folder that is not under %TEMP% (Runner.Guard).
param([Parameter(Mandatory = $true)][string]$Folder, [Parameter(Mandatory = $true)][string]$KeyHex)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$files = @(Get-ChildItem "$root\core\*.cs") + @(Get-ChildItem "$root\tests\core\*.cs") | ForEach-Object { $_.FullName }
$wv = Join-Path $root 'lib\webview2\Microsoft.Web.WebView2.Core.dll'
[void][Reflection.Assembly]::LoadFrom($wv)
$refs = 'System.Windows.Forms', 'System.Drawing', 'System.Security', 'Microsoft.CSharp', 'System.Core', 'PresentationCore', 'WindowsBase', 'System.Xaml', 'System.Management', $wv
Add-Type -Path $files -ReferencedAssemblies $refs
[VeloraTests.Runner]::SourceDir = Join-Path $root 'tests\core'
[VeloraTests.PowerCutChild]::Run($Folder, $KeyHex)
