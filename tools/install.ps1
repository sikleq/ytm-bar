# Ставит текущую Release-сборку поверх установленного YTM Bar, в папку, которую выбрали в установщике (по умолчанию
# C:\Program Files\YTM Bar). Запись туда требует прав: Windows спросит подтверждение. Сборка готовится без прав.
# Первая установка, ярлыки и удаление — дело Setup.exe. Вход Google, кэш и настройки лежат в %LOCALAPPDATA%\YtmBar и не трогаются.
#
# Запуск: powershell -ExecutionPolicy Bypass -File tools\install.ps1
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$uninstallKey = 'HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{6F0E9C2A-4B7D-4E1A-9C3F-2D8B5A71E4C6}_is1'
$target = (Get-ItemProperty $uninstallKey -ErrorAction SilentlyContinue).'Inno Setup: App Path'
if (-not $target) { throw 'YTM Bar не установлен: сначала поставьте Setup.exe (tools\build-release.ps1 собирает его в dist)' }
$exe = Join-Path $target 'YtmBar.exe'
$staging = Join-Path $root 'dist\install-staging'

if (Test-Path $staging) { Remove-Item $staging -Recurse -Force }
dotnet publish (Join-Path $root 'src\YtmBar\YtmBar.csproj') -c Release -r win-x64 --self-contained true -o $staging --nologo -v quiet `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:SatelliteResourceLanguages=ru
if ($LASTEXITCODE -ne 0) { throw "Сборка не удалась (код $LASTEXITCODE)" }

# Запущенная программа держит свой файл: закрываем её, иначе новый exe не встанет.
Get-Process YtmBar -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Seconds 1

$copy = "Copy-Item -LiteralPath '$staging\YtmBar.exe' -Destination '$exe' -Force"
$process = Start-Process powershell -Verb RunAs -Wait -PassThru -WindowStyle Hidden -ArgumentList '-NoProfile', '-Command', $copy
if ($process.ExitCode -ne 0) { throw "Файл не заменён (код $($process.ExitCode))" }
Remove-Item $staging -Recurse -Force

# Через Проводник, а не напрямую: запущенное из приложения Claude (пакет Microsoft Store) видело бы вместо настоящей
# %LOCALAPPDATA%\YtmBar личную копию в пакете Claude — со своим входом и настройками (см. CLAUDE.md).
Start-Process explorer.exe $exe
Write-Output "Установлено: $exe"
