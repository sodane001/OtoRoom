param([switch] $Upgrade)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
$version = (Get-Item -LiteralPath 'build/app/OtoLoom.exe').VersionInfo.ProductVersion
$setup = (Resolve-Path -LiteralPath "dist/OtoLoom-$version-Setup-x64.exe").Path
$samples = (Resolve-Path -LiteralPath "dist/OtoLoom-$version-Samples.zip").Path
function Confirm-OtoLoomPackage([string] $path) {
    $expected = (Get-Content -LiteralPath "$path.sha256" -Raw).Trim().Split(' ')[0]
    if ($expected -ne (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash) { throw "Invalid package hash $path" }
}
Confirm-OtoLoomPackage $setup
Confirm-OtoLoomPackage $samples
Write-Output "OK   $version installer and sample archive checksums"
$zip = [System.IO.Compression.ZipFile]::OpenRead($samples)
try {
    $names = @(Get-Content -LiteralPath 'checks/Samples/全音色を再生.m3u8' | Where-Object { $_.EndsWith('.wav') })
    if ($names.Count -lt 80 -or $zip.Entries.Count -ne $names.Count + 2) { throw 'Sample count mismatch' }
    $hashes = @{}
    foreach ($file in @('全音色を再生.m3u8','音色一覧.txt') + $names) {
        $entry = $zip.GetEntry($file)
        if ($null -eq $entry) { throw "Missing $file" }
        $stream = $entry.Open()
        try { $hash = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash } finally { $stream.Dispose() }
        if ($hashes.ContainsKey($hash) -or $hash -ne (Get-FileHash -LiteralPath (Join-Path 'checks/Samples' $file)).Hash) { throw "Duplicate or corrupted file $file" }
        $hashes[$hash] = $file
        if ($file.EndsWith('.wav') -and $entry.Length -ne 44100 * 4 * 2.5 + 46) { throw "WAV length $file" }
    }
    Write-Output "OK   $($names.Count) individually verified, unique stereo WAV samples and matching playlist"
} finally { $zip.Dispose() }
if (!$Upgrade) { return }
$previous = (Resolve-Path -LiteralPath "dist/OtoLoom-0.0.1-Setup-x64.exe").Path
Confirm-OtoLoomPackage $previous
$dest = Join-Path (Resolve-Path -LiteralPath 'checks').Path ("Upgrade-" + [Guid]::NewGuid().ToString('N'))
function Install-OtoLoomTestBuild([string] $path, [string] $expected) {
    $arguments = @('/OtoLoomSmoke=1','/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART','/NOCANCEL',('/DIR="' + $dest + '"'))
    $proc = Start-Process -FilePath $path -ArgumentList $arguments -WindowStyle Hidden -Wait -PassThru
    if ($proc.ExitCode -ne 0 -or (Get-Item -LiteralPath (Join-Path $dest 'OtoLoom.exe')).VersionInfo.ProductVersion -ne $expected) {
        throw "Installation of $expected failed"
    }
}
$uninstaller = Join-Path $dest 'unins000.exe'
try {
    Install-OtoLoomTestBuild $previous '0.0.1'
    Install-OtoLoomTestBuild $setup $version
    foreach ($file in @('OtoLoom.exe','OtoLoom.dll','Fonts\Bravura.otf','licenses\Bravura.txt','README.md')) {
        if ((Get-FileHash -LiteralPath (Join-Path $dest $file)).Hash -ne (Get-FileHash -LiteralPath (Join-Path 'build/app' $file)).Hash) { throw "Upgrade did not replace $file" }
    }
    Write-Output "OK   isolated upgrade from 0.0.1 to $version"
} finally {
    if (Test-Path -LiteralPath $uninstaller) {
        $uninstall = Start-Process -FilePath $uninstaller -ArgumentList '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART' -WindowStyle Hidden -Wait -PassThru
        if ($uninstall.ExitCode -ne 0 -or (Test-Path -LiteralPath (Join-Path $dest 'OtoLoom.exe'))) { throw 'Upgrade cleanup failed' }
        Write-Output 'OK   isolated upgrade uninstall'
    }
}
