$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
$version = (Get-Item build/app/OtoLoom.exe).VersionInfo.ProductVersion
$setup = (Resolve-Path -LiteralPath "dist/OtoLoom-$version-Setup-x64.exe").Path
$dest = Join-Path (Resolve-Path checks).Path ("Install-" + [Guid]::NewGuid().ToString('N'))
$p = Start-Process -FilePath $setup -ArgumentList @('/OtoLoomSmoke=1','/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART','/NOCANCEL',('/DIR="' + $dest + '"')) -WindowStyle Hidden -Wait -PassThru
if ($p.ExitCode -ne 0) { throw "Setup failed $($p.ExitCode)" }
$exe = Join-Path $dest 'OtoLoom.exe'
$uninstaller = Join-Path $dest 'unins000.exe'
if (!(Test-Path -LiteralPath $exe) -or !(Test-Path -LiteralPath $uninstaller)) { throw 'Missing installer payload' }
try {
    foreach ($file in 'OtoLoom.exe','OtoLoom.dll','coreclr.dll','PresentationFramework.dll','NAudio.WinMM.dll','NLayer.dll','licenses\NAudio.txt','licenses\NLayer.txt','licenses\Bravura.txt','Fonts\Bravura.otf','README.md') {
        if ((Get-FileHash -LiteralPath (Join-Path $dest $file)).Hash -ne (Get-FileHash -LiteralPath (Join-Path 'build/app' $file)).Hash) { throw "Checksum mismatch $file" }
    }
    Write-Output 'OK   installer files and self-contained .NET'
    $profilePath = Join-Path (Resolve-Path checks).Path 'InstallProfile'
    New-Item -ItemType Directory -Path $profilePath -Force | Out-Null
    Copy-Item -LiteralPath 'checks/InstallWorkspace.json' -Destination (Join-Path $profilePath 'workspace.json')
    $p = Start-Process -FilePath $exe -Environment @{ OTOLOOM_PROFILE=$profilePath } -ArgumentList ('"' + (Resolve-Path checks/UIAudio.otoloom).Path + '"') -WorkingDirectory $dest -WindowStyle Hidden -PassThru
    if (!($p.WaitForInputIdle(15000))) { throw "Startup timed out" }
    try {
        $end = (Get-Date).AddSeconds(20)
        do {
            Start-Sleep -Milliseconds 200
            $p.Refresh()
        } while (!$p.HasExited -and $p.MainWindowTitle -notlike '*UIAudio*' -and (Get-Date) -lt $end)
        if ($p.HasExited -or !$p.Responding -or $p.MainWindowTitle -notlike '*UIAudio*') { throw 'Startup or embedded MP3 failed' }
        if ((Get-Item $exe).VersionInfo.ProductVersion -ne $version) { throw 'Wrong installed version' }
        Write-Output "OK   installed $version launched and loaded $($p.MainWindowTitle)"
    } finally {
        if (!$p.HasExited -and (!$p.CloseMainWindow() -or !$p.WaitForExit(5000))) {
            Stop-Process -InputObject $p -Force
            $p.WaitForExit()
            throw 'Test app did not exit normally'
        }
    }
    if (!(Test-Path -LiteralPath (Join-Path $profilePath 'workspace.json'))) { throw 'Missing isolated workspace settings' }
    $restore = Get-Content -LiteralPath (Join-Path $profilePath 'workspace.json') -Raw | ConvertFrom-Json
    if ($restore.Root.A.A.Active -ne 'view' -or $restore.Root.A.B.Active -ne 'score') { throw 'Visualization and staff layout did not survive restart' }
    Write-Output 'OK   isolated profile, active viewer and staff, normal exit'
} finally {
    $u = Start-Process -FilePath $uninstaller -ArgumentList '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART' -WindowStyle Hidden -Wait -PassThru
    if ($u.ExitCode -ne 0 -or (Test-Path -LiteralPath $exe)) { throw "Uninstall failed $($u.ExitCode)" }
    Write-Output 'OK   uninstall'
}
