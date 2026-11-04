# Только чтение: память YTM Bar и его браузера, дескрипторы, объекты окон, память dwm. Лог: tools\dev\mem_watch.csv (не в git).
# Запуск: powershell -ExecutionPolicy Bypass -File tools\dev\mem_watch.ps1 -Minutes 10 -EverySeconds 20
param([int]$Minutes = 10, [int]$EverySeconds = 20, [string]$Out = "$PSScriptRoot\mem_watch.txt")
Add-Type -MemberDefinition @'
[DllImport("user32.dll")] public static extern uint GetGuiResources(IntPtr process, uint flags);
[StructLayout(LayoutKind.Sequential)] public struct LastInput { public uint Size; public uint Time; }
[DllImport("user32.dll")] public static extern bool GetLastInputInfo(ref LastInput info);
'@ -Name Gui -Namespace MemWatch

# Секунд без мыши и клавиатуры, дескрипторы Проводника, его pid: рост разбирается отдельно для работы и простоя.
function ExplorerFacts {
    $info = New-Object MemWatch.Gui+LastInput
    $info.Size = 8
    [void][MemWatch.Gui]::GetLastInputInfo([ref]$info)
    $idle = [Math]::Round(([uint32][Environment]::TickCount - $info.Time) / 1000)
    $explorer = @(Get-Process explorer -ErrorAction SilentlyContinue)
    'простой={0}с explorer_дескр={1} explorer_pid={2}' -f $idle, ($explorer | Measure-Object HandleCount -Sum).Sum, (($explorer | ForEach-Object Id) -join '+')
}

function Sample {
    $app = Get-Process YtmBar -ErrorAction SilentlyContinue | Select-Object -First 1
    if (-not $app) { return "$(Get-Date -Format HH:mm:ss) нет процесса dwm=$([Math]::Round((Get-Process dwm | Select-Object -First 1).PrivateMemorySize64 / 1MB))МБ explorer=$([Math]::Round((Get-Process explorer | Measure-Object PrivateMemorySize64 -Sum).Sum / 1MB))МБ $(ExplorerFacts)" }
    $web = @(Get-CimInstance Win32_Process -Filter "Name='msedgewebview2.exe'" | Where-Object { $_.CommandLine -match 'webview-exe-name=YtmBar' })
    $kinds = $web | ForEach-Object {
        $kind = if ($_.CommandLine -match '--type=([a-z-]+)') { $matches[1] } else { 'browser' }
        if ($_.CommandLine -match '--utility-sub-type=([a-z_.]+)') { $kind = $matches[1].Split('.')[0] }
        [pscustomobject]@{ Kind = $kind; Mb = [Math]::Round($_.PrivatePageCount / 1MB) }
    } | Group-Object Kind | ForEach-Object { '{0}={1}' -f $_.Name, ($_.Group | Measure-Object Mb -Sum).Sum }
    $webMb = [Math]::Round(($web | Measure-Object PrivatePageCount -Sum).Sum / 1MB)
    $dwm = Get-CimInstance Win32_Process -Filter "Name='dwm.exe'" | Select-Object -First 1
    $explorer = (Get-Process explorer -ErrorAction SilentlyContinue | Measure-Object PrivateMemorySize64 -Sum).Sum
    $os = Get-CimInstance Win32_OperatingSystem
    '{0} exe={1}МБ раб={2}МБ потоки={3} дескр={4} gdi={5} user={6} браузер={7}МБ[{8}] всего={9}МБ dwm={10}МБ explorer={12}МБ своб={11:N1}ГБ {13}' -f (Get-Date -Format HH:mm:ss),
        [Math]::Round($app.PrivateMemorySize64 / 1MB), [Math]::Round($app.WorkingSet64 / 1MB), $app.Threads.Count, $app.HandleCount,
        [MemWatch.Gui]::GetGuiResources($app.Handle, 0), [MemWatch.Gui]::GetGuiResources($app.Handle, 1),
        $webMb, ($kinds -join ' '), ([Math]::Round($app.PrivateMemorySize64 / 1MB) + $webMb),
        [Math]::Round($dwm.PrivatePageCount / 1MB), ($os.FreePhysicalMemory / 1MB), [Math]::Round($explorer / 1MB), (ExplorerFacts)
}

$end = (Get-Date).AddMinutes($Minutes)
do {
    Sample | Out-File $Out -Append -Encoding utf8
    Start-Sleep $EverySeconds
} while ((Get-Date) -lt $end)
