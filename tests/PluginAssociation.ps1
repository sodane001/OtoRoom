param([string]$Compiler = "$env:ProgramFiles\Inno Setup 7\ISCC.exe")
# Compile the real association declarations and cleanup handlers against a
# private, per-run registry prefix. Never replace a user's shell associations.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location -LiteralPath $root
$id = [guid]::NewGuid().ToString('N')
$relative = "Software\OtoRoom-Association-Test-$id"
$keys = "$relative\Classes"
$work = Join-Path $root "checks\Association-$id"
[void](New-Item -Path $work -ItemType Directory)
$work = (Resolve-Path -LiteralPath $work).Path
if ((Split-Path -Parent $work) -ne (Resolve-Path -LiteralPath checks).Path -or
    (Test-Path -LiteralPath "HKCU:\$relative")) {throw 'Unexpected association test root'}
$original = Get-Content -LiteralPath installer/OtoRoom.iss -Raw
$entries = ($original -split '\r?\n' | Where-Object { $_.StartsWith('Root: HKCU;') -and
    ($_ -match 'OtoRoom\.Plugin|\.otoroomp|Applications\\OtoRoom\.exe\\shell\\open\\command') }) -join [Environment]::NewLine
if (($entries -split '\r?\n').Count -ne 7) {throw 'Review the updated installer registry layout'}
$code = $original.Substring($original.IndexOf('function CanAssociatePlugin(): Boolean;'))
$code = $code.Replace("HKCR, '.otoroomp'", "HKCU, 'Software\Classes\.otoroomp'")
$code = $code.Replace('Software\Classes\',"$keys\")
$entries = $entries.Replace('Software\Classes\',"$keys\")
$payload = (Resolve-Path -LiteralPath 'build/OtoRoom').Path
$script = @"
[Setup]
AppName=OtoRoom Association Test $id
AppId=OtoRoom-Association-Test-$id
AppVersion=1
PrivilegesRequired=lowest
CreateUninstallRegKey=no
UsePreviousAppDir=no
DefaultDirName=$work\Empty
DisableProgramGroupPage=yes
ChangesAssociations=no
OutputDir=$work
OutputBaseFilename=AssociationFixture
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
[Files]
Source: "$payload\*"; DestDir: "{app}"; Flags: external ignoreversion recursesubdirs
[Registry]
$entries
[Code]
function IsTestRun(): Boolean;
begin
  Result := False;
end;
$code
"@
if ($script -match '(?i)Software\\Classes|HKCR|HKLM|HKU,|HKA,|\[Run\]|\[Icons\]' -or !$script.Contains("$keys\.otoroomp")) {
    throw 'Association test must use only its own isolated registry prefix'
}
$source = Join-Path $work 'AssociationFixture.iss'
$script | Set-Content -LiteralPath $source -Encoding utf8BOM
& $Compiler /Q $source
if ($LASTEXITCODE -ne 0) { throw 'Association test fixture did not compile' }
function Get-AssociationTestValue([string]$subkey,[string]$name='') {
    return [Microsoft.Win32.Registry]::GetValue("HKEY_CURRENT_USER\$keys\$subkey",$name,$null)
}
function Set-AssociationTestDefault([string]$value) {
    [Microsoft.Win32.Registry]::SetValue("HKEY_CURRENT_USER\$keys\.otoroomp",'',$value)
}
function Read-OtoRoomLiveAssociations {
    $rootPath='HKEY_CURRENT_USER\Software\Classes'
    return ('.otoroomp','.otoroom','OtoRoom.Plugin\shell\open\command','OtoRoom.Project\shell\open\command','Applications\OtoRoom.exe\shell\open\command' |
        ForEach-Object { [Microsoft.Win32.Registry]::GetValue("$rootPath\$_",'','') }) -join '|'
}
$before = Read-OtoRoomLiveAssociations
try {
    foreach ($mode in 'new','foreign','changed') {
        $dest = Join-Path $work "日本語 フォルダー $mode"
        if ($mode -eq 'foreign') {Set-AssociationTestDefault 'Other.Application'}
        else {Set-AssociationTestDefault ''}
        $result = Start-Process -FilePath (Join-Path $work 'AssociationFixture.exe') -ArgumentList @('/VERYSILENT','/NORESTART','/SUPPRESSMSGBOXES',('/DIR="'+$dest+'"')) -WindowStyle Hidden -Wait -PassThru
        if ($result.ExitCode -ne 0) {throw "Cannot install test registration $mode"}
        $expected = if ($mode -eq 'foreign') {'Other.Application'} else {'OtoRoom.Plugin'}
        $app = Join-Path $dest 'OtoRoom.exe'
        $command = '"'+$app+'" "%1"'
        if ((Get-AssociationTestValue '.otoroomp') -ne $expected -or
            (Get-AssociationTestValue 'OtoRoom.Plugin\shell\open\command') -ne $command -or
            (Get-AssociationTestValue 'Applications\OtoRoom.exe\shell\open\command') -ne $command -or
            (Get-AssociationTestValue 'OtoRoom.Plugin\DefaultIcon') -ne ('"'+$app+'",0') -or
            $null -eq (Get-AssociationTestValue '.otoroomp\OpenWithProgids' 'OtoRoom.Plugin') -or
            $null -eq (Get-AssociationTestValue 'Applications\OtoRoom.exe\SupportedTypes' '.otoroomp')) {
            throw "File association or command quoting error $mode"
        }
        if ($mode -eq 'new') { & "$PSScriptRoot/PluginShell.ps1" -App $app -PrivateClasses $keys }
        if ($mode -eq 'changed') {Set-AssociationTestDefault 'Other.Application'}
        $uninstaller = (Resolve-Path -LiteralPath (Join-Path $dest 'unins000.exe')).Path
        if ((Split-Path -Parent $uninstaller) -ne $dest) {throw 'Unexpected test uninstaller'}
        $remove = Start-Process -FilePath $uninstaller -ArgumentList '/VERYSILENT /NORESTART /SUPPRESSMSGBOXES' -WindowStyle Hidden -Wait -PassThru
        $remaining = if ($mode -eq 'new') {''} else {'Other.Application'}
        if ($remove.ExitCode -ne 0 -or [string](Get-AssociationTestValue '.otoroomp') -ne $remaining -or
            $null -ne (Get-AssociationTestValue 'OtoRoom.Plugin\shell\open\command') -or
            $null -ne (Get-AssociationTestValue '.otoroomp\OpenWithProgids' 'OtoRoom.Plugin') -or
            $null -ne (Get-AssociationTestValue 'Applications\OtoRoom.exe\SupportedTypes' '.otoroomp')) {
            throw "Unexpected association after uninstall $mode"
        }
        Write-Output "OK   isolated .otoroomp register/open/uninstall ($mode)"
    }
} finally {
    if ($relative -cmatch '^Software\\OtoRoom-Association-Test-[0-9a-f]{32}$' -and $relative -ceq "Software\OtoRoom-Association-Test-$id") {
        [Microsoft.Win32.Registry]::CurrentUser.DeleteSubKeyTree($relative,$false)
    }
    if ((Read-OtoRoomLiveAssociations) -ne $before) {throw 'Unexpected change to an actual file association'}
}
Write-Output 'OK   live .otoroom and .otoroomp associations unchanged'
