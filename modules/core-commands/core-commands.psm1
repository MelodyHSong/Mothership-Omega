# ==============================================================================
# Author: MelodyHSong
# Language: PowerShell (5.1 & 7+ compatible)
# File Name: modules/core-commands/core-commands.psm1
# Description: Built-in mship / mothership CLI for managing Møthership Ω.
# ==============================================================================

function Show-MshipHelp {
    $g = Get-MshipGlyphs
    $brand = Format-MshipText "$($g.Omega) >_" "Gold" -Bold
    $title = Format-MshipText $g.BrandTitle "Fg" -Bold
    $star  = Format-MshipText $g.Star "Gold"
    $inDeck = ($env:MSHIP_IN_DECK -eq "1")

    Write-Host ""
    Write-Host "  $brand  $title  $star   $(Format-MshipText '(Click any highlighted command or link!)' 'Muted')"
    Write-Host ""

    $coreRows = @(
        @("mship status",                   "mship status",     "Show the cute Paper Saucer HUD"),
        @("mship bye  (or goodbye)",        "",                 "Animated saucer farewell & shut down M$(([char]0x00F8))thership completely"),
        @("mship shutdown / mship restart", "",                 "Shut down or restart PC (requires y/N; supports cancel)"),
        @("mship warp / rain / pet / signal","mship warp",      "Hyperspace jump, starfall rain, saucer pet & signal"),
        @("mship banner / roll / flip",     "mship roll 1d20",  "ASCII block banner, dice roller (2d20) & coin flip"),
        @("mship speedtest / mship fetch",  "mship fetch",      "Orbital link speed test & space system summary card"),
        @("mship qr / barcode / img",       "",                 "Show crisp QR/Barcode/Image in terminal & save PNG"),
        @("mship serve / killport",         "",                 "Instant local HTTP dev server & kill port holder"),
        @("mship json / diff / calc / clip","",                 "Pretty JSON, file diff, calculator & clipboard save"),
        @("mship ping / timer / weather",   "mship weather",    "Sparkline ping radar, countdown timer & forecast"),
        @("mship watch / hash / uuid / pass","",                "Auto-rerun watch, SHA-256/MD5 check, UUID & password"),
        @("mship cheat <topic>",            "",                 "Instant terminal dev cheatsheet (git, ffmpeg, tar...)"),
        @("mship modules",                  "mship modules",    "List discovered PowerShell & Python modules"),
        @("mship doctor",                   "mship doctor",     "Run environment & toolchain telemetry check"),
        @("mship reload",                   "mship reload",     "Hot-reload config, prompt, theme, and modules"),
        @("mship hud [saucer|copilot|...]", "mship hud saucer", "Switch greeting: saucer, copilot, sakura, minimal, off"),
        @("mship prompt [single|two-line]", "mship prompt",     "Switch prompt layout and save to config.json"),
        @("mship theme [preset]",           "mship theme list", "Switch warm-cosmic theme preset"),
        @("mship launch",                   "mship launch",     "Interactive Universal Tool Launchpad"),
        @("mship new-module <slug> [--py]", "",                 "Scaffold a drop-in PowerShell or Python module"),
        @("mship config [edit]",            "mship config",     "Show or open config.json"),
        @("mship root",                     "mship root",       "Jump to the $($g.BrandTitle) home folder"),
        @("mship version",                  "mship version",    "Display version and runtime info")
    )

    if (-not $inDeck) {
        $coreRows = @(,@("mship deck  (or gui)", "mship deck", "Open the $($g.BrandTitle) Command Deck")) + $coreRows
    }

    foreach ($row in $coreRows) {
        $rawLabel = $row[0]
        $pad = " " * [Math]::Max(1, 33 - $rawLabel.Length)
        $runCmd = $row[1]
        $cmd  = if ($runCmd) { (Format-MshipAction -Text $rawLabel -Command $runCmd -Color "Peach") + $pad } else { (Format-MshipText $rawLabel "Peach") + $pad }
        $desc = Format-MshipText $row[2] "Fg"
        Write-Host "  $cmd $desc"
    }

    if ($inDeck) {
        Write-Host ""
        $bays = @(
            (Format-MshipBayAction -Text "[$($g.Star) Forge]"      -Bay "forge"     -Color "Mint"),
            (Format-MshipBayAction -Text "[$($g.Note) Audio]"      -Bay "audio"     -Color "Lavender"),
            (Format-MshipBayAction -Text "[$($g.Diamond) Journal]" -Bay "journal"   -Color "Sky"),
            (Format-MshipBayAction -Text "[Snooper]"               -Bay "snooper"   -Color "Peach"),
            (Format-MshipBayAction -Text "[Sweeper]"               -Bay "sweeper"   -Color "Gold"),
            (Format-MshipBayAction -Text "[Jiggler]"               -Bay "jiggler"   -Color "Mint"),
            (Format-MshipBayAction -Text "[Inspector]"             -Bay "inspector" -Color "Mint"),
            (Format-MshipBayAction -Text "[Snapshot]"              -Bay "capture"   -Color "Gold"),
            (Format-MshipBayAction -Text "[Alchemy]"               -Bay "alchemy"   -Color "Mint"),
            (Format-MshipBayAction -Text "[Prism]"                 -Bay "prism"     -Color "Lavender"),
            (Format-MshipBayAction -Text "[Glyphs]"                -Bay "glyphs"    -Color "Gold"),
            (Format-MshipBayAction -Text "[Routines]"              -Bay "routines"  -Color "Mint"),
            (Format-MshipBayAction -Text "[Purge]"                 -Bay "purge"     -Color "Coral"),
            (Format-MshipBayAction -Text "[Lexicon]"               -Bay "lexicon"   -Color "Sky"),
            (Format-MshipBayAction -Text "[Clipboard]"             -Bay "clipboard" -Color "Sky"),
            (Format-MshipBayAction -Text "[Settings]"              -Bay "settings"  -Color "Muted")
        ) -join "  "
        Write-Host ("  " + (Format-MshipText "$($g.Sparkle) Bays  " "Gold" -Bold) + $bays)
    }

    Write-Host ""
    Write-Host ("  " + (Format-MshipText "$($g.Star) Everyday Utility Bays" "Gold" -Bold))

    $utilLinks = @(
        (Format-MshipAction -Text "ports"      -Command "ports"      -Color "Sky"),
        (Format-MshipAction -Text "path-list"  -Command "path-list"  -Color "Sky"),
        (Format-MshipAction -Text "sizes"      -Command "sizes"      -Color "Sky"),
        (Format-MshipAction -Text "myip"       -Command "myip"       -Color "Sky"),
        (Format-MshipAction -Text "open-here"  -Command "open-here"  -Color "Sky"),
        (Format-MshipAction -Text "clip-path"  -Command "clip-path"  -Color "Sky")
    ) -join (Format-MshipText ", " "Dim")

    $projLinks = @(
        (Format-MshipAction -Text "dock list"  -Command "dock list"  -Color "Peach"),
        (Format-MshipAction -Text "dock help"  -Command "dock help"  -Color "Peach")
    ) -join (Format-MshipText ", " "Dim")

    $gitLinks = @(
        (Format-MshipAction -Text "gs"         -Command "gs"         -Color "Mint"),
        (Format-MshipAction -Text "gl"         -Command "gl"         -Color "Mint"),
        (Format-MshipAction -Text "vinfo"      -Command "vinfo"      -Color "Gold")
    ) -join (Format-MshipText ", " "Dim")

    Write-Host ("  {0} {1}" -f (Format-MshipText ("Utilities".PadRight(11)) "Muted"), $utilLinks)
    Write-Host ("  {0} {1}" -f (Format-MshipText ("Projects".PadRight(11))  "Muted"), $projLinks)
    Write-Host ("  {0} {1}" -f (Format-MshipText ("Git & Py".PadRight(11))  "Muted"), $gitLinks)

    Write-Host ""
    $studioLinks = @(
        (Format-MshipLink -Text "papersaucer.com"        -Url "https://papersaucer.com"          -Color "Gold"),
        (Format-MshipLink -Text "melodyhsong.com"        -Url "https://melodyhsong.com"          -Color "Lavender"),
        (Format-MshipLink -Text "github.com/melodyhsong" -Url "https://github.com/melodyhsong"   -Color "Sky")
    ) -join (Format-MshipText "  $($g.Dot)  " "Dim")
    Write-Host "  $(Format-MshipText $g.Sakura 'Gold') $studioLinks"
    Write-Host ""
}

