#ifndef Version
  #define Version "0.1.0"
#endif

#ifndef CommitSha
  #define CommitSha "unknown"
#endif

[Setup]
AppName=NoMercy MediaServer
AppVersion={#Version}
AppPublisher=NoMercy Entertainment
AppPublisherURL=https://nomercy.tv
AppSupportURL=https://github.com/NoMercy-Entertainment/nomercy-media-server
DefaultDirName={autopf}\NoMercy MediaServer
DefaultGroupName=NoMercy MediaServer
OutputBaseFilename=NoMercyMediaServer-{#Version}-windows-x64-setup
Compression=lzma2
SolidCompression=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
SetupIconFile=..\..\assets\icons\icon.ico
UninstallDisplayIcon={app}\NoMercyMediaServer.exe
PrivilegesRequired=admin
WizardStyle=modern
MinVersion=10.0
AppComments=Build: {#CommitSha}
VersionInfoCopyright=Build {#CommitSha}

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Types]
Name: "full"; Description: "Full installation (Server + App + Service + CLI)"
Name: "server"; Description: "Server only"
Name: "custom"; Description: "Custom installation"; Flags: iscustom

[Components]
Name: "server"; Description: "NoMercy MediaServer"; Types: full server custom; Flags: fixed
Name: "app"; Description: "NoMercy App (desktop media interface)"; Types: full
Name: "service"; Description: "NoMercy Launcher (system tray control)"; Types: full
Name: "cli"; Description: "NoMercy CLI (command-line tool)"; Types: full

[Files]
; Shared runtime and dependencies (always installed with server).
; This must recurse: the payload's subdirectories carry runtimes\ (the libnfs
; natives, without which NFS mounts fail with "Unable to load DLL 'nfs'"),
; Assets\, BuildHost-*\ and the satellite resource folder for every language.
; The optional executables are excluded here so they stay on their own components.
Source: "..\..\installer-payload\*"; DestDir: "{app}"; Components: server; Flags: ignoreversion recursesubdirs createallsubdirs; Excludes: "NoMercyApp.exe,NoMercyLauncher.exe,nomercy.exe,MicrosoftEdgeWebview2Setup.exe"

; Main executables per component
Source: "..\..\installer-payload\NoMercyApp.exe"; DestDir: "{app}"; Components: app; Flags: ignoreversion
; The app draws its window with WebView2. The CI payload step fetches Microsoft's bootstrapper and
; checks its Authenticode signature; a local build without it skips the install step.
Source: "..\..\installer-payload\MicrosoftEdgeWebview2Setup.exe"; DestDir: "{tmp}"; Components: app; Flags: deleteafterinstall skipifsourcedoesntexist
Source: "..\..\installer-payload\NoMercyLauncher.exe"; DestDir: "{app}"; Components: service; Flags: ignoreversion
Source: "..\..\installer-payload\nomercy.exe"; DestDir: "{app}"; Components: cli; Flags: ignoreversion

; Icon
Source: "..\..\assets\icons\icon.ico"; DestDir: "{app}"; DestName: "icon.ico"; Flags: ignoreversion

[Icons]
Name: "{group}\NoMercy MediaServer"; Filename: "{app}\NoMercyMediaServer.exe"; IconFilename: "{app}\icon.ico"
Name: "{group}\NoMercy MediaServer"; Filename: "{app}\NoMercyLauncher.exe"; IconFilename: "{app}\icon.ico"; Components: service
Name: "{group}\{cm:UninstallProgram,NoMercy MediaServer}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\NoMercy MediaServer"; Filename: "{app}\NoMercyLauncher.exe"; IconFilename: "{app}\icon.ico"; Components: service; Tasks: desktopicon

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Components: service
Name: "installservice"; Description: "Install as Windows Service (auto-start on boot)"; GroupDescription: "Service:"; Components: server
Name: "addtopath"; Description: "Add CLI to system PATH"; GroupDescription: "CLI:"; Components: cli

[Run]
; Older installers let every user change this folder; /L acts on a link, not its target.
Filename: "{sys}\icacls.exe"; Parameters: """{app}\binaries"" /reset /T /C /L"; Flags: runhidden
Filename: "sc.exe"; Parameters: "create NoMercyMediaServer binPath= ""\""{app}\NoMercyMediaServer.exe\"" --service"" start= auto DisplayName= ""NoMercy MediaServer"""; Flags: runhidden; Tasks: installservice
; An upgrade keeps the old service, so create fails; config moves it to --service.
Filename: "sc.exe"; Parameters: "config NoMercyMediaServer binPath= ""\""{app}\NoMercyMediaServer.exe\"" --service"""; Flags: runhidden; Tasks: installservice
Filename: "sc.exe"; Parameters: "start NoMercyMediaServer"; Flags: runhidden; Tasks: installservice
; Finish-page boxes, checked by default. The Launcher box is always offered: it starts the server
; when no service exists and only opens the tray when one does. The service box shows on a fresh
; install or when the server was running. Silent installs never show them: /LaunchAfterInstall=1
; starts the Launcher from [Code].
Filename: "sc.exe"; Parameters: "start NoMercyMediaServer"; Description: "Start the NoMercy MediaServer service"; Flags: runhidden postinstall skipifsilent; Check: ShouldOfferServiceStart
; --show opens the window in front, like Docker Desktop after its install.
Filename: "{app}\NoMercyLauncher.exe"; Parameters: "--show"; Description: "Start NoMercy MediaServer"; Flags: nowait postinstall skipifsilent; Components: service; Check: ShouldOfferLauncherStart
Filename: "{app}\NoMercyLauncher.exe"; Parameters: "--show"; Description: "Open NoMercy MediaServer"; Flags: nowait postinstall skipifsilent; Components: service; Check: ShouldOfferLauncherOpen

[UninstallRun]
Filename: "sc.exe"; Parameters: "stop NoMercyMediaServer"; Flags: runhidden; Tasks: installservice
Filename: "sc.exe"; Parameters: "delete NoMercyMediaServer"; Flags: runhidden; Tasks: installservice

[Registry]
Root: HKLM; Subkey: "SYSTEM\CurrentControlSet\Control\Session Manager\Environment"; ValueType: expandsz; ValueName: "Path"; ValueData: "{olddata};{app}"; Tasks: addtopath; Check: NeedsAddPath(ExpandConstant('{app}'))

[Code]
var
  WebView2Cancelled: Boolean;

function NeedsAddPath(Param: string): boolean;
var
  OrigPath: string;
begin
  if not RegQueryStringValue(HKEY_LOCAL_MACHINE,
    'SYSTEM\CurrentControlSet\Control\Session Manager\Environment',
    'Path', OrigPath)
  then begin
    Result := True;
    exit;
  end;
  Result := Pos(';' + Param + ';', ';' + OrigPath + ';') = 0;
end;

// Returns the /LaunchAfterInstall parameter value (1 = launch, 0 or absent = skip).
function LaunchAfterInstallParam: Boolean;
begin
  Result := ExpandConstant('{param:LaunchAfterInstall|0}') = '1';
end;

// Returns the /UpdateCacheCleanup parameter value (1 = delete installer, 0 or absent = skip).
function UpdateCacheCleanupParam: Boolean;
begin
  Result := ExpandConstant('{param:UpdateCacheCleanup|0}') = '1';
end;

const
  ServiceStopTimeout = 120000;

var
  ServerWasRunning: Boolean;
  WasInstalledBefore: Boolean;
  StoppedService: Boolean;

function ServiceExists: Boolean;
var
  ResultCode: Integer;
begin
  Result := Exec(ExpandConstant('{sys}\sc.exe'), 'query NoMercyMediaServer', '', SW_HIDE,
                 ewWaitUntilTerminated, ResultCode) and (ResultCode = 0);
end;

// The service runs NoMercyMediaServer.exe too, so one process check covers both.
function ServerProcessRunning: Boolean;
var
  ResultCode: Integer;
begin
  Result := Exec(ExpandConstant('{cmd}'),
                 '/C tasklist /FI "IMAGENAME eq NoMercyMediaServer.exe" /NH | find /I "NoMercyMediaServer.exe"',
                 '', SW_HIDE, ewWaitUntilTerminated, ResultCode) and (ResultCode = 0);
end;

// Runs before any file is replaced, while the old server still shows its state.
function InitializeSetup: Boolean;
begin
  ServerWasRunning := ServerProcessRunning;
  WasInstalledBefore := RegKeyExists(HKLM64,
    'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\NoMercy MediaServer_is1');
  Result := True;
end;

// Condition is the WHERE part of a query on Win32_Process.
function ProcessRunning(Condition: string): Boolean;
var
  Locator, Service, Found: Variant;
begin
  try
    Locator := CreateOleObject('WbemScripting.SWbemLocator');
    Service := Locator.ConnectServer('.', 'root\CIMV2');
    Found := Service.ExecQuery('SELECT ProcessId FROM Win32_Process WHERE ' + Condition);
    Result := Found.Count > 0;
  except
    Result := False;
  end;
end;

// Windows runs services in session 0, so a server the user started is not counted.
function ServiceProcessRunning: Boolean;
begin
  Result := ProcessRunning('Name = ''NoMercyMediaServer.exe'' AND SessionId = 0');
end;

// Runs before Windows checks for files in use. A server that is still starting stops late, and
// its process holds files after the service reads "stopped", so this waits for the process.
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  ResultCode, Waited: Integer;
begin
  Result := '';
  Waited := 0;
  while ServiceProcessRunning and (Waited < ServiceStopTimeout) do
  begin
    if Exec(ExpandConstant('{sys}\sc.exe'), 'stop NoMercyMediaServer', '', SW_HIDE,
            ewWaitUntilTerminated, ResultCode) and (ResultCode = 0) then
      StoppedService := True;
    Sleep(1000);
    Waited := Waited + 1000;
  end;
  Log(Format('Waited %d ms for the service process to end.', [Waited]));

  if ServiceProcessRunning then
  begin
    Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /FI "IMAGENAME eq NoMercyMediaServer.exe" /FI "SESSION eq 0"',
         '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
    Log(Format('The service process did not end by itself; taskkill returned %d.', [ResultCode]));
  end;
end;

procedure RestartStoppedService;
var
  ResultCode: Integer;
begin
  if StoppedService then
    Exec(ExpandConstant('{sys}\sc.exe'), 'start NoMercyMediaServer', '', SW_HIDE,
         ewWaitUntilTerminated, ResultCode);
  StoppedService := False;
end;

// A canceled or failed install brings the old server back.
procedure DeinitializeSetup;
begin
  RestartStoppedService;
end;

function ShouldOfferStart: Boolean;
begin
  Result := (ServerWasRunning or not WasInstalledBefore) and not LaunchAfterInstallParam;
end;

// A service the [Run] sc start step already started needs no box.
function ShouldOfferServiceStart: Boolean;
begin
  Result := ShouldOfferStart and ServiceExists and not WizardIsTaskSelected('installservice');
end;

function ShouldOfferLauncherStart: Boolean;
begin
  Result := not LaunchAfterInstallParam and not ServiceExists;
end;

function ShouldOfferLauncherOpen: Boolean;
begin
  Result := not LaunchAfterInstallParam and ServiceExists;
end;

// The SID of the user who ran the installer, read as that user (setup itself runs elevated).
function OriginalUserSid: string;
var
  UserFolder, OutFile: string;
  Lines: TArrayOfString;
  ResultCode, Start: Integer;
begin
  Result := '';
  // An elevated setup gives that user read access only on {tmp}, so one subfolder is
  // opened to signed-in users (S-1-5-4). The server checks the value before it trusts it.
  UserFolder := ExpandConstant('{tmp}\desktop-user');
  OutFile := UserFolder + '\sid.txt';
  if CreateDir(UserFolder)
     and Exec(ExpandConstant('{sys}\icacls.exe'), '"' + UserFolder + '" /grant *S-1-5-4:(OI)(CI)M',
              '', SW_HIDE, ewWaitUntilTerminated, ResultCode)
     and ExecAsOriginalUser(ExpandConstant('{cmd}'),
                            ExpandConstant('/D /C {sys}\whoami.exe /user /fo csv /nh > "') + OutFile + '"',
                            '', SW_HIDE, ewWaitUntilTerminated, ResultCode)
     and LoadStringsFromFile(OutFile, Lines) and (GetArrayLength(Lines) > 0) then
  begin
    // The line reads "DOMAIN\name","S-1-5-21-...".
    Start := Pos('"S-1-', Lines[0]);
    if Start > 0 then
      Result := Copy(Lines[0], Start + 1, Length(Lines[0]) - Start - 1);
  end;
end;

// The runtime's registered version, or '' when none is registered.
function WebView2Version: string;
var
  Version: string;
begin
  Result := '';
  if (RegQueryStringValue(HKLM32, 'SOFTWARE\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}', 'pv', Version) or
      RegQueryStringValue(HKLM64, 'SOFTWARE\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}', 'pv', Version) or
      RegQueryStringValue(HKCU, 'Software\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}', 'pv', Version))
     and (Version <> '0.0.0.0') then
    Result := Version;
end;

// Usable = a registered version whose msedgewebview2.exe is on disk. A registry value alone once said
// "installed" while WebView2 could not start; a setup run over a working runtime disturbs the app's window.
function WebView2Usable: Boolean;
var
  Version: string;
begin
  Version := WebView2Version;
  Result := (Version <> '') and
    (FileExists(ExpandConstant('{commonpf32}\Microsoft\EdgeWebView\Application\') + Version + '\msedgewebview2.exe') or
     FileExists(ExpandConstant('{localappdata}\Microsoft\EdgeWebView\Application\') + Version + '\msedgewebview2.exe'));
end;

// The bootstrapper exits when its install is done; until then the app must not open.
function WebView2SetupRunning: Boolean;
begin
  Result := ProcessRunning('Name = ''MicrosoftEdgeWebview2Setup.exe''');
end;

// Cancel during the WebView2 step: stop waiting and leave the runtime to finish by itself.
procedure CancelButtonClick(CurPageID: Integer; var Cancel, Confirm: Boolean);
begin
  WebView2Cancelled := True;
end;

// Run without waiting and poll, so the wizard stays responsive and Cancel works.
procedure InstallWebView2Runtime;
var
  SetupPath: string;
  ResultCode, Waited: Integer;
begin
  SetupPath := ExpandConstant('{tmp}\MicrosoftEdgeWebview2Setup.exe');
  if WebView2Usable then
    exit;
  if not FileExists(SetupPath) then
    exit;

  WizardForm.StatusLabel.Caption := 'Installing the Microsoft Edge WebView2 Runtime...';
  WizardForm.FilenameLabel.Caption := 'The NoMercy app window needs it. This can take about a minute.';
  WizardForm.ProgressGauge.Style := npbstMarquee;
  try
    WebView2Cancelled := False;
    Exec(SetupPath, '/silent /install', '', SW_HIDE, ewNoWait, ResultCode);
    Waited := 0;
    // Microsoft's setup takes about a minute on a new PC; the moving bar shows it still runs.
    while (Waited < 300000) and not WebView2Cancelled and WebView2SetupRunning do
    begin
      Sleep(500);
      Waited := Waited + 500;
    end;
  finally
    WizardForm.ProgressGauge.Style := npbstNormal;
    WizardForm.FilenameLabel.Caption := '';
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  InstallerPath, UserSid: string;
  ExecResultCode: Integer;
begin
  if CurStep = ssPostInstall then
    InstallWebView2Runtime;

  // Before [Run] starts the service: the desktop user may then reach its management
  // pipe, so the Launcher sees the service and its sign-in instead of "Disconnected".
  if CurStep = ssInstall then
  begin
    UserSid := OriginalUserSid;
    if UserSid <> '' then
      RegWriteStringValue(HKLM64, 'SOFTWARE\NoMercy\MediaServer', 'ManagementUserSid', UserSid)
    else
      Log('The desktop user could not be read; the Launcher asks for permission at its first start.');
  end;

  if CurStep = ssPostInstall then
  begin
    RestartStoppedService;

    // Delete the installer from the update cache after a successful install.
    // Only triggered when the Launcher spawned us with /UpdateCacheCleanup=1.
    if UpdateCacheCleanupParam then
    begin
      InstallerPath := ExpandConstant('{srcexe}');
      if FileExists(InstallerPath) then
        DeleteFile(InstallerPath);
      // Also delete the .sha256 sidecar
      if FileExists(InstallerPath + '.sha256') then
        DeleteFile(InstallerPath + '.sha256');
    end;

    // When /LaunchAfterInstall=1 the interactive [Run] entry is suppressed via Check:
    // ShouldShowLauncherEntry.  We launch the Launcher here unconditionally so it
    // starts even in /SILENT mode, honouring the user's auto-start preference.
    if LaunchAfterInstallParam then
    begin
      Exec(ExpandConstant('{app}\NoMercyLauncher.exe'), '', '', SW_SHOW,
           ewNoWait, ExecResultCode);
    end;
  end;
end;
