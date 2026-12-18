#define AppVersion GetStringFileInfo("..\build\OtoRoom\OtoRoom.exe", "ProductVersion")
[Setup]
AppId={{CDA24280-DAA5-4606-A659-96B2D5126E90}
AppName=OtoRoom
AppVersion={#AppVersion}
AppVerName=OtoRoom {#AppVersion}
AppPublisher=OtoRoom
DefaultDirName={localappdata}\Programs\OtoRoom
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
DisableProgramGroupPage=yes
DisableWelcomePage=no
DisableDirPage=auto
WizardStyle=modern dynamic
SetupIconFile=..\assets\OtoRoom.ico
UninstallDisplayIcon={app}\OtoRoom.exe
VersionInfoDescription=OtoRoom セットアップ
VersionInfoProductName=OtoRoom
VersionInfoProductTextVersion={#AppVersion}
VersionInfoVersion={#GetFileVersion("..\build\OtoRoom\OtoRoom.exe")}
Compression=lzma2/fast
SolidCompression=yes
OutputDir=..\dist
OutputBaseFilename=OtoRoom-{#AppVersion}-Setup-x64
CreateUninstallRegKey=not IsTestRun
UsePreviousAppDir=not IsTestRun

[Languages]
Name: "japanese"; MessagesFile: "compiler:Languages\Japanese.isl"

[Tasks]
Name: "desktopicon"; Description: "デスクトップにショートカットを作成する"; Flags: unchecked

[InstallDelete]
; Only the app-specific files of an earlier build in the selected install folder.
Type: files; Name: "{userprograms}\OtoLoom.lnk"; Check: RemoveLegacyLinks
Type: files; Name: "{userdesktop}\OtoLoom.lnk"; Check: RemoveLegacyLinks
Type: files; Name: "{app}\OtoLoom.runtimeconfig.json"; Check: LegacyInstall
Type: files; Name: "{app}\OtoLoom.deps.json"; Check: LegacyInstall
Type: files; Name: "{app}\OtoLoom.dll"; Check: LegacyInstall
Type: files; Name: "{app}\OtoLoom.exe"; Check: LegacyInstall

[Files]
Source: "..\build\OtoRoom\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{userprograms}\OtoRoom"; Filename: "{app}\OtoRoom.exe"; Check: not IsTestRun
Name: "{userdesktop}\OtoRoom"; Filename: "{app}\OtoRoom.exe"; Tasks: desktopicon; Check: not IsTestRun

[Run]
Filename: "{app}\OtoRoom.exe"; Description: "OtoRoom を起動する"; Flags: nowait postinstall skipifsilent

[Code]
function IsTestRun(): Boolean;
begin
  Result := ExpandConstant('{param:OtoRoomSmoke|0}') = '1';
end;


function LegacyInstall(): Boolean;
var
  Version: String;
begin
  Result := GetVersionNumbersString(ExpandConstant('{app}\OtoLoom.exe'), Version) and
    ((Version = '0.0.2.0') or (Version = '0.0.1.0') or (Version = '0.1.0.0'));
end;

function RemoveLegacyLinks(): Boolean;
begin
  Result := (not IsTestRun) and LegacyInstall;
end;
