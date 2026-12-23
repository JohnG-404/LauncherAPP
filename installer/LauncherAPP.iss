; Instalador do LauncherAPP (Inno Setup 6).
; Instala só para o usuário atual, sem pedir administrador, em %LocalAppData%\Programs\LauncherAPP.
; A biblioteca e as configurações (%LocalAppData%\LauncherAPP) ficam no computador ao desinstalar.
;
; Uso: publique o app em ..\publish (veja .github/workflows/release.yml) e rode
;   iscc /DAppVersion=1.0.0 installer\LauncherAPP.iss
; Com /DUpdateId=<conteúdo do base.id> sai o instalador de atualização: só os arquivos do app, para quem já tem o mesmo
; .NET instalado. É o que o app baixa sozinho sempre que pode.

#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#ifndef PublishDir
  #define PublishDir "..\publish"
#endif
#ifndef InstalledSize
  #define InstalledSize 0
#endif

[Setup]
AppId={{6F1B7C2E-4D7A-4C55-9B0E-3C1A2F8E9D10}
AppName=LauncherAPP
AppVersion={#AppVersion}
AppVerName=LauncherAPP {#AppVersion}
AppPublisher=LauncherAPP
; A assinatura digital só é aceita se estes dados baterem com os do LauncherAPP.exe (veja .signpath\).
VersionInfoVersion={#AppVersion}
VersionInfoProductName=LauncherAPP
VersionInfoProductTextVersion={#AppVersion}
DefaultDirName={localappdata}\Programs\LauncherAPP
DefaultGroupName=LauncherAPP
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
OutputDir=..\dist
#ifdef UpdateId
OutputBaseFilename=LauncherAPP-{#AppVersion}-update-{#UpdateId}
#else
OutputBaseFilename=LauncherAPP-{#AppVersion}-setup
#endif
; O tamanho em "Aplicativos instalados" é o do app inteiro, também depois de uma atualização pequena.
UninstallDisplaySize={#InstalledSize}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
SetupIconFile=..\src\LauncherApp.App\Assets\LauncherAPP.ico
UninstallDisplayIcon={app}\LauncherAPP.exe
UninstallDisplayName=LauncherAPP
CloseApplications=yes

[Languages]
#ifdef UpdateId
Name: "ptbr"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"
#else
Name: "ptbr"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"; InfoBeforeFile: "privacidade.pt-BR.txt"
Name: "en"; MessagesFile: "compiler:Default.isl"; InfoBeforeFile: "privacidade.en.txt"
#endif

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked
#ifndef UpdateId
; Só na primeira instalação: depois disso vale o que estiver em Configurações.
Name: "onlineimages"; Description: "{cm:OnlineImages}"; GroupDescription: "{cm:InternetAccess}"; Check: IsFirstInstall
Name: "checkupdates"; Description: "{cm:CheckUpdates}"; GroupDescription: "{cm:InternetAccess}"; Check: IsFirstInstall
#endif

[Files]
#ifndef UpdateId
Source: "{#PublishDir}\base\*"; DestDir: "{app}"; Excludes: "base.id"; Flags: ignoreversion recursesubdirs
#endif
Source: "{#PublishDir}\app\*"; DestDir: "{app}"; Excludes: "\LauncherAPP.exe"; Flags: ignoreversion recursesubdirs
#ifdef UpdateId
Source: "{#PublishDir}\app\LauncherAPP.exe"; DestDir: "{app}"; Flags: ignoreversion
#else
Source: "{#PublishDir}\app\LauncherAPP.exe"; DestDir: "{app}"; Flags: ignoreversion; AfterInstall: SaveInternetChoices
; Por último: uma instalação interrompida fica sem ele, e a próxima atualização baixa tudo de novo.
Source: "{#PublishDir}\base\base.id"; DestDir: "{app}"; Flags: ignoreversion

[InstallDelete]
Type: files; Name: "{app}\base.id"
#endif

[Icons]
Name: "{userprograms}\LauncherAPP"; Filename: "{app}\LauncherAPP.exe"
Name: "{userdesktop}\LauncherAPP"; Filename: "{app}\LauncherAPP.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\LauncherAPP.exe"; Description: "{cm:LaunchProgram,LauncherAPP}"; Flags: nowait postinstall skipifsilent
; Atualização automática: o app roda este instalador com /SILENT /RESTARTAPPLICATIONS; ao terminar, abre o app de novo.
; Outras instalações silenciosas, como a do WinGet, não abrem o app.
Filename: "{app}\LauncherAPP.exe"; Flags: nowait runasoriginaluser; Check: IsAppUpdate; AfterInstall: MakeSureAppOpened

[Registry]
; "Iniciar com o Windows" é gravado pelo app; o desinstalador apaga.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueName: "LauncherAPP"; ValueType: none; Flags: uninsdeletevalue dontcreatekey

[CustomMessages]
ptbr.InternetAccess=Acesso à internet (pode ser mudado em Configurações):
en.InternetAccess=Internet access (can be changed in Settings):
ptbr.OnlineImages=Buscar capas e ícones na internet
en.OnlineImages=Find covers and icons online
ptbr.CheckUpdates=Procurar atualizações
en.CheckUpdates=Check for updates
ptbr.CloseBeforeUninstall=O LauncherAPP está aberto, talvez só no ícone da bandeja, perto do relógio.%n%nClique no ícone com o botão direito, escolha Sair e depois clique em OK para continuar.
en.CloseBeforeUninstall=LauncherAPP is open, maybe only as an icon in the notification area, near the clock.%n%nRight-click the icon, choose Exit and then click OK to continue.

#ifdef UpdateId
ptbr.NeedsFullSetup=Este arquivo só atualiza um LauncherAPP já instalado. Baixe o LauncherAPP-{#AppVersion}-setup.exe.
en.NeedsFullSetup=This file only updates an installed LauncherAPP. Download LauncherAPP-{#AppVersion}-setup.exe instead.
#endif

[Code]
#ifdef UpdateId
// Sem o .NET certo na pasta, o app não abriria depois desta atualização.
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Id: AnsiString;
begin
  Result := '';
  if not LoadStringFromFile(ExpandConstant('{app}\base.id'), Id) or (Trim(String(Id)) <> '{#UpdateId}') then
    Result := CustomMessage('NeedsFullSetup');
end;
#else
function SettingsFile: String;
begin
  Result := ExpandConstant('{localappdata}\LauncherAPP\settings.json');
end;

function IsFirstInstall: Boolean;
begin
  Result := not FileExists(SettingsFile);
end;

function JsonBool(Value: Boolean): String;
begin
  if Value then Result := 'true' else Result := 'false';
end;

// Grava o que foi desmarcado antes de o app abrir pela primeira vez. O que não está no arquivo fica no padrão do app.
procedure SaveInternetChoices;
var
  Images, Updates: Boolean;
begin
  if not IsFirstInstall then Exit;
  Images := WizardIsTaskSelected('onlineimages');
  Updates := WizardIsTaskSelected('checkupdates');
  if Images and Updates then Exit;
  ForceDirectories(ExtractFileDir(SettingsFile));
  SaveStringToFile(SettingsFile, '{"DownloadCovers": ' + JsonBool(Images) + ', "DownloadIcons": ' + JsonBool(Images)
    + ', "CheckUpdates": ' + JsonBool(Updates) + '}', False);
end;
#endif

function IsAppUpdate: Boolean;
var
  I: Integer;
begin
  Result := False;
  if WizardSilent then
    for I := 1 to ParamCount do
      if CompareText(ParamStr(I), '/RESTARTAPPLICATIONS') = 0 then
        Result := True;
end;

// Espera o app abrir antes de o instalador seguir. O passo seguinte, "restart applications" do Restart Manager, mexe nos
// arquivos recém-copiados; se o app estiver começando nessa hora, o .NET não consegue ler os dele (0x80070020) e fecha.
// No teste, isso aconteceu em 16 de 84 atualizações. Aberto, o app cria o mutex. Se não abrir, tenta de novo; se só estiver
// demorando, a segunda cópia fecha sozinha.
procedure MakeSureAppOpened;
var
  Attempt, Wait, Code: Integer;
begin
  for Attempt := 1 to 8 do
  begin
    for Wait := 1 to 15 do
    begin
      if CheckForMutexes('Local\LauncherAPP.Instance') then Exit;
      Sleep(200);
    end;
    Log('O app ainda não abriu; abrindo de novo.');
    ExecAsOriginalUser(ExpandConstant('{app}\LauncherAPP.exe'), '', '', SW_SHOWNORMAL, ewNoWait, Code);
  end;
end;

// Só o desinstalador confere se o app está aberto. O instalador não usa AppMutex: a atualização automática roda este
// instalador com o app ainda fechando, e com AppMutex ela seria cancelada; lá quem fecha o app é CloseApplications.
function InitializeUninstall(): Boolean;
begin
  Result := True;
  while Result and CheckForMutexes('Local\LauncherAPP.Instance') do
    Result := SuppressibleMsgBox(CustomMessage('CloseBeforeUninstall'), mbError, MB_OKCANCEL, IDCANCEL) = IDOK;
end;
