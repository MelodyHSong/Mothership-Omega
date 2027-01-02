# ==============================================================================
# Author: MelodyHSong
# Language: PowerShell (5.1 & 7+ compatible)
# File Name: modules/bridge-fun/bridge-fun.psm1
# Description: Cozy space-bridge animations & playful terminal commands:
#              warp, rain/starfall, banner, roll, flip, pet, signal, and bye.
# ==============================================================================

# ------------------------------------------------------------------------------
# 1. mship warp [sector] — Hyperspace Star-Streak Jump Animation
# ------------------------------------------------------------------------------
function Invoke-MshipWarp {
    param(
        [Parameter(Position = 0, ValueFromRemainingArguments = $true)][string[]]$SectorParts
    )

    $sectors = @(
        "Cassiopeia-7 (Bioluminescent Nebula)",
        "Vela Nursery (Starlight Drift)",
        "Paper Saucer Waystation Omega",
        "Sakura Ring — Outer Orbit",
        "Lyra Relay — Quiet Channel",
        "Kepler-442b Observation Deck",
        "Andromeda Edge — Deep Tea Break"
    )
    $dest = if ($SectorParts -and $SectorParts.Count -gt 0) { ($SectorParts -join " ").Trim() } else { $sectors[(Get-Random -Minimum 0 -Maximum $sectors.Count)] }

    $esc = [string][char]27
    $sp4 = [string][char]0x2726
    $sp4o = [string][char]0x2727
    $dot = [string][char]0x00B7
    $dash = [string][char]0x2500
    $heavy = [string][char]0x2501

    $isInteractive = $true
    try { if ([Console]::IsOutputRedirected) { $isInteractive = $false } } catch { $isInteractive = $false }

    if (-not $isInteractive) {
        Write-Host ""
        Write-MshipLine "Warp complete -> $dest" -Level Ok
        Write-Host ""
        return
    }

    $rows = 7
    $cols = 54
    $rng = [System.Random]::new()
    $stars = @()
    for ($i = 0; $i -lt 18; $i++) {
        $stars += [PSCustomObject]@{ R = $rng.Next(0, $rows); C = $rng.Next(2, $cols - 2); Col = @("Sky", "Gold", "Lavender", "Mint")[$rng.Next(0, 4)] }
    }

    try {
        [Console]::Write("$esc[?25l")
        Write-Host ""
        $first = $true

        for ($step = 0; $step -lt 18; $step++) {
            $streak = if ($step -lt 4) { 1 } elseif ($step -lt 8) { 3 } elseif ($step -lt 14) { 7 } else { 2 }
            $speed  = if ($step -lt 4) { 1 } elseif ($step -lt 13) { 4 } else { 2 }
            $glyph  = if ($step -lt 4) { $dot } elseif ($step -lt 8) { $dash } elseif ($step -lt 14) { $heavy } else { $sp4o }

            $grid = @()
            for ($r = 0; $r -lt $rows; $r++) { $grid += (" " * $cols) }

            foreach ($st in $stars) {
                $st.C = ($st.C - $speed)
                if ($st.C -lt 1) {
                    $st.C = $cols - 2
                    $st.R = $rng.Next(0, $rows)
                }
            }

            $sb = New-Object System.Text.StringBuilder
            if (-not $first) { [void]$sb.Append("$esc[$($rows)A") }
            $first = $false

            for ($r = 0; $r -lt $rows; $r++) {
                $rowStars = @($stars | Where-Object { $_.R -eq $r } | Sort-Object C)
                $lineSb = New-Object System.Text.StringBuilder
                $cursor = 0
                foreach ($st in $rowStars) {
                    $startC = [Math]::Max($cursor, $st.C)
                    if ($startC -ge $cols) { continue }
                    if ($startC -gt $cursor) { [void]$lineSb.Append(" " * ($startC - $cursor)) }
                    $len = [Math]::Min($streak, $cols - $startC)
                    $seg = ($glyph * $len)
                    if ($step -ge 7 -and $step -le 13 -and $len -ge 2) {
                        $seg = $sp4 + ($glyph * ($len - 1))
                    }
                    [void]$lineSb.Append((Format-MshipText $seg $st.Col))
                    $cursor = $startC + $len
                }
                if ($r -eq 3 -and $step -ge 6 -and $step -le 13) {
                    $badge = "  " + (Format-MshipText "$sp4 WARP ENGAGED $sp4" "Gold" -Bold)
                    [void]$sb.Append("`r" + (" " * 16) + $badge + "$esc[K`n")
                } else {
                    [void]$sb.Append("`r  " + $lineSb.ToString() + "$esc[K`n")
                }
            }
            [Console]::Write($sb.ToString())
            Start-Sleep -Milliseconds 55
        }

        # Settle cleanly on sector arrival card
        $arrival = @(
            "",
            ("  " + (Format-MshipText "$sp4 WARP COMPLETE" "Mint" -Bold) + "  " + (Format-MshipText $sp4o "Gold")),
            ("  " + (Format-MshipText "Sector   " "Muted") + (Format-MshipText $dest "Peach" -Bold)),
            ("  " + (Format-MshipText "Orbit    " "Muted") + (Format-MshipText "Stable  $dot  Clear skies ahead" "Sky")),
            "", "", ""
        )
        $sbEnd = New-Object System.Text.StringBuilder
        [void]$sbEnd.Append("$esc[$($rows)A")
        for ($r = 0; $r -lt $rows; $r++) {
            [void]$sbEnd.Append("`r" + $arrival[$r] + "$esc[K`n")
        }
        [Console]::Write($sbEnd.ToString())
    } finally {
        [Console]::Write("$esc[?25h")
    }
}

