# ==============================================================================
# Author: MelodyHSong
# Language: PowerShell (5.1 & 7+ compatible)
# File Name: modules/bridge-tools/bridge-tools.psm1
# Description: Native Møthership Ω terminal utilities:
#              speedtest, fetch, ping radar, timer, weather, watch,
#              QR + Barcode (terminal & PNG), hash, uuid, pass, and cheat.
# ==============================================================================

function Import-MshipCoreAssembly {
    if ([Type]::GetType("Mothership.Core.BarcodeQrEngine, Mothership.Core", $false)) {
        return $true
    }
    $root = Get-MshipRoot
    $candidates = @(
        (Join-Path $root "Mothership.Core.dll"),
        (Join-Path $root "src\Mothership.App\bin\Release\net10.0-windows10.0.19041.0\Mothership.Core.dll"),
        (Join-Path $root "src\Mothership.Core\bin\Release\net10.0-windows\Mothership.Core.dll"),
        (Join-Path $root "src\Mothership.App\bin\Debug\net10.0-windows10.0.19041.0\Mothership.Core.dll")
    )
    foreach ($dll in $candidates) {
        if (Test-Path -LiteralPath $dll) {
            try {
                Add-Type -Path $dll -ErrorAction Stop
                return $true
            } catch {}
        }
    }
    return $false
}

function Format-MshipBar {
    param(
        [double]$Percent,
        [int]$Width = 18,
        [string]$FillColor = "Mint"
    )
    $p = [Math]::Max(0.0, [Math]::Min(100.0, $Percent))
    $filled = [int][Math]::Round(($p / 100.0) * $Width)
    $empty  = [Math]::Max(0, $Width - $filled)
    $fullCh = [string][char]0x2588
    $emptCh = [string][char]0x2591
    return (Format-MshipText ($fullCh * $filled) $FillColor) + (Format-MshipText ($emptCh * $empty) "Muted")
}

# ------------------------------------------------------------------------------
# 1. mship speedtest - Native Orbital Link Speed Test (Cloudflare endpoints)
# ------------------------------------------------------------------------------
function Invoke-MshipSpeedTest {
    param(
        [int]$DownloadMB = 10,
        [int]$UploadMB = 4
    )

    $g = Get-MshipGlyphs
    $esc = [string][char]27
    Write-Host ""
    Write-Host ("  " + (Format-MshipText "$($g.Sparkle) ORBITAL LINK SPEED TEST" "Gold" -Bold) + "  " + (Format-MshipText "(Cloudflare edge)" "Muted"))
    Write-Host ""

    $http = New-Object System.Net.Http.HttpClient
    $http.Timeout = [TimeSpan]::FromSeconds(25)
    try { $http.DefaultRequestHeaders.UserAgent.ParseAdd("MothershipOmega/2.0") } catch {}

    try {
        # Phase 1: Latency & Jitter (5 light probes)
        [Console]::Write("  " + (Format-MshipText "Ping     " "Muted") + (Format-MshipText "measuring latency..." "Dim"))
        $pings = New-Object System.Collections.Generic.List[double]
        for ($i = 0; $i -lt 5; $i++) {
            $sw = [System.Diagnostics.Stopwatch]::StartNew()
            $resp = $http.GetAsync("https://speed.cloudflare.com/__down?bytes=0").GetAwaiter().GetResult()
            $sw.Stop()
            $resp.Dispose()
            if ($i -gt 0) { $pings.Add($sw.Elapsed.TotalMilliseconds) } # skip TLS cold-start on probe 0
        }
        $avgPing = if ($pings.Count -gt 0) { ($pings | Measure-Object -Average).Average } else { 0 }
        $jitter = 0.0
        if ($pings.Count -ge 2) {
            $diffs = @()
            for ($k = 1; $k -lt $pings.Count; $k++) { $diffs += [Math]::Abs($pings[$k] - $pings[$k - 1]) }
            $jitter = ($diffs | Measure-Object -Average).Average
        }
        $pingCol = if ($avgPing -lt 35) { "Mint" } elseif ($avgPing -lt 85) { "Gold" } else { "Coral" }
        [Console]::Write("`r  " + (Format-MshipText "Ping     " "Muted") + (Format-MshipText ("{0:0.0} ms" -f $avgPing) $pingCol -Bold) + (Format-MshipText ("   jitter {0:0.0} ms" -f $jitter) "Dim") + "$esc[K`n")

        # Phase 2: Download throughput
        $dlBytes = [Math]::Max(1, $DownloadMB) * 1024 * 1024
        $swDl = [System.Diagnostics.Stopwatch]::StartNew()
        $dlResp = $http.GetAsync("https://speed.cloudflare.com/__down?bytes=$dlBytes", [System.Net.Http.HttpCompletionOption]::ResponseHeadersRead).GetAwaiter().GetResult()
        $dlStream = $dlResp.Content.ReadAsStreamAsync().GetAwaiter().GetResult()
        $buf = New-Object byte[] 65536
        [long]$dlRead = 0
        $lastDraw = 0
        while (($n = $dlStream.Read($buf, 0, $buf.Length)) -gt 0) {
            $dlRead += $n
            $ms = $swDl.ElapsedMilliseconds
            if (($ms - $lastDraw) -ge 80 -or $dlRead -ge $dlBytes) {
                $lastDraw = $ms
                $pct = [Math]::Min(100.0, ($dlRead * 100.0) / $dlBytes)
                $mbpsLive = if ($swDl.Elapsed.TotalSeconds -gt 0.05) { ($dlRead * 8.0) / ($swDl.Elapsed.TotalSeconds * 1000000.0) } else { 0 }
                $bar = Format-MshipBar -Percent $pct -Width 20 -FillColor "Sky"
                [Console]::Write("`r  " + (Format-MshipText "Download " "Muted") + "$bar " + (Format-MshipText ("{0,6:0.1} Mbps" -f $mbpsLive) "Sky" -Bold) + "$esc[K")
            }
        }
        $swDl.Stop()
        $dlStream.Dispose()
        $dlResp.Dispose()
        $dlMbps = ($dlRead * 8.0) / ([Math]::Max(0.05, $swDl.Elapsed.TotalSeconds) * 1000000.0)
        $barDl = Format-MshipBar -Percent 100 -Width 20 -FillColor "Sky"
        [Console]::Write("`r  " + (Format-MshipText "Download " "Muted") + "$barDl " + (Format-MshipText ("{0,6:0.1} Mbps" -f $dlMbps) "Sky" -Bold) + (Format-MshipText ("  ({0} MB)" -f $DownloadMB) "Dim") + "$esc[K`n")

        # Phase 3: Upload throughput
        $ulBytes = [Math]::Max(1, $UploadMB) * 1024 * 1024
        $payload = New-Object byte[] $ulBytes
        $barUl0 = Format-MshipBar -Percent 35 -Width 20 -FillColor "Lavender"
        [Console]::Write("  " + (Format-MshipText "Upload   " "Muted") + "$barUl0 " + (Format-MshipText "transmitting..." "Dim"))
        $swUl = [System.Diagnostics.Stopwatch]::StartNew()
        $content = New-Object System.Net.Http.ByteArrayContent(,$payload)
        $ulResp = $http.PostAsync("https://speed.cloudflare.com/__up", $content).GetAwaiter().GetResult()
        $swUl.Stop()
        $ulResp.Dispose()
        $content.Dispose()
        $ulMbps = ($ulBytes * 8.0) / ([Math]::Max(0.05, $swUl.Elapsed.TotalSeconds) * 1000000.0)
        $barUl = Format-MshipBar -Percent 100 -Width 20 -FillColor "Lavender"
        [Console]::Write("`r  " + (Format-MshipText "Upload   " "Muted") + "$barUl " + (Format-MshipText ("{0,6:0.1} Mbps" -f $ulMbps) "Lavender" -Bold) + (Format-MshipText ("  ({0} MB)" -f $UploadMB) "Dim") + "$esc[K`n")

        $grade = if ($dlMbps -ge 300) { "WARP" } elseif ($dlMbps -ge 100) { "HYPER" } elseif ($dlMbps -ge 35) { "STEADY" } elseif ($dlMbps -ge 10) { "CRUISE" } else { "LOW" }
        $gCol  = if ($dlMbps -ge 100) { "Mint" } elseif ($dlMbps -ge 35) { "Gold" } else { "Coral" }
        Write-Host ""
        Write-Host ("  " + (Format-MshipText "Signal   " "Muted") + (Format-MshipText "[$grade]" $gCol -Bold) + "  " + (Format-MshipText ("Down {0:0.1} Mbps | Up {1:0.1} Mbps | Ping {2:0.0} ms" -f $dlMbps, $ulMbps, $avgPing) "Fg"))
        Write-Host ""
    } catch {
        Write-Host ""
        Write-MshipLine "Speed test failed: $($_.Exception.Message)" -Level Error
    } finally {
        $http.Dispose()
    }
}

