<#
.SYNOPSIS
    Connect adb to the phone over Wi-Fi instead of USB.

.DESCRIPTION
    No arguments: switches the USB-connected device's adbd to TCP mode (default port 5555),
    reads the phone's Wi-Fi IP and connects to it.

    Subcommands:
      wifi                          USB -> tcpip(5555) -> connect to the phone's Wi-Fi IP
      connect <ip[:port]>           connect to an already-listening port (default 5555)
      pair <ip:port> <code>         Android 11+ Wireless debugging pairing, then connect
      disconnect [ip:port]          drop the Wi-Fi transport
      usb                           switch the device back to USB mode
      status                        list adb devices

.EXAMPLE
    .\scripts\adb-wifi.ps1

.EXAMPLE
    .\scripts\adb-wifi.ps1 pair 192.168.1.50:37000 123456

.EXAMPLE
    .\scripts\adb-wifi.ps1 connect 192.168.1.50:5555
#>
param(
    [Parameter(Position = 0)]
    [string] $Command = "wifi",

    [Parameter(Position = 1)]
    [string] $Arg1,

    [Parameter(Position = 2)]
    [string] $Arg2,

    [string] $Port = "5555",

    [string] $Adb = "adb"
)

$ErrorActionPreference = "Stop"

function Get-UsbSerial {
    if ($env:ANDROID_SERIAL) { return $env:ANDROID_SERIAL }
    $lines = & $Adb devices 2>$null
    foreach ($line in ($lines | Select-Object -Skip 1)) {
        $parts = ($line.Trim() -split '\s+')
        if ($parts.Count -ge 2 -and $parts[1] -eq "device" -and $parts[0] -notmatch ':') {
            return $parts[0]
        }
    }
    throw "No USB adb device found. Plug in USB first (or connect with: $PSCommandPath connect <ip[:port]>)."
}

function Get-DeviceWifiIp {
    param([string] $Serial)
    $lines = & $Adb -s $Serial shell ip -f inet addr show wlan0 2>$null
    foreach ($line in $lines) {
        if ($line -match 'inet\s+(\d+\.\d+\.\d+\.\d+)/') {
            return $Matches[1]
        }
    }
    # Fallback: source address of the default route works even if the iface isn't wlan0.
    $route = & $Adb -s $Serial shell ip route get 1.1.1.1 2>$null
    foreach ($line in $route) {
        if ($line -match 'src\s+(\d+\.\d+\.\d+\.\d+)') {
            return $Matches[1]
        }
    }
    return $null
}

function Resolve-Target {
    param([string] $Target)
    if ($Target -match ':') { return $Target }
    return "${Target}:$Port"
}

function Connect-Device {
    param([string] $Target)
    $resolved = Resolve-Target $Target
    $out = ""
    for ($attempt = 1; $attempt -le 5; $attempt++) {
        $out = (& $Adb connect $resolved 2>&1 | Out-String).Trim()
        if ($out -match "connected to") {
            Write-Host $out
            return $resolved
        }
        Start-Sleep -Seconds 1
    }
    throw "Could not connect to ${resolved}: $out"
}

function Write-SerialHint {
    param([string] $Target)
    Write-Host ""
    Write-Host "Wi-Fi adb ready: $Target"
    Write-Host "Both USB and Wi-Fi are now listed, so bare 'adb' calls need a target. Pick one:"
    Write-Host "  - unplug the USB cable, or"
    Write-Host "  - Git Bash:   export ANDROID_SERIAL=$Target"
    Write-Host "  - PowerShell: `$env:ANDROID_SERIAL = `"$Target`""
}

switch ($Command) {
    "wifi" {
        $serial = Get-UsbSerial
        Write-Host "Using USB device: $serial"

        $ip = Get-DeviceWifiIp -Serial $serial
        if (-not $ip) {
            throw "Could not read the phone's Wi-Fi IP. Make sure Wi-Fi is on and the phone has an address."
        }
        Write-Host "Phone Wi-Fi IP: $ip"

        Write-Host "Switching adbd to TCP mode on port $Port..."
        & $Adb -s $serial tcpip $Port
        if ($LASTEXITCODE -ne 0) {
            throw "Failed to switch $serial to TCP mode."
        }
        Start-Sleep -Seconds 1

        $target = Connect-Device $ip
        Write-SerialHint $target
    }

    "connect" {
        if (-not $Arg1) {
            Write-Host "Usage: $PSCommandPath connect <ip[:port]>" -ForegroundColor Red
            exit 2
        }
        $target = Connect-Device $Arg1
        Write-SerialHint $target
    }

    "pair" {
        if (-not $Arg1 -or -not $Arg2) {
            Write-Host "Usage: $PSCommandPath pair <ip:pairing_port> <pairing_code>" -ForegroundColor Red
            exit 2
        }
        $out = (& $Adb pair $Arg1 $Arg2 2>&1 | Out-String).Trim()
        Write-Host $out
        if ($out -notmatch "successfully paired") {
            throw "Pairing failed."
        }

        Start-Sleep -Seconds 1
        $discovered = (& $Adb mdns services 2>$null | Select-String -Pattern "_adb-tls-connect\._tcp").Line
        if ($discovered) {
            $address = (($discovered.Trim() -split '\s+') | Select-Object -Last 1)
            Write-Host "Discovered wireless-debugging endpoint: $address"
            $target = Connect-Device $address
            Write-SerialHint $target
        }
        else {
            Write-Host "Paired. Now run: $PSCommandPath connect <ip:port>  (use the IP:port from the Wireless debugging screen)"
        }
    }

    "disconnect" {
        if ($Arg1) {
            & $Adb disconnect $Arg1
        }
        else {
            & $Adb disconnect
        }
    }

    "usb" {
        $target = $Arg1
        if (-not $target) {
            $target = (& $Adb devices 2>$null | Select-Object -Skip 1 | ForEach-Object {
                    $parts = ($_.Trim() -split '\s+')
                    if ($parts.Count -ge 2 -and $parts[1] -eq "device" -and $parts[0] -match ':') { $parts[0] }
                } | Select-Object -First 1)
        }
        if (-not $target) {
            $target = Get-UsbSerial
        }
        & $Adb -s $target usb
        Write-Host "Switched $target back to USB mode."
    }

    "status" {
        & $Adb devices -l
    }

    default {
        Write-Host "Unknown command: $Command" -ForegroundColor Red
        Get-Help $PSCommandPath -Detailed
        exit 2
    }
}