# ------------------------------------------------------------------------------
# 2. mship rain / mship starfall — Bioluminescent Cosmic Rain Screensaver
# ------------------------------------------------------------------------------
function Start-MshipStarfall {
    param(
        [int]$DurationSeconds = 0
    )

    $isInteractive = $true
    try { if ([Console]::IsOutputRedirected -or [Console]::IsInputRedirected) { $isInteractive = $false } } catch { $isInteractive = $false }
    if (-not $isInteractive) {
        Write-MshipLine "Starfall requires an interactive terminal." -Level Muted
        return
    }

    $esc = [string][char]27
    $glyphs = @(
        [string][char]0x2726, [string][char]0x2727, [string][char]0x2606,
        [string][char]0x03A9, [string][char]0x00F8, [string][char]0x00B7,
        "0", "1", "*", "+"
    )

    $w = 72; $h = 18
    try {
        $w = [Math]::Max(36, [Math]::Min(120, [Console]::WindowWidth - 2))
        $h = [Math]::Max(10, [Math]::Min(30, [Console]::WindowHeight - 4))
    } catch {}

    $rng = [System.Random]::new()
    $colCount = [int]($w / 2)
    $drops = New-Object int[] $colCount
    $speeds = New-Object int[] $colCount
    for ($i = 0; $i -lt $colCount; $i++) {
        $drops[$i] = -$rng.Next(0, $h)
        $speeds[$i] = $rng.Next(1, 3)
    }

    $endAt = if ($DurationSeconds -gt 0) { (Get-Date).AddSeconds($DurationSeconds) } else { [DateTime]::MaxValue }

    try {
        [Console]::Write("$esc[?25l")
        Clear-Host
        while ((Get-Date) -lt $endAt) {
            if ([Console]::KeyAvailable) {
                $null = [Console]::ReadKey($true)
                break
            }

            $sb = New-Object System.Text.StringBuilder
            [void]$sb.Append("$esc[H")
            [void]$sb.Append("  " + (Format-MshipText "COSMIC STARFALL" "Gold" -Bold) + "  " + (Format-MshipText "(press any key to return to bridge)" "Dim") + "$esc[K`n")

            for ($r = 0; $r -lt $h; $r++) {
                $line = New-Object System.Text.StringBuilder
                [void]$line.Append("  ")
                for ($c = 0; $c -lt $colCount; $c++) {
                    $dist = $drops[$c] - $r
                    if ($dist -eq 0) {
                        $ch = $glyphs[$rng.Next(0, $glyphs.Count)]
                        [void]$line.Append((Format-MshipText "$ch " "Gold" -Bold))
                    } elseif ($dist -eq 1 -or $dist -eq 2) {
                        $ch = $glyphs[$rng.Next(0, $glyphs.Count)]
                        [void]$line.Append((Format-MshipText "$ch " "Mint"))
                    } elseif ($dist -ge 3 -and $dist -le 5) {
                        $ch = $glyphs[$rng.Next(0, $glyphs.Count)]
                        [void]$line.Append((Format-MshipText "$ch " "Sky"))
                    } elseif ($dist -eq 6) {
                        [void]$line.Append((Format-MshipText ([string][char]0x00B7 + " ") "Dim"))
                    } else {
                        [void]$line.Append("  ")
                    }
                }
                [void]$sb.Append($line.ToString() + "$esc[K`n")
            }

            for ($c = 0; $c -lt $colCount; $c++) {
                $drops[$c] += $speeds[$c]
                if (($drops[$c] - 7) -gt $h) {
                    $drops[$c] = -$rng.Next(1, 8)
                    $speeds[$c] = $rng.Next(1, 3)
                }
            }

            [Console]::Write($sb.ToString())
            Start-Sleep -Milliseconds 75
        }
        Clear-Host
    } finally {
        [Console]::Write("$esc[?25h")
    }
}