function Show-MshipModules {
    $g = Get-MshipGlyphs
    $mods = @(Get-MshipLoadedModules)

    Write-Host ""
    Write-Host ("  " + (Format-MshipText "$($g.Star) Loaded Modules ($($mods.Count))" "Gold" -Bold))
    Write-Host ""

    if ($mods.Count -eq 0) {
        Write-MshipLine "No modules found in ./modules." -Level Muted
        Write-Host ""
        return
    }

    foreach ($m in $mods) {
        $rtTag = if ($m.runtime -eq "python") {
            Format-MshipText "[PY]" "Sky"
        } else {
            Format-MshipText "[PS]" "Lavender"
        }

        $statusMark = if ($m.status -eq "loaded") {
            Format-MshipText $g.Check "Mint"
        } elseif ($m.status -eq "disabled") {
            Format-MshipText $g.Dot "Muted"
        } else {
            Format-MshipText $g.Cross "Coral"
        }

        $slugLabel = Format-MshipText ($m.slug.PadRight(18)) "Peach"
        $cmds = ""
        if ($m.commands -and $m.commands.Count -gt 0) {
            $cmdLinks = @($m.commands | ForEach-Object {
                Format-MshipAction -Text ([string]$_) -Command ([string]$_) -Color "Sky"
            })
            $cmds = (Format-MshipText "(" "Dim") + ($cmdLinks -join (Format-MshipText ", " "Dim")) + (Format-MshipText ")" "Dim")
        }

        Write-Host "  $statusMark $rtTag $slugLabel $cmds"
        if ($m.description) {
            Write-Host ("        " + (Format-MshipText $m.description "Dim"))
        }
        if ($m.status -like "error:*") {
            Write-Host ("        " + (Format-MshipText $m.status "Coral"))
        }
    }
    Write-Host ""
}

