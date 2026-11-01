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
; Автозапуск нужен не всем: по выбору. Программа при первом запуске видит ярлык в «Автозагрузке», включает
; настройку «Запускать вместе с Windows» и заменяет ярлык заданием Планировщика; дальше её меняют в меню настроек.
Name: "autostart"; Description: "Запускать вместе с Windows (в трей)"; Flags: unchecked
; Тема блоков на панели задач. Ответ записывается рядом с exe, программа читает его при первом запуске; дальше тему
; и настройки обеих тем меняют в меню настроек, раздел «Оформление».
Name: "theme_glass"; Description: "Стеклянная"; GroupDescription: "Тема виджета на панели задач:"; Flags: exclusive; Check: IsFreshInstall
Name: "theme_standard"; Description: "Стандартная"; GroupDescription: "Тема виджета на панели задач:"; Flags: exclusive unchecked; Check: IsFreshInstall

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
; Автозапуск — задание Планировщика, его создаёт программа; при удалении оно убирается.
Filename: "{sys}\schtasks.exe"; Parameters: "/Delete /TN ""YTM Bar"" /F"; Flags: runhidden; RunOnceId: "RemoveAutostartTask"

[UninstallDelete]
; Ярлык в «Автозагрузке»: от установщика или запасной вариант автозапуска; при удалении он убирается.
Type: files; Name: "{userstartup}\YTM Bar.lnk"
Type: files; Name: "{app}\install-theme.txt"

[Registry]
; Отметки автозапуска и запись Run от версий до 31.10.2026: при удалении убираются, чтобы Windows не искала удалённый exe.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder"; ValueName: "YTM Bar.lnk"; Flags: uninsdeletevalue dontcreatekey
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueName: "YtmBar"; Flags: uninsdeletevalue dontcreatekey
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run"; ValueName: "YtmBar"; Flags: uninsdeletevalue dontcreatekey

[Code]
var
  FreshInstall: Boolean;

// Запоминается до установки: потом запись об установке уже есть.
function InitializeSetup: Boolean;
begin
  FreshInstall := not RegKeyExists(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{6F0E9C2A-4B7D-4E1A-9C3F-2D8B5A71E4C6}_is1');
  Result := True;
end;

// Тему спрашиваем только при первой установке: обновление перезаписывало бы выбор, сделанный в настройках.
function IsFreshInstall: Boolean;
begin
  Result := FreshInstall;
end;

// Ответ о теме для программы: она прочитает его при первом запуске и удалит файл.
procedure CurStepChanged(CurStep: TSetupStep);
var
  Theme: String;
begin
  if (CurStep <> ssPostInstall) or not FreshInstall then
    Exit;
  if WizardIsTaskSelected('theme_standard') then
    Theme := 'standard'
  else
    Theme := 'glass';
  SaveStringToFile(ExpandConstant('{app}\install-theme.txt'), Theme, False);
end;

// После удаления спросить, стереть ли и данные: вход Google, настройки, журнал. По умолчанию «Нет» — чтобы после
// переустановки не входить в аккаунт заново. Тихое удаление (/SILENT) данные не трогает.
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  DataDir: String;
begin
  if (CurUninstallStep <> usPostUninstall) or UninstallSilent then
    Exit;
  DataDir := ExpandConstant('{localappdata}\YtmBar');
  if not DirExists(DataDir) then
    Exit;
  if MsgBox('Удалить также вход в аккаунт Google, настройки и журнал YTM Bar?' + #13#10#13#10 +
      'Если оставить, после новой установки входить заново не придётся.',
      mbConfirmation, MB_YESNO or MB_DEFBUTTON2) <> IDYES then
    Exit;
  // Процессы встроенного браузера закрываются вслед за программой и ещё держат файлы профиля.
  Sleep(2000);
  if not DelTree(DataDir, True, True, True) then
    MsgBox('Часть данных удалить не удалось: ' + DataDir + #13#10 + 'Её можно удалить вручную.', mbInformation, MB_OK);
end;
