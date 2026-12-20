# ==============================================================================
# Author: MelodyHSong
# Language: PowerShell (5.1 & 7+ compatible)
# File Name: modules/git-bay/git-bay.psm1
# Description: Cozy warm-cosmic Git helpers for Møthership Ω.
# ==============================================================================

function Assert-MshipGitRepo {
    $null = git rev-parse --is-inside-work-tree 2>$null
    if ($LASTEXITCODE -ne 0) {
        Write-MshipLine "Not inside a Git repository." -Level Warn
        return $false
    }
    return $true
}

function Get-MshipGitStatus {
    if (-not (Assert-MshipGitRepo)) { return }
    $g = Get-MshipGlyphs

    $lines = @(git status --porcelain=v2 --branch 2>$null)
    $branch = ""
    $upstream = ""
    $ab = ""
    $staged = @()
    $modified = @()
    $untracked = @()

    foreach ($line in $lines) {
        if ($line.StartsWith("# branch.head "))     { $branch = $line.Substring(14).Trim() }
        elseif ($line.StartsWith("# branch.upstream ")) { $upstream = $line.Substring(18).Trim() }
        elseif ($line.StartsWith("# branch.ab "))   { $ab = $line.Substring(12).Trim() }
        elseif ($line.StartsWith("? "))             { $untracked += $line.Substring(2) }
        elseif ($line.StartsWith("1 ") -or $line.StartsWith("2 ")) {
            $parts = $line -split ' '
            $xy = $parts[1]
            $file = ($parts[8..($parts.Length - 1)] -join ' ')
            if ($xy[0] -ne '.') { $staged += "$($xy[0]) $file" }
            if ($xy[1] -ne '.') { $modified += "$($xy[1]) $file" }
        }
    }

    Write-Host ""
    $header = "  $(Format-MshipText "$($g.Star) Git" 'Gold' -Bold)  $(Format-MshipText $branch 'Mint' -Bold)"
    if ($upstream) { $header += "  $(Format-MshipText "$($g.Arrow) $upstream" 'Muted')" }
    if ($ab)       { $header += "  $(Format-MshipText "($ab)" 'Sky')" }
    $header += "   " + (Format-MshipAction -Text "[Log]" -Command "gl" -Color "Lavender")
    Write-Host $header
    Write-Host ""

    if ($staged.Count -eq 0 -and $modified.Count -eq 0 -and $untracked.Count -eq 0) {
        Write-MshipLine "Working tree clean." -Level Ok
        Write-Host ""
        return
    }

    $repoRoot = (git rev-parse --show-toplevel 2>$null)
    if ($repoRoot) { $repoRoot = $repoRoot.Trim().Replace('/', '\') } else { $repoRoot = (Get-Location).ProviderPath }

    if ($staged.Count -gt 0) {
        Write-Host ("  " + (Format-MshipText "Staged ($($staged.Count))" "Mint" -Bold))
        foreach ($s in $staged) {
            $rel = if ($s.Length -gt 2) { $s.Substring(2).Trim() } else { $s }
            $full = Join-Path $repoRoot ($rel.Replace('/', '\'))
            $item = if (Test-Path -LiteralPath $full) { Format-MshipPathLink -Text "+ $s" -Path $full -Kind "forge" -Color "Mint" } else { Format-MshipText "+ $s" "Mint" }
            Write-Host "    $item"
        }
    }
    if ($modified.Count -gt 0) {
        Write-Host ("  " + (Format-MshipText "Modified ($($modified.Count))" "Peach" -Bold))
        foreach ($m in $modified) {
            $rel = if ($m.Length -gt 2) { $m.Substring(2).Trim() } else { $m }
            $full = Join-Path $repoRoot ($rel.Replace('/', '\'))
            $item = if (Test-Path -LiteralPath $full) { Format-MshipPathLink -Text "* $m" -Path $full -Kind "forge" -Color "Peach" } else { Format-MshipText "* $m" "Peach" }
            Write-Host "    $item"
        }
    }
    if ($untracked.Count -gt 0) {
        Write-Host ("  " + (Format-MshipText "Untracked ($($untracked.Count))" "Lavender" -Bold))
        foreach ($u in $untracked) {
            $full = Join-Path $repoRoot ($u.Replace('/', '\'))
            $item = if (Test-Path -LiteralPath $full) { Format-MshipPathLink -Text "? $u" -Path $full -Kind "forge" -Color "Lavender" } else { Format-MshipText "? $u" "Lavender" }
            Write-Host "    $item"
        }
    }
    Write-Host ""
}

function Get-MshipGitLog {
    param([Parameter(Position = 0)][int]$Count = 15)
    if (-not (Assert-MshipGitRepo)) { return }
    $g = Get-MshipGlyphs
    Write-Host ""
    Write-Host ("  " + (Format-MshipText "$($g.Star) Recent Commits ($Count)" "Gold" -Bold))
    Write-Host ""
    git log -n $Count --graph --decorate --oneline --color=always
    Write-Host ""
}

function New-MshipGitBranch {
    param([Parameter(Mandatory, Position = 0)][string]$Name)
    if (-not (Assert-MshipGitRepo)) { return }
    git checkout -b $Name
    if ($LASTEXITCODE -eq 0) {
        Write-MshipLine "Switched to new branch '$Name'." -Level Ok
    }
}

function Invoke-MshipGitQuickCommit {
    param([Parameter(Mandatory, Position = 0)][string]$Message)
    if (-not (Assert-MshipGitRepo)) { return }
    git add -A
    git commit -m $Message
    if ($LASTEXITCODE -eq 0) {
        Write-MshipLine "Committed: $Message" -Level Ok
    }
}

function Undo-MshipGitCommit {
    if (-not (Assert-MshipGitRepo)) { return }
    git reset --soft HEAD~1
    if ($LASTEXITCODE -eq 0) {
        Write-MshipLine "Soft-reset last commit (changes preserved in staging)." -Level Ok
    }
}

Set-Alias -Name "gs"     -Value "Get-MshipGitStatus"      -Scope Global -Force
Set-Alias -Name "gl"     -Value "Get-MshipGitLog"         -Scope Global -Option AllScope -Force
Set-Alias -Name "gnew"   -Value "New-MshipGitBranch"      -Scope Global -Force
Set-Alias -Name "gquick" -Value "Invoke-MshipGitQuickCommit" -Scope Global -Force
Set-Alias -Name "gundo"  -Value "Undo-MshipGitCommit"     -Scope Global -Force

Export-ModuleMember -Function @(
    "Get-MshipGitStatus",
    "Get-MshipGitLog",
    "New-MshipGitBranch",
    "Invoke-MshipGitQuickCommit",
    "Undo-MshipGitCommit"
) -Alias @("gs", "gl", "gnew", "gquick", "gundo")
