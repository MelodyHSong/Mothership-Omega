# ==============================================================================
# Author: MelodyHSong
# Language: PowerShell (5.1 & 7+ compatible)
# File Name: core/Theme.ps1
# Description: Warm cosmic minimalist glyphs, 4 switchable theme presets,
#              24-bit ANSI helpers, PSReadLine styling, & compact Workspace HUD.
# ==============================================================================

$script:MshipGlyphs = [ordered]@{
    Omega       = [string][char]0x03A9       # Ω
    SlashedO    = [string][char]0x00F8       # ø
    CapSlashedO = [string][char]0x00D8       # Ø
    Star        = [string][char]0x2606       # ☆
    Sparkle     = [string][char]0x2726       # ✦
    Sakura      = [string][char]0x273F       # ✿
    Diamond     = [string][char]0x2756       # ❖
    Branch      = [string][char]0x2387       # ⎇
    Note        = [string][char]0x266B       # ♫
    Moon        = [string][char]0x263E       # ☾
    Dot         = [string][char]0x2022       # •
    Bullet      = [string][char]0x25CF       # ●
    Check       = [string][char]0x2713       # ✓
    Cross       = [string][char]0x2717       # ✗
    Arrow       = [string][char]0x2192       # →
    BarFull     = [string][char]0x2588       # █
    BarLight    = [string][char]0x2591       # ░
    BoxTL       = [string][char]0x256D       # ╭
    BoxTR       = [string][char]0x256E       # ╮
    BoxBL       = [string][char]0x2570       # ╰
    BoxBR       = [string][char]0x256F       # ╯
    BoxH        = [string][char]0x2500       # ─
    BoxV        = [string][char]0x2502       # │
    Emblem      = ([string][char]0x03A9) + " >_"
    BrandTitle  = "M" + ([string][char]0x00F8) + "thership " + ([string][char]0x03A9)
}

$script:MshipThemes = [ordered]@{
    warm_cosmic = [ordered]@{
        label       = "Warm Cosmic"
        description = "Deep obsidian-plum with celestial gold, soft apricot, & pastel mint"
        colors      = [ordered]@{
            Fg       = @(236, 230, 223)  # #ECE6DF
            Muted    = @(142, 134, 158)  # #8E869E
            Dim      = @(98,  91,  114)  # #625B72
            Gold     = @(243, 210, 133)  # #F3D285
            Peach    = @(245, 184, 149)  # #F5B895
            Mint     = @(152, 226, 198)  # #98E2C6
            Lavender = @(196, 181, 253)  # #C4B5FD
            Coral    = @(242, 139, 130)  # #F28B82
            Sky      = @(165, 216, 255)  # #A5D8FF
        }
    }
    nebula_peach = [ordered]@{
        label       = "Nebula Peach"
        description = "Cozy dusk cocoa with sunset coral-peach, cream gold, & warm sage"
        colors      = [ordered]@{
            Fg       = @(245, 235, 228)  # #F5EBE4
            Muted    = @(163, 142, 148)  # #A38E94
            Dim      = @(114, 96,  102)  # #726066
            Gold     = @(250, 214, 146)  # #FAD692
            Peach    = @(255, 173, 143)  # #FFAD8F
            Mint     = @(168, 224, 186)  # #A8E0BA
            Lavender = @(238, 179, 215)  # #EEB3D7
            Coral    = @(245, 126, 130)  # #F57E82
            Sky      = @(184, 218, 255)  # #B8DAFF
        }
    }
    starlight_mint = [ordered]@{
        label       = "Starlight Mint"
        description = "Deep twilight teal-slate with seafoam mint, moonlit gold, & soft sky"
        colors      = [ordered]@{
            Fg       = @(230, 242, 239)  # #E6F2EF
            Muted    = @(128, 156, 158)  # #809C9E
            Dim      = @(84,  108, 112)  # #546C70
            Gold     = @(242, 222, 148)  # #F2DE94
            Peach    = @(138, 230, 206)  # #8AE6CE
            Mint     = @(162, 240, 182)  # #A2F0B6
            Lavender = @(189, 196, 255)  # #BDC4FF
            Coral    = @(244, 144, 144)  # #F49090
            Sky      = @(148, 218, 255)  # #94DAFF
        }
    }
    midnight_lavender = [ordered]@{
        label       = "Midnight Lavender"
        description = "Velvet indigo night with soft violet-lavender, pale butter gold, & blush"
        colors      = [ordered]@{
            Fg       = @(238, 234, 248)  # #EEEAF8
            Muted    = @(148, 138, 176)  # #948AB0
            Dim      = @(102, 93,  128)  # #665D80
            Gold     = @(247, 226, 154)  # #F7E29A
            Peach    = @(205, 182, 255)  # #CDB6FF
            Mint     = @(154, 232, 212)  # #9AE8D4
            Lavender = @(244, 184, 218)  # #F4B8DA
            Coral    = @(245, 134, 148)  # #F58694
            Sky      = @(168, 210, 255)  # #A8D2FF
        }
    }
}