# ------------------------------------------------------------------------------
# 2. mship fetch - Space System Card (neofetch-style Møthership edition)
# ------------------------------------------------------------------------------
function Show-MshipFetch {
    $g = Get-MshipGlyphs
    $os = $null; $cpu = $null; $gpu = $null
    try { $os  = Get-CimInstance Win32_OperatingSystem -ErrorAction SilentlyContinue } catch {}
    try { $cpu = Get-CimInstance Win32_Processor -ErrorAction SilentlyContinue | Select-Object -First 1 } catch {}
    try { $gpu = Get-CimInstance Win32_VideoController -ErrorAction SilentlyContinue | Where-Object { $_.Name -notmatch 'Basic Display' } | Select-Object -First 1 } catch {}

    $osName = if ($os) { ($os.Caption -replace 'Microsoft ', '').Trim() + " (Build $($os.BuildNumber))" } else { [Environment]::OSVersion.VersionString }
    $cpuName = if ($cpu) { ($cpu.Name -replace '\s+', ' ').Trim() } else { "Unknown CPU" }
    $gpuName = if ($gpu) { $gpu.Name.Trim() } else { "Integrated Display" }

    $uptimeStr = "Unknown"
    if ($os -and $os.LastBootUpTime) {
        $up = (Get-Date) - $os.LastBootUpTime
        $uptimeStr = if ($up.Days -gt 0) { "$($up.Days)d $($up.Hours)h $($up.Minutes)m" } else { "$($up.Hours)h $($up.Minutes)m" }
    }

    $ramStr = "N/A"
    if ($os -and $os.TotalVisibleMemorySize -gt 0) {
        $totGb = $os.TotalVisibleMemorySize / 1MB
        $freeGb = $os.FreePhysicalMemory / 1MB
        $usedGb = $totGb - $freeGb
        $ramPct = ($usedGb / $totGb) * 100.0
        $ramStr = (Format-MshipBar -Percent $ramPct -Width 12 -FillColor "Sky") + " " + ("{0:0.0}/{1:0.0} GB ({2:0}%)" -f $usedGb, $totGb, $ramPct)
    }

    $diskRows = @()
    try {
        $readyDrives = @([System.IO.DriveInfo]::GetDrives() | Where-Object { $_.IsReady -and $_.TotalSize -gt 0 })
        foreach ($drv in $readyDrives) {
            $letter = $drv.Name.TrimEnd('\')
            $totD   = $drv.TotalSize / 1GB
            $freeD  = $drv.AvailableFreeSpace / 1GB
            $usedD  = $totD - $freeD
            $dPct   = ($usedD / $totD) * 100.0
            $barCol = if ($dPct -ge 90) { "Coral" } elseif ($dPct -ge 78) { "Gold" } else { "Mint" }
            $lbl    = ("Disk $letter").PadRight(8)
            $volTag = if ($drv.VolumeLabel) { "  " + (Format-MshipText "[$($drv.VolumeLabel)]" "Dim") } else { "" }
            $sizeStr = if ($totD -ge 1024) {
                $freeStr = if ($freeD -ge 1024) { "{0:0.00} TB" -f ($freeD / 1024.0) } else { "{0:0.0} GB" -f $freeD }
                "{0} free / {1:0.00} TB ({2:0}%)" -f $freeStr, ($totD / 1024.0), $dPct
            } else {
                "{0:0.0} GB free / {1:0.0} GB ({2:0}%)" -f $freeD, $totD, $dPct
            }
            $barStr = (Format-MshipBar -Percent $dPct -Width 12 -FillColor $barCol) + " " + $sizeStr + $volTag
            $diskRows += ((Format-MshipText $lbl "Muted") + $barStr)
        }
    } catch {}
    if ($diskRows.Count -eq 0) {
        $diskRows += ((Format-MshipText "Disk    " "Muted") + "N/A")
    }

    $cfg = Get-MshipActiveConfig
    $themeName = if ($cfg -and $cfg.theme -and $cfg.theme.preset) { [string]$cfg.theme.preset } else { "warm-cosmic" }
    $pilot = "$($env:USERNAME)@$($env:COMPUTERNAME)"
    $shellVer = "pwsh $($PSVersionTable.PSVersion.Major).$($PSVersionTable.PSVersion.Minor)"

    $star4  = [string][char]0x2726
    $star4o = [string][char]0x2727
    $dotMid = [string][char]0x00B7
    $shade1 = [string][char]0x2591
    $sw2 = ([string][char]0x2588) * 2
    $swatches = "  " + (Format-MshipText $sw2 "Gold") + " " + (Format-MshipText $sw2 "Peach") + " " + (Format-MshipText $sw2 "Mint") + " " + (Format-MshipText $sw2 "Sky") + " " + (Format-MshipText $sw2 "Lavender") + " " + (Format-MshipText $sw2 "Coral") + "  "

    # Every row is strictly 21 visual columns wide, centered on col 10
    $art = @(
        (Format-MshipText "        .---.        " "Sky"),
        (Format-MshipText "      _/$star4 $star4o $dotMid\_      " "Gold" -Bold),
        (Format-MshipText "      '-(---)-'      " "Lavender" -Bold),
        (Format-MshipText "        /$($shade1 * 3)\        " "Mint"),
        (Format-MshipText "       /$($shade1)$star4$($shade1)$star4o$($shade1)\       " "Sky"),
        (Format-MshipText "      /$($shade1 * 7)\      " "Mint"),
        (Format-MshipText "     $star4  $($g.Omega) >_  $star4      " "Gold" -Bold),
        "                     ",
        $swatches
    )

    $rowOs     = (Format-MshipText "OS      " "Muted") + (Format-MshipText $osName "Fg")
    $rowCpu    = (Format-MshipText "CPU     " "Muted") + (Format-MshipText $cpuName "Fg")
    $rowGpu    = (Format-MshipText "GPU     " "Muted") + (Format-MshipText $gpuName "Fg")
    $rowRam    = (Format-MshipText "RAM     " "Muted") + $ramStr
    $rowUptime = (Format-MshipText "Uptime  " "Muted") + (Format-MshipText $uptimeStr "Mint") + (Format-MshipText "  $($g.Dot)  " "Dim") + (Format-MshipText $shellVer "Sky")
    $rowTheme  = (Format-MshipText "Theme   " "Muted") + (Format-MshipText $themeName "Lavender")

    $info = @(
        (Format-MshipText $pilot "Gold" -Bold),
        (Format-MshipText ("-" * [Math]::Min(36, $pilot.Length + 6)) "Dim"),
        $rowOs,
        $rowCpu,
        $rowGpu,
        $rowRam
    ) + $diskRows + @(
        $rowUptime,
        $rowTheme
    )

    Write-Host ""
    $rows = [Math]::Max($art.Count, $info.Count)
    for ($i = 0; $i -lt $rows; $i++) {
        $left  = if ($i -lt $art.Count)  { $art[$i] }  else { "                     " }
        $right = if ($i -lt $info.Count) { $info[$i] } else { "" }
        Write-Host "  $left  $right"
    }
    Write-Host ""
}

# ------------------------------------------------------------------------------
# 3. mship ping <host> [-Count N] - Live Sparkline Latency Radar
# ------------------------------------------------------------------------------
function Invoke-MshipPing {
    param(
        [Parameter(Position = 0)][string]$Target = "1.1.1.1",
        [int]$Count = 12
    )

    $g = Get-MshipGlyphs
    $sparks = @(
        [string][char]0x2581, [string][char]0x2582, [string][char]0x2583, [string][char]0x2584,
        [string][char]0x2585, [string][char]0x2586, [string][char]0x2587, [string][char]0x2588
    )

    Write-Host ""
    Write-Host ("  " + (Format-MshipText "$($g.Sparkle) LATENCY RADAR" "Gold" -Bold) + "  " + (Format-MshipText "$Target ($Count probes)" "Sky"))
    Write-Host ""

    $ping = New-Object System.Net.NetworkInformation.Ping
    $rtts = New-Object System.Collections.Generic.List[double]
    $lost = 0
    $sparkLine = ""

    try {
        for ($i = 1; $i -le $Count; $i++) {
            try {
                $reply = $ping.Send($Target, 1500)
                if ($reply.Status -eq [System.Net.NetworkInformation.IPStatus]::Success) {
                    $ms = [double]$reply.RoundtripTime
                    $rtts.Add($ms)
                    $col = if ($ms -lt 30) { "Mint" } elseif ($ms -lt 85) { "Gold" } else { "Coral" }
                    $idx = [Math]::Min(7, [Math]::Max(0, [int][Math]::Floor($ms / 18.0)))
                    $sparkLine += Format-MshipText $sparks[$idx] $col
                    Write-Host ("  [{0,2}/{1}] {2}  {3}  {4}" -f $i, $Count, (Format-MshipText ("{0,5:0} ms" -f $ms) $col -Bold), (Format-MshipText ("TTL=$($reply.Options.Ttl)") "Dim"), $sparkLine)
                } else {
                    $lost++
                    $sparkLine += Format-MshipText "x" "Coral"
                    Write-Host ("  [{0,2}/{1}] {2}  {3}" -f $i, $Count, (Format-MshipText "TIMEOUT" "Coral" -Bold), $sparkLine)
                }
            } catch {
                $lost++
                $sparkLine += Format-MshipText "x" "Coral"
                Write-Host ("  [{0,2}/{1}] {2}" -f $i, $Count, (Format-MshipText $_.Exception.Message "Coral"))
            }
            if ($i -lt $Count) { Start-Sleep -Milliseconds 450 }
        }
    } finally {
        $ping.Dispose()
    }

    Write-Host ""
    if ($rtts.Count -gt 0) {
        $stats = $rtts | Measure-Object -Minimum -Maximum -Average
        $jit = 0.0
        if ($rtts.Count -ge 2) {
            $d = @(); for ($k = 1; $k -lt $rtts.Count; $k++) { $d += [Math]::Abs($rtts[$k] - $rtts[$k - 1]) }
            $jit = ($d | Measure-Object -Average).Average
        }
        $lossPct = ($lost * 100.0) / $Count
        Write-Host ("  " + (Format-MshipText "Summary  " "Muted") +
            (Format-MshipText ("min {0:0}ms  avg {1:0.1}ms  max {2:0}ms  jitter {3:0.1}ms  loss {4:0}%" -f $stats.Minimum, $stats.Average, $stats.Maximum, $jit, $lossPct) "Fg"))
    } else {
        Write-MshipLine "No replies received from $Target." -Level Error
    }
    Write-Host ""
}

# ------------------------------------------------------------------------------
# 4. mship timer <duration> [label] - Live In-Place Orbital Countdown
# ------------------------------------------------------------------------------
function Start-MshipTimer {
    param(
        [Parameter(Position = 0)][string]$Duration = "5m",
        [Parameter(Position = 1, ValueFromRemainingArguments = $true)][string[]]$LabelParts
    )

    $totalSec = 0
    if ($Duration -match '^\d+$') {
        $totalSec = [int]$Duration * 60
    } else {
        $durMatches = [regex]::Matches($Duration.ToLowerInvariant(), '(\d+)\s*([hms])')
        foreach ($m in $durMatches) {
            $v = [int]$m.Groups[1].Value
            switch ($m.Groups[2].Value) {
                "h" { $totalSec += $v * 3600 }
                "m" { $totalSec += $v * 60 }
                "s" { $totalSec += $v }
            }
        }
    }

    if ($totalSec -le 0) {
        Write-MshipLine "Usage: mship timer <duration> [label]   (examples: 90s, 5m, 25m Focus, 1h30m)" -Level Warn
        return
    }

    $label = if ($LabelParts -and $LabelParts.Count -gt 0) { ($LabelParts -join " ").Trim() } else { "Orbital Timer" }
    $g = Get-MshipGlyphs
    $esc = [string][char]27
    $endTime = (Get-Date).AddSeconds($totalSec)

    Write-Host ""
    Write-Host ("  " + (Format-MshipText "$($g.Sparkle) $label" "Gold" -Bold) + "  " + (Format-MshipText "(Ctrl+C to cancel)" "Dim"))

    try {
        [Console]::Write("$esc[?25l")
        while ($true) {
            $rem = [Math]::Max(0, [int][Math]::Ceiling(($endTime - (Get-Date)).TotalSeconds))
            $elapsed = $totalSec - $rem
            $pct = ($elapsed * 100.0) / $totalSec
            $ts = [TimeSpan]::FromSeconds($rem)
            $clock = if ($ts.TotalHours -ge 1) { "{0:00}:{1:00}:{2:00}" -f [int]$ts.TotalHours, $ts.Minutes, $ts.Seconds } else { "{0:00}:{1:00}" -f $ts.Minutes, $ts.Seconds }
            $bar = Format-MshipBar -Percent $pct -Width 26 -FillColor "Mint"
            [Console]::Write("`r  $bar  " + (Format-MshipText $clock "Peach" -Bold) + "  " + (Format-MshipText ("{0,3:0}%" -f $pct) "Muted") + "$esc[K")
            if ($rem -le 0) { break }
            Start-Sleep -Milliseconds 250
        }
        [Console]::Write("`n")
        Write-MshipLine "$label complete!" -Level Ok
        try {
            [Console]::Beep(587, 140)
            [Console]::Beep(880, 220)
        } catch {}
    } finally {
        [Console]::Write("$esc[?25h")
    }
    Write-Host ""
}

# ------------------------------------------------------------------------------
# 5. mship weather [city] - Compact Atmospheric Forecast Card
# ------------------------------------------------------------------------------
function Get-MshipWeather {
    param(
        [Parameter(Position = 0, ValueFromRemainingArguments = $true)][string[]]$CityParts
    )

    $city = if ($CityParts -and $CityParts.Count -gt 0) { ($CityParts -join " ").Trim() } else { "" }
    $encoded = if ($city) { [Uri]::EscapeDataString($city) } else { "" }
    $url = "https://wttr.in/${encoded}?format=j1"

    $g = Get-MshipGlyphs
    try {
        $resp = Invoke-RestMethod -Uri $url -TimeoutSec 10 -Headers @{ "User-Agent" = "MothershipOmega/2.0" }
        $cur  = $resp.current_condition[0]
        $area = $resp.nearest_area[0]
        $place = "$($area.areaName[0].value), $($area.country[0].value)"
        $desc  = $cur.weatherDesc[0].value

        Write-Host ""
        Write-Host ("  " + (Format-MshipText "$($g.Sparkle) ATMOSPHERIC REPORT" "Gold" -Bold) + "  " + (Format-MshipText $place "Sky" -Bold))
        Write-Host ("  " + (Format-MshipText "$($cur.temp_C)C / $($cur.temp_F)F" "Peach" -Bold) +
            "  " + (Format-MshipText "(feels $($cur.FeelsLikeC)C / $($cur.FeelsLikeF)F)" "Muted") +
            "  $($g.Dot)  " + (Format-MshipText $desc "Mint"))
        Write-Host ("  " + (Format-MshipText "Humidity $($cur.humidity)%  $($g.Dot)  Wind $($cur.windspeedKmph) km/h $($cur.winddir16Point)  $($g.Dot)  UV $($cur.uvIndex)" "Dim"))
        Write-Host ""

        foreach ($day in @($resp.weather | Select-Object -First 3)) {
            $dDate = $day.date
            $dDesc = if ($day.hourly -and $day.hourly.Count -ge 5) { $day.hourly[4].weatherDesc[0].value } else { "" }
            Write-Host ("  " + (Format-MshipText $dDate "Lavender") + "   " +
                (Format-MshipText ("{0,3}C..{1,3}C" -f $day.mintempC, $day.maxtempC) "Gold") +
                (Format-MshipText (" ({0}F..{1}F)" -f $day.mintempF, $day.maxtempF) "Dim") +
                "   " + (Format-MshipText $dDesc "Fg"))
        }
        Write-Host ""
    } catch {
        Write-MshipLine "Could not reach weather service: $($_.Exception.Message)" -Level Error
    }
}

# ------------------------------------------------------------------------------
# 6. mship watch [sec] <command> - Auto-Rerun Monitor
# ------------------------------------------------------------------------------
function Start-MshipWatch {
    param(
        [Parameter(ValueFromRemainingArguments = $true)][object[]]$WatchArgs
    )

    if (-not $WatchArgs -or $WatchArgs.Count -eq 0) {
        Write-MshipLine "Usage: mship watch [seconds] <command>   (example: mship watch 2 'gs')" -Level Warn
        return
    }

    $interval = 2.0
    $cmdTokens = $WatchArgs
    if ($WatchArgs.Count -ge 2 -and ($WatchArgs[0] -match '^\d+(\.\d+)?$')) {
        $interval = [Math]::Max(0.5, [double]$WatchArgs[0])
        $cmdTokens = $WatchArgs[1..($WatchArgs.Count - 1)]
    }
    $cmdText = ($cmdTokens -join " ").Trim()
    if (-not $cmdText) {
        Write-MshipLine "Please provide a command to watch." -Level Warn
        return
    }

    $g = Get-MshipGlyphs
    $sb = [ScriptBlock]::Create($cmdText)

    try {
        while ($true) {
            Clear-Host
            $now = (Get-Date).ToString("HH:mm:ss")
            Write-Host ("  " + (Format-MshipText "$($g.Sparkle) WATCHING" "Gold" -Bold) + "  " +
                (Format-MshipText $cmdText "Peach") + "  " +
                (Format-MshipText "(every ${interval}s  $($g.Dot)  $now  $($g.Dot)  Ctrl+C to stop)" "Dim"))
            Write-Host ("  " + (Format-MshipText ("-" * 60) "Dim"))
            try {
                & $sb | Out-Host
            } catch {
                Write-MshipLine $_.Exception.Message -Level Error
            }
            Start-Sleep -Milliseconds ([int]($interval * 1000))
        }
    } catch {}
}

# ------------------------------------------------------------------------------
# 7. mship qr <text> [-Out path.png] [-NoSave] & mship barcode <text>
# ------------------------------------------------------------------------------
function Send-MshipTerminalImage {
    param(
        [Parameter(Mandatory)][string]$FilePath
    )
    if ($env:MSHIP_IN_DECK -eq "1" -and (Test-Path -LiteralPath $FilePath -PathType Leaf)) {
        $esc = [string][char]27
        $bel = [string][char]7
        $enc = [System.Uri]::EscapeDataString($FilePath)
        # Invisible OSC 8 auto-preview signal handled natively by CozyGlassTerminalControl
        [Console]::Write("$esc]8;;mship://autoimg/$enc$bel$esc]8;;$bel")
    }
}

function Show-MshipImage {
    param(
        [Parameter(Position = 0)][string]$Path
    )

    if (-not $Path -or -not (Test-Path -LiteralPath $Path -PathType Leaf)) {
        Write-MshipLine "Usage: mship img <image-file.png|jpg|webp|gif>" -Level Warn
        return
    }

    $full = (Resolve-Path -LiteralPath $Path).ProviderPath
    $g = Get-MshipGlyphs
    Send-MshipTerminalImage -FilePath $full
    $prevLink = Format-MshipLink -Text "[Preview]" -Url ("mship://showimg/" + [System.Uri]::EscapeDataString($full)) -Color "Sky"
    $openLink = Format-MshipPathLink -Text (Split-Path -Leaf $full) -Path $full -Color "Peach"
    Write-Host ""
    Write-Host ("  " + (Format-MshipText "$($g.Sparkle) Image  " "Gold" -Bold) + "$prevLink  $openLink")
    Write-Host ""
}

function New-MshipQr {
    param(
        [Parameter(Position = 0)][string]$Text,
        [Parameter(Position = 1)][Alias("File")][string]$Save = "",
        [switch]$NoSave,
        [switch]$Ascii
    )

    if (-not $Text) {
        Write-MshipLine "Usage: mship qr <text-or-url> [file.png | -Save file.png] [-NoSave] [-Ascii]" -Level Warn
        return
    }

    if (-not (Import-MshipCoreAssembly)) {
        Write-MshipLine "Mothership.Core.dll not found. Run '.\build.bat' first." -Level Error
        return
    }

    $g = Get-MshipGlyphs
    $inDeck = ($env:MSHIP_IN_DECK -eq "1")
    try {
        $matrix = [Mothership.Core.BarcodeQrEngine]::EncodeQr($Text)
        $dim = $matrix.GetLength(0)

        $outPath = $Save
        $isTemp = $false
        if (-not $NoSave) {
            if (-not $outPath) {
                $desktop = [Environment]::GetFolderPath("Desktop")
                if (-not $desktop -or -not (Test-Path -LiteralPath $desktop)) { $desktop = (Get-Location).ProviderPath }
                $outPath = Join-Path $desktop ("qr_" + (Get-Date -Format "yyyyMMdd_HHmmss") + ".png")
            }
        } elseif ($inDeck -and (-not $Ascii)) {
            $outPath = Join-Path ([System.IO.Path]::GetTempPath()) ("qr_preview_" + (Get-Date -Format "yyyyMMdd_HHmmss") + ".png")
            $isTemp = $true
        }

        $fullOut = $null
        if ($outPath) {
            $png = [Mothership.Core.BarcodeQrEngine]::EncodeQrPng($matrix, 12, 4, $true)
            $parent = Split-Path -Path $outPath -Parent
            if ($parent) { New-Item -ItemType Directory -Path $parent -Force | Out-Null }
            [System.IO.File]::WriteAllBytes($outPath, $png)
            $fullOut = (Resolve-Path -LiteralPath $outPath).ProviderPath
        }

        Write-Host ""
        Write-Host ("  " + (Format-MshipText "$($g.Sparkle) QR CODE ($($dim)x$($dim))" "Gold" -Bold) + "  " + (Format-MshipText $Text "Sky"))

        if ($inDeck -and $fullOut -and (-not $Ascii)) {
            # Show the crisp, scannable PNG directly inside the CozyGlass terminal card!
            Send-MshipTerminalImage -FilePath $fullOut
            $prevLink = Format-MshipLink -Text "[Preview Image]" -Url ("mship://showimg/" + [System.Uri]::EscapeDataString($fullOut)) -Color "Sky"
            if (-not $isTemp) {
                $fileLink = Format-MshipPathLink -Text $fullOut -Path $fullOut -Color "Peach"
                Write-Host ("  " + (Format-MshipText "$($g.Check) Saved PNG  " "Mint" -Bold) + "$prevLink  $fileLink")
            } else {
                Write-Host ("  " + (Format-MshipText "$($g.Check) Previewing in terminal  " "Mint" -Bold) + $prevLink)
            }
        } else {
            $blocks = [Mothership.Core.BarcodeQrEngine]::RenderQrTerminalHalfBlocks($matrix, 2, $true)
            Write-Host ""
            foreach ($line in ($blocks -split "`r?`n")) {
                Write-Host ("  " + (Format-MshipText $line "Fg"))
            }
            Write-Host ""
            if ($fullOut -and (-not $isTemp)) {
                $fileLink = Format-MshipPathLink -Text $fullOut -Path $fullOut -Color "Peach"
                Write-Host ("  " + (Format-MshipText "$($g.Check) Saved PNG  " "Mint" -Bold) + $fileLink)
            }
        }
        Write-Host ""
    } catch {
        Write-MshipLine "QR error: $($_.Exception.Message)" -Level Error
    }
}

function New-MshipBarcode {
    param(
        [Parameter(Position = 0)][string]$Text,
        [Parameter(Position = 1)][ValidateSet("128", "39")][string]$Format = "128",
        [Parameter(Position = 2)][Alias("File")][string]$Save = "",
        [switch]$NoSave,
        [switch]$Ascii
    )

    if (-not $Text) {
        Write-MshipLine "Usage: mship barcode <text> [128|39] [file.png | -Save file.png] [-NoSave] [-Ascii]" -Level Warn
        return
    }

    if (-not (Import-MshipCoreAssembly)) {
        Write-MshipLine "Mothership.Core.dll not found. Run '.\build.bat' first." -Level Error
        return
    }

    $g = Get-MshipGlyphs
    $inDeck = ($env:MSHIP_IN_DECK -eq "1")
    try {
        $bars = if ($Format -eq "39") {
            [Mothership.Core.BarcodeQrEngine]::EncodeCode39($Text)
        } else {
            [Mothership.Core.BarcodeQrEngine]::EncodeCode128B($Text)
        }

        $outPath = $Save
        $isTemp = $false
        if (-not $NoSave) {
            if (-not $outPath) {
                $desktop = [Environment]::GetFolderPath("Desktop")
                if (-not $desktop -or -not (Test-Path -LiteralPath $desktop)) { $desktop = (Get-Location).ProviderPath }
                $outPath = Join-Path $desktop ("barcode${Format}_" + (Get-Date -Format "yyyyMMdd_HHmmss") + ".png")
            }
        } elseif ($inDeck -and (-not $Ascii)) {
            $outPath = Join-Path ([System.IO.Path]::GetTempPath()) ("barcode${Format}_preview_" + (Get-Date -Format "yyyyMMdd_HHmmss") + ".png")
            $isTemp = $true
        }

        $fullOut = $null
        if ($outPath) {
            $png = [Mothership.Core.BarcodeQrEngine]::EncodeBarcodePng($bars, 3, 110, 10, $true)
            $parent = Split-Path -Path $outPath -Parent
            if ($parent) { New-Item -ItemType Directory -Path $parent -Force | Out-Null }
            [System.IO.File]::WriteAllBytes($outPath, $png)
            $fullOut = (Resolve-Path -LiteralPath $outPath).ProviderPath
        }

        Write-Host ""
        Write-Host ("  " + (Format-MshipText "$($g.Sparkle) CODE $Format BARCODE ($($bars.Length) modules)" "Gold" -Bold) + "  " + (Format-MshipText $Text "Sky"))

        if ($inDeck -and $fullOut -and (-not $Ascii)) {
            # Show the crisp, zero-wrap, scannable PNG directly inside the CozyGlass terminal!
            Send-MshipTerminalImage -FilePath $fullOut
            $prevLink = Format-MshipLink -Text "[Preview Image]" -Url ("mship://showimg/" + [System.Uri]::EscapeDataString($fullOut)) -Color "Sky"
            if (-not $isTemp) {
                $fileLink = Format-MshipPathLink -Text $fullOut -Path $fullOut -Color "Peach"
                Write-Host ("  " + (Format-MshipText "$($g.Check) Saved PNG  " "Mint" -Bold) + "$prevLink  $fileLink")
            } else {
                Write-Host ("  " + (Format-MshipText "$($g.Check) Previewing in terminal  " "Mint" -Bold) + $prevLink)
            }
        } else {
            $winW = 80
            try { $winW = [Math]::Max(40, [Console]::WindowWidth - 6) } catch {}
            if (($bars.Length + 6) -le $winW) {
                $term = [Mothership.Core.BarcodeQrEngine]::RenderBarcodeTerminal($bars, 4, $true)
                Write-Host ""
                foreach ($line in ($term -split "`r?`n")) {
                    Write-Host ("  " + (Format-MshipText $line "Fg"))
                }
                Write-Host ""
            } else {
                Write-Host ("  " + (Format-MshipText "(Barcode is $($bars.Length) cols wide; terminal is $winW cols -- open the saved PNG for crisp scanning)" "Muted"))
            }
            if ($fullOut -and (-not $isTemp)) {
                $fileLink = Format-MshipPathLink -Text $fullOut -Path $fullOut -Color "Peach"
                Write-Host ("  " + (Format-MshipText "$($g.Check) Saved PNG  " "Mint" -Bold) + $fileLink)
            }
        }
        Write-Host ""
    } catch {
        Write-MshipLine "Barcode error: $($_.Exception.Message)" -Level Error
    }
}

# ------------------------------------------------------------------------------
# 8. mship hash <file> [expected], mship uuid [count], mship pass [length]
# ------------------------------------------------------------------------------
function Get-MshipHash {
    param(
        [Parameter(Position = 0)][string]$Path,
        [Parameter(Position = 1)][string]$Expected = ""
    )

    if (-not $Path -or -not (Test-Path -LiteralPath $Path -PathType Leaf)) {
        Write-MshipLine "Usage: mship hash <file> [expected-hash]" -Level Warn
        return
    }

    $full = (Resolve-Path -LiteralPath $Path).ProviderPath
    $sha = (Get-FileHash -LiteralPath $full -Algorithm SHA256).Hash.ToLowerInvariant()
    $md5 = (Get-FileHash -LiteralPath $full -Algorithm MD5).Hash.ToLowerInvariant()
    $size = (Get-Item -LiteralPath $full).Length

    Write-Host ""
    Write-Host ("  " + (Format-MshipText (Split-Path -Leaf $full) "Gold" -Bold) + "  " + (Format-MshipText ("({0:N0} bytes)" -f $size) "Dim"))
    Write-Host ("  " + (Format-MshipText "SHA-256  " "Muted") + (Format-MshipText $sha "Sky"))
    Write-Host ("  " + (Format-MshipText "MD5      " "Muted") + (Format-MshipText $md5 "Lavender"))

    if ($Expected) {
        $clean = $Expected.Trim().ToLowerInvariant()
        if ($clean -eq $sha) {
            Write-MshipLine "SHA-256 EXACT MATCH" -Level Ok
        } elseif ($clean -eq $md5) {
            Write-MshipLine "MD5 EXACT MATCH" -Level Ok
        } else {
            Write-MshipLine "HASH MISMATCH" -Level Error
        }
    } else {
        try { Set-Clipboard -Value $sha } catch {}
        Write-Host ("  " + (Format-MshipText "(SHA-256 copied to clipboard)" "Dim"))
    }
    Write-Host ""
}

function New-MshipUuid {
    param([int]$Count = 1)
    $n = [Math]::Max(1, [Math]::Min(50, $Count))
    $ids = @()
    for ($i = 0; $i -lt $n; $i++) {
        $id = [Guid]::NewGuid().ToString()
        $ids += $id
        Write-Host ("  " + (Format-MshipText $id "Mint" -Bold))
    }
    try { Set-Clipboard -Value ($ids -join [Environment]::NewLine) } catch {}
    Write-Host ("  " + (Format-MshipText "(copied to clipboard)" "Dim"))
}

function New-MshipPassword {
    param([int]$Length = 24)
    $len = [Math]::Max(8, [Math]::Min(128, $Length))
    $alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789!@#`$%^&*-_=+"
    $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    $bytes = New-Object byte[] $len
    $rng.GetBytes($bytes)
    $rng.Dispose()
    $sb = New-Object System.Text.StringBuilder
    for ($i = 0; $i -lt $len; $i++) {
        [void]$sb.Append($alphabet[$bytes[$i] % $alphabet.Length])
    }
    $pw = $sb.ToString()
    try { Set-Clipboard -Value $pw } catch {}
    Write-Host ""
    Write-Host ("  " + (Format-MshipText $pw "Gold" -Bold))
    Write-Host ("  " + (Format-MshipText "($len chars copied to clipboard)" "Dim"))
    Write-Host ""
}

# ------------------------------------------------------------------------------
# 9. mship cheat <topic> - Instant Terminal Dev Cheatsheet
# ------------------------------------------------------------------------------
function Get-MshipCheat {
    param(
        [Parameter(Position = 0, ValueFromRemainingArguments = $true)][string[]]$TopicParts
    )

    if (-not $TopicParts -or $TopicParts.Count -eq 0) {
        Write-MshipLine "Usage: mship cheat <topic>   (examples: mship cheat git, mship cheat ffmpeg, mship cheat tar)" -Level Warn
        return
    }

    $topic = ($TopicParts -join "/").Trim()
    $url = "https://cheat.sh/${topic}?T"
    try {
        $text = Invoke-RestMethod -Uri $url -TimeoutSec 10 -Headers @{ "User-Agent" = "curl/8.0" }
        Write-Host ""
        Write-Host $text
    } catch {
        Write-MshipLine "Could not fetch cheatsheet for '$topic': $($_.Exception.Message)" -Level Error
    }
}

# ------------------------------------------------------------------------------
# 10. mship serve [port] [dir] - Instant Local HTTP Static Dev Server
# ------------------------------------------------------------------------------
function Start-MshipServe {
    param(
        [Parameter(Position = 0)][int]$Port = 8080,
        [Parameter(Position = 1)][string]$Directory = "."
    )

    if (-not (Test-Path -LiteralPath $Directory -PathType Container)) {
        Write-MshipLine "Directory not found: $Directory" -Level Error
        return
    }

    $rootDir = (Resolve-Path -LiteralPath $Directory).ProviderPath
    $url = "http://localhost:$Port/"
    $listener = New-Object System.Net.HttpListener
    $listener.Prefixes.Add($url)

    $mimeMap = @{
        ".html" = "text/html; charset=utf-8"; ".htm" = "text/html; charset=utf-8"
        ".css"  = "text/css; charset=utf-8";  ".js"  = "application/javascript; charset=utf-8"
        ".mjs"  = "application/javascript; charset=utf-8"; ".json" = "application/json; charset=utf-8"
        ".svg"  = "image/svg+xml"; ".png" = "image/png"; ".jpg" = "image/jpeg"; ".jpeg" = "image/jpeg"
        ".gif"  = "image/gif"; ".webp" = "image/webp"; ".ico" = "image/x-icon"
        ".woff" = "font/woff"; ".woff2" = "font/woff2"; ".ttf" = "font/ttf"
        ".mp4"  = "video/mp4"; ".webm" = "video/webm"; ".mp3" = "audio/mpeg"; ".wav" = "audio/wav"
        ".txt"  = "text/plain; charset=utf-8"; ".md" = "text/markdown; charset=utf-8"; ".xml" = "application/xml"
        ".wasm" = "application/wasm"; ".pdf" = "application/pdf"
    }

    $g = Get-MshipGlyphs
    try {
        $listener.Start()
    } catch {
        Write-MshipLine "Could not bind $url ($($_.Exception.Message)). Try another port." -Level Error
        return
    }

    Write-Host ""
    Write-Host ("  " + (Format-MshipText "$($g.Sparkle) LOCAL DEV SERVER" "Gold" -Bold) + "  " + (Format-MshipLink -Text $url -Url $url -Color "Mint" -Bold))
    Write-Host ("  " + (Format-MshipText "Serving  " "Muted") + (Format-MshipText $rootDir "Sky") + "  " + (Format-MshipText "(Ctrl+C to stop)" "Dim"))
    Write-Host ""

    try {
        while ($listener.IsListening) {
            $ctxTask = $listener.GetContextAsync()
            while (-not $ctxTask.AsyncWaitHandle.WaitOne(200)) { }
            $ctx = $ctxTask.GetAwaiter().GetResult()
            $req = $ctx.Request
            $res = $ctx.Response

            $relPath = [Uri]::UnescapeDataString($req.Url.AbsolutePath.TrimStart('/')) -replace '/', '\'
            $fullPath = [System.IO.Path]::GetFullPath((Join-Path $rootDir $relPath))
            $status = 200

            try {
                if (-not $fullPath.StartsWith($rootDir, [System.StringComparison]::OrdinalIgnoreCase)) {
                    $status = 403
                    $res.StatusCode = 403
                } elseif (Test-Path -LiteralPath $fullPath -PathType Container) {
                    $idx = Join-Path $fullPath "index.html"
                    if (Test-Path -LiteralPath $idx -PathType Leaf) {
                        $fullPath = $idx
                        $bytes = [System.IO.File]::ReadAllBytes($fullPath)
                        $res.ContentType = "text/html; charset=utf-8"
                        $res.ContentLength64 = $bytes.Length
                        $res.OutputStream.Write($bytes, 0, $bytes.Length)
                    } else {
                        $entries = Get-ChildItem -LiteralPath $fullPath | Sort-Object @{E={$_.PSIsContainer};Descending=$true}, Name
                        $sb = New-Object System.Text.StringBuilder
                        [void]$sb.Append("<!doctype html><html><head><meta charset='utf-8'><title>Index of /$($req.Url.AbsolutePath.TrimStart('/'))</title><style>body{background:#0b1017;color:#e6eef5;font-family:Consolas,monospace;padding:20px}a{color:#5ed6c6;text-decoration:none}a:hover{text-decoration:underline}li{margin:4px 0}</style></head><body><h3>Index of $($req.Url.AbsolutePath)</h3><ul>")
                        foreach ($en in $entries) {
                            $href = ($req.Url.AbsolutePath.TrimEnd('/') + "/" + [Uri]::EscapeDataString($en.Name))
                            $label = if ($en.PSIsContainer) { "$($en.Name)/" } else { $en.Name }
                            [void]$sb.Append("<li><a href='$href'>$label</a></li>")
                        }
                        [void]$sb.Append("</ul></body></html>")
                        $bytes = [System.Text.Encoding]::UTF8.GetBytes($sb.ToString())
                        $res.ContentType = "text/html; charset=utf-8"
                        $res.ContentLength64 = $bytes.Length
                        $res.OutputStream.Write($bytes, 0, $bytes.Length)
                    }
                } elseif (Test-Path -LiteralPath $fullPath -PathType Leaf) {
                    $ext = [System.IO.Path]::GetExtension($fullPath).ToLowerInvariant()
                    $res.ContentType = if ($mimeMap.ContainsKey($ext)) { $mimeMap[$ext] } else { "application/octet-stream" }
                    $bytes = [System.IO.File]::ReadAllBytes($fullPath)
                    $res.ContentLength64 = $bytes.Length
                    $res.OutputStream.Write($bytes, 0, $bytes.Length)
                } else {
                    $status = 404
                    $res.StatusCode = 404
                    $bytes = [System.Text.Encoding]::UTF8.GetBytes("404 Not Found")
                    $res.OutputStream.Write($bytes, 0, $bytes.Length)
                }
            } catch {
                $status = 500
                try { $res.StatusCode = 500 } catch {}
            } finally {
                try { $res.OutputStream.Close() } catch {}
            }

            $sCol = if ($status -lt 300) { "Mint" } elseif ($status -lt 400) { "Sky" } elseif ($status -lt 500) { "Gold" } else { "Coral" }
            $ts = (Get-Date).ToString("HH:mm:ss")
            Write-Host ("  " + (Format-MshipText $ts "Dim") + "  " + (Format-MshipText "$status" $sCol -Bold) + "  " + (Format-MshipText $req.HttpMethod "Lavender") + "  " + (Format-MshipText $req.Url.AbsolutePath "Fg"))
        }
    } finally {
        try { $listener.Stop(); $listener.Close() } catch {}
        Write-MshipLine "Stopped local server on port $Port." -Level Muted
    }
}

# ------------------------------------------------------------------------------
# 11. mship killport <port> - Terminate Process Holding a TCP Port
# ------------------------------------------------------------------------------
function Stop-MshipPort {
    param(
        [Parameter(Position = 0)][int]$Port
    )

    if ($Port -le 0 -or $Port -gt 65535) {
        Write-MshipLine "Usage: mship killport <port>   (example: mship killport 3000)" -Level Warn
        return
    }

    $conns = @(Get-NetTCPConnection -LocalPort $Port -State Listen -ErrorAction SilentlyContinue)
    if ($conns.Count -eq 0) {
        Write-MshipLine "No process is currently listening on TCP port $Port." -Level Info
        return
    }

    $pids = @($conns | Select-Object -ExpandProperty OwningProcess -Unique | Where-Object { $_ -gt 4 })
    foreach ($procId in $pids) {
        $p = Get-Process -Id $procId -ErrorAction SilentlyContinue
        $pName = if ($p) { $p.ProcessName } else { "PID $procId" }
        try {
            Stop-Process -Id $procId -Force -ErrorAction Stop
            Write-MshipLine "Terminated '$pName' (PID $procId) on TCP port $Port." -Level Ok
        } catch {
            Write-MshipLine "Could not stop '$pName' (PID $procId): $($_.Exception.Message)" -Level Error
        }
    }
}

# ------------------------------------------------------------------------------
# 12. mship json <file-or-string> - Color-Highlighted JSON Pretty-Printer
# ------------------------------------------------------------------------------
function Format-MshipJson {
    param(
        [Parameter(Position = 0, ValueFromPipeline = $true)][string]$InputText
    )

    begin { $buf = New-Object System.Text.StringBuilder }
    process {
        if ($null -ne $InputText) {
            if ($buf.Length -gt 0) { [void]$buf.AppendLine() }
            [void]$buf.Append($InputText)
        }
    }
    end {
        $raw = $buf.ToString().Trim()
        if (-not $raw) {
            Write-MshipLine "Usage: mship json <file.json | json-string>  (or pipe into mship json)" -Level Warn
            return
        }
        if ((Test-Path -LiteralPath $raw -PathType Leaf)) {
            $raw = [System.IO.File]::ReadAllText((Resolve-Path -LiteralPath $raw).ProviderPath, [System.Text.Encoding]::UTF8)
        }
        try {
            $doc = [System.Text.Json.JsonDocument]::Parse($raw)
            $opts = New-Object System.Text.Json.JsonSerializerOptions
            $opts.WriteIndented = $true
            $pretty = [System.Text.Json.JsonSerializer]::Serialize($doc.RootElement, $opts)
            $doc.Dispose()

            Write-Host ""
            foreach ($line in ($pretty -split "`r?`n")) {
                $colored = [regex]::Replace($line, '("([^"\\]|\\.)*")(\s*:)|("([^"\\]|\\.)*")|\b(true|false|null)\b|(-?\d+(\.\d+)?)', {
                    param($m)
                    if ($m.Groups[1].Success) {
                        return (Format-MshipText $m.Groups[1].Value "Sky") + (Format-MshipText $m.Groups[3].Value "Dim")
                    } elseif ($m.Groups[4].Success) {
                        return Format-MshipText $m.Groups[4].Value "Mint"
                    } elseif ($m.Groups[6].Success) {
                        return Format-MshipText $m.Groups[6].Value "Lavender" -Bold
                    } else {
                        return Format-MshipText $m.Groups[7].Value "Gold"
                    }
                })
                Write-Host "  $colored"
            }
            Write-Host ""
        } catch {
            Write-MshipLine "Invalid JSON: $($_.Exception.Message)" -Level Error
        }
    }
}

# ------------------------------------------------------------------------------
# 13. mship clip [save [path]] - Clipboard Inspector & Screenshot PNG Saver
# ------------------------------------------------------------------------------
function Invoke-MshipClip {
    param(
        [Parameter(Position = 0)][string]$Action = "",
        [Parameter(Position = 1)][string]$SavePath = ""
    )

    $act = if ($Action) { $Action.Trim().ToLowerInvariant() } else { "show" }
    $g = Get-MshipGlyphs

    if ($act -eq "clear") {
        try { Set-Clipboard -Value $null } catch {}
        Write-MshipLine "Clipboard cleared." -Level Ok
        return
    }

    if ($act -eq "save") {
        try {
            Add-Type -AssemblyName System.Windows.Forms -ErrorAction SilentlyContinue
            Add-Type -AssemblyName System.Drawing -ErrorAction SilentlyContinue
            if ([System.Windows.Forms.Clipboard]::ContainsImage()) {
                $img = [System.Windows.Forms.Clipboard]::GetImage()
                if (-not $SavePath) {
                    $desktop = [Environment]::GetFolderPath("Desktop")
                    $SavePath = Join-Path $desktop ("clip_" + (Get-Date -Format "yyyyMMdd_HHmmss") + ".png")
                }
                $parent = Split-Path -Path $SavePath -Parent
                if ($parent) { New-Item -ItemType Directory -Path $parent -Force | Out-Null }
                $img.Save($SavePath, [System.Drawing.Imaging.ImageFormat]::Png)
                $w = $img.Width; $h = $img.Height
                $img.Dispose()
                $full = (Resolve-Path -LiteralPath $SavePath).ProviderPath
                Send-MshipTerminalImage -FilePath $full
                $prevLink = Format-MshipLink -Text "[Preview]" -Url ("mship://showimg/" + [System.Uri]::EscapeDataString($full)) -Color "Sky"
                $fileLink = Format-MshipPathLink -Text $full -Path $full -Color "Peach"
                Write-Host ""
                Write-Host ("  " + (Format-MshipText "$($g.Check) Saved clipboard image (${w}x${h})  " "Mint" -Bold) + "$prevLink  $fileLink")
                Write-Host ""
            } elseif ([System.Windows.Forms.Clipboard]::ContainsText()) {
                $txt = [System.Windows.Forms.Clipboard]::GetText()
                if (-not $SavePath) {
                    $desktop = [Environment]::GetFolderPath("Desktop")
                    $SavePath = Join-Path $desktop ("clip_" + (Get-Date -Format "yyyyMMdd_HHmmss") + ".txt")
                }
                [System.IO.File]::WriteAllText($SavePath, $txt, (New-Object System.Text.UTF8Encoding($false)))
                $full = (Resolve-Path -LiteralPath $SavePath).ProviderPath
                Write-MshipLine "Saved clipboard text ($($txt.Length) chars) -> $full" -Level Ok
            } else {
                Write-MshipLine "Clipboard has no image or text to save." -Level Warn
            }
        } catch {
            Write-MshipLine "Clipboard save error: $($_.Exception.Message)" -Level Error
        }
        return
    }

    # Show current clipboard summary
    try {
        Add-Type -AssemblyName System.Windows.Forms -ErrorAction SilentlyContinue
        if ([System.Windows.Forms.Clipboard]::ContainsImage()) {
            $img = [System.Windows.Forms.Clipboard]::GetImage()
            $w = $img.Width; $h = $img.Height
            $img.Dispose()
            Write-MshipLine "Clipboard holds an Image (${w}x${h}). Run 'mship clip save' to export as PNG." -Level Info
        } elseif ([System.Windows.Forms.Clipboard]::ContainsFileDropList()) {
            $files = @([System.Windows.Forms.Clipboard]::GetFileDropList())
            Write-MshipLine "Clipboard holds $($files.Count) file(s):" -Level Info
            foreach ($f in ($files | Select-Object -First 8)) { Write-Host ("    " + (Format-MshipText $f "Sky")) }
        } else {
            $txt = Get-Clipboard -Raw -ErrorAction SilentlyContinue
            if ($txt) {
                $lines = ($txt -split "`r?`n")
                Write-Host ""
                Write-Host ("  " + (Format-MshipText "$($g.Sparkle) CLIPBOARD ($($txt.Length) chars, $($lines.Count) lines)" "Gold" -Bold))
                foreach ($ln in ($lines | Select-Object -First 12)) {
                    Write-Host ("  " + (Format-MshipText $ln "Fg"))
                }
                if ($lines.Count -gt 12) { Write-Host ("  " + (Format-MshipText "... ($($lines.Count - 12) more lines)" "Dim")) }
                Write-Host ""
            } else {
                Write-MshipLine "Clipboard is empty." -Level Muted
            }
        }
    } catch {
        Write-MshipLine "Clipboard error: $($_.Exception.Message)" -Level Error
    }
}

# ------------------------------------------------------------------------------
# 14. mship calc <expr> - Fast Terminal Math & Base Converter
# ------------------------------------------------------------------------------
function Invoke-MshipCalc {
    param(
        [Parameter(Position = 0, ValueFromRemainingArguments = $true)][string[]]$ExprParts
    )

    if (-not $ExprParts -or $ExprParts.Count -eq 0) {
        Write-MshipLine "Usage: mship calc <expression>   (examples: mship calc '1920*1080/16', mship calc '0xFF + 1', mship calc 'sqrt(144)')" -Level Warn
        return
    }

    $expr = ($ExprParts -join " ").Trim()
    # Convert 0xHEX and 0bBIN literals + friendly math functions
    $eval = [regex]::Replace($expr, '0x([0-9a-fA-F]+)', { param($m) [Convert]::ToInt64($m.Groups[1].Value, 16).ToString() })
    $eval = [regex]::Replace($eval, '0b([01]+)', { param($m) [Convert]::ToInt64($m.Groups[1].Value, 2).ToString() })
    $eval = $eval -replace '\bpi\b', '[Math]::PI'
    $eval = $eval -replace '\bsqrt\(', '[Math]::Sqrt('
    $eval = $eval -replace '\babs\(', '[Math]::Abs('
    $eval = $eval -replace '\bsin\(', '[Math]::Sin('
    $eval = $eval -replace '\bcos\(', '[Math]::Cos('
    $eval = $eval -replace '\bpow\(', '[Math]::Pow('
    $eval = [regex]::Replace($eval, '(\d+(?:\.\d+)?)\s*\^\s*(\d+(?:\.\d+)?)', '[Math]::Pow($1,$2)')

    # Safety allowlist check before evaluation
    $sanitized = $eval -replace '\[Math\]::(PI|Sqrt|Abs|Sin|Cos|Pow)', ''
    if ($sanitized -match '[^0-9\+\-\*/%\(\)\.,\s]') {
        Write-MshipLine "Unsupported tokens in expression: $expr" -Level Error
        return
    }

    try {
        $val = Invoke-Expression $eval
        Write-Host ""
        Write-Host ("  " + (Format-MshipText "$expr =" "Muted") + "  " + (Format-MshipText "$val" "Mint" -Bold))
        if ($val -is [int] -or $val -is [long] -or ($val -is [double] -and [Math]::Floor($val) -eq $val -and [Math]::Abs($val) -lt 9007199254740991)) {
            $intVal = [long]$val
            $hex = "0x" + $intVal.ToString("X")
            $bin = "0b" + [Convert]::ToString($intVal, 2)
            Write-Host ("  " + (Format-MshipText "Hex " "Dim") + (Format-MshipText $hex "Gold") + "   " + (Format-MshipText "Bin " "Dim") + (Format-MshipText $bin "Sky"))
        }
        try { Set-Clipboard -Value "$val" } catch {}
        Write-Host ""
    } catch {
        Write-MshipLine "Calc error: $($_.Exception.Message)" -Level Error
    }
}

# ------------------------------------------------------------------------------
# 15. mship diff <fileA> <fileB> - Color-Coded Terminal File Diff
# ------------------------------------------------------------------------------
function Show-MshipDiff {
    param(
        [Parameter(Position = 0)][string]$FileA,
        [Parameter(Position = 1)][string]$FileB
    )

    if (-not $FileA -or -not $FileB -or -not (Test-Path -LiteralPath $FileA -PathType Leaf) -or -not (Test-Path -LiteralPath $FileB -PathType Leaf)) {
        Write-MshipLine "Usage: mship diff <fileA> <fileB>" -Level Warn
        return
    }

    $aPath = (Resolve-Path -LiteralPath $FileA).ProviderPath
    $bPath = (Resolve-Path -LiteralPath $FileB).ProviderPath
    $g = Get-MshipGlyphs

    Write-Host ""
    Write-Host ("  " + (Format-MshipText "$($g.Sparkle) DIFF" "Gold" -Bold) + "  " + (Format-MshipText (Split-Path -Leaf $aPath) "Coral") + "  ->  " + (Format-MshipText (Split-Path -Leaf $bPath) "Mint"))
    Write-Host ""

    $git = Get-Command git -ErrorAction SilentlyContinue
    if ($git) {
        $lines = & $git.Source diff --no-index --no-color -- $aPath $bPath 2>$null
        if (-not $lines -or $lines.Count -eq 0) {
            Write-MshipLine "Files are identical." -Level Ok
            Write-Host ""
            return
        }
        foreach ($ln in $lines) {
            if ($ln.StartsWith("+++") -or $ln.StartsWith("---")) {
                Write-Host ("  " + (Format-MshipText $ln "Muted"))
            } elseif ($ln.StartsWith("@@")) {
                Write-Host ("  " + (Format-MshipText $ln "Sky" -Bold))
            } elseif ($ln.StartsWith("+")) {
                Write-Host ("  " + (Format-MshipText $ln "Mint"))
            } elseif ($ln.StartsWith("-")) {
                Write-Host ("  " + (Format-MshipText $ln "Coral"))
            } else {
                Write-Host ("  " + (Format-MshipText $ln "Dim"))
            }
        }
        Write-Host ""
        return
    }

    # Pure PowerShell fallback if git is absent
    $aLines = @(Get-Content -LiteralPath $aPath)
    $bLines = @(Get-Content -LiteralPath $bPath)
    $diffs = @(Compare-Object -ReferenceObject $aLines -DifferenceObject $bLines)
    if ($diffs.Count -eq 0) {
        Write-MshipLine "Files are identical." -Level Ok
    } else {
        foreach ($d in $diffs) {
            if ($d.SideIndicator -eq "<=") {
                Write-Host ("  " + (Format-MshipText ("- " + $d.InputObject) "Coral"))
            } else {
                Write-Host ("  " + (Format-MshipText ("+ " + $d.InputObject) "Mint"))
            }
        }
    }
    Write-Host ""
}

# ------------------------------------------------------------------------------
# 16. mship shutdown / mship restart - Safe PC Power Controls (y/N Required)
# ------------------------------------------------------------------------------
function Invoke-MshipPowerAction {
    param(
        [Parameter(Mandatory)][ValidateSet("Shutdown", "Restart")][string]$Mode,
        [Parameter(Position = 0)][string]$Arg = ""
    )

    $g = Get-MshipGlyphs
    $machine = if ($env:COMPUTERNAME) { $env:COMPUTERNAME } else { "this PC" }
    $cleanArg = if ($Arg) { $Arg.Trim().ToLowerInvariant() } else { "" }

    if ($cleanArg -in @("cancel", "abort", "-a", "/a")) {
        $null = & shutdown.exe /a 2>&1
        if ($LASTEXITCODE -eq 0) {
            Write-MshipLine "Reactor sequence aborted - engines back online, staying in orbit!" -Level Ok
        } else {
            Write-MshipLine "All reactors nominal - no shutdown or restart sequence is currently active." -Level Info
        }
        return
    }

    $delay = 3
    if ($cleanArg -match '^\d+$') {
        $delay = [Math]::Max(0, [Math]::Min(86400, [int]$cleanArg))
    } elseif ($cleanArg) {
        $cmdName = if ($Mode -eq "Shutdown") { "shutdown" } else { "restart" }
        Write-MshipLine "Usage: mship $cmdName [delay-seconds | cancel]" -Level Warn
        return
    }

    $isShutdown = ($Mode -eq "Shutdown")
    $title      = if ($isShutdown) { "REACTOR POWER-DOWN SEQUENCE" } else { "REACTOR RE-IGNITION SEQUENCE" }
    $accent     = if ($isShutdown) { "Coral" } else { "Gold" }
    $brief      = if ($isShutdown) {
        "Preparing to power down the hull (shut down $machine) in ${delay}s. Secure any unsaved logs!"
    } else {
        "Preparing to cycle the core (restart $machine) in ${delay}s. Secure any unsaved logs!"
    }
    $promptMsg  = if ($isShutdown) {
        "  Confirm full reactor power-down (shut down $machine)? [y/N]"
    } else {
        "  Confirm reactor cycle (restart $machine)? [y/N]"
    }
    $cancelMsg  = if ($isShutdown) {
        "Power-down aborted - reactors humming, keeping $machine in orbit."
    } else {
        "Re-ignition aborted - keeping $machine steady in orbit."
    }
    $cmdHint    = if ($isShutdown) { "mship shutdown cancel" } else { "mship restart cancel" }

    Write-Host ""
    Write-Host ("  " + (Format-MshipText "$($g.Sparkle) $title" $accent -Bold) + "  " + (Format-MshipText $machine "Peach"))
    Write-Host ("  " + (Format-MshipText $brief "Fg"))
    Write-Host ""

    $reply = $null
    try {
        $reply = Read-Host $promptMsg
    } catch {
        Write-MshipLine $cancelMsg -Level Muted
        Write-Host ""
        return
    }

    if ($null -eq $reply -or ($reply.Trim().ToLowerInvariant() -notin @("y", "yes"))) {
        Write-MshipLine $cancelMsg -Level Info
        Write-Host ""
        return
    }

    $flag = if ($isShutdown) { "/s" } else { "/r" }
    $goMsg = if ($isShutdown) {
        "Spinning down reactors on $machine in ${delay}s... Safe dreams, pilot! (run '$cmdHint' to abort)"
    } else {
        "Cycling core on $machine in ${delay}s... See you back on the bridge! (run '$cmdHint' to abort)"
    }
    $note = if ($isShutdown) {
        "Mothership Omega: reactor power-down sequence initiated. Safe dreams, pilot!"
    } else {
        "Mothership Omega: reactor re-ignition sequence initiated. See you back on the bridge!"
    }
    Write-MshipLine $goMsg -Level Warn
    Write-Host ""
    & shutdown.exe $flag /t $delay /c $note
}

function Stop-MshipComputer {
    param(
        [Parameter(Position = 0)][string]$Option = ""
    )
    Invoke-MshipPowerAction -Mode "Shutdown" -Arg $Option
}

function Restart-MshipComputer {
    param(
        [Parameter(Position = 0)][string]$Option = ""
    )
    Invoke-MshipPowerAction -Mode "Restart" -Arg $Option
}

Set-Alias -Name "speedtest" -Value "Invoke-MshipSpeedTest" -Scope Global -Force
Set-Alias -Name "fetch"     -Value "Show-MshipFetch"       -Scope Global -Force
Set-Alias -Name "mping"     -Value "Invoke-MshipPing"      -Scope Global -Force
Set-Alias -Name "timer"     -Value "Start-MshipTimer"      -Scope Global -Force
Set-Alias -Name "weather"   -Value "Get-MshipWeather"      -Scope Global -Force
Set-Alias -Name "watch"     -Value "Start-MshipWatch"      -Scope Global -Force
Set-Alias -Name "qr"        -Value "New-MshipQr"           -Scope Global -Force
Set-Alias -Name "barcode"   -Value "New-MshipBarcode"      -Scope Global -Force
Set-Alias -Name "mimg"      -Value "Show-MshipImage"       -Scope Global -Force
Set-Alias -Name "mhash"     -Value "Get-MshipHash"         -Scope Global -Force
Set-Alias -Name "uuid"      -Value "New-MshipUuid"         -Scope Global -Force
Set-Alias -Name "genpass"   -Value "New-MshipPassword"     -Scope Global -Force
Set-Alias -Name "cheat"     -Value "Get-MshipCheat"        -Scope Global -Force
Set-Alias -Name "serve"     -Value "Start-MshipServe"      -Scope Global -Force
Set-Alias -Name "killport"  -Value "Stop-MshipPort"        -Scope Global -Force
Set-Alias -Name "mjson"     -Value "Format-MshipJson"      -Scope Global -Force
Set-Alias -Name "mclip"     -Value "Invoke-MshipClip"      -Scope Global -Force
Set-Alias -Name "calc"      -Value "Invoke-MshipCalc"      -Scope Global -Force
Set-Alias -Name "mdiff"     -Value "Show-MshipDiff"        -Scope Global -Force

Export-ModuleMember -Function @(
    "Invoke-MshipSpeedTest",
    "Show-MshipFetch",
    "Invoke-MshipPing",
    "Start-MshipTimer",
    "Get-MshipWeather",
    "Start-MshipWatch",
    "New-MshipQr",
    "New-MshipBarcode",
    "Show-MshipImage",
    "Get-MshipHash",
    "New-MshipUuid",
    "New-MshipPassword",
    "Get-MshipCheat",
    "Start-MshipServe",
    "Stop-MshipPort",
    "Format-MshipJson",
    "Invoke-MshipClip",
    "Invoke-MshipCalc",
    "Show-MshipDiff",
    "Stop-MshipComputer",
    "Restart-MshipComputer"
) -Alias @(
    "speedtest", "fetch", "mping", "timer", "weather", "watch",
    "qr", "barcode", "mimg", "mhash", "uuid", "genpass", "cheat",
    "serve", "killport", "mjson", "mclip", "calc", "mdiff"
)