# ------------------------------------------------------------------------------
# 3. mship banner <text> [-Copy] — Crisp 5-Row Block-Letter ASCII Banner
# ------------------------------------------------------------------------------
function Show-MshipBanner {
    param(
        [Parameter(Position = 0, ValueFromRemainingArguments = $true)][string[]]$TextParts,
        [switch]$Copy
    )

    $raw = if ($TextParts -and $TextParts.Count -gt 0) { ($TextParts -join " ").Trim() } else { "MOTHERSHIP" }
    $upper = $raw.ToUpperInvariant()

    $font = @{
        'A' = @(' ▄▀▄ ','█   █','█████','█   █','█   █')
        'B' = @('████ ','█   █','████ ','█   █','████ ')
        'C' = @(' ████','█    ','█    ','█    ',' ████')
        'D' = @('████ ','█   █','█   █','█   █','████ ')
        'E' = @('█████','█    ','████ ','█    ','█████')
        'F' = @('█████','█    ','████ ','█    ','█    ')
        'G' = @(' ████','█    ','█  ██','█   █',' ████')
        'H' = @('█   █','█   █','█████','█   █','█   █')
        'I' = @('█████','  █  ','  █  ','  █  ','█████')
        'J' = @('█████','   █ ','   █ ','█  █ ',' ██  ')
        'K' = @('█   █','█  █ ','███  ','█  █ ','█   █')
        'L' = @('█    ','█    ','█    ','█    ','█████')
        'M' = @('█   █','██ ██','█ █ █','█   █','█   █')
        'N' = @('█   █','██  █','█ █ █','█  ██','█   █')
        'O' = @(' ███ ','█   █','█   █','█   █',' ███ ')
        'P' = @('████ ','█   █','████ ','█    ','█    ')
        'Q' = @(' ███ ','█   █','█   █','█  ██',' ████')
        'R' = @('████ ','█   █','████ ','█  █ ','█   █')
        'S' = @(' ████','█    ',' ███ ','    █','████ ')
        'T' = @('█████','  █  ','  █  ','  █  ','  █  ')
        'U' = @('█   █','█   █','█   █','█   █',' ███ ')
        'V' = @('█   █','█   █','█   █',' █ █ ','  █  ')
        'W' = @('█   █','█   █','█ █ █','██ ██','█   █')
        'X' = @('█   █',' █ █ ','  █  ',' █ █ ','█   █')
        'Y' = @('█   █',' █ █ ','  █  ','  █  ','  █  ')
        'Z' = @('█████','   █ ','  █  ',' █   ','█████')
        '0' = @(' ███ ','█  ██','█ █ █','██  █',' ███ ')
        '1' = @('  █  ',' ██  ','  █  ','  █  ','█████')
        '2' = @('████ ','    █',' ███ ','█    ','█████')
        '3' = @('████ ','    █',' ███ ','    █','████ ')
        '4' = @('█   █','█   █','█████','    █','    █')
        '5' = @('█████','█    ','████ ','    █','████ ')
        '6' = @(' ████','█    ','████ ','█   █',' ███ ')
        '7' = @('█████','   █ ','  █  ',' █   ',' █   ')
        '8' = @(' ███ ','█   █',' ███ ','█   █',' ███ ')
        '9' = @(' ███ ','█   █',' ████','    █','████ ')
        '!' = @('  █  ','  █  ','  █  ','     ','  █  ')
        '?' = @(' ███ ','    █','  ██ ','     ','  █  ')
        '-' = @('     ','     ','█████','     ','     ')
        '.' = @('     ','     ','     ','     ','  █  ')
        ' ' = @('   ','   ','   ','   ','   ')
    }

    # Build with runtime block glyph to stay pure-ASCII safe on PS 5.1
    $blk = [string][char]0x2588
    $top = [string][char]0x2580
    $bot = [string][char]0x2584
    $lines = @("", "", "", "", "")
    foreach ($ch in $upper.ToCharArray()) {
        $key = [string]$ch
        if ($ch -eq [char]0x00D8 -or $ch -eq [char]0x00F8) { $key = "O" }
        $pat = if ($font.ContainsKey($key)) { $font[$key] } else { $font[" "] }
        for ($r = 0; $r -lt 5; $r++) {
            $lines[$r] += $pat[$r] + " "
        }
    }

    $rowColors = @("Gold", "Peach", "Mint", "Sky", "Lavender")
    Write-Host ""
    for ($r = 0; $r -lt 5; $r++) {
        Write-Host ("  " + (Format-MshipText $lines[$r] $rowColors[$r] -Bold))
    }
    Write-Host ""

    if ($Copy) {
        try { Set-Clipboard -Value ($lines -join [Environment]::NewLine) } catch {}
        Write-MshipLine "Banner copied to clipboard." -Level Ok
    }
}

