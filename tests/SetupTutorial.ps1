param([switch]$Quick)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location -LiteralPath $root
$version = (Get-Item -LiteralPath 'build/OtoRoom/OtoRoom.exe').VersionInfo.ProductVersion
$expected = ([xml](Get-Content -Raw -LiteralPath 'src/OtoRoom.csproj')).Project.PropertyGroup.Version
if ($version -ne $expected) { throw "Build $expected first." }
$work = Join-Path $root ('checks/Setup-' + $version + '-' + [guid]::NewGuid().ToString('N'))
[void](New-Item -ItemType Directory -Path $work)
$work = (Resolve-Path -LiteralPath $work).Path
function Test-OtoRoomInstaller([string]$release, [string]$name, [string]$dest, [string]$prior) {
    $path = (Resolve-Path -LiteralPath "dist/OtoRoom-$release-Setup-x64.exe").Path
    if ((Get-FileHash -LiteralPath $path).Hash -ne (Get-Content -LiteralPath "$path.sha256" -Raw).Split(' ')[0]) { throw "Installer hash mismatch $release" }
    $log = Join-Path $work ($name + '.log')
    $options = @('/OtoRoomSmoke=1','/VERYSILENT','/NORESTART','/SUPPRESSMSGBOXES','/NOCANCEL',('/DIR="' + $dest + '"'),('/LOG="' + $log + '"'))
    $setup = Start-Process -FilePath $path -ArgumentList $options -WindowStyle Hidden -Wait -PassThru
    $app = Join-Path $dest 'OtoRoom.exe'
    if ($setup.ExitCode -ne 0 -or (Get-Item -LiteralPath $app).VersionInfo.ProductVersion -ne $release) { throw "Installation error $name, log $log" }
    if ($prior -eq '') { return }
    if (-not (Select-String -LiteralPath $log -SimpleMatch -Quiet -Pattern "OtoRoom tutorial source = $prior")) { throw "Expected $prior tutorial, log $log" }
    foreach ($file in 'OtoRoom.exe','OtoRoom.dll','OtoRoom.Voice.dll','OtoRoom.Video.exe','OtoRoom.VstHost.exe','README.md','図解ガイド.html','リリースノート.md','plugins/GlassGarden.otoroomp','plugins/FirstStep.otoroomp','plugins/README.md','plugins/otoroomp.schema.json','plugins/Catalog.md','output/pdf/OtoRoom-Plugin-Guide.pdf') {
        if ((Get-FileHash -LiteralPath (Join-Path $dest $file)).Hash -ne (Get-FileHash -LiteralPath (Join-Path 'build/OtoRoom' $file)).Hash) {
            throw "Installed binary mismatch $name $file"
        }
    }
    Write-Output "OK   $name   tutorial source = $prior; app and native binaries match"
}

function Get-OtoRoomAssociation {
    return [Microsoft.Win32.Registry]::GetValue('HKEY_CURRENT_USER\Software\Classes\OtoRoom.Project\shell\open\command','','')
}
$assoc = Get-OtoRoomAssociation
$priorVersions = if ($Quick) { @('fresh','0.0.22') } else { @('fresh','0.0.14','0.0.15','0.0.16','0.0.17','0.0.18','0.0.19','0.0.20','0.0.21','0.0.22') }
foreach ($previous in $priorVersions) {
    $dir = Join-Path $work "from-$previous"
    [void](New-Item -ItemType Directory -Path $dir)
    $dir = (Resolve-Path -LiteralPath $dir).Path
    if ((Split-Path -Parent $dir) -ne $work) { throw "Unsafe test path $dir" }
    $source = 'fresh'
    if ($previous -ne 'fresh') {
        Test-OtoRoomInstaller $previous "prepare-$previous" $dir ''
        $source = "$previous.0"
    }
    $fixture = Join-Path $dir '確認用.otoroom'
    Copy-Item -LiteralPath 'tests/fixtures/Legacy-0.0.2.otoloom' -Destination $fixture
    $hash = (Get-FileHash -LiteralPath $fixture).Hash
    Test-OtoRoomInstaller $version "from-$previous" $dir $source
    if ($previous -eq 'fresh') {
        Test-OtoRoomInstaller $version 'reinstall' $dir 'same'
        $exit = Start-Process -FilePath (Join-Path $dir 'OtoRoom.exe') -ArgumentList "--tutorial-only=$version.0" -WindowStyle Hidden -PassThru
        if (-not $exit.WaitForExit(20000) -or $exit.ExitCode -ne 0) { throw 'Packaged tutorial dispatch failed' }
        Write-Output 'OK   same-version invocation exits without opening a project'
    }
    $uninstaller = (Resolve-Path -LiteralPath (Join-Path $dir 'unins000.exe')).Path
    if ((Split-Path -Parent $uninstaller) -ne $dir) { throw 'Unexpected uninstall location' }
    $exit = Start-Process -FilePath $uninstaller -ArgumentList '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART' -WindowStyle Hidden -PassThru -Wait
    if ($exit.ExitCode -ne 0 -or (Test-Path -LiteralPath (Join-Path $dir 'OtoRoom.exe')) -or (Get-FileHash -LiteralPath $fixture).Hash -ne $hash) {
        throw "Isolated uninstall or preservation failed $previous"
    }
    if ((Get-OtoRoomAssociation) -ne $assoc) { throw 'Association changed outside smoke installation' }
    Write-Output "OK   isolated uninstall preserved the extra project and the existing file association ($previous)"
}
Write-Output "Logs   $work"
