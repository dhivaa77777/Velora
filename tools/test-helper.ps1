# Velora - tools/test-helper.ps1: runs the REAL helper (in this process, as you - not SYSTEM) on its own test pipe and
# its own settings folder, then drives it through tests\core\HelperTests.cs. Scratch folders under %TEMP% only.
# The installed SecureFolder helper, its pipe and C:\ProgramData\SecureFolder are never touched.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$testRoot = [IO.Path]::Combine([IO.Path]::GetTempPath(), 'velora-tests')
$env:SECUREFOLDER_PIPE = 'velora-test-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)
$env:SECUREFOLDER_HOME = Join-Path $testRoot ('helper-home-' + [Guid]::NewGuid().ToString('N').Substring(0, 6))
$env:SECUREFOLDER_LOCKOUT_SECONDS = '5'
if ($env:SECUREFOLDER_HOME -like '*ProgramData*') { throw 'SAFETY: test home must be under %TEMP%' }
$files = @(Get-ChildItem "$root\core\*.cs") + @(Get-ChildItem "$root\tests\core\*.cs") | ForEach-Object { $_.FullName }
$wv = Join-Path $root 'lib\webview2\Microsoft.Web.WebView2.Core.dll'
[void][Reflection.Assembly]::LoadFrom($wv)
$refs = 'System.Windows.Forms', 'System.Drawing', 'System.Security', 'Microsoft.CSharp', 'System.Core', 'PresentationCore', 'WindowsBase', 'System.Xaml', 'System.Management', $wv
Add-Type -Path $files -ReferencedAssemblies $refs
[VeloraTests.Runner]::SourceDir = Join-Path $root 'tests\core'
Write-Host "  helper pipe: $env:SECUREFOLDER_PIPE   settings: $env:SECUREFOLDER_HOME"
$failed = [VeloraTests.Runner]::Run($testRoot, 'HelperTests')
[VeloraTests.Runner]::Cleanup($testRoot)
exit $failed
