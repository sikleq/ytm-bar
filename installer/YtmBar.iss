; Установщик YTM Bar (Inno Setup 6). Собирается tools\build-release.ps1, руками: ISCC /DAppVersion=1.0.0 /DSourceDir=...
; Ставит без прав администратора в %LOCALAPPDATA%\Programs\YtmBar (туда же, куда tools\install.ps1), ярлык в «Пуск»,
; удаляется через «Приложения» Windows. Вход Google и настройки (%LOCALAPPDATA%\YtmBar) не трогает ни установка,
; ни удаление.

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\dist\app"
#endif
#ifndef OutputDir
  #define OutputDir "..\dist"
#endif

[Setup]
AppId={{6F0E9C2A-4B7D-4E1A-9C3F-2D8B5A71E4C6}
AppName=YTM Bar
AppVersion={#AppVersion}
AppVerName=YTM Bar {#AppVersion}
AppPublisher=sikleq
AppPublisherURL=https://github.com/sikleq/ytm-bar
DefaultDirName={localappdata}\Programs\YtmBar
DisableDirPage=yes
DefaultGroupName=YTM Bar
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
OutputDir={#OutputDir}
OutputBaseFilename=YtmBar-{#AppVersion}-Setup
SetupIconFile=..\src\YtmBar\Assets\app.ico
UninstallDisplayIcon={app}\YtmBar.exe
UninstallDisplayName=YTM Bar
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
; Запущенную программу закрыть перед заменой файлов и открыть снова после установки.
CloseApplications=force
RestartApplications=no

[Languages]
Name: "ru"; MessagesFile: "compiler:Languages\Russian.isl"

[Tasks]
Name: "desktopicon"; Description: "Значок на рабочем столе"; Flags: unchecked
; Автозапуск нужен не всем: по выбору. Программа при первом запуске видит ярлык в «Автозагрузке» и включает
; настройку «Запускать вместе с Windows»; дальше её меняют в меню настроек.
Name: "autostart"; Description: "Запускать вместе с Windows (в трей)"; Flags: unchecked

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[InstallDelete]
; С 31.10.2026 программа — один exe: файлы прежних сборок (.NET по отдельности, папки языков) убираются.
Type: files; Name: "{app}\*.dll"
Type: files; Name: "{app}\*.json"
Type: files; Name: "{app}\*.pdb"
Type: files; Name: "{app}\*.xml"
Type: filesandordirs; Name: "{app}\cs"
Type: filesandordirs; Name: "{app}\de"
Type: filesandordirs; Name: "{app}\es"
Type: filesandordirs; Name: "{app}\fr"
Type: filesandordirs; Name: "{app}\it"
Type: filesandordirs; Name: "{app}\ja"
Type: filesandordirs; Name: "{app}\ko"
Type: filesandordirs; Name: "{app}\pl"
Type: filesandordirs; Name: "{app}\pt-BR"
Type: filesandordirs; Name: "{app}\ru"
Type: filesandordirs; Name: "{app}\runtimes"
Type: filesandordirs; Name: "{app}\tr"
Type: filesandordirs; Name: "{app}\zh-Hans"
Type: filesandordirs; Name: "{app}\zh-Hant"

[Icons]
Name: "{userprograms}\YTM Bar"; Filename: "{app}\YtmBar.exe"; Comment: "Плеер YouTube Music на панели задач"
Name: "{userdesktop}\YTM Bar"; Filename: "{app}\YtmBar.exe"; Tasks: desktopicon
Name: "{userstartup}\YTM Bar"; Filename: "{app}\YtmBar.exe"; Parameters: "--tray"; Tasks: autostart

[Run]
Filename: "{app}\YtmBar.exe"; Description: "Запустить YTM Bar"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "{sys}\taskkill.exe"; Parameters: "/IM YtmBar.exe /F"; Flags: runhidden; RunOnceId: "StopYtmBar"

[UninstallDelete]
; Автозапуск — ярлык в «Автозагрузке», его программа ставит сама; при удалении он убирается.
Type: files; Name: "{userstartup}\YTM Bar.lnk"

[Registry]
; Отметки автозапуска и запись Run от версий до 31.10.2026: при удалении убираются, чтобы Windows не искала удалённый exe.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder"; ValueName: "YTM Bar.lnk"; Flags: uninsdeletevalue dontcreatekey
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueName: "YtmBar"; Flags: uninsdeletevalue dontcreatekey
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run"; ValueName: "YtmBar"; Flags: uninsdeletevalue dontcreatekey