$script:MshipActiveThemeName = "warm_cosmic"
$script:MshipPalette = $script:MshipThemes["warm_cosmic"].colors

function Get-MshipThemes {
    $list = @()
    foreach ($key in $script:MshipThemes.Keys) {
        $t = $script:MshipThemes[$key]
        $list += [PSCustomObject]@{
            Name        = $key
            Label       = $t.label
            Description = $t.description
            Active      = ($key -eq $script:MshipActiveThemeName)
        }
    }
    return $list
}

function Apply-MshipThemeFromConfig {
    $desired = "warm_cosmic"
    if ($script:MshipConfig -and $script:MshipConfig.theme -and $script:MshipConfig.theme.palette) {
        $cand = [string]$script:MshipConfig.theme.palette
        if ($script:MshipThemes.Contains($cand)) {
            $desired = $cand
        }
    }
    $script:MshipActiveThemeName = $desired
    $script:MshipPalette = $script:MshipThemes[$desired].colors
}

function Set-MshipTheme {
    param(
        [Parameter(Mandatory)][string]$Name,
        [switch]$SyncTerminal
    )

    $key = $Name.Trim().ToLowerInvariant()
    if (-not $script:MshipThemes.Contains($key)) {
        $valid = ($script:MshipThemes.Keys -join ", ")
        Write-MshipLine "Unknown theme '$Name'. Available: $valid" -Level Warn
        return $false
    }

    $script:MshipActiveThemeName = $key
    $script:MshipPalette = $script:MshipThemes[$key].colors

    if ($script:MshipConfig) {
        $script:MshipConfig.theme.palette = $key
        Save-MshipConfig -Config $script:MshipConfig
    }

    Set-MshipPSReadLineTheme

    if ($SyncTerminal) {
        $py = Get-Command python -ErrorAction SilentlyContinue
        $setupPy = Join-Path $script:MshipRoot "setup_integration.py"
        if ($py -and (Test-Path -LiteralPath $setupPy)) {
            & $py.Source $setupPy --sync-theme $key
        }
    }

    Write-MshipLine "Active theme set to '$($script:MshipThemes[$key].label)' ($key)." -Level Ok
    return $true
}

function Test-MshipColorEnabled {
    if ($env:NO_COLOR) { return $false }
    if ($script:MshipConfig -and $script:MshipConfig.theme -and ($script:MshipConfig.theme.use_color -eq $false)) {
        return $false
    }
    return $true
}

function Get-MshipAnsi {
    param(
        [Parameter(Mandatory)][string]$ColorName,
        [switch]$Bold
    )

    if (-not (Test-MshipColorEnabled)) { return "" }
    $esc = [char]27
    if (-not $script:MshipPalette.Contains($ColorName)) {
        return ""
    }
    $rgb = $script:MshipPalette[$ColorName]
    $prefix = if ($Bold) { "1;" } else { "" }
    return "$esc[${prefix}38;2;$($rgb[0]);$($rgb[1]);$($rgb[2])m"
}

