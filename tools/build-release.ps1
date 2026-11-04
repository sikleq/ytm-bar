# Собирает релиз YTM Bar для GitHub Releases в папку dist:
#   YtmBar-<версия>-Setup.exe     установщик (Inno Setup): с правами администратора, папка на выбор, по умолчанию C:\Program Files\YTM Bar, ярлык в «Пуск»
#   YtmBar-<версия>-portable.zip  папка YtmBar с portable.txt: всё (вход, настройки, журнал) хранится рядом, в Data
# Сборка автономная (.NET внутри): работает на Windows 10 2004+ / 11 без установленного .NET.
# Всё собрано в один YtmBar.exe (вместо ~485 файлов .NET и WPF); языки .NET — только русский.
#
# Нужен Inno Setup 6 (winget install JRSoftware.InnoSetup).
# Запуск: powershell -ExecutionPolicy Bypass -File tools\build-release.ps1
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'src\YtmBar\YtmBar.csproj'
$dist = Join-Path $root 'dist'
$app = Join-Path $dist 'app'

$version = ([xml](Get-Content $project -Raw)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
if (-not $version) { throw 'В YtmBar.csproj нет <Version>' }

$iscc = @("$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe") |
    Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw 'Не найден Inno Setup 6 (ISCC.exe): winget install JRSoftware.InnoSetup' }

if (Test-Path $dist) { Remove-Item $dist -Recurse -Force }
dotnet publish $project -c Release -r win-x64 --self-contained true -o $app --nologo -v quiet `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:SatelliteResourceLanguages=ru
if ($LASTEXITCODE -ne 0) { throw "Сборка не удалась (код $LASTEXITCODE)" }
# Отладочные символы в релизе не нужны.
Get-ChildItem $app -Filter *.pdb | Remove-Item

# Portable: та же сборка в папке YtmBar и метка portable.txt рядом с exe.
$portable = Join-Path $dist 'portable\YtmBar'
New-Item -ItemType Directory -Force $portable | Out-Null
Copy-Item "$app\*" $portable -Recurse
Set-Content -Path (Join-Path $portable 'portable.txt') -Encoding UTF8 -Value @(
    'Portable-версия YTM Bar: вход Google, настройки и журнал хранятся в папке Data рядом с программой.',
    'Удалите этот файл, чтобы программа хранила данные в %LOCALAPPDATA%\YtmBar, как установленная.')
$zip = Join-Path $dist "YtmBar-$version-portable.zip"
Compress-Archive -Path $portable -DestinationPath $zip

& $iscc /Q "/DAppVersion=$version" "/DSourceDir=$app" "/DOutputDir=$dist" (Join-Path $root 'installer\YtmBar.iss')
if ($LASTEXITCODE -ne 0) { throw "Inno Setup не собрал установщик (код $LASTEXITCODE)" }

Get-ChildItem $dist -File | ForEach-Object { '{0}  {1:N1} МБ' -f $_.Name, ($_.Length / 1MB) }