function Start-MshipDeckGui {
    param(
        [string[]]$DeckArgs = @()
    )

    $root = Get-MshipRoot
    $instExe = Join-Path $root "MothershipCommandDeck.exe"
    $relExe  = Join-Path $root "src\Mothership.App\bin\Release\net10.0-windows10.0.19041.0\MothershipCommandDeck.exe"
    $dbgExe  = Join-Path $root "src\Mothership.App\bin\Debug\net10.0-windows10.0.19041.0\MothershipCommandDeck.exe"
    $exe = if (Test-Path -LiteralPath $instExe) { $instExe } elseif (Test-Path -LiteralPath $relExe) { $relExe } elseif (Test-Path -LiteralPath $dbgExe) { $dbgExe } else { $null }

    if (-not $exe) {
        Write-MshipLine "Command Deck binary not found yet. Run '.\build.bat' in $root first." -Level Warn
        return
    }

    if ($DeckArgs -and $DeckArgs.Count -gt 0) {
        Start-Process -FilePath $exe -ArgumentList $DeckArgs -WorkingDirectory $root
    } else {
        Start-Process -FilePath $exe -WorkingDirectory $root
    }
    Write-MshipLine "Launched M$(([char]0x00F8))thership $(([char]0x03A9)) Command Deck." -Level Ok
}