function Get-MshipReset {
    if (-not (Test-MshipColorEnabled)) { return "" }
    return "$([char]27)[0m"
}

function Format-MshipText {
    param(
        [Parameter(Mandatory)][AllowEmptyString()][string]$Text,
        [string]$Color = "Fg",
        [switch]$Bold
    )

    if (-not (Test-MshipColorEnabled)) { return $Text }
    return "$(Get-MshipAnsi -ColorName $Color -Bold:$Bold)$Text$(Get-MshipReset)"
}

function Format-MshipLink {
    param(
        [Parameter(Mandatory)][string]$Text,
        [Parameter(Mandatory)][string]$Url,
        [string]$Color = "Sky",
        [switch]$Bold
    )

    $styled = Format-MshipText -Text $Text -Color $Color -Bold:$Bold
    if (-not (Test-MshipColorEnabled)) { return $Text }
    $esc = [char]27
    return "${esc}]8;;${Url}${esc}\${styled}${esc}]8;;${esc}\"
}

function Format-MshipAction {
    param(
        [Parameter(Mandatory)][string]$Text,
        [Parameter(Mandatory)][string]$Command,
        [string]$Color = "Sky",
        [switch]$Bold
    )

    $encoded = [System.Uri]::EscapeDataString($Command)
    return Format-MshipLink -Text $Text -Url "mship://run/$encoded" -Color $Color -Bold:$Bold
}

function Format-MshipBayAction {
    param(
        [Parameter(Mandatory)][string]$Text,
        [Parameter(Mandatory)][string]$Bay,
        [string]$Color = "Lavender",
        [switch]$Bold
    )

    $encoded = [System.Uri]::EscapeDataString($Bay)
    return Format-MshipLink -Text $Text -Url "mship://bay/$encoded" -Color $Color -Bold:$Bold
}

function Format-MshipPathLink {
    param(
        [Parameter(Mandatory)][string]$Text,
        [Parameter(Mandatory)][string]$Path,
        [ValidateSet("open", "snoop", "forge")]
        [string]$Kind = "open",
        [string]$Color = "Peach",
        [switch]$Bold
    )

    $encoded = [System.Uri]::EscapeDataString($Path)
    return Format-MshipLink -Text $Text -Url "mship://$Kind/$encoded" -Color $Color -Bold:$Bold
}

function Write-MshipLine {
    param(
        [string]$Message,
        [ValidateSet("Info", "Ok", "Warn", "Error", "Muted")]
        [string]$Level = "Info",
        [string]$Prefix
    )

    $g = $script:MshipGlyphs
    if (-not $Prefix) {
        switch ($Level) {
            "Info"  { $Prefix = Format-MshipText $g.Star "Gold" }
            "Ok"    { $Prefix = Format-MshipText $g.Check "Mint" }
            "Warn"  { $Prefix = Format-MshipText "!" "Peach" -Bold }
            "Error" { $Prefix = Format-MshipText $g.Cross "Coral" -Bold }
            "Muted" { $Prefix = Format-MshipText $g.Dot "Muted" }
        }
    }

    $msgColor = switch ($Level) {
        "Error" { "Coral" }
        "Muted" { "Muted" }
        default { "Fg" }
    }
    Write-Host ("  {0} {1}" -f $Prefix, (Format-MshipText $Message $msgColor))
}

function Set-MshipPSReadLineTheme {
    if (-not (Test-MshipColorEnabled)) { return }
    if ($script:MshipConfig -and $script:MshipConfig.theme -and ($script:MshipConfig.theme.psreadline_theme -eq $false)) {
        return
    }
    if (-not (Get-Module -Name PSReadLine)) { return }

    try {
        $colors = @{
            Command          = Get-MshipAnsi "Peach"
            Parameter        = Get-MshipAnsi "Lavender"
            String           = Get-MshipAnsi "Mint"
            Number           = Get-MshipAnsi "Gold"
            Variable         = Get-MshipAnsi "Sky"
            Operator         = Get-MshipAnsi "Muted"
            Comment          = Get-MshipAnsi "Dim"
            Keyword          = Get-MshipAnsi "Gold"
            Error            = Get-MshipAnsi "Coral"
            Default          = Get-MshipAnsi "Fg"
            InlinePrediction = Get-MshipAnsi "Dim"
        }
        Set-PSReadLineOption -Colors $colors -ErrorAction SilentlyContinue
    } catch {
        # Older PSReadLine hosts may not support every color key; ignore silently.
    }
}

