# Velora (native) - tests\run-native-tests.ps1: compiles native\src\*.cs + native\tests\*.cs in memory and runs
# the tests. Separate from tools\test-core.ps1 and tools\test-ui on purpose: this never touches tests\core or
# tests\ui, which prove the existing, still-running Velora.
param([string]$Filter = '')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$files = @(Get-ChildItem (Join-Path $root 'src') -Filter '*.cs') + @(Get-ChildItem $PSScriptRoot -Filter '*.cs') | ForEach-Object { $_.FullName }
$refs = 'System.Windows.Forms', 'System.Drawing', 'PresentationFramework', 'PresentationCore', 'WindowsBase', 'System.Xaml', 'System.Core', 'System.Net.Http'
Add-Type -Path $files -ReferencedAssemblies $refs
exit [VeloraNativeTests.Runner]::Run($Filter)
