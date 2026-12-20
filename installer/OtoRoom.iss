#define AppVersion GetStringFileInfo("..\build\OtoRoom\OtoRoom.exe", "ProductVersion")
[Setup]
AppId={{CDA24280-DAA5-4606-A659-96B2D5126E90}
AppName=OtoRoom
AppVersion={#AppVersion}
AppVerName=OtoRoom {#AppVersion}
AppPublisher=OtoRoom
DefaultDirName={localappdata}\Programs\OtoRoom
PrivilegesRequired=lowest
ChangesAssociations=yes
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

[Registry]
Root: HKCU; Subkey: "Software\Classes\.otoroom"; ValueType: string; ValueName: ""; ValueData: "OtoRoom.Project"; Flags: uninsdeletekeyifempty; Check: CanAssociate
Root: HKCU; Subkey: "Software\Classes\.otoroom\OpenWithProgids"; ValueType: string; ValueName: "OtoRoom.Project"; ValueData: ""; Flags: uninsdeletevalue uninsdeletekeyifempty; Check: not IsTestRun
Root: HKCU; Subkey: "Software\Classes\OtoRoom.Project"; ValueType: string; ValueName: ""; ValueData: "OtoRoom プロジェクト"; Flags: uninsdeletekey; Check: not IsTestRun
Root: HKCU; Subkey: "Software\Classes\OtoRoom.Project\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: """{app}\OtoRoom.exe"",0"; Check: not IsTestRun
Root: HKCU; Subkey: "Software\Classes\OtoRoom.Project\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\OtoRoom.exe"" ""%1"""; Check: not IsTestRun
Root: HKCU; Subkey: "Software\Classes\Applications\OtoRoom.exe\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\OtoRoom.exe"" ""%1"""; Flags: uninsdeletekey; Check: not IsTestRun
Root: HKCU; Subkey: "Software\Classes\Applications\OtoRoom.exe\SupportedTypes"; ValueType: string; ValueName: ".otoroom"; ValueData: ""; Flags: uninsdeletevalue uninsdeletekeyifempty; Check: not IsTestRun
Root: HKCU; Subkey: "Software\Classes\.otoroomp"; ValueType: string; ValueName: ""; ValueData: "OtoRoom.Plugin"; Flags: uninsdeletekeyifempty; Check: CanAssociatePlugin
Root: HKCU; Subkey: "Software\Classes\.otoroomp\OpenWithProgids"; ValueType: string; ValueName: "OtoRoom.Plugin"; ValueData: ""; Flags: uninsdeletevalue uninsdeletekeyifempty; Check: not IsTestRun
Root: HKCU; Subkey: "Software\Classes\OtoRoom.Plugin"; ValueType: string; ValueName: ""; ValueData: "OtoRoom 専用プラグイン"; Flags: uninsdeletekey; Check: not IsTestRun
Root: HKCU; Subkey: "Software\Classes\OtoRoom.Plugin\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: """{app}\OtoRoom.exe"",0"; Check: not IsTestRun
Root: HKCU; Subkey: "Software\Classes\OtoRoom.Plugin\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\OtoRoom.exe"" ""%1"""; Check: not IsTestRun
Root: HKCU; Subkey: "Software\Classes\Applications\OtoRoom.exe\SupportedTypes"; ValueType: string; ValueName: ".otoroomp"; ValueData: ""; Flags: uninsdeletevalue uninsdeletekeyifempty; Check: not IsTestRun

[InstallDelete]
; Only unchanged samples originally installed by OtoRoom are retired.
Type: files; Name: "{app}\VOCALOID7 サンプル\ひかりのつぶ - 伴奏.otoroom"; Check: OriginalSample('ひかりのつぶ - 伴奏.otoroom', '0C050B5CDDA5C08DE8A1219AEAA31D3D064673FC315A26EC582777FDBD4DE131')
Type: files; Name: "{app}\VOCALOID7 サンプル\ひかりのつぶ.mid"; Check: OriginalSample('ひかりのつぶ.mid', '3A4CBEAFD6B11B02F8929C662B86CDE86983D0F82929230F68BC2ECF56511FBE')
Type: files; Name: "{app}\VOCALOID7 サンプル\使い方.txt"; Check: OriginalSample('使い方.txt', '9FC1DC3674ACCB57C07F3344044E115C07861BE26C0A9ACCA705F51CDF1B3F85')
Type: dirifempty; Name: "{app}\VOCALOID7 サンプル"
; Only the app-specific files of an earlier build in the selected install folder.
Type: files; Name: "{userprograms}\OtoLoom.lnk"; Check: RemoveLegacyLinks
Type: files; Name: "{userdesktop}\OtoLoom.lnk"; Check: RemoveLegacyLinks
Type: files; Name: "{app}\OtoLoom.runtimeconfig.json"; Check: LegacyInstall
Type: files; Name: "{app}\OtoLoom.deps.json"; Check: LegacyInstall
Type: files; Name: "{app}\OtoLoom.dll"; Check: LegacyInstall
Type: files; Name: "{app}\OtoLoom.exe"; Check: LegacyInstall

[Files]
Source: "..\build\OtoRoom\*"; DestDir: "{app}"; Excludes: "\VOCALOID7 サンプル\*"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{userprograms}\OtoRoom"; Filename: "{app}\OtoRoom.exe"; Check: not IsTestRun
Name: "{userdesktop}\OtoRoom"; Filename: "{app}\OtoRoom.exe"; Tasks: desktopicon; Check: not IsTestRun

[Run]
Filename: "{app}\OtoRoom.exe"; Parameters: "{code:GuideArgs}"; StatusMsg: "チュートリアルをご覧ください。閉じるとセットアップが完了します。"; Flags: skipifsilent; Check: OfferTutorial
Filename: "{app}\OtoRoom.exe"; Description: "OtoRoom を起動する"; Flags: nowait postinstall skipifsilent

[Code]
function IsTestRun(): Boolean;
begin
  Result := ExpandConstant('{param:OtoRoomSmoke|0}') = '1';
end;


var
  PriorRelease: String;

function PriorAt(const Folder: String): String;
var
  Old: String;
begin
  Result := '';
  if Folder = '' then Exit;
  Old := AddBackslash(Folder) + 'OtoRoom.exe';
  if not FileExists(Old) then Old := AddBackslash(Folder) + 'OtoLoom.exe';
  if FileExists(Old) then
    if not GetVersionNumbersString(Old, Result) then Result := '';
end;

// Capture before [InstallDelete] and [Files]. Test installations must see
// only the isolated destination, even if a real installation exists.
procedure CurStepChanged(CurStep: TSetupStep);
var
  Folder: String;
begin
  if CurStep <> ssInstall then Exit;
  PriorRelease := PriorAt(ExpandConstant('{app}'));
  if (PriorRelease = '') and (not IsTestRun) then
    if RegQueryStringValue(HKCU,
        'Software\Microsoft\Windows\CurrentVersion\Uninstall\{CDA24280-DAA5-4606-A659-96B2D5126E90}_is1',
        'InstallLocation', Folder) then PriorRelease := PriorAt(Folder);
  if PriorRelease = '' then PriorRelease := 'fresh';
  if PriorRelease = '{#AppVersion}.0' then PriorRelease := 'same';
  Log('OtoRoom tutorial source = ' + PriorRelease);
end;

function GuideArgs(Param: String): String;
begin
  Result := '--tutorial-only=' + PriorRelease;
end;

function OfferTutorial(): Boolean;
begin
  Result := (not WizardSilent) and (not IsTestRun) and (PriorRelease <> 'same');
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

function OriginalSample(Name, Hash: String): Boolean;
var
  Path: String;
begin
  Path := ExpandConstant('{app}\VOCALOID7 サンプル\') + Name;
  Result := False;
  if FileExists(Path) then
    try
      Result := CompareText(GetSHA256OfFile(Path), Hash) = 0;
    except
      Result := False;
    end;
end;

function CanAssociate(): Boolean;
var
  Current: String;
begin
  Result := (not IsTestRun) and
    ((not RegQueryStringValue(HKCU, 'Software\Classes\.otoroom', '', Current)) or
     (Current = '') or (Current = 'OtoRoom.Project'));
end;

function CanAssociatePlugin(): Boolean;
var
  Current: String;
begin
  Result := (not IsTestRun) and
    ((not RegQueryStringValue(HKCR, '.otoroomp', '', Current)) or
     (Current = '') or (Current = 'OtoRoom.Plugin'));
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Current, Command: String;
begin
  if CurUninstallStep = usUninstall then begin
    if RegQueryStringValue(HKCU, 'Software\Classes\OtoRoom.Project\shell\open\command', '', Command) and
       (CompareText(Command, ExpandConstant('"{app}\OtoRoom.exe" "%1"')) = 0) and
       RegQueryStringValue(HKCU, 'Software\Classes\.otoroom', '', Current) and (Current = 'OtoRoom.Project') then
      RegDeleteValue(HKCU, 'Software\Classes\.otoroom', '');
    if RegQueryStringValue(HKCU, 'Software\Classes\OtoRoom.Plugin\shell\open\command', '', Command) and
       (CompareText(Command, ExpandConstant('"{app}\OtoRoom.exe" "%1"')) = 0) and
       RegQueryStringValue(HKCU, 'Software\Classes\.otoroomp', '', Current) and (Current = 'OtoRoom.Plugin') then
      RegDeleteValue(HKCU, 'Software\Classes\.otoroomp', '');
  end;
end;
