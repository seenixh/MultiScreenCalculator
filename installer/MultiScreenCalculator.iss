; Inno Setup script for Multi-Screen Calculator.
; Built by tools\build-release.ps1, which passes the version:  ISCC.exe /DAppVersion=1.2.3 installer\MultiScreenCalculator.iss
;
; Installs per user (no administrator prompt) into %LOCALAPPDATA%\Programs\Multi-Screen Calculator.
; The app is self-contained (.NET included), so nothing else needs to be installed.
; Screens, sessions and settings live in %APPDATA%\MultiScreenCalc and are never touched by
; installing, updating, or uninstalling.

#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#define AppName "Multi-Screen Calculator"
#define AppExe "MultiScreenCalc.exe"
#define RepoUrl "https://github.com/seenixh/MultiScreenCalculator"

[Setup]
AppId={{328D50C6-02CE-4A01-B3DC-99260675347A}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=seenixh
AppPublisherURL={#RepoUrl}
AppSupportURL={#RepoUrl}/issues
AppUpdatesURL={#RepoUrl}/releases
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
DisableDirPage=auto
PrivilegesRequired=lowest
OutputDir=..\dist
OutputBaseFilename=MultiScreenCalculator-Setup-{#AppVersion}
SetupIconFile=..\src\MultiScreenCalc\Assets\app.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
; Close a running copy before replacing it (the in-app updater also closes the app itself first).
CloseApplications=force
RestartApplications=no
ChangesAssociations=yes
VersionInfoVersion={#AppVersion}
VersionInfoProductName={#AppName}
VersionInfoCompany=seenixh
VersionInfoDescription={#AppName} Setup

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked
Name: "fileassoc"; Description: "Open saved calculator sessions (.mscalc files) with {#AppName}"; GroupDescription: "File types:"

[Files]
Source: "..\dist\{#AppExe}"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Registry]
; Per-user file association for exported/saved sessions (.mscalc).
Root: HKCU; Subkey: "Software\Classes\.mscalc"; ValueType: string; ValueName: ""; ValueData: "MultiScreenCalc.Session"; Flags: uninsdeletevalue; Tasks: fileassoc
Root: HKCU; Subkey: "Software\Classes\MultiScreenCalc.Session"; ValueType: string; ValueName: ""; ValueData: "{#AppName} session"; Flags: uninsdeletekey; Tasks: fileassoc
Root: HKCU; Subkey: "Software\Classes\MultiScreenCalc.Session\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: "{app}\{#AppExe},0"; Tasks: fileassoc
Root: HKCU; Subkey: "Software\Classes\MultiScreenCalc.Session\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#AppExe}"" ""%1"""; Tasks: fileassoc

[Run]
; Without "skipifsilent", this also runs after a silent update from the in-app updater, so the app comes straight back.
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall

[UninstallRun]
Filename: "{sys}\taskkill.exe"; Parameters: "/F /IM {#AppExe}"; Flags: runhidden; RunOnceId: "StopMultiScreenCalc"
