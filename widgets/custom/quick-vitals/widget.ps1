# Møthership Ω Sideloaded Script Widget — outputs JSON rows or plain text
$drive = Get-PSDrive C
$freeGb = [math]::Round($drive.Free / 1GB, 1)
$usedPct = [math]::Round(($drive.Used / ($drive.Used + $drive.Free)) * 100, 0)
$procs = (Get-Process).Count

@{
    title    = "Quick Vitals"
    subtitle = "Live PowerShell script • $(Get-Date -Format 'HH:mm:ss')"
    rows     = @(
        @{ label = "C: Free Space"; value = "$freeGb GB"; percent = $usedPct },
        @{ label = "Active Procs";  value = "$procs running" },
        @{ label = "Host";          value = $env:COMPUTERNAME }
    )
} | ConvertTo-Json -Depth 4 -Compress