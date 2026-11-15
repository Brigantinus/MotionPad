; Inno Setup 6 - single installer for WiinUPro (WiinUSoft has been merged/removed).
;
; Build:  Installers\build_installer.ps1   (publishes the app, then runs ISCC on this script)
; Input:  build\publish\   - self-contained `dotnet publish -r win-x64` output (no .NET runtime needed)
;         Drivers\ViGEmBus_1.22.0_x64_x86_arm64.exe - Nefarius-signed virtual gamepad bus driver
; Output: build\WiinUPro_<version>_setup.exe

#define MyAppName "WiinUPro"
#define MyAppExeName "WiinUPro.exe"
#define PublishDir "build\publish"
#define MyAppVersion GetVersionNumbersString(PublishDir + "\" + MyAppExeName)
#define MyAppPublisher "Justin Keys & contributors"
#define MyAppURL "https://github.com/KeyPuncher/WiinUPro"
#define ViGEmBusSetup "ViGEmBus_1.22.0_x64_x86_arm64.exe"

[Setup]
; Same AppId as the original WiinUPro installer, so this replaces an older install cleanly.
AppId={{40F0DCB4-E81A-45CE-A596-F2D083E1D535}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}
AppUpdatesURL={#MyAppURL}
VersionInfoVersion={#MyAppVersion}
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableDirPage=auto
AllowNoIcons=yes
OutputDir=build
OutputBaseFilename=WiinUPro_{#MyAppVersion}_setup
Compression=lzma2/max
SolidCompression=yes
; The published build is win-x64 only.
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
; Admin is needed for Program Files and for the ViGEmBus driver install.
PrivilegesRequired=admin
WizardStyle=modern
WizardSmallImageFile=WiinUPro.bmp
SetupIconFile=wup_install.ico
UninstallDisplayIcon={app}\uninstall.ico

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "french"; MessagesFile: "compiler:Languages\French.isl"
Name: "german"; MessagesFile: "compiler:Languages\German.isl"
Name: "polish"; MessagesFile: "compiler:Languages\Polish.isl"
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"

[CustomMessages]
english.InstallRecommended=Recommended (WiinUPro + Xbox controller driver)
english.InstallSome=Pick and Choose
english.ComponentViGEm=ViGEmBus virtual gamepad driver - third-party driver by Nefarius Software Solutions, required for Xbox 360 (XInput) controller emulation. Skipped if already installed.
english.ComponentGCN=GameCube Adapter driver setup (Zadig - adapter must be plugged in)
english.InstallingViGEm=Installing the ViGEmBus driver (follow its setup window)...
english.DriverNotice=Note: the ViGEmBus driver is a separate, third-party kernel driver (signed by Nefarius Software Solutions). Its own setup window will open and ask for your consent. Uninstalling WiinUPro does not remove it, since other apps may rely on it - remove it from "Installed apps" if you no longer need it.
french.InstallRecommended=Recommandé (WiinUPro + pilote manette Xbox)
french.InstallSome=Choisir
french.ComponentViGEm=Pilote de manette virtuelle ViGEmBus (tiers, Nefarius Software Solutions) - requis pour l'émulation de manette Xbox 360. Ignoré s'il est déjà installé.
french.ComponentGCN=Pilote de l'adaptateur GameCube (Zadig - l'adaptateur doit être branché)
french.InstallingViGEm=Installation du pilote ViGEmBus (suivez sa fenêtre d'installation)...
french.DriverNotice=Remarque : ViGEmBus est un pilote tiers (signé par Nefarius Software Solutions). Sa propre fenêtre d'installation s'ouvrira et demandera votre accord. La désinstallation de WiinUPro ne le supprime pas.
german.InstallRecommended=Empfohlen (WiinUPro + Xbox-Controller-Treiber)
german.InstallSome=Benutzerdefiniert
german.ComponentViGEm=ViGEmBus-Treiber für virtuelle Gamepads - Drittanbieter-Treiber von Nefarius Software Solutions, nötig für die Xbox-360-(XInput)-Controller-Emulation. Wird übersprungen, wenn bereits installiert.
german.ComponentGCN=GameCube-Adapter-Treiber einrichten (Zadig - Adapter muss angeschlossen sein)
german.InstallingViGEm=ViGEmBus-Treiber wird installiert (bitte dem Setup-Fenster folgen)...
german.DriverNotice=Hinweis: ViGEmBus ist ein separater Kernel-Treiber eines Drittanbieters (signiert von Nefarius Software Solutions). Sein eigenes Setup-Fenster öffnet sich und fragt nach Ihrer Zustimmung. Beim Deinstallieren von WiinUPro bleibt er erhalten, da andere Programme ihn nutzen können - bei Bedarf über "Installierte Apps" entfernen.
polish.InstallRecommended=Zalecane (WiinUPro + sterownik kontrolera Xbox)
polish.InstallSome=Wybierz
polish.ComponentViGEm=Sterownik wirtualnego gamepada ViGEmBus (zewnętrzny, Nefarius Software Solutions) - wymagany do emulacji kontrolera Xbox 360. Pomijany, jeśli jest już zainstalowany.
polish.ComponentGCN=Sterownik adaptera GameCube (Zadig - adapter musi być podłączony)
polish.InstallingViGEm=Instalowanie sterownika ViGEmBus (postępuj zgodnie z oknem instalatora)...
polish.DriverNotice=Uwaga: ViGEmBus to zewnętrzny sterownik (podpisany przez Nefarius Software Solutions). Otworzy się jego własne okno instalatora z prośbą o zgodę. Odinstalowanie WiinUPro go nie usuwa.
spanish.InstallRecommended=Recomendado (WiinUPro + controlador de mando Xbox)
spanish.InstallSome=Escoger
spanish.ComponentViGEm=Controlador de mando virtual ViGEmBus (de terceros, Nefarius Software Solutions) - necesario para emular un mando Xbox 360. Se omite si ya está instalado.
spanish.ComponentGCN=Controlador del adaptador GameCube (Zadig - el adaptador debe estar enchufado)
spanish.InstallingViGEm=Instalando el controlador ViGEmBus (siga su ventana de instalación)...
spanish.DriverNotice=Nota: ViGEmBus es un controlador de terceros (firmado por Nefarius Software Solutions). Se abrirá su propia ventana de instalación y pedirá su consentimiento. Desinstalar WiinUPro no lo elimina.

[Types]
Name: "full"; Description: "{cm:InstallRecommended}"
Name: "custom"; Description: "{cm:InstallSome}"; Flags: iscustom

[Components]
Name: "main"; Description: "WiinUPro"; Types: full custom; Flags: fixed
Name: "vigem"; Description: "{cm:ComponentViGEm}"; Types: full
Name: "gcn"; Description: "{cm:ComponentGCN}"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Components: main; Excludes: "*.pdb,lang_test.json"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "wup_uninstall.ico"; DestDir: "{app}"; DestName: "uninstall.ico"; Components: main; Flags: ignoreversion
Source: "Drivers\{#ViGEmBusSetup}"; DestDir: "{tmp}"; Components: vigem; Flags: deleteafterinstall
Source: "Drivers\zadig_2.1.2.gcn.exe"; DestDir: "{app}"; Components: gcn; Flags: ignoreversion

[InstallDelete]
; Leftovers from the old .NET Framework / SCP-based WiinUPro builds.
Type: files; Name: "{app}\ScpControl.dll"
Type: files; Name: "{app}\Xbox360Driver.exe"
Type: filesandordirs; Name: "{app}\SCP_Driver"

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{group}\{cm:UninstallProgram,{#MyAppName}}"; Filename: "{uninstallexe}"; IconFilename: "{app}\uninstall.ico"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
; Run interactively (not silently) so the user sees and consents to the third-party driver install.
Filename: "{tmp}\{#ViGEmBusSetup}"; StatusMsg: "{cm:InstallingViGEm}"; Components: vigem; Check: not IsViGEmBusInstalled; Flags: waituntilterminated
Filename: "{app}\zadig_2.1.2.gcn.exe"; Components: gcn; Flags: waituntilterminated
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent

[Code]
function IsViGEmBusInstalled(): Boolean;
begin
  Result := RegKeyExists(HKLM, 'SYSTEM\CurrentControlSet\Services\ViGEmBus');
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  // Plainly flag the third-party driver before anything is installed.
  if (CurPageID = wpReady) and WizardIsComponentSelected('vigem') and not IsViGEmBusInstalled() then
    WizardForm.ReadyMemo.Lines.Add(#13#10 + CustomMessage('DriverNotice'));
end;

/////////////////////////////////////////////////////////////////////
function GetUninstallString(): String;
var
  sUnInstPath: String;
  sUnInstallString: String;
begin
  sUnInstPath := ExpandConstant('Software\Microsoft\Windows\CurrentVersion\Uninstall\{#emit SetupSetting("AppId")}_is1');
  sUnInstallString := '';
  if not RegQueryStringValue(HKLM, sUnInstPath, 'UninstallString', sUnInstallString) then
    RegQueryStringValue(HKCU, sUnInstPath, 'UninstallString', sUnInstallString);
  Result := sUnInstallString;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  DirName: String;
begin
  if CurUninstallStep = usPostUninstall then
  begin
    DirName := ExpandConstant('{userappdata}') + '\WiinUPro';
    if DirExists(DirName) then
    begin
      // An upgrade runs the old uninstaller silently while the new install is still
      // registered - keep preferences in that case; only ask on a real uninstall.
      if (GetUninstallString() = '') then
      begin
        if SuppressibleMsgBox('Do you want to delete your saved WiinUPro preferences?',
          mbConfirmation, MB_YESNO, IDNO) = IDYES then
          DelTree(DirName, True, True, True);
      end;
    end;
  end;
end;

/////////////////////////////////////////////////////////////////////
function UnInstallOldVersion(): Integer;
var
  sUnInstallString: String;
  iResultCode: Integer;
begin
  // 1 = nothing to uninstall, 2 = failed to run uninstaller, 3 = uninstalled
  sUnInstallString := GetUninstallString();
  if sUnInstallString <> '' then
  begin
    sUnInstallString := RemoveQuotes(sUnInstallString);
    if Exec(sUnInstallString, '/SILENT /NORESTART /SUPPRESSMSGBOXES', '', SW_HIDE, ewWaitUntilTerminated, iResultCode) then
      Result := 3
    else
      Result := 2;
  end
  else
    Result := 1;
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  // Remove an older WiinUPro (e.g. the .NET Framework/SCP build) before installing over it.
  if (CurStep = ssInstall) and (GetUninstallString() <> '') then
    UnInstallOldVersion();
end;
