# Velora - places.ps1 (7.3.0): where Windows keeps its own folders, asked in several ways, one after the other.
# Never a drive letter or a language written into the code. The program folder must be one only an administrator can change (the helper
# runs with system rights), so there is no fallback to a user's own folder: if Windows names none, nothing is installed.

function Get-VeloraFolder([string[]]$ways, [string]$what) {
    foreach ($p in $ways) { if ($p -and (Test-Path -LiteralPath $p -PathType Container)) { return $p.TrimEnd('\') } }
    throw "Windows did not say where its $what folder is. Nothing was changed."
}
function Get-VeloraProgramFiles {
    Get-VeloraFolder @(
        $env:ProgramW6432,                                                        # the 64-bit folder, also when a 32-bit program asks
        $env:ProgramFiles,
        [Environment]::GetFolderPath('ProgramFiles'),
        (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion' -ErrorAction SilentlyContinue).ProgramFilesDir,
        $(if ($env:SystemDrive) { "$env:SystemDrive\Program Files" })
    ) 'Program Files'
}
function Get-VeloraProgramData {
    Get-VeloraFolder @(
        [Environment]::GetFolderPath('CommonApplicationData'),                    # first: this is what the helper itself asks
        $env:ProgramData,
        (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList' -ErrorAction SilentlyContinue).ProgramData,
        $(if ($env:SystemDrive) { "$env:SystemDrive\ProgramData" })
    ) 'ProgramData'
}
