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
    Dot         = [string][char]0x2022       # •
    Bullet      = [string][char]0x25CF       # ●
    Check       = [string][char]0x2713       # ✓
    Cross       = [string][char]0x2717       # ✗
    Arrow       = [string][char]0x2192       # →
    BarFull     = [string][char]0x2588       # █
    BarLight    = [string][char]0x2591       # ░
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
            Command   = Get-MshipAnsi "Peach"
            Parameter = Get-MshipAnsi "Lavender"
            String    = Get-MshipAnsi "Mint"
            Number    = Get-MshipAnsi "Gold"
            Variable  = Get-MshipAnsi "Sky"
            Operator  = Get-MshipAnsi "Muted"
            Comment   = Get-MshipAnsi "Dim"
            Keyword   = Get-MshipAnsi "Gold"
            Error     = Get-MshipAnsi "Coral"
            Default   = Get-MshipAnsi "Fg"
        }
        Set-PSReadLineOption -Colors $colors -ErrorAction SilentlyContinue
    } catch {
        # Older PSReadLine hosts may not support every color key; ignore silently.
    }
}

function Show-MshipHud {
    $g = $script:MshipGlyphs
    $brand = Format-MshipText "$($g.Omega) >_" "Gold" -Bold
    $title = Format-MshipText $g.BrandTitle "Fg" -Bold
    $star  = Format-MshipText $g.Star "Gold"
    $themeLabel = $script:MshipThemes[$script:MshipActiveThemeName].label

    $cwd = (Get-Location).ProviderPath
    $shortCwd = Get-MshipShortPath -FullPath $cwd -MaxSegments 4

    # Runtime & Python info
    $psKind = if ($PSVersionTable.PSEdition -eq "Core") { "pwsh" } else { "ps" }
    $psVer  = "$psKind $($PSVersionTable.PSVersion.Major).$($PSVersionTable.PSVersion.Minor)"
    $venvTxt = if ($env:VIRTUAL_ENV) {
        "venv:" + (Split-Path -Leaf $env:VIRTUAL_ENV)
    } elseif ($env:CONDA_DEFAULT_ENV) {
        "conda:" + $env:CONDA_DEFAULT_ENV
    } else {
        "no venv"
    }

    # Git summary
    $gitSeg = Get-MshipGitSegment -CurrentPath $cwd
    $gitLabel = if ($gitSeg) { $gitSeg } else { Format-MshipText "not a git repo" "Dim" }

    # Ecosystem counts
    $modCount = if ($script:MshipLoadedModules) {
        @($script:MshipLoadedModules | Where-Object { $_.status -eq "loaded" }).Count
    } else { 0 }

    $toolCount = 0
    $toolsPath = Join-Path $script:MshipRoot "tools.json"
    if (Test-Path -LiteralPath $toolsPath) {
        try {
            $tData = ([System.IO.File]::ReadAllText($toolsPath, [System.Text.Encoding]::UTF8) | ConvertFrom-Json)
            if ($tData.tools) { $toolCount = @($tData.tools).Count }
        } catch {}
    }

    $dockCount = 0
    $dockPath = Join-Path $script:MshipRoot "dock.json"
    if (Test-Path -LiteralPath $dockPath) {
        try {
            $dData = ([System.IO.File]::ReadAllText($dockPath, [System.Text.Encoding]::UTF8) | ConvertFrom-Json)
            if ($dData.projects) { $dockCount = @($dData.projects).Count }
        } catch {}
    }

    # Drive free space
    $driveInfo = ""
    try {
        $driveLetter = (Split-Path -Qualifier $cwd).TrimEnd(':')
        $drv = Get-PSDrive -Name $driveLetter -ErrorAction SilentlyContinue
        if ($drv -and $null -ne $drv.Free) {
            $freeGb = [Math]::Round($drv.Free / 1GB, 1)
            $driveInfo = "${driveLetter}: ${freeGb} GB free"
        }
    } catch {}

    $nowStr = (Get-Date).ToString("HH:mm")
    $rule = Format-MshipText ("-" * 58) "Dim"

    Write-Host ""
    Write-Host "  $brand  $title  $star  $(Format-MshipText $themeLabel 'Lavender')  $(Format-MshipText $nowStr 'Muted')"
    Write-Host "  $rule"
    Write-Host ("  {0} {1}   {2} {3}" -f (Format-MshipText "Dock   " "Muted"), (Format-MshipText $shortCwd "Peach"), (Format-MshipText "Git" "Muted"), $gitLabel)
    Write-Host ("  {0} {1} {2} {3}   {4}" -f (Format-MshipText "Engine " "Muted"), (Format-MshipText $psVer "Mint"), (Format-MshipText $g.Dot "Dim"), (Format-MshipText $venvTxt "Gold"), (Format-MshipText $driveInfo "Muted"))
    Write-Host ("  {0} {1} modules {2} {3} tools {2} {4} projects   {5}" -f `
        (Format-MshipText "Bays   " "Muted"), `
        (Format-MshipText "$modCount" "Fg" -Bold), `
        (Format-MshipText $g.Dot "Dim"), `
        (Format-MshipText "$toolCount" "Fg" -Bold), `
        (Format-MshipText "$dockCount" "Fg" -Bold), `
        (Format-MshipText "'mship deck' for GUI" "Sky"))
    Write-Host "  $rule"
    Write-Host ""
}

function Show-MshipGreeting {
    if ($script:MshipConfig -and $script:MshipConfig.shell -and ($script:MshipConfig.shell.show_greeting -eq $false)) {
        return
    }

    if ($script:MshipConfig -and $script:MshipConfig.shell -and ($script:MshipConfig.shell.greeting_style -eq "hud")) {
        Show-MshipHud
        return
    }

    $g = $script:MshipGlyphs
    $modCount = if ($script:MshipLoadedModules) {
        @($script:MshipLoadedModules | Where-Object { $_.status -eq "loaded" }).Count
    } else { 0 }
    $psKind = if ($PSVersionTable.PSEdition -eq "Core") { "pwsh" } else { "ps" }
    $psVer  = "$psKind $($PSVersionTable.PSVersion.Major).$($PSVersionTable.PSVersion.Minor)"

    $brand = Format-MshipText "$($g.Omega) >_" "Gold" -Bold
    $title = Format-MshipText $g.BrandTitle "Fg" -Bold
    $star  = Format-MshipText $g.Star "Gold"
    $meta  = Format-MshipText "$psVer $($g.Dot) $modCount modules $($g.Dot) 'mship help' / 'mship deck'" "Muted"

    Write-Host ""
    Write-Host "  $brand  $title  $star  $meta"
    Write-Host ""
}
