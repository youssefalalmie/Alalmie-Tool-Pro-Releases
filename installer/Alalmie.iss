#ifndef BuildNumber
  #define BuildNumber "1"
#endif
#define AppVersion "1.0." + BuildNumber
[Setup]
AppId={{A69D52B8-2AE2-4F05-BB4B-40B2E5302989}
AppName=Alalmie Tool Pro
AppVersion={#AppVersion}
AppPublisher=Alalmie
DefaultDirName={localappdata}\Programs\Alalmie Tool Pro
DefaultGroupName=Alalmie Tool Pro
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
UsePreviousAppDir=yes
CloseApplications=yes
RestartApplications=no
SetupLogging=yes
UninstallDisplayIcon={app}\Alalmie.Tool.exe
OutputDir=..\artifacts\setup
OutputBaseFilename=Alalmie-Tool-Pro-Setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
[Files]
Source: "..\artifacts\win-x64\Alalmie.Update.exe"; Flags: dontcopy noencryption
Source: "..\artifacts\win-x64\*"; DestDir: "{app}"; Excludes: "build-version.json"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\artifacts\win-x64\build-version.json"; DestDir: "{app}"; Flags: ignoreversion
[INI]
Filename: "{app}\installed.ini"; Section: "Install"; Key: "Mode"; String: "Setup"; Flags: uninsdeleteentry
[Icons]
Name: "{userprograms}\Alalmie Tool Pro"; Filename: "{app}\Alalmie.Tool.exe"; WorkingDir: "{app}"
Name: "{userdesktop}\Alalmie Tool Pro"; Filename: "{app}\Alalmie.Tool.exe"; WorkingDir: "{app}"
[Run]
Filename: "{app}\Alalmie.Tool.exe"; WorkingDir: "{app}"; Description: "Launch Alalmie Tool Pro"; Flags: nowait postinstall skipifsilent
Filename: "{app}\Alalmie.Tool.exe"; Parameters: "--update-restart"; WorkingDir: "{app}"; Flags: nowait skipifnotsilent; Check: IsAutomaticUpdate
[Code]
function IsAutomaticUpdate: Boolean;
begin
  Result := ExpandConstant('{param:AUTOUPDATE|0}') = '1';
end;


function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  ResultCode: Integer;
begin
  Result := '';
  { Older clients pass AUTOUPDATE and cannot stop their bundled ADB themselves. }
  if IsAutomaticUpdate then
  begin
    ExtractTemporaryFile('Alalmie.Update.exe');
    if not Exec(ExpandConstant('{tmp}\Alalmie.Update.exe'),
      '--stop-adb "' + ExpandConstant('{app}') + '"', '', SW_HIDE,
      ewWaitUntilTerminated, ResultCode) or (ResultCode <> 0) then
      Result := 'Could not close the bundled ADB server. Close tools using ADB and retry.';
  end;
end;
