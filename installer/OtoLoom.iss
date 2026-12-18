#define AppVersion GetStringFileInfo("..\build\app\OtoLoom.exe", "ProductVersion")
[Setup]
AppId={{CDA24280-DAA5-4606-A659-96B2D5126E90}
AppName=OtoLoom
AppVersion={#AppVersion}
AppVerName=OtoLoom {#AppVersion}
AppPublisher=OtoLoom
DefaultDirName={localappdata}\Programs\OtoLoom
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
DisableProgramGroupPage=yes
DisableWelcomePage=no
DisableDirPage=auto
WizardStyle=modern dynamic
SetupIconFile=..\assets\OtoLoom.ico
UninstallDisplayIcon={app}\OtoLoom.exe
VersionInfoDescription=OtoLoom セットアップ
VersionInfoProductName=OtoLoom
VersionInfoProductTextVersion={#AppVersion}
VersionInfoVersion={#GetFileVersion("..\build\app\OtoLoom.exe")}
Compression=lzma2/fast
SolidCompression=yes
OutputDir=..\dist
OutputBaseFilename=OtoLoom-{#AppVersion}-Setup-x64
CreateUninstallRegKey=not IsTestRun
UsePreviousAppDir=not IsTestRun

[Languages]
Name: "japanese"; MessagesFile: "compiler:Languages\Japanese.isl"

[Tasks]
Name: "desktopicon"; Description: "デスクトップにショートカットを作成する"; Flags: unchecked

[Files]
Source: "..\build\app\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{userprograms}\OtoLoom"; Filename: "{app}\OtoLoom.exe"; Check: not IsTestRun
Name: "{userdesktop}\OtoLoom"; Filename: "{app}\OtoLoom.exe"; Tasks: desktopicon; Check: not IsTestRun

[Run]
Filename: "{app}\OtoLoom.exe"; Description: "OtoLoom を起動する"; Flags: nowait postinstall skipifsilent

[Code]
function IsTestRun(): Boolean;
begin
  Result := ExpandConstant('{param:OtoLoomSmoke|0}') = '1';
end;

