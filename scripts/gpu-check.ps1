# Velora - gpu-check.ps1 (5.1): is there a graphics chip Velora's window may use? Used by install.ps1 and update.ps1.
# Writes gpu.txt in the program folder (read by the GPU support engine, core\GpuEngine.cs):
#     gpu=yes   at least one real graphics chip whose driver works: any brand (Intel, AMD, NVIDIA, Qualcomm, ...),
#               built in or separate; on a laptop with two chips Windows picks which one draws the window
#     gpu=no    none: only Windows' fallback ("Microsoft Basic Display Adapter"), a remote / virtual / USB display,
#               or chips whose driver reports a problem: the window draws with the CPU and uses the lighter effects
# "no" switches the graphics chip OFF for the window, so it is only written when that is clear. When unsure the answer is
# "yes", and the window checks again by itself every time it opens (app/js/core/gpu.js: a software renderer or a blocked
# driver there also means the lighter effects).
# The check runs again with every update, so a new graphics chip or driver is picked up. It reads only the names and
# states Windows reports (Win32_VideoController); nothing is sent anywhere. VELORA_GPU_TEST=yes|no forces the answer
# (dry-run tests only).

# Not a graphics chip that can draw: Windows' fallback, remote / virtual machines, screen-sharing and USB display drivers.
$script:VeloraNotRealGpu = 'Microsoft Basic (Display|Render)|Remote Display|Remote Desktop|RDP|Hyper-V|VirtualBox|VMware|Parallels|QXL|VirtIO|Red Hat|Standard VGA|Parsec|Citrix|Indirect Display|Virtual Display|Virtual Monitor|Virtual Desktop|spacedesk|DisplayLink|Duet|Splashtop|Mirage|Meta Virtual'

# Decides from a list of adapters (objects with Name, ConfigManagerErrorCode, Status) - kept apart so the tests can feed
# it made-up adapters of every brand.
function Select-VeloraGpu($adapters) {
    $all = @($adapters | Where-Object { $_ -and $_.Name -and "$($_.Name)".Trim() })
    if (-not $all.Count) { return @{ State = 'unknown'; Name = '' } }
    $real = @($all | Where-Object { "$($_.Name)" -notmatch $script:VeloraNotRealGpu })
    # a working driver: no Device Manager problem code (0, or not reported) and a status that is OK (or not reported)
    $usable = @($real | Where-Object { ($null -eq $_.ConfigManagerErrorCode -or $_.ConfigManagerErrorCode -eq 0) -and (-not $_.Status -or $_.Status -eq 'OK') })
    $names = { param($list) ((@($list) | ForEach-Object { "$($_.Name)".Trim() } | Select-Object -Unique) -join ' + ') }
    if ($usable.Count) { return @{ State = 'yes'; Name = (& $names $usable) } }
    return @{ State = 'no'; Name = (& $names $all) }
}

function Get-VeloraGpu {
    if ($env:VELORA_GPU_TEST -in 'yes', 'no') { return @{ State = $env:VELORA_GPU_TEST; Name = "test ($env:VELORA_GPU_TEST)" } }
    try { $all = @(Get-CimInstance Win32_VideoController -ErrorAction Stop) } catch { return @{ State = 'unknown'; Name = '' } }
    return Select-VeloraGpu $all
}

# Writes <dst>\gpu.txt and returns what was found. "unknown" (Windows could not say) leaves the old file as it is.
function Write-VeloraGpu([string]$dst) {
    $g = Get-VeloraGpu
    if ($g.State -eq 'unknown') { return $g }
    $name = ($g.Name -replace '[\x00-\x1f<>]', ' ')
    if ($name.Length -gt 120) { $name = $name.Substring(0, 120) }
    Set-Content -Path (Join-Path $dst 'gpu.txt') -Value @("# Velora: the graphics chip found by the installer / update on $(Get-Date -Format 'yyyy-MM-dd HH:mm') (gpu-check.ps1)", "gpu=$($g.State)", "name=$name") -Encoding UTF8
    return $g
}
