; Instalador Universal do Clipora 1.0.72 (Inno Setup 6)
; 10 idiomas (PT-BR, PT-PT, EN, ES, FR, DE, IT, ZH, JA, RU)
; Suporta: Modo Usuário (%LocalAppData%\Programs\Clipora) OU Administrador (%ProgramFiles%\Clipora)
;          Instalação padrão no Windows (Menu Iniciar, Busca/App Paths, Área de Trabalho, Desinstalador)
;          OU Geração de Versão Portátil (com portable.flag, sem registro no Windows)

#define MyAppName "Clipora"
#define MyAppVersion "1.0.72"
#define MyAppPublisher "Clipora"
#define MyAppExeName "Clipora.exe"

[Setup]
AppId={{8F6E3C21-5B4A-4D7E-9A1C-4C1B0FA10001}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName}
AppPublisher={#MyAppPublisher}
AppPublisherURL=https://github.com/cwbffm/clipora
AppSupportURL=https://github.com/cwbffm/clipora/issues
AppUpdatesURL=https://github.com/cwbffm/clipora/releases/latest
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
Uninstallable=not IsPortableMode
UninstallDisplayName={#MyAppName}
UninstallDisplayIcon={app}\{#MyAppExeName}
OutputDir=Output
OutputBaseFilename=Clipora-{#MyAppVersion}-Setup
SetupIconFile=app.ico
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
ShowLanguageDialog=yes
UsePreviousLanguage=no
ArchitecturesAllowed=x64compatible x86compatible
CloseApplications=no
RestartApplications=no
VersionInfoVersion=1.0.72.0
VersionInfoProductName={#MyAppName}
VersionInfoProductVersion=1.0.72.0
VersionInfoDescription=Clipora 1.0.72 Universal Installer (User, Admin or Portable)

[Languages]
Name: "pt_BR"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"
Name: "pt_PT"; MessagesFile: "compiler:Languages\Portuguese.isl"
Name: "en";    MessagesFile: "compiler:Default.isl"
Name: "es";    MessagesFile: "compiler:Languages\Spanish.isl"
Name: "fr";    MessagesFile: "compiler:Languages\French.isl"
Name: "de";    MessagesFile: "compiler:Languages\German.isl"
Name: "it";    MessagesFile: "compiler:Languages\Italian.isl"
Name: "zh";    MessagesFile: "compiler:Default.isl,ChineseSimplified.isl"
Name: "ja";    MessagesFile: "compiler:Languages\Japanese.isl"
Name: "ru";    MessagesFile: "compiler:Languages\Russian.isl"

[CustomMessages]
; --- Português (Brasil) ---
pt_BR.StartupGroup=Inicialização:
pt_BR.StartupTask=Iniciar o {#MyAppName} junto com o Windows
pt_BR.UninstallLink=Desinstalar {#MyAppName}
pt_BR.AppComment=Gerenciador de área de transferência, modelos, emojis e captura de tela
pt_BR.UninstComment=Remover o {#MyAppName} deste computador
pt_BR.ModeTitle=Tipo de Instalação
pt_BR.ModeSub=Escolha como deseja usar o {#MyAppName} neste computador.
pt_BR.ModeDesc=Você pode instalar normalmente no Windows (com Menu Iniciar, Busca e desinstalador) ou gerar uma pasta portátil pronta para pendrive.
pt_BR.ModeNormal=Instalar no Windows (recomendado — Menu Iniciar, Busca do Windows e desinstalador)
pt_BR.ModePortable=Gerar versão portátil (sem instalação no sistema; salva os dados na pasta Dados)
pt_BR.PortableFolder=Clipora-Portatil

; --- Português (Portugal) ---
pt_PT.StartupGroup=Arranque:
pt_PT.StartupTask=Iniciar o {#MyAppName} com o Windows
pt_PT.UninstallLink=Desinstalar {#MyAppName}
pt_PT.AppComment=Gestor de área de transferência, modelos, emojis e captura de ecrã
pt_PT.UninstComment=Remover o {#MyAppName} deste computador
pt_PT.ModeTitle=Tipo de Instalação
pt_PT.ModeSub=Escolha como pretende utilizar o {#MyAppName} neste computador.
pt_PT.ModeDesc=Pode instalar normalmente no Windows (com Menu Iniciar, Pesquisa e desinstalador) ou gerar uma pasta portátil pronta para pen USB.
pt_PT.ModeNormal=Instalar no Windows (recomendado — Menu Iniciar, Pesquisa do Windows e desinstalador)
pt_PT.ModePortable=Gerar versão portátil (sem instalação no sistema; guarda os dados na pasta Dados)
pt_PT.PortableFolder=Clipora-Portatil

; --- English ---
en.StartupGroup=Startup:
en.StartupTask=Start {#MyAppName} with Windows
en.UninstallLink=Uninstall {#MyAppName}
en.AppComment=Clipboard manager, templates, emojis and screenshot tool
en.UninstComment=Remove {#MyAppName} from this computer
en.ModeTitle=Installation Mode
en.ModeSub=Choose how you want to use {#MyAppName} on this computer.
en.ModeDesc=You can install normally on Windows (with Start Menu, Windows Search and uninstaller) or extract a portable folder ready for a USB drive.
en.ModeNormal=Install on Windows (recommended — Start Menu, Windows Search and uninstaller)
en.ModePortable=Create portable version (no system install; saves data inside the Dados folder)
en.PortableFolder=Clipora-Portable

; --- Español ---
es.StartupGroup=Inicio:
es.StartupTask=Iniciar {#MyAppName} con Windows
es.UninstallLink=Desinstalar {#MyAppName}
es.AppComment=Gestor de portapapeles, plantillas, emojis y captura de pantalla
es.UninstComment=Eliminar {#MyAppName} de este equipo
es.ModeTitle=Tipo de instalación
es.ModeSub=Elige cómo deseas usar {#MyAppName} en este equipo.
es.ModeDesc=Puedes instalar normalmente en Windows (con Menú Inicio, Búsqueda y desinstalador) o crear una carpeta portátil lista para USB.
es.ModeNormal=Instalar en Windows (recomendado — Menú Inicio, Búsqueda de Windows y desinstalador)
es.ModePortable=Crear versión portátil (sin instalación en el sistema; guarda los datos en la carpeta Dados)
es.PortableFolder=Clipora-Portatil

; --- Français ---
fr.StartupGroup=Démarrage :
fr.StartupTask=Lancer {#MyAppName} au démarrage de Windows
fr.UninstallLink=Désinstaller {#MyAppName}
fr.AppComment=Gestionnaire de presse-papiers, modèles, emojis et capture d'écran
fr.UninstComment=Supprimer {#MyAppName} de cet ordinateur
fr.ModeTitle=Mode d'installation
fr.ModeSub=Choisissez comment utiliser {#MyAppName} sur cet ordinateur.
fr.ModeDesc=Vous pouvez l'installer normalement sous Windows (Menu Démarrer, Recherche et désinstalleur) ou créer un dossier portable prêt pour clé USB.
fr.ModeNormal=Installer sous Windows (recommandé — Menu Démarrer, Recherche Windows et désinstalleur)
fr.ModePortable=Créer une version portable (sans installation système ; données dans le dossier Dados)
fr.PortableFolder=Clipora-Portable

; --- Deutsch ---
de.StartupGroup=Autostart:
de.StartupTask={#MyAppName} mit Windows starten
de.UninstallLink={#MyAppName} deinstallieren
de.AppComment=Zwischenablage-Manager, Vorlagen, Emojis und Screenshot-Werkzeug
de.UninstComment={#MyAppName} von diesem Computer entfernen
de.ModeTitle=Installationsart
de.ModeSub=Wählen Sie aus, wie Sie {#MyAppName} auf diesem Computer nutzen möchten.
de.ModeDesc=Sie können normal unter Windows installieren (Startmenü, Windows-Suche und Deinstallation) oder einen portablen Ordner für USB-Sticks erstellen.
de.ModeNormal=Unter Windows installieren (empfohlen — Startmenü, Windows-Suche und Deinstallation)
de.ModePortable=Portable Version erstellen (keine Systeminstallation; Daten im Ordner Dados)
de.PortableFolder=Clipora-Portable

; --- Italiano ---
it.StartupGroup=Avvio:
it.StartupTask=Avvia {#MyAppName} con Windows
it.UninstallLink=Disinstalla {#MyAppName}
it.AppComment=Gestore appunti, modelli, emoji e strumento di cattura schermo
it.UninstComment=Rimuovi {#MyAppName} da questo computer
it.ModeTitle=Tipo di installazione
it.ModeSub=Scegli come utilizzare {#MyAppName} su questo computer.
it.ModeDesc=Puoi installare normalmente su Windows (Menu Start, Ricerca e programma di disinstallazione) o creare una cartella portatile per chiavetta USB.
it.ModeNormal=Installa su Windows (consigliato — Menu Start, Ricerca Windows e disinstallazione)
it.ModePortable=Crea versione portatile (nessuna installazione di sistema; dati nella cartella Dados)
it.PortableFolder=Clipora-Portable

; --- 中文 (简体) ---
zh.StartupGroup=启动：
zh.StartupTask=随 Windows 自动启动 {#MyAppName}
zh.UninstallLink=卸载 {#MyAppName}
zh.AppComment=剪贴板管理器、模板、表情符号与截图工具
zh.UninstComment=从此计算机中移除 {#MyAppName}
zh.ModeTitle=安装模式
zh.ModeSub=选择您希望在此计算机上使用 {#MyAppName} 的方式。
zh.ModeDesc=您可以正常安装到 Windows（含开始菜单、Windows 搜索和卸载程序），或生成适合 U 盘使用的便携版文件夹。
zh.ModeNormal=安装到 Windows（推荐 — 开始菜单、Windows 搜索与卸载程序）
zh.ModePortable=生成便携版（不写入系统；所有数据保存在 Dados 文件夹中）
zh.PortableFolder=Clipora-Portable

; --- 日本語 ---
ja.StartupGroup=スタートアップ:
ja.StartupTask=Windows 起動時に {#MyAppName} を起動する
ja.UninstallLink={#MyAppName} をアンインストール
ja.AppComment=クリップボード管理・テンプレート・絵文字・スクリーンショットツール
ja.UninstComment=このコンピューターから {#MyAppName} を削除します
ja.ModeTitle=インストールモード
ja.ModeSub=このコンピューターで {#MyAppName} をどのように使用するか選択してください。
ja.ModeDesc=Windows に通常インストール（スタートメニュー・Windows 検索・アンインストーラー対応）するか、USB 向けのポータブル版を作成できます。
ja.ModeNormal=Windows にインストール（推奨 — スタートメニュー・Windows 検索・アンインストーラー）
ja.ModePortable=ポータブル版を作成（システム登録なし・データは Dados フォルダに保存）
ja.PortableFolder=Clipora-Portable

; --- Русский ---
ru.StartupGroup=Автозапуск:
ru.StartupTask=Запускать {#MyAppName} вместе с Windows
ru.UninstallLink=Удалить {#MyAppName}
ru.AppComment=Менеджер буфера обмена, шаблоны, эмодзи и снимки экрана
ru.UninstComment=Удалить {#MyAppName} с этого компьютера
ru.ModeTitle=Режим установки
ru.ModeSub=Выберите способ использования {#MyAppName} на этом компьютере.
ru.ModeDesc=Вы можете установить программу в Windows (меню «Пуск», поиск Windows и деинсталлятор) или создать портативную папку для флешки.
ru.ModeNormal=Установить в Windows (рекомендуется — меню «Пуск», поиск Windows и удаление)
ru.ModePortable=Создать портативную версию (без записи в систему; данные в папке Dados)
ru.PortableFolder=Clipora-Portable

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Check: not IsPortableMode
Name: "startup"; Description: "{cm:StartupTask}"; GroupDescription: "{cm:StartupGroup}"; Flags: unchecked; Check: not IsPortableMode

[Files]
Source: "Clipora.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "LEIAME.txt"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
; Menu Iniciar + Busca do Windows (padrão oficial do Windows)
Name: "{autoprograms}\{#MyAppName}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Comment: "{cm:AppComment}"; Check: not IsPortableMode
Name: "{autoprograms}\{#MyAppName}\{cm:UninstallLink}"; Filename: "{uninstallexe}"; Comment: "{cm:UninstComment}"; Check: not IsPortableMode
; Área de Trabalho (opcional)
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Comment: "{cm:AppComment}"; Tasks: desktopicon; Check: not IsPortableMode

[Registry]
; App Paths: permite encontrar e abrir "Clipora" direto pela Busca do Windows e Win+R
Root: HKA; Subkey: "Software\Microsoft\Windows\CurrentVersion\App Paths\{#MyAppExeName}"; ValueType: string; ValueName: ""; ValueData: "{app}\{#MyAppExeName}"; Flags: uninsdeletekey; Check: not IsPortableMode
Root: HKA; Subkey: "Software\Microsoft\Windows\CurrentVersion\App Paths\{#MyAppExeName}"; ValueType: string; ValueName: "Path"; ValueData: "{app}"; Flags: uninsdeletekey; Check: not IsPortableMode
; Inicialização com o Windows (opcional)
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "{#MyAppName}"; ValueData: """{app}\{#MyAppExeName}"""; Flags: uninsdeletevalue; Tasks: startup; Check: not IsPortableMode

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent

[Code]
var
  ModePage: TInputOptionWizardPage;
  PortableParam: Boolean;
  UpdateParam: Boolean;
  DirFromCmdLine: Boolean;
  SavedNormalDir: String;

function IsPortableMode: Boolean;
begin
  if PortableParam then
    Result := True
  else if ModePage <> nil then
    Result := (ModePage.SelectedValueIndex = 1)
  else
    Result := False;
end;



function InitializeSetup: Boolean;
var
  I: Integer;
begin
  PortableParam := False;
  DirFromCmdLine := False;
  for I := 1 to ParamCount do
  begin
    if CompareText(ParamStr(I), '/PORTABLE') = 0 then
      PortableParam := True
    else if CompareText(ParamStr(I), '/CLIPORAUPDATE') = 0 then
      UpdateParam := True
    else if CompareText(Copy(ParamStr(I), 1, 5), '/DIR=') = 0 then
      DirFromCmdLine := True;
  end;
  Result := True;
end;

procedure InitializeWizard;
begin
  ModePage := CreateInputOptionPage(
    wpWelcome,
    ExpandConstant('{cm:ModeTitle}'),
    ExpandConstant('{cm:ModeSub}'),
    ExpandConstant('{cm:ModeDesc}'),
    True,
    False
  );
  ModePage.Add(ExpandConstant('{cm:ModeNormal}'));
  ModePage.Add(ExpandConstant('{cm:ModePortable}'));
  if PortableParam then
    ModePage.SelectedValueIndex := 1
  else
    ModePage.SelectedValueIndex := 0;
  SavedNormalDir := '';
end;

function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;
  if (CurPageID = ModePage.ID) and (not DirFromCmdLine) then
  begin
    if SavedNormalDir = '' then
      SavedNormalDir := WizardForm.DirEdit.Text;
    if IsPortableMode then
      WizardForm.DirEdit.Text := ExpandConstant('{userdesktop}\{cm:PortableFolder}')
    else
      WizardForm.DirEdit.Text := SavedNormalDir;
  end;
end;

function ShouldSkipPage(PageID: Integer): Boolean;
begin
  Result := False;
  if (PageID = wpSelectTasks) and IsPortableMode then
    Result := True;
end;


const
  WM_CLOSE = $0010;
  WM_QUERYENDSESSION = $0011;
  WM_ENDSESSION = $0016;
  ENDSESSION_CLOSEAPP = $00000001;

procedure StopRunningClipora;
var
  Wnd: HWND;
  WaitMs, ResultCode: Integer;
begin
  if not CheckForMutexes('Clipora_SingleInstance') then
    Exit;

  Wnd := FindWindowByWindowName('CLCLModernoMsg');
  if Wnd <> 0 then
    PostMessage(Wnd, WM_CLOSE, 0, 0);

  Wnd := FindWindowByWindowName('Clipora');
  if Wnd <> 0 then
  begin
    SendMessage(Wnd, WM_QUERYENDSESSION, 0, ENDSESSION_CLOSEAPP);
    PostMessage(Wnd, WM_ENDSESSION, 1, ENDSESSION_CLOSEAPP);
  end;

  WaitMs := 0;
  while CheckForMutexes('Clipora_SingleInstance') and (WaitMs < 2500) do
  begin
    Sleep(100);
    WaitMs := WaitMs + 100;
  end;

  if CheckForMutexes('Clipora_SingleInstance') then
  begin
    Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM {#MyAppExeName}', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
    WaitMs := 0;
    while CheckForMutexes('Clipora_SingleInstance') and (WaitMs < 2000) do
    begin
      Sleep(100);
      WaitMs := WaitMs + 100;
    end;
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  if UpdateParam and CheckForMutexes('Clipora_SingleInstance') then
    Result := 'Clipora is running. Close it before updating.';
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  FlagPath: String;
begin
  if CurStep = ssInstall then
  begin
    if not UpdateParam then StopRunningClipora;
  end
  else if (CurStep = ssPostInstall) and IsPortableMode then
  begin
    FlagPath := ExpandConstant('{app}\portable.flag');
    SaveStringToFile(FlagPath, 'Modo portatil ativo: os dados ficam na pasta Dados ao lado do Clipora.exe.' + #13#10, False);
  end;
end;

function InitializeUninstall: Boolean;
begin
  StopRunningClipora;
  Result := not CheckForMutexes('Clipora_SingleInstance');
  if not Result then
    SuppressibleMsgBox(
      'Feche o Clipora pela opção Sair no ícone da bandeja e tente novamente.' + #13#10 +
      'Exit Clipora from its tray icon and try again.', mbInformation, MB_OK, IDOK);
end;
