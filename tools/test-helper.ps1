# Velora - tools/test-helper.ps1: runs the REAL helper (in this process, as you - not SYSTEM) on its own test pipe and
# its own settings folder, then drives it through tests\core\HelperTests.cs. Scratch folders under %TEMP% only.
# The installed SecureFolder helper, its pipe and C:\ProgramData\SecureFolder are never touched (beyond the marker below).
#
# The two SECUREFOLDER_* variables below are honoured only with a marker file at the REAL app folder (never the test
# one), so setting them alone is no longer enough on an installed copy. That folder is owned by SYSTEM and denies even
# a plain administrator account that is not itself elevated - so unlike every other part of this script, this one
# needs a real "Run as administrator" to read or write. Rather than ask for that by hand each time, this script
# re-launches itself elevated (one UAC prompt) when it is not already.
$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin)
{
    $out = Join-Path ([IO.Path]::GetTempPath()) ('velora-test-helper-' + [Guid]::NewGuid().ToString('N').Substring(0, 8) + '.log')
    $p = Start-Process powershell -Verb RunAs -Wait -PassThru -ArgumentList '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $MyInvocation.MyCommand.Path, $out
    Get-Content $out -ErrorAction SilentlyContinue
    exit $p.ExitCode
}
$transcript = $args[0]
$writer = $null
if ($transcript) { $writer = New-Object IO.StreamWriter($transcript, $false); $writer.AutoFlush = $true; [Console]::SetOut($writer); [Console]::SetError($writer) }
try
{
    $ErrorActionPreference = 'Stop'
    $root = Split-Path $PSScriptRoot
    $testRoot = [IO.Path]::Combine([IO.Path]::GetTempPath(), 'velora-tests')
    $env:SECUREFOLDER_PIPE = 'velora-test-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)
    $env:SECUREFOLDER_HOME = Join-Path $testRoot ('helper-home-' + [Guid]::NewGuid().ToString('N').Substring(0, 6))
    $env:SECUREFOLDER_LOCKOUT_SECONDS = '5'
    if ($env:SECUREFOLDER_HOME -like '*ProgramData*') { throw 'SAFETY: test home must be under %TEMP%' }
    $realAppDir = Join-Path $env:ProgramData 'SecureFolder'
    New-Item -ItemType Directory -Force $realAppDir | Out-Null
    $marker = Join-Path $realAppDir 'allow-test-mode.marker'
    if (-not (Test-Path $marker)) { New-Item -ItemType File -Path $marker | Out-Null }
    $files = @(Get-ChildItem "$root\core\*.cs") + @(Get-ChildItem "$root\tests\core\*.cs") | ForEach-Object { $_.FullName }
    $wv = Join-Path $root 'lib\webview2\Microsoft.Web.WebView2.Core.dll'
    [void][Reflection.Assembly]::LoadFrom($wv)
    $refs = 'System.Windows.Forms', 'System.Drawing', 'System.Security', 'Microsoft.CSharp', 'System.Core', 'PresentationCore', 'WindowsBase', 'System.Xaml', 'System.Management', $wv
    Add-Type -Path $files -ReferencedAssemblies $refs
    [VeloraTests.Runner]::SourceDir = Join-Path $root 'tests\core'
    [Console]::WriteLine("  helper pipe: $env:SECUREFOLDER_PIPE   settings: $env:SECUREFOLDER_HOME")
    $failed = [VeloraTests.Runner]::Run($testRoot, 'HelperTests')
    [VeloraTests.Runner]::Cleanup($testRoot)
}
finally { if ($writer) { $writer.Flush(); $writer.Close() } }
exit $failed
