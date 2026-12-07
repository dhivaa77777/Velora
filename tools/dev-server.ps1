# Velora - tools/dev-server.ps1: runs the real Velora server with SAMPLE folders (tools/DevHost.cs) for trying the app
# in a browser. Port 8790 (never 8765, which the installed app uses). Touches no real folder.
#   .\tools\dev-server.ps1      then open the link in tools\.dev-entry.txt (renewed every 50 s)
param([int]$Port = 8790)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$wv = Join-Path $root 'lib\webview2\Microsoft.Web.WebView2.Core.dll'
[void][Reflection.Assembly]::LoadFrom($wv)
$files = @(Get-ChildItem "$root\core\*.cs") + @(Get-Item "$root\tools\DevHost.cs") | ForEach-Object { $_.FullName }
$refs = 'System.Windows.Forms', 'System.Drawing', 'System.Security', 'Microsoft.CSharp', 'System.Core', 'PresentationCore', 'WindowsBase', 'System.Xaml', 'System.Management', $wv
Add-Type -Path $files -ReferencedAssemblies $refs
[VeloraDev.Dev]::Run((Join-Path $root 'app'), $Port, (Join-Path $PSScriptRoot '.dev-entry.txt'))
