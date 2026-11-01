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

# Программа собрана в один exe: файлы прежних сборок (.NET по отдельности, папки языков) убираем.
# Установщик (unins000.*) не трогаем.
if (Test-Path $target) {
    Get-ChildItem $target -File -Include *.dll, *.json, *.pdb, *.xml -Recurse | Remove-Item -Force
    Get-ChildItem $target -Directory | Remove-Item -Recurse -Force
}

dotnet publish (Join-Path $root 'src\YtmBar\YtmBar.csproj') -c Release -r win-x64 --self-contained true -o $target --nologo -v quiet `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true `
    -p:SatelliteResourceLanguages=ru
if ($LASTEXITCODE -ne 0) { throw "Сборка не удалась (код $LASTEXITCODE)" }
Get-ChildItem $target -Filter *.pdb | Remove-Item

$shell = New-Object -ComObject WScript.Shell
$link = $shell.CreateShortcut($shortcut)
$link.TargetPath = $exe
$link.WorkingDirectory = $target
$link.IconLocation = "$exe,0"
$link.Description = 'Плеер YouTube Music на панели задач'
$link.Save()

# Через Проводник, а не напрямую: запущенное из приложения Claude (пакет Microsoft Store) видело бы вместо настоящей
# %LOCALAPPDATA%\YtmBar личную копию в пакете Claude — со своим входом и настройками (см. CLAUDE.md).
Start-Process explorer.exe $exe
Write-Output "Установлено: $exe"
Write-Output "Ярлык: $shortcut"