function Get-MshipPilotName {
    if ($script:MshipConfig -and $script:MshipConfig.shell -and $script:MshipConfig.shell.pilot_name) {
        $custom = ([string]$script:MshipConfig.shell.pilot_name).Trim()
        if ($custom) { return $custom }
    }
    if ($env:USERNAME) { return $env:USERNAME }
    return "Pilot"
}

function Get-MshipTimeGreeting {
    param([string]$Pilot = (Get-MshipPilotName))
    $hr = (Get-Date).Hour
    $g = $script:MshipGlyphs
    if ($hr -ge 5 -and $hr -lt 12) {
        return [ordered]@{
            Text    = "Good morning, $Pilot"
            Badge   = $g.Sakura
            Kaomoji = "(o^-^o)" + $g.Sparkle
        }
    } elseif ($hr -ge 12 -and $hr -lt 17) {
        return [ordered]@{
            Text    = "Good afternoon, $Pilot"
            Badge   = $g.Sparkle
            Kaomoji = "(^-^)/" + $g.Sparkle
        }
    } elseif ($hr -ge 17 -and $hr -lt 21) {
        return [ordered]@{
            Text    = "Good evening, $Pilot"
            Badge   = $g.Star
            Kaomoji = "(*^_^*)" + $g.Star
        }
    } else {
        return [ordered]@{
            Text    = "Cozy night orbit, $Pilot"
            Badge   = $g.Moon
            Kaomoji = "(-.-)zZ " + $g.Moon
        }
    }
}

function Get-MshipGreetingContext {
    $g = $script:MshipGlyphs
    $cwd = (Get-Location).ProviderPath
    $shortCwd = Get-MshipShortPath -FullPath $cwd -MaxSegments 4

    # Runtime & optional active Python venv (omitted when no venv is active)
    $psKind = if ($PSVersionTable.PSEdition -eq "Core") { "pwsh" } else { "ps" }
    $psVer  = "$psKind $($PSVersionTable.PSVersion.Major).$($PSVersionTable.PSVersion.Minor)"
    $venvTxt = $null
    if ($env:VIRTUAL_ENV) {
        $venvTxt = "venv:" + (Split-Path -Leaf $env:VIRTUAL_ENV)
    } elseif ($env:CONDA_DEFAULT_ENV -and $env:CONDA_DEFAULT_ENV -ne "base") {
        $venvTxt = "conda:" + $env:CONDA_DEFAULT_ENV
    }

    # Git summary ONLY when the folder is an initialized git repo
    $gitSeg = Get-MshipGitSegment -CurrentPath $cwd

    # Drive free space (clickable -> Stellar Snooper)
    $driveInfo = ""
    $driveRoot = ""
    try {
        $driveLetter = (Split-Path -Qualifier $cwd).TrimEnd(':')
        $drv = Get-PSDrive -Name $driveLetter -ErrorAction SilentlyContinue
        if ($drv -and $null -ne $drv.Free) {
            $freeGb = [Math]::Round($drv.Free / 1GB, 1)
            $driveInfo = "${driveLetter}: ${freeGb} GB free"
            $driveRoot = "${driveLetter}:\"
        }
    } catch {}

    # Clickable quick actions (no redundant 'mship deck' when already inside the Command Deck!)
    $inDeck = ($env:MSHIP_IN_DECK -eq "1")
    $chipHelp     = Format-MshipAction    -Text "[$($g.Sparkle) Help]"     -Command "mship help" -Color "Sky"
    $chipProjects = Format-MshipAction    -Text "[$($g.Diamond) Projects]" -Command "dock list"  -Color "Peach"
    if ($inDeck) {
        $chipThird  = Format-MshipBayAction -Text "[$($g.Star) Forge]" -Bay "forge" -Color "Mint"
        $chipFourth = Format-MshipBayAction -Text "[$($g.Note) Audio]" -Bay "audio" -Color "Lavender"
    } else {
        $chipThird  = Format-MshipAction -Text "[$($g.Star) Deck GUI]" -Command "mship deck" -Color "Mint"
        $chipFourth = Format-MshipAction -Text "[$($g.Check) Doctor]"  -Command "mship doctor" -Color "Lavender"
    }

    $dockLink = Format-MshipPathLink -Text $shortCwd -Path $cwd -Kind "open" -Color "Peach"
    $gitPart = ""
    if ($gitSeg) {
        $gitClickable = Format-MshipAction -Text "$($g.Branch) $gitSeg" -Command "gs" -Color "Lavender"
        $gitPart = "   $gitClickable"
    }

    $shellParts = @((Format-MshipText $psVer "Mint"))
    if ($venvTxt) {
        $shellParts += (Format-MshipText $venvTxt "Gold")
    }
    if ($driveInfo) {
        $driveChip = if ($inDeck -and $driveRoot) {
            Format-MshipPathLink -Text $driveInfo -Path $driveRoot -Kind "snoop" -Color "Muted"
        } else {
            Format-MshipText $driveInfo "Muted"
        }
        $shellParts += $driveChip
    }
    $shellLine = $shellParts -join (" " + (Format-MshipText $g.Dot "Dim") + " ")

    return [ordered]@{
        Cwd          = $cwd
        ShortCwd     = $shortCwd
        DockLink     = $dockLink
        GitPart      = $gitPart
        ShellLine    = $shellLine
        ActionStrip  = "$chipHelp  $chipProjects  $chipThird  $chipFourth"
        InDeck       = $inDeck
        Greeting     = Get-MshipTimeGreeting
    }
}

