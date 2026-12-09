# Velora - tools/test-gpu.ps1 (5.1): checks gpu-check.ps1's decision with made-up graphics chips of every brand and kind,
# then shows what it finds on THIS PC. Reads only; writes nothing (gpu.txt is written by the installer / update only).
#   .\tools\test-gpu.ps1
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '..\scripts\gpu-check.ps1')
function A($name, $code = 0, $status = 'OK') { [pscustomobject]@{ Name = $name; ConfigManagerErrorCode = $code; Status = $status } }

$cases = @(
    @('NVIDIA alone',                     @(A 'NVIDIA GeForce RTX 4060'), 'yes'),
    @('AMD alone',                        @(A 'AMD Radeon RX 7800 XT'), 'yes'),
    @('AMD built-in (Ryzen laptop)',      @(A 'AMD Radeon(TM) Graphics'), 'yes'),
    @('Intel built-in',                   @(A 'Intel(R) UHD Graphics 620'), 'yes'),
    @('Intel Arc',                        @(A 'Intel(R) Arc(TM) A770 Graphics'), 'yes'),
    @('Qualcomm (ARM laptop)',            @(A 'Qualcomm(R) Adreno(TM) X1-85 GPU'), 'yes'),
    @('Laptop: Intel + NVIDIA',           @((A 'Intel(R) UHD Graphics'), (A 'NVIDIA GeForce RTX 2050')), 'yes'),
    @('Laptop: AMD + NVIDIA',             @((A 'AMD Radeon(TM) Graphics'), (A 'NVIDIA GeForce RTX 4050 Laptop GPU')), 'yes'),
    @('NVIDIA broken (code 43) + Intel',  @((A 'NVIDIA GeForce GTX 1650' 43 'Error'), (A 'Intel(R) UHD Graphics')), 'yes'),
    @('Only broken NVIDIA',               @(A 'NVIDIA GeForce GTX 1650' 43 'Error'), 'no'),
    @('Status not reported',              @(A 'AMD Radeon RX 580' 0 $null), 'yes'),
    @('Old driver, no problem code given',@(A 'NVIDIA GeForce GT 710' $null 'OK'), 'yes'),
    @('No driver (Basic Display)',        @(A 'Microsoft Basic Display Adapter'), 'no'),
    @('Remote Desktop',                   @(A 'Microsoft Remote Display Adapter'), 'no'),
    @('Hyper-V machine',                  @(A 'Microsoft Hyper-V Video'), 'no'),
    @('VirtualBox / VMware / Parallels',  @((A 'VirtualBox Graphics Adapter (WDDM)'), (A 'VMware SVGA 3D'), (A 'Parallels Display Adapter (WDDM)')), 'no'),
    @('USB display only (DisplayLink)',   @(A 'DisplayLink USB Device'), 'no'),
    @('Intel + DisplayLink dock',         @((A 'Intel(R) Iris(R) Xe Graphics'), (A 'DisplayLink USB Device')), 'yes'),
    @('Intel + spacedesk',                @((A 'Intel(R) UHD Graphics'), (A 'spacedesk Graphics Adapter')), 'yes'),
    @('Windows gave nothing',             @(), 'unknown')
)
$bad = 0
foreach ($c in $cases) {
    $g = Select-VeloraGpu $c[1]
    $ok = $g.State -eq $c[2]
    if (-not $ok) { $bad++ }
    '{0}  {1,-36} -> {2,-7} {3}' -f ($(if ($ok) { 'PASS' } else { 'FAIL' }), $c[0], $g.State, $g.Name)
}
''
$here = Get-CimInstance Win32_VideoController | Select-Object Name, ConfigManagerErrorCode, Status, @{ n = 'VRAM_MB_reported'; e = { [math]::Round($_.AdapterRAM / 1MB) } }
'This PC''s graphics chips (as Windows reports them):'
$here | Format-Table -AutoSize | Out-String -Width 200
$g = Select-VeloraGpu $here
"This PC's answer: gpu=$($g.State)  name=$($g.Name)"
"$($cases.Count - $bad) passed, $bad failed"
if ($bad) { exit 1 }
