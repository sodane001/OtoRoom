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
    foreach ($file in 'OtoLoom.exe','OtoLoom.dll','coreclr.dll','PresentationFramework.dll','NAudio.WinMM.dll','licenses\NAudio.txt') {
        if ((Get-FileHash -LiteralPath (Join-Path $dest $file)).Hash -ne (Get-FileHash -LiteralPath (Join-Path 'build/app' $file)).Hash) { throw "Checksum mismatch $file" }
    }
    Write-Output 'OK   installer files and self-contained .NET'
    $p = Start-Process -FilePath $exe -ArgumentList ('"' + (Resolve-Path checks/Demo.otoloom).Path + '"') -WorkingDirectory $dest -WindowStyle Hidden -PassThru
    if (!($p.WaitForInputIdle(15000))) { throw "Startup timed out" }
    Start-Sleep -Milliseconds 1500
    $p.Refresh()
    if ($p.HasExited -or !$p.Responding) { throw 'Startup failed' }
    Write-Output "OK   installed application launched and responding $($p.MainWindowTitle)"
    if (!$p.CloseMainWindow() -or !$p.WaitForExit(5000)) { Stop-Process -InputObject $p -Force; $p.WaitForExit() }
} finally {
    $u = Start-Process -FilePath $uninstaller -ArgumentList '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART' -WindowStyle Hidden -Wait -PassThru
    if ($u.ExitCode -ne 0 -or (Test-Path -LiteralPath $exe)) { throw "Uninstall failed $($u.ExitCode)" }
    Write-Output 'OK   uninstall'
}