function New-MshipModuleScaffold {
    param(
        [Parameter(Mandatory)][string]$Slug,
        [switch]$Python
    )

    $cleanSlug = ($Slug.Trim().ToLowerInvariant() -replace '[^a-z0-9\-_]', '-')
    if (-not $cleanSlug) {
        Write-MshipLine "Please provide a valid ASCII module name (e.g. 'git-tools')." -Level Error
        return
    }

    $root = Get-MshipRoot
    $targetDir = Join-Path (Join-Path $root "modules") $cleanSlug

    if (Test-Path -LiteralPath $targetDir) {
        Write-MshipLine "Module '$cleanSlug' already exists at: $targetDir" -Level Warn
        return
    }

    New-Item -ItemType Directory -Path $targetDir -Force | Out-Null
    $utf8NoBom = New-Object System.Text.UTF8Encoding($false)

    if ($Python) {
        $entryFile = ($cleanSlug -replace '-', '_') + ".py"
        $manifest = [ordered]@{
            name        = $cleanSlug
            version     = "0.1.0"
            runtime     = "python"
            entry       = $entryFile
            command     = $cleanSlug
            aliases     = @()
            enabled     = $true
            description = "Custom Python module for Mothership."
        } | ConvertTo-Json -Depth 4

        $pyTemplate = @"
#!/usr/bin/env python3
"""Drop-in Python module '$cleanSlug' for Møthership Ω."""

import sys


def main(argv=None):
    args = argv if argv is not None else sys.argv[1:]
    print(f"☆ [{cleanSlug_placeholder}] Ready! Args: {args}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
"@ -replace '\{cleanSlug_placeholder\}', $cleanSlug

        [System.IO.File]::WriteAllText((Join-Path $targetDir "module.json"), $manifest + [Environment]::NewLine, $utf8NoBom)
        [System.IO.File]::WriteAllText((Join-Path $targetDir $entryFile), $pyTemplate + [Environment]::NewLine, $utf8NoBom)
        Write-MshipLine "Created Python module '$cleanSlug' in modules\$cleanSlug\" -Level Ok
    } else {
        $entryFile = "$cleanSlug.psm1"
        $fnName = "Invoke-" + (($cleanSlug -split '[-_]' | ForEach-Object {
            if ($_.Length -gt 0) { $_.Substring(0, 1).ToUpperInvariant() + $_.Substring(1) }
        }) -join '')

        $manifest = [ordered]@{
            name        = $cleanSlug
            version     = "0.1.0"
            runtime     = "powershell"
            entry       = $entryFile
            enabled     = $true
            description = "Custom PowerShell module for Mothership."
            commands    = @($cleanSlug)
        } | ConvertTo-Json -Depth 4

        $psTemplate = @"
# Drop-in PowerShell module '$cleanSlug' for Mothership

function $fnName {
    param([Parameter(ValueFromRemainingArguments = `$true)][object[]]`$Args)
    Write-MshipLine "[$cleanSlug] Ready! Args: `$(`$Args -join ' ')" -Level Info
}

Set-Alias -Name '$cleanSlug' -Value '$fnName' -Scope Global -Force
Export-ModuleMember -Function '$fnName' -Alias '$cleanSlug'
"@

        [System.IO.File]::WriteAllText((Join-Path $targetDir "module.json"), $manifest + [Environment]::NewLine, $utf8NoBom)
        [System.IO.File]::WriteAllText((Join-Path $targetDir $entryFile), $psTemplate + [Environment]::NewLine, $utf8NoBom)
        Write-MshipLine "Created PowerShell module '$cleanSlug' in modules\$cleanSlug\" -Level Ok
    }

    Reload-Mothership
}

function Show-MshipHelloAnimation {
    param(
        [string]$Message = "Hello World!"
    )

    if (-not $Message -or -not $Message.Trim()) {
        $Message = "Hello World!"
    }

    $esc     = [string][char]27
    $star4   = [string][char]0x2726   # ✦
    $star4o  = [string][char]0x2727   # ✧
    $starSh  = [string][char]0x2730   # ✰
    $dotMid  = [string][char]0x00B7   # ·
    $oSlashU = [string][char]0x00D8   # Ø
    $omegaU  = [string][char]0x03A9   # Ω
    $shade1  = [string][char]0x2591   # ░
    $shade2  = [string][char]0x2592   # ▒
    $boxTL   = [string][char]0x2554   # ╔
    $boxH    = [string][char]0x2550   # ═
    $boxTR   = [string][char]0x2557   # ╗
    $boxV    = [string][char]0x2551   # ║
    $boxBL   = [string][char]0x255A   # ╚
    $boxBR   = [string][char]0x255D   # ╝

    $innerText = " $star4 M$($oSlashU)THERSHIP $omegaU   "
    $barH      = $boxH * $innerText.Length
    $boxTop    = "$boxTL$barH$boxTR"
    $boxMid    = "$boxV$innerText$boxV"
    $boxBot    = "$boxBL$barH$boxBR"

    $isInteractive = $true
    try {
        if ([Console]::IsOutputRedirected) { $isInteractive = $false }
    } catch {
        $isInteractive = $false
    }

    if (-not $isInteractive) {
        Write-Host ""
        Write-Host "  $Message"
        Write-Host ""
        Write-Host "  $boxTop"
        Write-Host "  $boxMid"
        Write-Host "  $boxBot"
        Write-Host "  Made with $starSh by Paper Saucer Softworks"
        Write-Host ""
        return
    }

    $stageHeight = 9
    $stageWidth  = 46
    $centerCol   = 14

    $renderStage = {
        param([string[]]$FrameLines, [bool]$MoveUp)
        $sb = New-Object System.Text.StringBuilder
        if ($MoveUp) {
            [void]$sb.Append("$esc[$($stageHeight)A")
        }
        for ($i = 0; $i -lt $stageHeight; $i++) {
            $ln = if ($i -lt $FrameLines.Count) { $FrameLines[$i] } else { "" }
            [void]$sb.Append("`r$ln$esc[K`n")
        }
        [Console]::Write($sb.ToString())
    }

    $makeSaucer = {
        param([int]$Col, [int]$Tick, [bool]$WithTrail)
        $dome = "  .---.  "
        $l1 = if (($Tick % 3) -eq 0) { $star4 } else { $star4o }
        $l2 = if (($Tick % 3) -eq 1) { $star4 } else { $star4o }
        $l3 = if (($Tick % 3) -eq 2) { $star4 } else { $dotMid }
        $body = "_/$l1 $l2 $l3\_"
        $rim  = "'-(---)-'"

        $trail = ""
        if ($WithTrail -and $Col -ge 5) {
            $tPad = " " * ($Col - 4)
            $tGlyph = if (($Tick % 2) -eq 0) { "$star4o $dotMid " } else { "$dotMid $star4o " }
            $trail = $tPad + (Format-MshipText $tGlyph "Dim")
        }

        $sliceText = {
            param([string]$Txt, [int]$Offset)
            if ($Offset -lt 0) {
                $cut = -$Offset
                if ($cut -ge $Txt.Length) { return "" }
                return $Txt.Substring($cut)
            }
            $space = " " * $Offset
            $full = $space + $Txt
            if ($full.Length -gt $stageWidth) { return $full.Substring(0, $stageWidth) }
            return $full
        }

        $s1 = & $sliceText $dome $Col
        $s2 = & $sliceText $body $Col
        $s3 = & $sliceText $rim  $Col

        $line1 = Format-MshipText $s1 "Sky"
        $line2 = if ($trail -and $Col -lt ($stageWidth - 2)) {
            $visBody = if (($Col + $body.Length) -gt $stageWidth) { $body.Substring(0, [Math]::Max(0, $stageWidth - $Col)) } else { $body }
            $trail + (Format-MshipText $visBody "Gold" -Bold)
        } else {
            Format-MshipText $s2 "Gold" -Bold
        }
        $line3 = Format-MshipText $s3 "Lavender"
        return @($line1, $line2, $line3)
    }

    try {
        [Console]::Write("$esc[?25l")
        Write-Host ""

        $first = $true
        $tick  = 0

        # Act 1: Cute saucer flies in from the left and settles at center
        for ($c = -6; $c -le $centerCol; $c += 2) {
            $tick++
            $sc = & $makeSaucer $c $tick $true
            $starLine = if (($tick % 2) -eq 0) {
                "    " + (Format-MshipText $star4o "Dim") + "                " + (Format-MshipText $dotMid "Dim") + "             " + (Format-MshipText $star4 "Dim")
            } else {
                "    " + (Format-MshipText $dotMid "Dim") + "                " + (Format-MshipText $star4o "Dim") + "             " + (Format-MshipText $dotMid "Dim")
            }
            $frame = @($starLine, $sc[0], $sc[1], $sc[2], "", "", "", "", "")
            & $renderStage $frame (-not $first)
            $first = $false
            Start-Sleep -Milliseconds 50
        }

        # Act 2: Tractor beam powers on & beams down "Hello World!"
        $beamSteps = @(1, 2, 3)
        foreach ($depth in $beamSteps) {
            $tick++
            $sc = & $makeSaucer $centerCol $tick $false
            $pad = " " * $centerCol
            $b1 = if ($depth -ge 1) { "$pad  " + (Format-MshipText "/$($shade1 * 3)\" "Mint") } else { "" }
            $b2 = if ($depth -ge 2) { "$pad "  + (Format-MshipText "/$($shade1 * 5)\" "Sky") } else { "" }
            $b3 = if ($depth -ge 3) { "$pad"   + (Format-MshipText "/$($shade2 * 7)\" "Mint") } else { "" }
            $frame = @("", $sc[0], $sc[1], $sc[2], $b1, $b2, $b3, "", "")
            & $renderStage $frame $true
            Start-Sleep -Milliseconds 75
        }

        $msgPadCol = [Math]::Max(2, $centerCol + 4 - [int]([Math]::Floor($Message.Length / 2.0)))
        $msgPad = " " * $msgPadCol

        for ($len = 1; $len -le $Message.Length; $len++) {
            $tick++
            $sc = & $makeSaucer $centerCol $tick $false
            $pad = " " * $centerCol
            $spL = if (($tick % 2) -eq 0) { $star4 } else { $star4o }
            $spR = if (($tick % 2) -eq 0) { $star4o } else { $star4 }
            $b1 = "$pad  " + (Format-MshipText "/$($shade1 * 3)\" "Mint")
            $b2 = "$pad "  + (Format-MshipText "/$($shade1)$spL$($shade1)$spR$($shade1)\" "Sky")
            $b3 = "$pad"   + (Format-MshipText "/$($shade1 * 7)\" "Mint")

            $partial = $Message.Substring(0, $len)
            $cursorSpark = if ($len -lt $Message.Length) { Format-MshipText $star4 "Gold" } else { "" }
            $msgLine = "$msgPad" + (Format-MshipText $partial "Peach" -Bold) + $cursorSpark

            $frame = @("", $sc[0], $sc[1], $sc[2], $b1, $b2, $b3, $msgLine, "")
            & $renderStage $frame $true
            Start-Sleep -Milliseconds 60
        }

        # Celebratory sparkle hover with full beamed message
        for ($h = 0; $h -lt 4; $h++) {
            $tick++
            $sc = & $makeSaucer $centerCol $tick $false
            $pad = " " * $centerCol
            $sp = if (($h % 2) -eq 0) { $star4 } else { $star4o }
            $b1 = "$pad  " + (Format-MshipText "/$($shade1 * 3)\" "Mint")
            $b2 = "$pad "  + (Format-MshipText "/$($shade1 * 5)\" "Sky")
            $msgLine = "$msgPad" + (Format-MshipText "$sp " "Gold") + (Format-MshipText $Message "Peach" -Bold) + (Format-MshipText " $sp" "Gold")
            $frame = @("", $sc[0], $sc[1], $sc[2], $b1, $b2, "", $msgLine, "")
            & $renderStage $frame $true
            Start-Sleep -Milliseconds 110
        }

        # Act 3: Tractor beam retracts & saucer zips off to the right
        $finalMsgLine = "  " + (Format-MshipText $star4 "Gold") + " " + (Format-MshipText $Message "Peach" -Bold)
        for ($c = $centerCol + 2; $c -le $stageWidth + 2; $c += 3) {
            $tick++
            $sc = & $makeSaucer $c $tick $true
            $frame = @("", $sc[0], $sc[1], $sc[2], "", "", "", $finalMsgLine, "")
            & $renderStage $frame $true
            Start-Sleep -Milliseconds 48
        }

        # Act 4: Clean final reveal of Møthership Ω badge & Paper Saucer Softworks signature
        $styledTop = "  " + (Format-MshipText $boxTop "Sky" -Bold)
        $styledMid = "  " + (Format-MshipText $boxV "Sky" -Bold) +
                     (Format-MshipText " $star4 " "Gold" -Bold) +
                     (Format-MshipText "M$($oSlashU)THERSHIP " "Fg" -Bold) +
                     (Format-MshipText "$omegaU" "Gold" -Bold) +
                     "   " +
                     (Format-MshipText $boxV "Sky" -Bold)
        $styledBot = "  " + (Format-MshipText $boxBot "Sky" -Bold)
        $madeWith  = "  " + (Format-MshipText "Made with " "Muted") +
                     (Format-MshipText $starSh "Gold" -Bold) +
                     (Format-MshipText " by " "Muted") +
                     (Format-MshipLink -Text "Paper Saucer Softworks" -Url "https://papersaucer.com" -Color "Peach")

        $finalFrame = @(
            "",
            $finalMsgLine,
            "",
            $styledTop,
            $styledMid,
            $styledBot,
            $madeWith,
            "",
            ""
        )
        & $renderStage $finalFrame $true
    } finally {
        [Console]::Write("$esc[?25h")
    }
}

function Invoke-MshipCli {
    param(
        [Parameter(Position = 0)][string]$Subcommand = "help",
        [Parameter(ValueFromRemainingArguments = $true)][object[]]$Rest
    )

    $cmd = if ($Subcommand) { $Subcommand.ToLowerInvariant() } else { "help" }

    switch ($cmd) {
        "help"    { Show-MshipHelp }
        "-h"      { Show-MshipHelp }
        "--help"  { Show-MshipHelp }
        "modules" { Show-MshipModules }
        "mods"    { Show-MshipModules }
        "status"  { Show-MshipHud }
        "hello"   {
            $customMsg = if ($Rest -and $Rest.Count -gt 0) { ($Rest -join " ") } else { "Hello World!" }
            Show-MshipHelloAnimation -Message $customMsg
        }
        "speedtest" { Invoke-MshipSpeedTest @Rest }
        "fetch"     { Show-MshipFetch }
        "ping"      { Invoke-MshipPing @Rest }
        "timer"     { Start-MshipTimer @Rest }
        "weather"   { Get-MshipWeather @Rest }
        "watch"     { Start-MshipWatch @Rest }
        "qr" {
            $qrText = ""; $qrSave = ""; $qrNoSave = $false; $qrAscii = $false
            for ($i = 0; $i -lt $Rest.Count; $i++) {
                $tok = [string]$Rest[$i]
                if ($tok -in @("-NoSave", "--no-save")) { $qrNoSave = $true }
                elseif ($tok -in @("-Ascii", "--ascii")) { $qrAscii = $true }
                elseif (($tok -in @("-Save", "-File", "--save", "--out")) -and ($i + 1) -lt $Rest.Count) { $i++; $qrSave = [string]$Rest[$i] }
                elseif (-not $qrText) { $qrText = $tok }
                elseif (-not $qrSave) { $qrSave = $tok }
            }
            New-MshipQr -Text $qrText -Save $qrSave -NoSave:$qrNoSave -Ascii:$qrAscii
        }
        "barcode" {
            $bcText = ""; $bcFmt = "128"; $bcSave = ""; $bcNoSave = $false; $bcAscii = $false
            for ($i = 0; $i -lt $Rest.Count; $i++) {
                $tok = [string]$Rest[$i]
                if ($tok -in @("-NoSave", "--no-save")) { $bcNoSave = $true }
                elseif ($tok -in @("-Ascii", "--ascii")) { $bcAscii = $true }
                elseif (($tok -in @("-Format", "--format")) -and ($i + 1) -lt $Rest.Count) { $i++; $bcFmt = [string]$Rest[$i] }
                elseif (($tok -in @("-Save", "-File", "--save", "--out")) -and ($i + 1) -lt $Rest.Count) { $i++; $bcSave = [string]$Rest[$i] }
                elseif (-not $bcText) { $bcText = $tok }
                elseif ($tok -in @("128", "39")) { $bcFmt = $tok }
                elseif (-not $bcSave) { $bcSave = $tok }
            }
            New-MshipBarcode -Text $bcText -Format $bcFmt -Save $bcSave -NoSave:$bcNoSave -Ascii:$bcAscii
        }
        "img"       { Show-MshipImage @Rest }
        "hash"      { Get-MshipHash @Rest }
        "uuid"      { New-MshipUuid @Rest }
        "pass"      { New-MshipPassword @Rest }
        "cheat"     { Get-MshipCheat @Rest }
        "serve"     { Start-MshipServe @Rest }
        "killport"  { Stop-MshipPort @Rest }
        "json"      { Format-MshipJson @Rest }
        "clip"      { Invoke-MshipClip @Rest }
        "calc"      { Invoke-MshipCalc @Rest }
        "diff"      { Show-MshipDiff @Rest }
        "warp"      { Invoke-MshipWarp @Rest }
        "rain"      { Start-MshipStarfall @Rest }
        "starfall"  { Start-MshipStarfall @Rest }
        "banner"    {
            $copyFlag = $false
            $parts = @()
            foreach ($tok in $Rest) {
                if ([string]$tok -in @("-Copy", "--copy")) { $copyFlag = $true }
                else { $parts += [string]$tok }
            }
            Show-MshipBanner -TextParts $parts -Copy:$copyFlag
        }
        "roll"      { Invoke-MshipRoll @Rest }
        "flip"      { Invoke-MshipFlip }
        "pet"       { Invoke-MshipPet @Rest }
        "signal"    { Show-MshipSignal }
        "bye"       { Invoke-MshipBye @Rest }
        "goodbye"   { Invoke-MshipBye @Rest }
        "shutdown"  { Stop-MshipComputer @Rest }
        "poweroff"  { Stop-MshipComputer @Rest }
        "restart"   { Restart-MshipComputer @Rest }
        "reboot"    { Restart-MshipComputer @Rest }
        "reload"  { Reload-Mothership }
        "deck"      { Start-MshipDeckGui -DeckArgs @($Rest | ForEach-Object { [string]$_ }) }
        "gui"       { Start-MshipDeckGui -DeckArgs @($Rest | ForEach-Object { [string]$_ }) }
        "notes"     { Start-MshipDeckGui -DeckArgs @("--notes") }
        "journal"   { Start-MshipDeckGui -DeckArgs @("--journal") }
        "snooper"   { Start-MshipDeckGui -DeckArgs @("--snooper") }
        "visor"     { Start-MshipDeckGui -DeckArgs @("--visor") }
        "sweeper"   { Start-MshipDeckGui -DeckArgs @("--sweeper") }
        "audio"     { Start-MshipDeckGui -DeckArgs @("--audio") }
        "jiggler"   { Start-MshipDeckGui -DeckArgs @("--jiggler") }
        "purge"     { Start-MshipDeckGui -DeckArgs @("--purge") }
        "delete"    { Start-MshipDeckGui -DeckArgs @("--purge") }
        "net-clean" { Start-MshipDeckGui -DeckArgs @("--net-clean") }
        "ports-ui"  { Start-MshipDeckGui -DeckArgs @("--ports") }
        "capture"   { Start-MshipDeckGui -DeckArgs @("--capture") }
        "snapshot"  { Start-MshipDeckGui -DeckArgs @("--capture") }
        "alchemy"   { Start-MshipDeckGui -DeckArgs @("--alchemy") }
        "prism"     { Start-MshipDeckGui -DeckArgs @("--prism") }
        "cipher"    { Start-MshipDeckGui -DeckArgs @("--prism") }
        "glyphs"    { Start-MshipDeckGui -DeckArgs @("--glyphs") }
        "charmap"   { Start-MshipDeckGui -DeckArgs @("--glyphs") }
        "kaomoji"   { Start-MshipDeckGui -DeckArgs @("--glyphs") }
        "color"     { Start-MshipDeckGui -DeckArgs @("--color") }
        "eyedropper"{ Start-MshipDeckGui -DeckArgs @("--eyedropper") }
        "routines"  { Start-MshipDeckGui -DeckArgs @("--routines") }
        "scenes"    { Start-MshipDeckGui -DeckArgs @("--routines") }
        "translate" { Start-MshipDeckGui -DeckArgs @("--translator") }
        "translator"{ Start-MshipDeckGui -DeckArgs @("--translator") }
        "lexicon"   { Start-MshipDeckGui -DeckArgs @("--lexicon") }
        "viewer"    {
            if ($Rest -and $Rest.Count -gt 0) {
                $targetPath = [string]$Rest[0]
                try { $targetPath = (Resolve-Path -LiteralPath $targetPath -ErrorAction Stop).Path } catch {}
                Start-MshipDeckGui -DeckArgs @("--viewer", $targetPath)
            } else {
                Start-MshipDeckGui -DeckArgs @("--viewer")
            }
        }
        "inspector" {
            if ($Rest -and $Rest.Count -gt 0) {
                $targetPath = [string]$Rest[0]
                try { $targetPath = (Resolve-Path -LiteralPath $targetPath -ErrorAction Stop).Path } catch {}
                Start-MshipDeckGui -DeckArgs @("--inspector", $targetPath)
            } else {
                Start-MshipDeckGui -DeckArgs @("--inspector")
            }
        }
        "settings"  { Start-MshipDeckGui -DeckArgs @("--settings") }
        "forge"     { Start-MshipDeckGui -DeckArgs @("--forge") }
        "clipboard" { Start-MshipDeckGui -DeckArgs @("--clipboard") }
        "overlay"   { Start-MshipDeckGui }
        "startup" {
            $root = Get-MshipRoot
            $setupPy = Join-Path $root "setup_integration.py"
            $py = Get-Command python -ErrorAction SilentlyContinue
            $sub = if ($Rest -and $Rest.Count -gt 0) { ([string]$Rest[0]).ToLowerInvariant() } else { "status" }
            $cfg = Get-MshipActiveConfig

            if ($sub -eq "on") {
                $cfg.startup.enabled = $true
                Save-MshipConfig -Config $cfg
                if ($py) { & $py.Source $setupPy --sync-startup }
            } elseif ($sub -eq "off") {
                $cfg.startup.enabled = $false
                Save-MshipConfig -Config $cfg
                if ($py) { & $py.Source $setupPy --sync-startup }
            } else {
                Write-MshipLine "Startup enabled: $($cfg.startup.enabled) (overlay=$($cfg.startup.launch_overlay), deck=$($cfg.startup.launch_deck), terminal=$($cfg.startup.launch_terminal))" -Level Info
                Write-MshipLine "Use 'mship startup on', 'mship startup off', or configure in 'mship deck'." -Level Muted
            }
        }
        "launch"  {
            if (Get-Command run-tool -ErrorAction SilentlyContinue) {
                if ($Rest -and $Rest.Count -gt 0) {
                    $extra = if ($Rest.Count -gt 1) { $Rest[1..($Rest.Count - 1)] } else { @() }
                    run-tool ([string]$Rest[0]) @extra
                } else {
                    run-tool
                }
            } else {
                Write-MshipLine "Universal Tools module is not loaded." -Level Warn
            }
        }
        "theme" {
            $themes = @(Get-MshipThemes)
            if (-not $Rest -or $Rest.Count -eq 0) {
                $menuItems = @()
                foreach ($t in $themes) {
                    $tag = if ($t.Active) { "ACTIVE" } else { "THEME" }
                    $menuItems += [PSCustomObject]@{
                        Label  = "$($t.Label) ($($t.Name))"
                        Detail = $t.Description
                        Tag    = $tag
                        Value  = $t.Name
                    }
                }
                $chosen = Show-MshipMenu -Title "Select Warm Cosmic Theme" -Items $menuItems
                if ($chosen) {
                    $null = Set-MshipTheme -Name $chosen -SyncTerminal
                }
            } else {
                $arg = ([string]$Rest[0]).ToLowerInvariant()
                if ($arg -eq "list") {
                    Write-Host ""
                    foreach ($t in $themes) {
                        $mark = if ($t.Active) { Format-MshipText ([string][char]0x2606) "Gold" } else { " " }
                        Write-Host ("  {0} {1}  {2}" -f $mark, (Format-MshipText ($t.Name.PadRight(20)) "Peach" -Bold), (Format-MshipText $t.Description "Muted"))
                    }
                    Write-Host ""
                } else {
                    $null = Set-MshipTheme -Name $arg -SyncTerminal
                }
            }
        }
        "hud" {
            $mode = if ($Rest -and $Rest.Count -gt 0) { ([string]$Rest[0]).ToLowerInvariant() } else { "" }
            $cfg = Get-MshipActiveConfig
            if ($mode -in @("saucer", "copilot", "sakura", "minimal", "hud")) {
                $normalized = if ($mode -eq "hud") { "saucer" } else { $mode }
                $cfg.shell.show_greeting = $true
                $cfg.shell.greeting_style = $normalized
                Save-MshipConfig -Config $cfg
                Write-MshipLine "Startup greeting set to '$normalized'." -Level Ok
                Show-MshipHud -Style $normalized
            } elseif ($mode -eq "off") {
                $cfg.shell.show_greeting = $false
                Save-MshipConfig -Config $cfg
                Write-MshipLine "Startup greeting disabled." -Level Ok
            } else {
                Show-MshipHud
            }
        }
        "prompt" {
            $mode = if ($Rest -and $Rest.Count -gt 0) { ([string]$Rest[0]).ToLowerInvariant() } else { "" }
            $cfg = Get-MshipActiveConfig
            if ($mode -in @("single", "two-line")) {
                $cfg.prompt.layout = $mode
                Save-MshipConfig -Config $cfg
                Reload-Mothership
                Write-MshipLine "Prompt layout set to '$mode'." -Level Ok
            } else {
                Write-MshipLine "Current prompt layout: '$($cfg.prompt.layout)'. Use 'mship prompt single' or 'mship prompt two-line'." -Level Info
            }
        }
        "new-module" {
            $slug = $null
            $isPy = $false
            foreach ($arg in $Rest) {
                $s = [string]$arg
                if ($s -in @("--python", "--py", "-python", "-py")) {
                    $isPy = $true
                } elseif (-not $slug) {
                    $slug = $s
                }
            }
            if (-not $slug) {
                Write-MshipLine "Usage: mship new-module <slug> [--python]" -Level Warn
                return
            }
            New-MshipModuleScaffold -Slug $slug -Python:$isPy
        }
        "config" {
            $root = Get-MshipRoot
            $cfgPath = Join-Path $root "config.json"
            $action = if ($Rest -and $Rest.Count -gt 0) { ([string]$Rest[0]).ToLowerInvariant() } else { "show" }
            if ($action -eq "edit") {
                if (Get-Command code -ErrorAction SilentlyContinue) {
                    & code $cfgPath
                } else {
                    Start-Process notepad.exe -ArgumentList "`"$cfgPath`""
                }
                Write-MshipLine "Opened $cfgPath" -Level Ok
            } else {
                Write-Host ""
                Write-MshipLine "Config: $cfgPath" -Level Info
                Write-Host (Get-Content -LiteralPath $cfgPath -Raw)
            }
        }
        "doctor" {
            if (Get-Command mship-doctor -ErrorAction SilentlyContinue) {
                & mship-doctor @Rest
            } else {
                Write-MshipLine "Doctor module is not loaded. Run 'mship modules' to check status." -Level Warn
            }
        }
        "root" {
            $root = Get-MshipRoot
            Set-Location -LiteralPath $root
            Write-MshipLine "Docked at $root" -Level Ok
        }
        "version" {
            $g = Get-MshipGlyphs
            $cfg = Get-MshipActiveConfig
            $ver = if ($cfg -and $cfg.version) { $cfg.version } else { "1.0.0" }
            Write-MshipLine "$($g.BrandTitle) v$ver  $($g.Dot)  PowerShell $($PSVersionTable.PSVersion)" -Level Info
        }
        default {
            Write-MshipLine "Unknown command '$Subcommand'. Run 'mship help' to see available commands." -Level Warn
        }
    }
}

Set-Alias -Name "mship" -Value "Invoke-MshipCli" -Scope Global -Force
Set-Alias -Name "mothership" -Value "Invoke-MshipCli" -Scope Global -Force

Export-ModuleMember -Function @(
    "Invoke-MshipCli",
    "Show-MshipHelp",
    "Show-MshipHelloAnimation",
    "Show-MshipModules",
    "Start-MshipDeckGui",
    "New-MshipModuleScaffold"
) -Alias @("mship", "mothership")
