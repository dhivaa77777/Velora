# Velora - hotspot-setup.ps1 (7.2.0): the laptop-hotspot way, set up by the installer and the updater.
# It looks whether this PC's Wi-Fi can make a hotspot (Velora looks again every time it runs, so a USB Wi-Fi plugged in later counts),
# and lets phones ON THAT HOTSPOT ONLY reach the phone port. The rule opens nothing while the hotspot is off.
$veloraHotspotRule = 'Velora laptop hotspot (own hotspot only)'

function Set-VeloraHotspot([int]$Port) {
    $can = $null
    try { $can = [bool](Get-CimInstance Win32_NetworkAdapter -Filter "ServiceName='vwifimp'" -ErrorAction Stop) } catch { }
    $made = $false; $blocked = $false
    try {
        if (-not (Get-NetFirewallRule -DisplayName $veloraHotspotRule -ErrorAction SilentlyContinue)) {
            New-NetFirewallRule -DisplayName $veloraHotspotRule -Direction Inbound -Action Allow -Protocol TCP -LocalPort $Port -Profile Any -LocalAddress 192.168.137.1 -RemoteAddress 192.168.137.0/24 -ErrorAction Stop | Out-Null
            $made = $true
        }
    } catch { $blocked = $true }
    $text = if ($can -eq $false) { 'this PC has no Wi-Fi that can make a hotspot, so Velora will not offer that way (home Wi-Fi and a phone hotspot still work)' }
        elseif ($blocked) { "Windows Firewall could not be set (another security program may be in charge of it). For the laptop hotspot, allow port $Port there." }
        elseif ($can) { 'this PC can make its own hotspot: it is offered in Velora, Devices (off until you turn it on)' }
        else { 'Windows could not say if this PC can make a hotspot; Velora checks again when it runs' }
    return [pscustomobject]@{ Capable = $can; Made = $made; Text = $text }
}

function Remove-VeloraHotspotRule {
    Get-NetFirewallRule -DisplayName $veloraHotspotRule -ErrorAction SilentlyContinue | Remove-NetFirewallRule -ErrorAction SilentlyContinue
}
