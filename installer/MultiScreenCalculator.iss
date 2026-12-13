; Inno Setup script for Multi-Screen Calculator.
; Built by tools\build-release.ps1, which passes the version:  ISCC.exe /DAppVersion=1.2.3 installer\MultiScreenCalculator.iss
;
; Installs per user (no administrator prompt) into %LOCALAPPDATA%\Programs\Multi-Screen Calculator.
; The app is self-contained (.NET included), so nothing else needs to be installed.
; Screens, sessions and settings live in %APPDATA%\MultiScreenCalc and are never touched by
; installing, updating, or uninstalling.
;
; Updates: the app downloads the new installer and runs it with /UPDATE=auto (nothing shown; the app comes back without
; taking the focus, minimized with /MINIMIZED=1), /UPDATE=click (its progress shown; the app comes back) or /UPDATE=exit
; (nothing shown, as the app closes; it isn't started again), and /UPDATEPID=<its process ID>: the installer waits for
; that process to end before it puts anything in. The app is started again whether or not the update went in, and it
; tells by its own version. Versions before 1.5.0 run it with /SILENT and no /UPDATE; the app is started after that too.
; (A copy with its own data folder, MULTISCREENCALC_DATA, passes it on to the copy started here.)
;
; /DTestBuild makes an installer for testing updates without touching a real install: another name, ID and folder, no
; file type, nothing that stops other copies, and the app is only started for a test copy (MULTISCREENCALC_DATA set).
; /DSourceExe=<path> takes the program from elsewhere than dist\MultiScreenCalc.exe.

#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#ifndef SourceExe
  #define SourceExe "..\dist\MultiScreenCalc.exe"
#endif
#define AppExe "MultiScreenCalc.exe"
#define RepoUrl "https://github.com/seenixh/MultiScreenCalculator"
#ifdef TestBuild
  #define AppId "{{9B6E1F2C-7A4D-4E8B-B3C5-2D8F6A1E9C47}"
  #define AppName "Multi-Screen Calculator Test"
#else
  #define AppId "{{328D50C6-02CE-4A01-B3DC-99260675347A}"
  #define AppName "Multi-Screen Calculator"
#endif

[Setup]
AppId={#AppId}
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
#ifdef TestBuild
OutputBaseFilename=MultiScreenCalculator-Setup-{#AppVersion}-TEST
#else
OutputBaseFilename=MultiScreenCalculator-Setup-{#AppVersion}
ChangesAssociations=yes
#endif
SetupIconFile=..\src\MultiScreenCalc\Assets\app.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
; Close a running copy before replacing it (an update waits for the app that started it to close first).
CloseApplications=force
RestartApplications=no
VersionInfoVersion={#AppVersion}
; The app's updater checks this name (a test installer has it too).
VersionInfoProductName=Multi-Screen Calculator
VersionInfoCompany=seenixh
VersionInfoDescription={#AppName} Setup

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked
#ifndef TestBuild
Name: "fileassoc"; Description: "Open saved calculator sessions (.mscalc files) with {#AppName}"; GroupDescription: "File types:"
#endif

[Files]
Source: "{#SourceExe}"; DestName: "{#AppExe}"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

#ifndef TestBuild
[Registry]
; Per-user file association for exported/saved sessions (.mscalc).
Root: HKCU; Subkey: "Software\Classes\.mscalc"; ValueType: string; ValueName: ""; ValueData: "MultiScreenCalc.Session"; Flags: uninsdeletevalue; Tasks: fileassoc
Root: HKCU; Subkey: "Software\Classes\MultiScreenCalc.Session"; ValueType: string; ValueName: ""; ValueData: "{#AppName} session"; Flags: uninsdeletekey; Tasks: fileassoc
Root: HKCU; Subkey: "Software\Classes\MultiScreenCalc.Session\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: "{app}\{#AppExe},0"; Tasks: fileassoc
Root: HKCU; Subkey: "Software\Classes\MultiScreenCalc.Session\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#AppExe}"" ""%1"""; Tasks: fileassoc

#endif

[Run]
; Without "skipifsilent", this also runs after a silent install (and after an update from a version before 1.5.0), so
; the app comes straight back. An update with /UPDATE starts it in DeinitializeSetup instead.
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall; Check: StartAfterInstall

[UninstallDelete]
; What an update of a stand-alone copy leaves after swapping in a new version (it goes the next time the app starts).
Type: files; Name: "{app}\{#AppExe}.old"

#ifndef TestBuild
[UninstallRun]
Filename: "{sys}\taskkill.exe"; Parameters: "/F /IM {#AppExe}"; Flags: runhidden; RunOnceId: "StopMultiScreenCalc"
#endif

[Code]
var
  UpdateMode: String;  // /UPDATE=auto, click or exit: run by the app's own update (see the top)

function InitializeSetup(): Boolean;
begin
  UpdateMode := Lowercase(ExpandConstant('{param:UPDATE|}'));
  Result := True;
end;

// A test installer starts the app only for a test copy (one with its own data folder).
function MayStartApp: Boolean;
begin
#ifdef TestBuild
  Result := GetEnv('MULTISCREENCALC_DATA') <> '';
#else
  Result := True;
#endif
end;

// The [Run] entry: not for an update with /UPDATE (DeinitializeSetup starts the app then).
function StartAfterInstall: Boolean;
begin
  Result := (UpdateMode = '') and MayStartApp;
end;

// An update: the app comes back when the installer is done, whether or not the update went in (it can tell by its
// version), unless it was closed on purpose.
procedure DeinitializeSetup;
var
  Args: String;
  Code, Show: Integer;
begin
  Show := SW_SHOWNORMAL;
  if UpdateMode = 'auto' then
  begin
    Show := 4;  // SW_SHOWNOACTIVATE
    Args := '--updated --silent';
    if ExpandConstant('{param:MINIMIZED|0}') = '1' then Args := Args + ' --minimized';
  end
  else if UpdateMode = 'click' then Args := '--updated'
  else exit;
  if not MayStartApp then exit;
  try
    Exec(ExpandConstant('{app}\{#AppExe}'), Args, ExpandConstant('{app}'), Show, ewNoWait, Code);
  except
  end;
end;

function OpenProcess(dwDesiredAccess: Longword; bInheritHandle: Bool; dwProcessId: Longword): Longword;
external 'OpenProcess@kernel32.dll stdcall';
function WaitForSingleObject(hHandle: Longword; dwMilliseconds: Longword): Longword;
external 'WaitForSingleObject@kernel32.dll stdcall';
function CloseHandle(hObject: Longword): Bool;
external 'CloseHandle@kernel32.dll stdcall';

// An update: the app that started it closes right away; wait up to 30 seconds for it to be gone.
procedure WaitForUpdatingCopy;
var
  Pid, H: Longword;
begin
  Pid := StrToIntDef(ExpandConstant('{param:UPDATEPID|0}'), 0);
  if Pid = 0 then exit;
  H := OpenProcess($00100000, False, Pid);  // SYNCHRONIZE
  if H = 0 then exit;                       // gone already
  WaitForSingleObject(H, 30000);
  CloseHandle(H);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  if UpdateMode <> '' then WaitForUpdatingCopy;
#if defined(TestBuild) && defined(TestFail)
  // /DTestFail (test installers only): stops here, as an update that can't go in would.
  Result := 'This test installer stops on purpose.';
#endif
end;
