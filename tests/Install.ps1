$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
$version = (Get-Item build/OtoRoom/OtoRoom.exe).VersionInfo.ProductVersion
$setup = (Resolve-Path -LiteralPath "dist/OtoRoom-$version-Setup-x64.exe").Path
$dest = Join-Path (Resolve-Path checks).Path ("Install-" + [Guid]::NewGuid().ToString('N'))
$p = Start-Process -FilePath $setup -ArgumentList @('/OtoRoomSmoke=1','/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART','/NOCANCEL',('/DIR="' + $dest + '"')) -WindowStyle Hidden -Wait -PassThru
if ($p.ExitCode -ne 0) { throw "Setup failed $($p.ExitCode)" }
$exe = Join-Path $dest 'OtoRoom.exe'
$uninstaller = Join-Path $dest 'unins000.exe'
if (!(Test-Path -LiteralPath $exe) -or !(Test-Path -LiteralPath $uninstaller)) { throw 'Missing installer payload' }
try {
    if (Test-Path -LiteralPath (Join-Path $dest 'VOCALOID7 サンプル')) {throw "Unexpected bundled demo"}
    foreach ($file in 'OtoRoom.exe','OtoRoom.dll','OtoRoom.VstHost.exe','OtoRoom.Video.exe','OtoRoom.Voice.dll','licenses\World.txt','VST サンプル\RoomKeys.vst3\Contents\x86_64-win\RoomKeys.vst3','VST サンプル\RoomDrive.dll','VST サンプル\RoomTrim.vst3\Contents\x86_64-win\RoomTrim.vst3','licenses\VST3.txt','coreclr.dll','System.Security.Cryptography.ProtectedData.dll','PresentationFramework.dll','NAudio.WinMM.dll','NLayer.dll','licenses\NAudio.txt','licenses\NLayer.txt','licenses\Bravura.txt','Fonts\Bravura.otf','README.md','TERMS.md','plugins/FirstStep.otoroomp','plugins/GlassGarden.otoroomp','plugins/README.md','plugins/Catalog.md','plugins/otoroomp.schema.json','output/pdf/OtoRoom-Plugin-Guide.pdf') {
        if ((Get-FileHash -LiteralPath (Join-Path $dest $file)).Hash -ne (Get-FileHash -LiteralPath (Join-Path 'build/OtoRoom' $file)).Hash) { throw "Checksum mismatch $file" }
    }
    Write-Output 'OK   installer files and self-contained .NET'
    & "$PSScriptRoot/PluginShell.ps1" -App $exe
    $profilePath = Join-Path (Resolve-Path checks).Path 'InstallProfile'
    New-Item -ItemType Directory -Path $profilePath -Force | Out-Null
    Copy-Item -LiteralPath 'checks/InstallWorkspace.json' -Destination (Join-Path $profilePath 'workspace.json')
    $vst = Get-Content -Raw -LiteralPath checks/catalog.json | ConvertFrom-Json
    $vst += @(Get-Content -Raw -LiteralPath checks/keys-catalog.json | ConvertFrom-Json | Where-Object { $_.Name -eq 'Room Keys' })
    foreach($entry in $vst) {
        $binary = if($entry.Name -eq 'Room Keys') {'RoomKeys.vst3\Contents\x86_64-win\RoomKeys.vst3'} elseif($entry.Format -eq 'VST3') {'RoomTrim.vst3\Contents\x86_64-win\RoomTrim.vst3'} else {'RoomDrive.dll'}
        $entry.Path = Join-Path $dest ('VST サンプル\' + $binary)
        if ((Get-FileHash -LiteralPath $entry.Path).Hash -ne $entry.Hash){throw 'Invalid bundled plug-in'}
    }
    ConvertTo-Json -InputObject $vst | Set-Content -LiteralPath (Join-Path $profilePath 'vst-effects.json') -Encoding utf8
    $p=Start-Process -FilePath $exe -Environment @{ OTOROOM_PROFILE=$profilePath } -WorkingDirectory $dest -WindowStyle Hidden -PassThru
    try {
        $end=(Get-Date).AddSeconds(15)
        do {Start-Sleep -Milliseconds 200; $p.Refresh()} while (!$p.HasExited -and $p.MainWindowTitle -notlike "プロジェクト*OtoRoom" -and (Get-Date) -lt $end)
        if ($p.HasExited -or $p.MainWindowTitle -notlike "プロジェクト*OtoRoom" -or !$p.Responding){throw 'Missing project startup window'}
        Write-Output 'OK   starts at project picker'
    }finally{if(!$p.HasExited -and (!$p.CloseMainWindow() -or !$p.WaitForExit(5000))){Stop-Process -InputObject $p -Force;throw 'Picker did not exit'}}
    foreach($songName in 'UIAudio','VstClip','RoomKeys','ひかりのつぶ','GlassGarden') {
        $song = if ($songName -eq 'GlassGarden') {(Resolve-Path -LiteralPath "dist/OtoRoom-$version-GlassGarden.otoroom").Path}
                else {(Resolve-Path -LiteralPath "checks/$songName.otoroom").Path}
        $p = Start-Process -FilePath $exe -Environment @{ OTOROOM_PROFILE=$profilePath } -ArgumentList ('"' + $song + '"') -WorkingDirectory $dest -WindowStyle Hidden -PassThru
        if (!($p.WaitForInputIdle(15000))) { throw "Startup timed out" }
        try {
            $end = (Get-Date).AddSeconds(20)
            do {
                Start-Sleep -Milliseconds 200
                $p.Refresh()
            } while (!$p.HasExited -and $p.MainWindowTitle -notlike "*$songName*" -and (Get-Date) -lt $end)
            if ($p.HasExited -or !$p.Responding -or $p.MainWindowTitle -notlike "*$songName*") { throw 'Startup or embedded MP3 failed' }
            if ((Get-Item $exe).VersionInfo.ProductVersion -ne $version) { throw 'Wrong installed version' }
            Write-Output "OK   installed $version launched and loaded $($p.MainWindowTitle)"
            if($songName -in 'VstClip','RoomKeys') {
                $helper = @(Get-Process -Name 'OtoRoom.VstHost' -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq (Join-Path $dest 'OtoRoom.VstHost.exe') })
                if($helper.Count -ne 1 -or $helper[0].HasExited){throw 'Installed VST host not running'}
                Write-Output "OK   bundled VST3 in a project, private host started"
            }
        } finally {
            if (!$p.HasExited -and (!$p.CloseMainWindow() -or !$p.WaitForExit(5000))) {
                Stop-Process -InputObject $p -Force
                $p.WaitForExit()
                throw 'Test app did not exit normally'
            }
        }
        if ($songName -in 'VstClip','RoomKeys' -and !$helper[0].WaitForExit(5000)) {throw 'VST host left running after exit'}
    }
    $utauProfile = (Get-Content -Raw -LiteralPath 'checks/UtauTestProfile.txt').Trim()
    if ((Split-Path -Parent $utauProfile) -ne (Resolve-Path 'checks').Path -or (Split-Path -Leaf $utauProfile) -notmatch '^UtauTest-[a-f0-9]{32}$') {
        throw 'Unexpected voice test path'
    }
    $project = Join-Path $utauProfile 'voice.otoroom'
    $catalog = Join-Path $utauProfile 'singers.json'
    $checksum = (Get-FileHash -LiteralPath $catalog).Hash
    $p = Start-Process -FilePath $exe -Environment @{ OTOROOM_PROFILE=$utauProfile } -ArgumentList ('"' + $project + '"') -WorkingDirectory $dest -WindowStyle Hidden -PassThru
    try {
        $end=(Get-Date).AddSeconds(20)
        do {
            Start-Sleep -Milliseconds 150
            $p.Refresh()
        } while (!$p.HasExited -and $p.MainWindowTitle -notlike 'voice*OtoRoom*' -and (Get-Date) -lt $end)
        if ($p.HasExited -or !$p.Responding -or $p.MainWindowTitle -notlike 'voice*OtoRoom*') { throw 'Installed app did not load the saved singer project' }
        Write-Output 'OK   installed application reopened a project with a saved UTAU voice'
    } finally {
        if (!$p.HasExited -and (!$p.CloseMainWindow() -or !$p.WaitForExit(5000))) {
            Stop-Process -InputObject $p -Force
            throw 'Test app with saved UTAU voice failed to exit normally'
        }
    }
    if ($checksum -ne (Get-FileHash -LiteralPath $catalog).Hash) { throw 'Voice data changed on launch' }
    if (!(Test-Path -LiteralPath (Join-Path $profilePath 'workspace.json'))) { throw 'Missing isolated workspace settings' }
    $restore = Get-Content -LiteralPath (Join-Path $profilePath 'workspace.json') -Raw | ConvertFrom-Json
    if ($restore.Root.A.A.Active -ne 'view' -or $restore.Root.A.B.Active -ne 'score') { throw 'Visualization and staff layout did not survive restart' }
    Write-Output 'OK   isolated profile, active viewer and staff, normal exit'
} finally {
    $u = Start-Process -FilePath $uninstaller -ArgumentList '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART' -WindowStyle Hidden -Wait -PassThru
    if ($u.ExitCode -ne 0 -or (Test-Path -LiteralPath $exe)) { throw "Uninstall failed $($u.ExitCode)" }
    if ($checksum -and $checksum -ne (Get-FileHash -LiteralPath $catalog).Hash) { throw 'Uninstall modified the saved singers' }
    Write-Output 'OK   uninstall'
}
