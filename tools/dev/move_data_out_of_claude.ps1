# One-off: copies YTM Bar data (Google login, settings, log) from the private copy inside the Claude package to the real
# %LOCALAPPDATA%\YtmBar. The previous real folder is kept as YtmBar.before-copy, the private copy is left untouched.
# Start it through WMI (see CLAUDE.md), otherwise the redirection would write back into the package.
$local = $env:LOCALAPPDATA
$from = Join-Path $local 'Packages\Claude_pzs8sxrjxfjjc\LocalCache\Local\YtmBar'
$to = Join-Path $local 'YtmBar'
$keep = Join-Path $local 'YtmBar.before-copy'
$report = Join-Path $PSScriptRoot 'move_data.txt'
& {
    if (-not (Test-Path $from)) { "no private copy: $from"; return }
    if (Test-Path $keep) { "backup already exists, nothing done: $keep"; return }
    Get-Process YtmBar, msedgewebview2 -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -eq 'YtmBar' -or $_.Path -and (Get-CimInstance Win32_Process -Filter "ProcessId=$($_.Id)").CommandLine -match 'YtmBar' } |
        Stop-Process -Force
    Start-Sleep -Seconds 3
    if (Test-Path $to) { Rename-Item $to $keep }
    robocopy $from $to /E /R:1 /W:1 /NFL /NDL /NP
    "robocopy exit: $LASTEXITCODE"
} *>&1 | Out-File $report -Encoding utf8
