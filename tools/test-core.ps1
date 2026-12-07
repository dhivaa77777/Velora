# Velora - tools/test-core.ps1: compiles core\*.cs + tests\core\*.cs in memory (as Velora itself does) and runs the tests.
#   .\tools\test-core.ps1                 all tests
#   .\tools\test-core.ps1 -Filter Vault   only tests whose name contains "Vault"
# Tests only ever touch throwaway folders under %TEMP%\velora-tests (the runner refuses anything else).
param([string]$Filter = '')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$files = @(Get-ChildItem "$root\core\*.cs") + @(Get-ChildItem "$root\tests\core\*.cs") | ForEach-Object { $_.FullName }
$wv = Join-Path $root 'lib\webview2\Microsoft.Web.WebView2.Core.dll'      # Microsoft-signed (WebView2 SDK, as shipped with Visual Studio)
[void][Reflection.Assembly]::LoadFrom($wv)
$refs = 'System.Windows.Forms', 'System.Drawing', 'System.Security', 'Microsoft.CSharp', 'System.Core', 'PresentationCore', 'WindowsBase', 'System.Xaml', 'System.Management', $wv
# the C# 5 compiler built into Windows (.NET Framework), exactly as Velora compiles itself: in memory, no files to block
Add-Type -Path $files -ReferencedAssemblies $refs
$testRoot = [IO.Path]::Combine([IO.Path]::GetTempPath(), 'velora-tests')
[VeloraTests.Runner]::SourceDir = Join-Path $root 'tests\core'
$failed = [VeloraTests.Runner]::Run($testRoot, $Filter)
[VeloraTests.Runner]::Cleanup($testRoot)
exit $failed
