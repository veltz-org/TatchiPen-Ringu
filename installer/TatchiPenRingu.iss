#ifndef MyAppVersion
  #define MyAppVersion "3.0.0"
#endif

#define MyAppName "TatchiPen Ringu"
#define MyAppInternalName "TatchiPenRingu"
#define MyAppPublisher "veltz-org (TatchiPen Ringu — Made with AI)"
#define MyAppURL "https://github.com/veltz-org/TatchiPen-Ringu"
#define MyAppExeName "TatchiPenRingu.exe"

[Setup]
AppId={{8D6B4A2E-5F1A-4D78-9C30-1E9A4B2F7D10}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}/issues
AppUpdatesURL={#MyAppURL}/releases
AppComments=Strictly stylus-only Windows 11 radial tool wheel for Xournal++ (Apache 2.0 • Made with AI)
AppCopyright=Copyright (C) 2026 veltz-org (TatchiPen Ringu)
LicenseFile=..\LICENSE
DefaultDirName={localappdata}\Programs\{#MyAppName}
DefaultGroupName={#MyAppName}
AllowNoIcons=yes
DisableWelcomePage=no
DisableDirPage=no
DisableProgramGroupPage=no
DisableReadyPage=no
PrivilegesRequired=lowest
OutputDir=..\dist
OutputBaseFilename=TatchiPenRingu-Setup-v{#MyAppVersion}
SetupIconFile=..\assets\TatchiPenRingu.ico
WizardStyle=modern
Compression=lzma2/max
SolidCompression=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
AppMutex=Local\TatchiPenRingu_SingleInstance_Mutex_v1
CloseApplications=force
RestartApplications=no
CreateUninstallRegKey=yes
UninstallDisplayName={#MyAppName}
UninstallDisplayIcon={app}\{#MyAppExeName}
VersionInfoVersion={#MyAppVersion}.0
VersionInfoProductName={#MyAppName}
VersionInfoCompany={#MyAppPublisher}
VersionInfoDescription={#MyAppName} Setup

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "startmenuicon"; Description: "Create a &Start Menu shortcut"; GroupDescription: "Shortcuts:"
Name: "desktopicon"; Description: "Create a &Desktop shortcut"; GroupDescription: "Shortcuts:"; Flags: unchecked
Name: "autostart"; Description: "Run {#MyAppName} automatically when &Windows starts (minimized to tray)"; GroupDescription: "Startup:"

[Files]
Source: "..\publish\{#MyAppExeName}"; DestDir: "{app}"; Flags: ignoreversion; Excludes: ".tmp.drive*,desktop.ini,Thumbs.db"
Source: "..\assets\TatchiPenRingu.ico"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\NOTICE"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\PRIVACY.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\SECURITY.md"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\TatchiPenRingu.ico"; Comment: "Launch TatchiPen Ringu Stylus Radial Wheel"; Tasks: startmenuicon
Name: "{group}\Uninstall {#MyAppName}"; Filename: "{uninstallexe}"; IconFilename: "{app}\TatchiPenRingu.ico"; Tasks: startmenuicon
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\TatchiPenRingu.ico"; Comment: "Launch TatchiPen Ringu Stylus Radial Wheel"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "{#MyAppInternalName}"; ValueData: """{app}\{#MyAppExeName}"" --minimized"; Tasks: autostart; Flags: uninsdeletevalue

[Run]
Filename: "{app}\{#MyAppExeName}"; Parameters: "--healthcheck"; Flags: runhidden waituntilterminated; StatusMsg: "Verifying installation..."
Filename: "{app}\{#MyAppExeName}"; Parameters: "--minimized"; Description: "Launch {#MyAppName} in system tray"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "taskkill.exe"; Parameters: "/IM {#MyAppExeName} /F"; Flags: runhidden; RunOnceId: "KillTatchiPenRingu"

[UninstallDelete]
Type: files; Name: "{autoprograms}\{#MyAppName}.lnk"
Type: files; Name: "{autodesktop}\{#MyAppName}.lnk"
Type: dirifempty; Name: "{app}"

[Code]
procedure CurStepChanged(CurStep: TSetupStep);
var
  LegacyDir: String;
  LegacyStartLink: String;
begin
  if CurStep = ssInstall then
  begin
    LegacyDir := ExpandConstant('{localappdata}\Programs\TatchiPenRingu');
    if (CompareText(LegacyDir, ExpandConstant('{app}')) <> 0) and DirExists(LegacyDir) then
    begin
      DelTree(LegacyDir, True, True, True);
    end;

    LegacyStartLink := ExpandConstant('{autoprograms}\TatchiPen Ringu.lnk');
    if FileExists(LegacyStartLink) then
    begin
      DeleteFile(LegacyStartLink);
    end;
  end;

  if CurStep = ssPostInstall then
  begin
    if not WizardIsTaskSelected('autostart') then
    begin
      RegDeleteValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', '{#MyAppInternalName}');
      RegDeleteValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run', '{#MyAppInternalName}');
    end;
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  DataDir: String;
begin
  if CurUninstallStep = usUninstall then
  begin
    RegDeleteValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', '{#MyAppInternalName}');
    RegDeleteValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run', '{#MyAppInternalName}');
  end;

  if CurUninstallStep = usPostUninstall then
  begin
    DataDir := ExpandConstant('{localappdata}\{#MyAppInternalName}');
    if DirExists(DataDir) and (not UninstallSilent) then
    begin
      if MsgBox('Do you also want to remove your saved TatchiPen Ringu settings and custom wheel layout?',
                mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
      begin
        DelTree(DataDir, True, True, True);
      end;
    end;
  end;
end;
