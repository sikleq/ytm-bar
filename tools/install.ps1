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
# Ждём, пока процесс правда выйдет: через 1 с файл бывал ещё занят, копирование падало, и установка удавалась только со второго раза (11.11.2026).
Get-Process YtmBar -ErrorAction SilentlyContinue | Stop-Process -Force
Get-Process YtmBar -ErrorAction SilentlyContinue | Wait-Process -Timeout 15 -ErrorAction SilentlyContinue

# С правами администратора выполняется только замена файла. Папка сборки доступна любой программе пользователя, поэтому файл сначала
# копируется в защищённую папку, там сверяется с отпечатком, снятым до запроса прав, и лишь потом встаёт на место.
# Копия с повтором: Windows отпускает файл не сразу после выхода процесса.
$source = Join-Path $staging 'YtmBar.exe'
$hash = (Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash
$quote = { param($text) "'" + $text.Replace("'", "''") + "'" }
$copy = @"
`$ErrorActionPreference = 'Stop'
`$source = $(& $quote $source)
`$target = $(& $quote $exe)
`$fresh = `$target + '.new'
foreach (`$try in 1..20) {
    try {
        Copy-Item -LiteralPath `$source -Destination `$fresh -Force
        if ((Get-FileHash -LiteralPath `$fresh -Algorithm SHA256).Hash -ne '$hash') { Remove-Item -LiteralPath `$fresh -Force; exit 2 }
        Move-Item -LiteralPath `$fresh -Destination `$target -Force
        exit 0
    } catch { Start-Sleep -Milliseconds 500 }
}
Remove-Item -LiteralPath `$fresh -Force -ErrorAction SilentlyContinue
exit 1
"@
$encoded = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($copy))
$powershell = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
$process = Start-Process $powershell -Verb RunAs -Wait -PassThru -WindowStyle Hidden -ArgumentList '-NoProfile', '-EncodedCommand', $encoded
if ($process.ExitCode -eq 2) { throw 'Файл сборки изменился во время установки, ничего не заменено' }
if ($process.ExitCode -ne 0) { throw "Файл не заменён (код $($process.ExitCode))" }
Remove-Item $staging -Recurse -Force

# Через WMI, а не напрямую: запущенное из приложения Claude (пакет Microsoft Store) видело бы вместо настоящей
# %LOCALAPPDATA%\YtmBar личную копию в пакете Claude — со своим входом и настройками (см. CLAUDE.md).
# Сразу в трей, как при входе в Windows: через Проводник ключ --tray не передать, и после установки открывалось окно (11.11.2026).
$started = Invoke-CimMethod -ClassName Win32_Process -MethodName Create -Arguments @{ CommandLine = "cmd /c start `"`" `"$exe`" --tray" }
if ($started.ReturnValue -ne 0) { Start-Process explorer.exe $exe }
Write-Output "Установлено: $exe"
