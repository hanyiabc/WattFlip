; Per-user installer: needs no admin rights. Build with: ISCC /DAppVersion=1.0.0 installer.iss
#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif

[Setup]
AppId={{7C1E2A54-5B0E-4C39-9E0B-3D1D5A6F2B71}
AppName=WattFlip
AppVersion={#AppVersion}
AppPublisher=hanyiabc
AppPublisherURL=https://github.com/hanyiabc/WattFlip
DefaultDirName={localappdata}\Programs\WattFlip
PrivilegesRequired=lowest
MinVersion=10.0
DisableProgramGroupPage=yes
DisableDirPage=yes
CloseApplications=no
OutputDir=dist
OutputBaseFilename=WattFlip-Setup
SetupIconFile=WattFlip.ico
UninstallDisplayIcon={app}\WattFlip.exe
WizardStyle=modern

[Tasks]
Name: startup; Description: "Start WattFlip when I sign in"

[Files]
Source: "bin\Release\net48\WattFlip.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\WattFlip"; Filename: "{app}\WattFlip.exe"
Name: "{userstartup}\WattFlip"; Filename: "{app}\WattFlip.exe"; Tasks: startup

[Run]
Filename: "{app}\WattFlip.exe"; Description: "Start WattFlip"; Flags: nowait postinstall

[UninstallRun]
; Closes WattFlip, restores the original power plan and deletes the Eco plan.
Filename: "{app}\WattFlip.exe"; Parameters: "--uninstall"; RunOnceId: "RemoveEcoPlan"

[Code]
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Exe: String;
  Code: Integer;
begin
  Exe := ExpandConstant('{app}\WattFlip.exe');
  if FileExists(Exe) then
    Exec(Exe, '--quit', '', SW_HIDE, ewWaitUntilTerminated, Code);
  Result := '';
end;