function Show-MshipHud {
    param(
        [string]$Style = "",
        [switch]$NoAnimation
    )

    $g = $script:MshipGlyphs
    if (-not $Style) {
        if ($script:MshipConfig -and $script:MshipConfig.shell -and $script:MshipConfig.shell.greeting_style) {
            $Style = ([string]$script:MshipConfig.shell.greeting_style).Trim().ToLowerInvariant()
        } else {
            $Style = "saucer"
        }
    }
    if ($Style -eq "hud" -or -not $Style) { $Style = "saucer" }

    $ctx = Get-MshipGreetingContext
    $gr  = $ctx.Greeting

    $hBar = $g.BoxH * 22
    $topRule = Format-MshipText "$($g.BoxTL)$hBar " "Dim"
    $topTitle = "$(Format-MshipText $g.Sparkle 'Gold') $(Format-MshipText $g.BrandTitle 'Fg' -Bold) $(Format-MshipText $g.Sparkle 'Gold')"
    $topRight = Format-MshipText " $hBar$($g.BoxTR)" "Dim"
    $botRule  = Format-MshipText ("$($g.BoxBL)" + ($g.BoxH * 62) + "$($g.BoxBR)") "Dim"
    $bar      = Format-MshipText $g.BoxV "Dim"

    if ($Style -eq "sakura") {
        $sakura = Format-MshipText $g.Sakura "Gold" -Bold
        $title  = Format-MshipText $g.BrandTitle "Fg" -Bold
        $dot    = Format-MshipText $g.Dot "Dim"
        Write-Host ""
        Write-Host "  $sakura $title  $dot  $(Format-MshipText $gr.Text 'Lavender')  $dot  $($ctx.DockLink)$($ctx.GitPart)"
        Write-Host "    $($ctx.ShellLine)  $dot  $($ctx.ActionStrip)"
        Write-Host ""
        return
    }

    if ($Style -eq "minimal") {
        $brand = Format-MshipText $g.Emblem "Gold" -Bold
        $title = Format-MshipText $g.BrandTitle "Fg" -Bold
        $dot   = Format-MshipText $g.Dot "Dim"
        Write-Host ""
        Write-Host "  $brand  $title  $dot  $($ctx.DockLink)$($ctx.GitPart)  $dot  $($ctx.ShellLine)"
        Write-Host "  $($ctx.ActionStrip)"
        Write-Host ""
        return
    }

    if ($Style -eq "copilot") {
        $face = Format-MshipText $gr.Kaomoji "Gold" -Bold
        $hello = Format-MshipText $gr.Text "Fg" -Bold
        Write-Host ""
        Write-Host "  $topRule$topTitle$topRight"
        Write-Host "  $bar  $face   $hello"
        Write-Host ("  {0}  {1} {2}{3}" -f $bar, (Format-MshipText "Dock  " "Muted"), $ctx.DockLink, $ctx.GitPart)
        Write-Host ("  {0}  {1} {2}" -f $bar, (Format-MshipText "Shell " "Muted"), $ctx.ShellLine)
        Write-Host "  $bar  $($ctx.ActionStrip)"
        Write-Host "  $botRule"
        Write-Host ""
        return
    }

    # Default: Cute Origami Paper Saucer mascot ("saucer")
    $u1 = Format-MshipText "     .---.     " "Gold" -Bold
    $u2 = Format-MshipText "   _/_____\_   " "Peach"
    $u3 = Format-MshipText "   '-(---)-'   " "Lavender" -Bold
    $u4 = Format-MshipText "     /   \     " "Mint"
    $uBlank = "               "

    $hello = "$(Format-MshipText $gr.Text 'Fg' -Bold) $(Format-MshipText $gr.Badge 'Gold')"
    $dockRow  = "{0} {1}{2}" -f (Format-MshipText "Dock  " "Muted"), $ctx.DockLink, $ctx.GitPart
    $shellRow = "{0} {1}"    -f (Format-MshipText "Shell " "Muted"), $ctx.ShellLine

    $finalLines = @(
        "  $topRule$topTitle$topRight",
        "  $bar",
        "  $bar $u1 $hello",
        "  $bar $u2 $dockRow",
        "  $bar $u3 $shellRow",
        "  $bar $u4",
        "  $bar $uBlank $($ctx.ActionStrip)",
        "  $bar",
        "  $botRule"
    )

    $allowAnim = (-not $NoAnimation) -and (Test-MshipColorEnabled)
    if ($allowAnim -and $script:MshipConfig -and $script:MshipConfig.shell -and ($script:MshipConfig.shell.animate_greeting -eq $false)) {
        $allowAnim = $false
    }
    if ($allowAnim) {
        try {
            if ([Console]::IsOutputRedirected) { $allowAnim = $false }
        } catch {
            $allowAnim = $false
        }
    }

    if (-not $allowAnim) {
        Write-Host ""
        foreach ($ln in $finalLines) { Write-Host $ln }
        Write-Host ""
        return
    }

    $esc = [string][char]27
    $sp4 = [string][char]0x2726
    $sp4o = [string][char]0x2727
    $height = $finalLines.Count

    $drawCard = {
        param([string[]]$Lines, [bool]$MoveUp)
        $sb = New-Object System.Text.StringBuilder
        if ($MoveUp) { [void]$sb.Append("$esc[$($height)A") }
        for ($i = 0; $i -lt $height; $i++) {
            $ln = if ($i -lt $Lines.Count) { $Lines[$i] } else { "" }
            [void]$sb.Append("`r$ln$esc[K`n")
        }
        [Console]::Write($sb.ToString())
    }

    $makeShiftedSaucer = {
        param([int]$Offset, [string]$BeamColor, [bool]$ShowBeam, [int]$Step)
        $raw1 = "  .---.  "
        $raw2 = "_/_____\_"
        $raw3 = "'-(---)-'"
        $raw4 = "  /   \  "

        $padL = [Math]::Max(0, $Offset)
        $s1 = ((" " * $padL) + $raw1).PadRight(15).Substring(0, 15)
        $s2 = ((" " * $padL) + $raw2).PadRight(15).Substring(0, 15)
        $s3 = ((" " * $padL) + $raw3).PadRight(15).Substring(0, 15)
        $s4 = if ($ShowBeam) {
            if ($Step -eq 1) {
                ((" " * $padL) + "  /$sp4o\  ").PadRight(15).Substring(0, 15)
            } else {
                ((" " * $padL) + $raw4).PadRight(15).Substring(0, 15)
            }
        } else {
            $uBlank
        }

        return @(
            (Format-MshipText $s1 "Gold" -Bold),
            (Format-MshipText $s2 "Peach"),
            (Format-MshipText $s3 "Lavender" -Bold),
            (Format-MshipText $s4 $BeamColor)
        )
    }

    try {
        [Console]::Write("$esc[?25l")
        Write-Host ""

        $first = $true

        # Phase 1: Frame unfurls & saucer glides smoothly into its dock slot
        $glideOffsets = @(0, 1, 2, 3)
        for ($i = 0; $i -lt $glideOffsets.Count; $i++) {
            $w = [Math]::Min(22, 6 + ($i * 6))
            $bw = [Math]::Min(62, 18 + ($i * 15))
            $tr = Format-MshipText ("$($g.BoxTL)" + ($g.BoxH * $w) + " ") "Dim"
            $rr = Format-MshipText (" " + ($g.BoxH * $w) + "$($g.BoxTR)") "Dim"
            $br = Format-MshipText ("$($g.BoxBL)" + ($g.BoxH * $bw) + "$($g.BoxBR)") "Dim"
            $sc = & $makeShiftedSaucer $glideOffsets[$i] "Mint" $false 0
            $spark = if (($i % 2) -eq 0) { Format-MshipText " $sp4o" "Dim" } else { Format-MshipText " $sp4" "Gold" }

            $frame = @(
                "  $tr$topTitle$rr",
                "  $bar",
                "  $bar $($sc[0])$spark",
                "  $bar $($sc[1])",
                "  $bar $($sc[2])",
                "  $bar $uBlank",
                "  $bar $uBlank",
                "  $bar",
                "  $br"
            )
            & $drawCard $frame (-not $first)
            $first = $false
            Start-Sleep -Milliseconds 42
        }

        # Phase 2: Tractor beam powers on & beams in greeting, dock, shell, and action strip
        for ($step = 1; $step -le 4; $step++) {
            $beamCol = if ($step -eq 1) { "Gold" } elseif ($step -eq 2) { "Sky" } else { "Mint" }
            $sc = & $makeShiftedSaucer 3 $beamCol $true $step

            $rHello = if ($step -ge 1) { $hello } else { "" }
            $rDock  = if ($step -ge 2) { $dockRow } else { "" }
            $rShell = if ($step -ge 3) { $shellRow } else { "" }
            $rAct   = if ($step -ge 4) { $ctx.ActionStrip } else { "" }

            $frame = @(
                "  $topRule$topTitle$topRight",
                "  $bar",
                "  $bar $($sc[0]) $rHello",
                "  $bar $($sc[1]) $rDock",
                "  $bar $($sc[2]) $rShell",
                "  $bar $($sc[3])",
                "  $bar $uBlank $rAct",
                "  $bar",
                "  $botRule"
            )
            & $drawCard $frame $true
            Start-Sleep -Milliseconds 55
        }

        # Final settled crisp card
        & $drawCard $finalLines $true
        Write-Host ""
    } finally {
        [Console]::Write("$esc[?25h")
    }
}

function Show-MshipGreeting {
    if ($script:MshipConfig -and $script:MshipConfig.shell -and ($script:MshipConfig.shell.show_greeting -eq $false)) {
        return
    }

    $style = "saucer"
    if ($script:MshipConfig -and $script:MshipConfig.shell -and $script:MshipConfig.shell.greeting_style) {
        $style = ([string]$script:MshipConfig.shell.greeting_style).Trim().ToLowerInvariant()
    }
    if ($style -eq "off") { return }

    Show-MshipHud -Style $style
}
