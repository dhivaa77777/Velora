# Velora (native) - run-native.ps1
# Compiles native\src\*.cs in memory and runs the window - the same way Velora itself builds (scripts\Velora.ps1,
# tools\test-core.ps1): the C# compiler already built into Windows, no Visual Studio, no .NET SDK, no project file,
# and nothing written to disk for an antivirus to block.
#   .\native\run-native.ps1            run it
#   .\native\run-native.ps1 -Check     only compile, say so, and exit (no window)
param([switch]$Check)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
try {
    if (-not ('VeloraNative.Program' -as [type])) {
        $files = Get-ChildItem (Join-Path $root 'src') -Filter '*.cs' | ForEach-Object { $_.FullName }
        $refs = 'System.Windows.Forms', 'System.Drawing', 'PresentationFramework', 'PresentationCore', 'WindowsBase', 'System.Xaml', 'System.Core', 'System.Net.Http'
        Add-Type -Path $files -ReferencedAssemblies $refs
    }
    if ($Check) { Write-Output 'compiled ok'; exit 0 }
    exit [VeloraNative.Program]::Run()
}
catch {
    Write-Output ('compile failed: ' + $_.Exception.Message)
    if ($Check) { exit 1 }
    Add-Type -AssemblyName System.Windows.Forms
    [void][System.Windows.Forms.MessageBox]::Show("Velora (native) could not start:`n`n$($_.Exception.Message)", 'Velora', 'OK', 'Error')
    exit 1
}