# ------------------------------------------------------------------------------
# 4. mship roll [2d20] & mship flip — Dice Roller & Animated Coin Flip
# ------------------------------------------------------------------------------
function Invoke-MshipRoll {
    param(
        [Parameter(Position = 0)][string]$Spec = "1d20"
    )

    $s = $Spec.Trim().ToLowerInvariant()
    if ($s -match '^(\d*)d(\d+)([+-]\d+)?$') {
        $count = if ($Matches[1]) { [Math]::Max(1, [Math]::Min(50, [int]$Matches[1])) } else { 1 }
        $sides = [Math]::Max(2, [Math]::Min(1000, [int]$Matches[2]))
        $mod   = if ($Matches[3]) { [int]$Matches[3] } else { 0 }
    } elseif ($s -match '^\d+$') {
        $count = 1
        $sides = [Math]::Max(2, [Math]::Min(1000, [int]$s))
        $mod   = 0
    } else {
        Write-MshipLine "Usage: mship roll [NdM+K]   (examples: mship roll d20, mship roll 2d6+3, mship roll 4d8)" -Level Warn
        return
    }

    $rolls = @()
    $sum = 0
    for ($i = 0; $i -lt $count; $i++) {
        $v = Get-Random -Minimum 1 -Maximum ($sides + 1)
        $rolls += $v
        $sum += $v
    }
    $total = $sum + $mod
    $g = Get-MshipGlyphs
    $rollList = ($rolls | ForEach-Object {
        if ($_ -eq $sides) { Format-MshipText "[$_]" "Mint" -Bold }
        elseif ($_ -eq 1)  { Format-MshipText "[$_]" "Coral" -Bold }
        else               { Format-MshipText "[$_]" "Sky" }
    }) -join " "

    $callout = ""
    if ($count -eq 1 -and $sides -eq 20 -and $rolls[0] -eq 20) {
        $callout = "  " + (Format-MshipText "$($g.Sparkle) NATURAL 20! CRITICAL!" "Mint" -Bold)
    } elseif ($count -eq 1 -and $sides -eq 20 -and $rolls[0] -eq 1) {
        $callout = "  " + (Format-MshipText "NAT 1... cosmic turbulence!" "Coral" -Bold)
    }

    $modStr = if ($mod -gt 0) { " + $mod" } elseif ($mod -lt 0) { " - $([Math]::Abs($mod))" } else { "" }
    Write-Host ""
    Write-Host ("  " + (Format-MshipText "$($g.Sparkle) ROLL ${count}d${sides}${modStr}" "Gold" -Bold) + "   $rollList   " + (Format-MshipText "= $total" "Peach" -Bold) + $callout)
    Write-Host ""
}

