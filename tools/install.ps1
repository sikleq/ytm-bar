# Ставит YTM Bar для ежедневной работы: Release-сборка в %LOCALAPPDATA%\Programs\YtmBar, ярлык в «Пуск»,
# запуск оттуда (при запуске программа сама переписывает автозапуск на свой путь).
# Вход Google, кэш и настройки лежат отдельно, в %LOCALAPPDATA%\YtmBar, и не трогаются.
#
# Запуск: powershell -ExecutionPolicy Bypass -File tools\install.ps1
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$target = Join-Path $env:LOCALAPPDATA 'Programs\YtmBar'
$exe = Join-Path $target 'YtmBar.exe'
$shortcut = Join-Path ([Environment]::GetFolderPath('Programs')) 'YTM Bar.lnk'

# Запущенная программа держит свои файлы: закрываем её, иначе сборка не перезапишет exe.
Get-Process YtmBar -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Seconds 1

dotnet publish (Join-Path $root 'src\YtmBar\YtmBar.csproj') -c Release -r win-x64 --self-contained true -o $target --nologo -v quiet
if ($LASTEXITCODE -ne 0) { throw "Сборка не удалась (код $LASTEXITCODE)" }

$shell = New-Object -ComObject WScript.Shell
$link = $shell.CreateShortcut($shortcut)
$link.TargetPath = $exe
$link.WorkingDirectory = $target
$link.IconLocation = "$exe,0"
$link.Description = 'Плеер YouTube Music на панели задач'
$link.Save()

Start-Process $exe
Write-Output "Установлено: $exe"
Write-Output "Ярлык: $shortcut"
