# Read-only report of what the real app sees, not the copy inside the Claude package. Output: tools\dev\real_view.txt.
# Start it through WMI, otherwise it inherits the AppData redirection of the Claude app (see CLAUDE.md):
#   Invoke-CimMethod Win32_Process -MethodName Create -Arguments @{ CommandLine = 'powershell -NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File "<this file>"' }
$data = Join-Path $env:LOCALAPPDATA 'YtmBar'
& {
    "time: $(Get-Date)"
    "--- data folder"
    Get-ChildItem $data -Force -ErrorAction SilentlyContinue | Select-Object Name, Length, CreationTime, LastWriteTime | Format-Table -AutoSize | Out-String -Width 200
    "--- settings"
    Get-Content (Join-Path $data 'settings.json') -Encoding UTF8 -ErrorAction SilentlyContinue
    "--- log"
    Get-Content (Join-Path $data 'log.txt') -Encoding UTF8 -Tail 80 -ErrorAction SilentlyContinue
    "--- cookies file"
    Get-Item (Join-Path $data 'WebView2\EBWebView\Default\Network\Cookies') -ErrorAction SilentlyContinue | Select-Object Length, CreationTime, LastWriteTime | Format-List | Out-String
    "--- install"
    $installed = (Get-ItemProperty 'HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{6F0E9C2A-4B7D-4E1A-9C3F-2D8B5A71E4C6}_is1' -ErrorAction SilentlyContinue).'Inno Setup: App Path'
    "folder: $installed"
    if ($installed) { Get-ChildItem $installed -Force -ErrorAction SilentlyContinue | Select-Object Name, Length, LastWriteTime | Format-Table -AutoSize | Out-String -Width 200 }
    "old folder exists: $(Test-Path (Join-Path $env:LOCALAPPDATA 'Programs\YtmBar'))"
    "--- startup folder"
    Get-ChildItem ([Environment]::GetFolderPath('Startup')) -ErrorAction SilentlyContinue | Select-Object Name, LastWriteTime | Format-Table -AutoSize | Out-String -Width 200
    "--- scheduler task"
    Get-ScheduledTask -TaskName 'YTM Bar' -ErrorAction SilentlyContinue | ForEach-Object { "state: $($_.State)"; "exe: $($_.Actions[0].Execute) $($_.Actions[0].Arguments)"; "priority: $($_.Settings.Priority)" }
    Get-ScheduledTaskInfo -TaskName 'YTM Bar' -ErrorAction SilentlyContinue | ForEach-Object { "last run: $($_.LastRunTime) result: $($_.LastTaskResult)" }
    "--- Run (names only)"
    (Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run').PSObject.Properties | Where-Object { $_.Name -notmatch '^PS' } | ForEach-Object { $_.Name }
} *>&1 | Out-File (Join-Path $PSScriptRoot 'real_view.txt') -Encoding utf8