function Invoke-MshipFlip {
    $g = Get-MshipGlyphs
    $esc = [string][char]27
    $isInteractive = $true
    try { if ([Console]::IsOutputRedirected) { $isInteractive = $false } } catch { $isInteractive = $false }

    $frames = @("( o )", "( | )", "( * )", "( | )", "( o )", "( | )", "( * )")
    if ($isInteractive) {
        Write-Host ""
        foreach ($f in $frames) {
            [Console]::Write("`r  " + (Format-MshipText "Flipping coin " "Muted") + (Format-MshipText $f "Gold" -Bold) + "$esc[K")
            Start-Sleep -Milliseconds 70
        }
    }

    $isHeads = (Get-Random -Minimum 0 -Maximum 2) -eq 0
    $face = if ($isHeads) { "HEADS" } else { "TAILS" }
    $col  = if ($isHeads) { "Mint" } else { "Lavender" }
    if ($isInteractive) {
        [Console]::Write("`r  " + (Format-MshipText "$($g.Sparkle) COIN LANDED ON " "Muted") + (Format-MshipText $face $col -Bold) + "$esc[K`n`n")
    } else {
        Write-Host "  $face"
    }
}

# ------------------------------------------------------------------------------
# 5. mship pet [boop|feed|dance|sleep] — Animated Paper Saucer Desk Companion
# ------------------------------------------------------------------------------
function Invoke-MshipPet {
    param(
        [Parameter(Position = 0)][string]$Action = ""
    )

    $act = if ($Action) { $Action.Trim().ToLowerInvariant() } else { "hi" }
    $sp4 = [string][char]0x2726
    $sp4o = [string][char]0x2727
    $heart = [string][char]0x2665
    $note = [string][char]0x266A

    $moods = @{
        "boop"  = @{ Face = "( > w < )"; Msg = "Beep-boop! Hull sensors ticklish! $sp4"; Col = "Peach" }
        "feed"  = @{ Face = "( ^ o ^ )"; Msg = "Nom nom... starlight snacks refueled thrusters to 100%! $heart"; Col = "Mint" }
        "dance" = @{ Face = "~( ^ - ^ )~"; Msg = "$note Zero-gravity saucer wiggle engaged! $note"; Col = "Lavender" }
        "sleep" = @{ Face = "( - _ - ) zzZ"; Msg = "Entering cozy low-power orbit... wake me for coffee."; Col = "Sky" }
        "hi"    = @{ Face = "( ^ _ ^ )"; Msg = "Paper Saucer reporting for duty! Try: boop, feed, dance, sleep"; Col = "Gold" }
    }
    $m = if ($moods.ContainsKey($act)) { $moods[$act] } else { $moods["hi"] }

    $esc = [string][char]27
    $isInteractive = $true
    try { if ([Console]::IsOutputRedirected) { $isInteractive = $false } } catch { $isInteractive = $false }

    $steps = if ($act -eq "dance") { @(0, 3, 6, 3, 0, 2) } elseif ($act -eq "boop") { @(2, 4, 1, 3, 2) } else { @(1, 2, 3, 2) }

    if ($isInteractive) {
        try {
            [Console]::Write("$esc[?25l")
            Write-Host ""
            $first = $true
            for ($i = 0; $i -lt $steps.Count; $i++) {
                $pad = " " * (2 + $steps[$i])
                $sp = if (($i % 2) -eq 0) { $sp4 } else { $sp4o }
                $l1 = "$pad   .---.   $sp"
                $l2 = "$pad _/ $($m.Face) \_"
                $l3 = "$pad'-(---------)-'"
                $sb = New-Object System.Text.StringBuilder
                if (-not $first) { [void]$sb.Append("$esc[4A") }
                $first = $false
                [void]$sb.Append("`r" + (Format-MshipText $l1 "Gold" -Bold) + "$esc[K`n")
                [void]$sb.Append("`r" + (Format-MshipText $l2 $m.Col -Bold) + "$esc[K`n")
                [void]$sb.Append("`r" + (Format-MshipText $l3 "Lavender") + "$esc[K`n")
                [void]$sb.Append("`r  " + (Format-MshipText $m.Msg "Fg") + "$esc[K`n")
                [Console]::Write($sb.ToString())
                Start-Sleep -Milliseconds 130
            }
            Write-Host ""
        } finally {
            [Console]::Write("$esc[?25h")
        }
    } else {
        Write-Host "  $($m.Face)  $($m.Msg)"
    }
}

