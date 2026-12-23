; Instalador do LauncherAPP (Inno Setup 6).
; Instala só para o usuário atual, sem pedir administrador, em %LocalAppData%\Programs\LauncherAPP.
; A biblioteca e as configurações (%LocalAppData%\LauncherAPP) ficam no computador ao desinstalar.
;
; Uso: publique o app em ..\publish (veja .github/workflows/release.yml) e rode
;   iscc /DAppVersion=1.0.0 installer\LauncherAPP.iss

#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#ifndef PublishDir
  #define PublishDir "..\publish"
#endif

[Setup]
AppId={{6F1B7C2E-4D7A-4C55-9B0E-3C1A2F8E9D10}
AppName=LauncherAPP
AppVersion={#AppVersion}
AppVerName=LauncherAPP {#AppVersion}
AppPublisher=LauncherAPP
DefaultDirName={localappdata}\Programs\LauncherAPP
DefaultGroupName=LauncherAPP
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
OutputDir=..\dist
OutputBaseFilename=LauncherAPP-{#AppVersion}-setup
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
SetupIconFile=..\src\LauncherApp.App\Assets\LauncherAPP.ico
UninstallDisplayIcon={app}\LauncherAPP.exe
UninstallDisplayName=LauncherAPP
CloseApplications=yes

[Languages]
Name: "ptbr"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#PublishDir}\LauncherAPP.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#PublishDir}\Fonts\Licenses\*"; DestDir: "{app}\Fonts\Licenses"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\LauncherAPP"; Filename: "{app}\LauncherAPP.exe"
Name: "{userdesktop}\LauncherAPP"; Filename: "{app}\LauncherAPP.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\LauncherAPP.exe"; Description: "{cm:LaunchProgram,LauncherAPP}"; Flags: nowait postinstall skipifsilent
; Atualização automática: o app roda este instalador com /SILENT; ao terminar, abre o app de novo.
Filename: "{app}\LauncherAPP.exe"; Flags: nowait runasoriginaluser; Check: WizardSilent

[Registry]
; "Iniciar com o Windows" é gravado pelo app; o desinstalador apaga.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueName: "LauncherAPP"; ValueType: none; Flags: uninsdeletevalue dontcreatekey

[CustomMessages]
ptbr.CloseBeforeUninstall=O LauncherAPP está aberto, talvez só no ícone da bandeja, perto do relógio.%n%nClique no ícone com o botão direito, escolha Sair e depois clique em OK para continuar.
en.CloseBeforeUninstall=LauncherAPP is open, maybe only as an icon in the notification area, near the clock.%n%nRight-click the icon, choose Exit and then click OK to continue.

[Code]
// Só o desinstalador confere se o app está aberto. O instalador não usa AppMutex: a atualização automática roda este
// instalador com o app ainda fechando, e com AppMutex ela seria cancelada; lá quem fecha o app é CloseApplications.
function InitializeUninstall(): Boolean;
begin
  Result := True;
  while Result and CheckForMutexes('Local\LauncherAPP.Instance') do
    Result := SuppressibleMsgBox(CustomMessage('CloseBeforeUninstall'), mbError, MB_OKCANCEL, IDCANCEL) = IDOK;
end;
