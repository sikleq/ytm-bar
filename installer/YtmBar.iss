; Установщик YTM Bar (Inno Setup 6). Собирается tools\build-release.ps1, руками: ISCC /DAppVersion=1.0.0 /DSourceDir=...
; Ставит с правами администратора в выбранную папку, по умолчанию C:\Program Files\YTM Bar, ярлык в «Пуск» по выбору, удаляется
; через «Приложения» Windows или unins000.exe в папке программы. Прежнюю установку из %LOCALAPPDATA%\Programs\YtmBar
; (до 04.11.2026) убирает сама. Вход Google и настройки (%LOCALAPPDATA%\YtmBar) не трогает ни установка, ни удаление.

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
DefaultDirName={autopf}\YTM Bar
DisableDirPage=no
DefaultGroupName=YTM Bar
DisableProgramGroupPage=yes
PrivilegesRequired=admin
; Автозапуск и данные принадлежат пользователю: ярлык в «Автозагрузке» и записи HKCU намеренны.
UsedUserAreasWarning=no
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
Name: "startmenu"; Description: "Ярлык в меню «Пуск»"
Name: "startmenu\common"; Description: "Для всех пользователей"; Flags: exclusive
Name: "startmenu\user"; Description: "Только для этого пользователя"; Flags: exclusive unchecked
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
; Обновление с другим выбором: ярлык прежнего выбора иначе остался бы (замер 04.11.2026). Только эти два файла.
Type: files; Name: "{commonprograms}\YTM Bar.lnk"; Tasks: not startmenu\common
Type: files; Name: "{userprograms}\YTM Bar.lnk"; Tasks: not startmenu\user

[Icons]
Name: "{commonprograms}\YTM Bar"; Filename: "{app}\YtmBar.exe"; Comment: "Плеер YouTube Music на панели задач"; Tasks: startmenu\common
Name: "{userprograms}\YTM Bar"; Filename: "{app}\YtmBar.exe"; Comment: "Плеер YouTube Music на панели задач"; Tasks: startmenu\user
Name: "{userdesktop}\YTM Bar"; Filename: "{app}\YtmBar.exe"; Tasks: desktopicon
Name: "{userstartup}\YTM Bar"; Filename: "{app}\YtmBar.exe"; Parameters: "--tray"; Tasks: autostart

[Run]
Filename: "{app}\YtmBar.exe"; Description: "Запустить YTM Bar"; Flags: nowait postinstall skipifsilent runasoriginaluser

[UninstallRun]
Filename: "{sys}\taskkill.exe"; Parameters: "/IM YtmBar.exe /F"; Flags: runhidden; RunOnceId: "StopYtmBar"
; Автозапуск — задание Планировщика, его создаёт программа; при удалении оно убирается.
Filename: "{sys}\schtasks.exe"; Parameters: "/Delete /TN ""YTM Bar"" /F"; Flags: runhidden; RunOnceId: "RemoveAutostartTask"

[UninstallDelete]
; Ярлык в «Автозагрузке»: от установщика или запасной вариант автозапуска; при удалении он убирается.
Type: files; Name: "{userstartup}\YTM Bar.lnk"

[Registry]
; Отметки автозапуска и запись Run от версий до 31.10.2026: при удалении убираются, чтобы Windows не искала удалённый exe.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder"; ValueName: "YTM Bar.lnk"; Flags: uninsdeletevalue dontcreatekey
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueName: "YtmBar"; Flags: uninsdeletevalue dontcreatekey
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run"; ValueName: "YtmBar"; Flags: uninsdeletevalue dontcreatekey

[Code]
const
  UninstallKey = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{6F0E9C2A-4B7D-4E1A-9C3F-2D8B5A71E4C6}_is1';
  OldUninstallTimeoutMs = 30000;
  OldUninstallPollMs = 500;

var
  FreshInstall: Boolean;

// Запоминается до установки: потом запись об установке уже есть.
function InitializeSetup: Boolean;
begin
  FreshInstall := not RegKeyExists(HKLM64, UninstallKey) and not RegKeyExists(HKCU, UninstallKey);
  Result := True;
end;

// Тему спрашиваем только при первой установке: обновление перезаписывало бы выбор, сделанный в настройках.
function IsFreshInstall: Boolean;
begin
  Result := FreshInstall;
end;

// Прежняя установка без прав администратора лежала в папке пользователя: иначе осталась бы вторая копия и вторая строка
// в «Приложениях». Её удаление данные не трогает. Удалитель работает во втором процессе, поэтому ждём исчезновения файла.
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  OldUninstaller: String;
  Code, WaitedMs: Integer;
begin
  Result := '';
  OldUninstaller := ExpandConstant('{localappdata}\Programs\YtmBar\unins000.exe');
  if not FileExists(OldUninstaller) then
    Exit;
  if not ExecAsOriginalUser(OldUninstaller, '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART', '', SW_HIDE, ewWaitUntilTerminated, Code) then
    Log('Прежняя установка: удалитель не запустился');
  WaitedMs := 0;
  while FileExists(OldUninstaller) and (WaitedMs < OldUninstallTimeoutMs) do
  begin
    Sleep(OldUninstallPollMs);
    WaitedMs := WaitedMs + OldUninstallPollMs;
  end;
  if FileExists(OldUninstaller) then
    Log('Прежняя установка осталась: ' + OldUninstaller)
  else
    // Удалитель оставлял пустую папку (замер 04.11.2026). RemoveDir удаляет только пустую.
    RemoveDir(ExtractFileDir(OldUninstaller));
end;

// Ответ о теме для программы: она прочитает его при первом запуске и удалит файл. Папка данных, а не папка программы:
// Program Files обычному пользователю только для чтения, файл не удалился бы, и тема применялась бы при каждом запуске.
procedure CurStepChanged(CurStep: TSetupStep);
var
  Theme: String;
  Code: Integer;
begin
  if (CurStep <> ssPostInstall) or not FreshInstall then
    Exit;
  if WizardIsTaskSelected('theme_standard') then
    Theme := 'standard'
  else
    Theme := 'glass';
  ExecAsOriginalUser(ExpandConstant('{cmd}'),
    '/c mkdir "%LOCALAPPDATA%\YtmBar" 2>nul & (echo ' + Theme + ')> "%LOCALAPPDATA%\YtmBar\install-theme.txt"',
    '', SW_HIDE, ewWaitUntilTerminated, Code);
end;

// Сам удалитель оставлял пустую папку программы: он ещё лежит в ней, когда работает этот код, а процессы браузера закрываются
// вслед за программой и могут держать папку. Отдельный процесс ждёт и убирает её; rd удаляет только пустую, чужие файлы останутся.
procedure RemoveAppFolderAfterExit;
var
  Folder: String;
  Code: Integer;
begin
  Folder := ExpandConstant('{app}');
  Exec(ExpandConstant('{cmd}'),
    '/c for /l %i in (1,1,30) do @(ping -n 2 127.0.0.1 >nul & rd "' + Folder + '" 2>nul & if not exist "' + Folder + '" exit /b)',
    ExpandConstant('{sys}'), SW_HIDE, ewNoWait, Code);
end;

// После удаления спросить, стереть ли и данные: вход Google, настройки, журнал. По умолчанию «Нет» — чтобы после
// переустановки не входить в аккаунт заново. Тихое удаление (/SILENT) данные не трогает.
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  DataDir: String;
begin
  if CurUninstallStep = usPostUninstall then
    RemoveAppFolderAfterExit;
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