# ------------------------------------------------------------------------------
# 6. mship signal — Cozy Cosmic Transmission / Fortune Card
# ------------------------------------------------------------------------------
function Show-MshipSignal {
    $g = Get-MshipGlyphs
    $transmissions = @(
        "Drink water, unclench your jaw, and commit your working branch.",
        "Every big ship started as a single blinking cursor in the dark.",
        "Deep-space telemetry confirms: your build will pass on the next try.",
        "A cozy workspace makes even thorny bugs feel smaller.",
        "Reminder from Orbital Control: save your files before refactoring.",
        "Somewhere out past Cassiopeia, a tiny saucer is rooting for you.",
        "The best shortcut is the one you don't have to look up twice.",
        "Pause for 30 seconds and look away from the monitor. Your eyes are precious.",
        "Small clean commits travel faster than giant risky monoliths.",
        "Signal strength: 100%. Creativity reserves: replenished."
    )
    $msg = $transmissions[(Get-Random -Minimum 0 -Maximum $transmissions.Count)]
    $freq = "{0:0.0} MHz" -f (142.0 + (Get-Random -Minimum 1 -Maximum 95) / 10.0)

    Write-Host ""
    Write-Host ("  " + (Format-MshipText "$($g.Sparkle) INCOMING TRANSMISSION" "Gold" -Bold) + "  " + (Format-MshipText "[$freq]" "Dim"))
    Write-Host ("  " + (Format-MshipText "`"$msg`"" "Peach"))
    Write-Host ""
}

# ------------------------------------------------------------------------------
# 7. mship bye / mship goodbye — Animated Saucer Departure & Full Shutdown
# ------------------------------------------------------------------------------
function Invoke-MshipBye {
    param(
        [switch]$NoKill
    )

    $esc    = [string][char]27
    $sp4    = [string][char]0x2726
    $sp4o   = [string][char]0x2727
    $moon   = [string][char]0x263E
    $dot    = [string][char]0x00B7
    $boxTL  = [string][char]0x2554
    $boxH   = [string][char]0x2550
    $boxTR  = [string][char]0x2557
    $boxV   = [string][char]0x2551
    $boxBL  = [string][char]0x255A
    $boxBR  = [string][char]0x255D

    $pilot = if ($env:USERNAME) { $env:USERNAME } else { "Pilot" }
    $inner = " $moon  SEE YOU IN ORBIT, $pilot!  $sp4 "
    $bar   = $boxH * $inner.Length
    $bTop  = "$boxTL$bar$boxTR"
    $bMid  = "$boxV$inner$boxV"
    $bBot  = "$boxBL$bar$boxBR"

    $isInteractive = $true
    try { if ([Console]::IsOutputRedirected) { $isInteractive = $false } } catch { $isInteractive = $false }

    if ($isInteractive) {
        $stageH = 8
        $stageW = 48
        $draw = {
            param([string[]]$Lines, [bool]$Up)
            $sb = New-Object System.Text.StringBuilder
            if ($Up) { [void]$sb.Append("$esc[$($stageH)A") }
            for ($i = 0; $i -lt $stageH; $i++) {
                $ln = if ($i -lt $Lines.Count) { $Lines[$i] } else { "" }
                [void]$sb.Append("`r$ln$esc[K`n")
            }
            [Console]::Write($sb.ToString())
        }

        try {
            [Console]::Write("$esc[?25l")
            Write-Host ""
            $first = $true

            # Act 1: Cozy wave before liftoff
            $waveFrames = @(
                @{ Sp = $sp4;  Msg = "Powering down bridge systems..." },
                @{ Sp = $sp4o; Msg = "Stowing star charts & docking bays..." },
                @{ Sp = $sp4;  Msg = "Safe travels, $pilot! ( ^ _ ^ )/" },
                @{ Sp = $sp4o; Msg = "Safe travels, $pilot! ( ^ _ ^ )/" }
            )
            foreach ($wf in $waveFrames) {
                $frame = @(
                    "",
                    ("            " + (Format-MshipText "  .---.  " "Gold" -Bold)),
                    ("            " + (Format-MshipText "_/$($wf.Sp) $($wf.Sp) $($wf.Sp)\_" "Peach" -Bold)),
                    ("            " + (Format-MshipText "'-(---)-'" "Lavender" -Bold)),
                    ("            " + (Format-MshipText "  /   \  " "Mint")),
                    "",
                    ("  " + (Format-MshipText "$($wf.Sp) $($wf.Msg)" "Sky")),
                    ""
                )
                & $draw $frame (-not $first)
                $first = $false
                Start-Sleep -Milliseconds 210
            }

            # Act 2: Saucer lifts off and zooms into orbit leaving stardust
            for ($c = 12; $c -le $stageW; $c += 4) {
                $pad = " " * $c
                $trailPad = " " * [Math]::Max(2, $c - 5)
                $trail = $trailPad + (Format-MshipText "$dot $sp4o $sp4 " "Dim")
                $rowOffset = if ($c -gt 28) { 0 } else { 1 }
                $d1 = if (($c + 9) -le $stageW) { "$pad  .---.  " } else { "" }
                $d2 = if (($c + 9) -le $stageW) { "_/$sp4 $sp4o $sp4\_" } else { "" }
                $d3 = if (($c + 9) -le $stageW) { "$pad'-(---)-'" } else { "" }

                $frame = @("", "", "", "", "", "", "", "")
                $frame[$rowOffset]     = Format-MshipText $d1 "Gold" -Bold
                $frame[$rowOffset + 1] = if ($d2) { $trail + (Format-MshipText $d2 "Peach" -Bold) } else { $trail }
                $frame[$rowOffset + 2] = Format-MshipText $d3 "Lavender"
                $frame[6] = "  " + (Format-MshipText "$sp4 Goodbye, $pilot! Closing M$(([char]0x00F8))thership $(([char]0x03A9))..." "Gold")
                & $draw $frame $true
                Start-Sleep -Milliseconds 55
            }

            # Act 3: Final goodbye badge
            $endFrame = @(
                "",
                ("  " + (Format-MshipText $bTop "Sky" -Bold)),
                ("  " + (Format-MshipText $bMid "Gold" -Bold)),
                ("  " + (Format-MshipText $bBot "Sky" -Bold)),
                ("  " + (Format-MshipText "  Paper Saucer Softworks -- Bridge offline." "Muted")),
                "", "", ""
            )
            & $draw $endFrame $true
            Start-Sleep -Milliseconds 420
        } finally {
            [Console]::Write("$esc[?25h")
        }
    } else {
        Write-Host ""
        Write-Host "  $bTop"
        Write-Host "  $bMid"
        Write-Host "  $bBot"
        Write-Host ""
    }

    if ($NoKill) { return }

    # Graceful full shutdown of Møthership Ω Command Deck & all child/worker processes
    $root = Get-MshipRoot
    $instExe = Join-Path $root "MothershipCommandDeck.exe"
    $relExe  = Join-Path $root "src\Mothership.App\bin\Release\net10.0-windows10.0.19041.0\MothershipCommandDeck.exe"
    $dbgExe  = Join-Path $root "src\Mothership.App\bin\Debug\net10.0-windows10.0.19041.0\MothershipCommandDeck.exe"
    $exe = if (Test-Path -LiteralPath $instExe) { $instExe } elseif (Test-Path -LiteralPath $relExe) { $relExe } elseif (Test-Path -LiteralPath $dbgExe) { $dbgExe } else { $null }

    if ($exe) {
        try {
            Start-Process -FilePath $exe -ArgumentList "--exit" -WindowStyle Hidden -ErrorAction SilentlyContinue
            Start-Sleep -Milliseconds 700
        } catch {}
    }

    # Safety cleanup if any MothershipCommandDeck process is still alive
    try {
        $procs = Get-Process -Name "MothershipCommandDeck" -ErrorAction SilentlyContinue
        if ($procs) {
            $procs | Stop-Process -Force -ErrorAction SilentlyContinue
        }
    } catch {}

    # Exit the current terminal shell cleanly too if launched inside Mothership
    if ($env:MSHIP_IN_DECK -eq "1") {
        exit 0
    }
}

Set-Alias -Name "warp"     -Value "Invoke-MshipWarp"   -Scope Global -Force
Set-Alias -Name "rain"     -Value "Start-MshipStarfall"-Scope Global -Force
Set-Alias -Name "starfall" -Value "Start-MshipStarfall"-Scope Global -Force
Set-Alias -Name "banner"   -Value "Show-MshipBanner"   -Scope Global -Force
Set-Alias -Name "roll"     -Value "Invoke-MshipRoll"   -Scope Global -Force
Set-Alias -Name "flip"     -Value "Invoke-MshipFlip"   -Scope Global -Force
Set-Alias -Name "pet"      -Value "Invoke-MshipPet"    -Scope Global -Force
Set-Alias -Name "signal"   -Value "Show-MshipSignal"   -Scope Global -Force
Set-Alias -Name "bye"      -Value "Invoke-MshipBye"    -Scope Global -Force
Set-Alias -Name "goodbye"  -Value "Invoke-MshipBye"    -Scope Global -Force

Export-ModuleMember -Function @(
    "Invoke-MshipWarp",
    "Start-MshipStarfall",
    "Show-MshipBanner",
    "Invoke-MshipRoll",
    "Invoke-MshipFlip",
    "Invoke-MshipPet",
    "Show-MshipSignal",
    "Invoke-MshipBye"
) -Alias @(
    "warp", "rain", "starfall", "banner", "roll", "flip", "pet", "signal", "bye", "goodbye"
)
