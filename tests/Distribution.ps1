param([switch] $Upgrade,[switch] $Rebuild)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
$version = (Get-Item -LiteralPath 'build/OtoRoom/OtoRoom.exe').VersionInfo.ProductVersion
$setup = (Resolve-Path -LiteralPath "dist/OtoRoom-$version-Setup-x64.exe").Path
$examples = (Resolve-Path -LiteralPath "dist/OtoRoom-$version-VST-Examples.zip").Path
$source = (Resolve-Path -LiteralPath "dist/OtoRoom-$version-Source.zip").Path
$plugins = (Resolve-Path -LiteralPath "dist/OtoRoom-$version-Plugins.zip").Path
$samples = (Resolve-Path -LiteralPath "dist/OtoRoom-$version-Samples.zip").Path
function Confirm-OtoRoomPackage([string] $path) {
    $expected = (Get-Content -LiteralPath "$path.sha256" -Raw).Trim().Split(' ')[0]
    if ($expected -ne (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash) { throw "Invalid package hash $path" }
}
Confirm-OtoRoomPackage $setup
Confirm-OtoRoomPackage $samples
Confirm-OtoRoomPackage $examples
Confirm-OtoRoomPackage $source
Confirm-OtoRoomPackage $plugins
$kit = [System.IO.Compression.ZipFile]::OpenRead($plugins)
$archive = [System.IO.Compression.ZipFile]::OpenRead($source)
try {
    foreach ($package in $kit,$archive) {
        if ($package.Entries.FullName -match '(^|/)(Credentials/|mcp-project\.key$|.*\.dpapi$)') {
            throw 'Private user data found in a distribution archive'
        }
    }
    if (Get-ChildItem -LiteralPath 'build/OtoRoom' -Recurse -File -Force | Where-Object { $_.Name -like '*.dpapi' -or $_.Name -eq 'mcp-project.key' }) {
        throw 'Private user data found in installer payload'
    }
    Write-Output 'OK   no saved API or MCP credentials in payload and source'
    $files = 'plugins/README.md','plugins/FirstStep.otoroomp','plugins/GlassGarden.otoroomp','plugins/Catalog.md','plugins/otoroomp.schema.json','output/pdf/OtoRoom-Plugin-Guide.pdf'
    if ($kit.Entries.Count -ne ($files.Count+2)) {throw 'Unexpected .otoroomp kit entries'}
    foreach ($song in 'GlassGarden.otoroom','GlassGarden.wav') {
        $local = (Resolve-Path -LiteralPath "dist/OtoRoom-$version-$song").Path
        Confirm-OtoRoomPackage $local
        $stream = $kit.GetEntry($song).Open()
        try { $digest = (Get-FileHash -InputStream $stream).Hash } finally { $stream.Dispose() }
        if ($digest -ne (Get-FileHash -LiteralPath $local).Hash -or $digest -ne (Get-FileHash -LiteralPath "checks/Studio018/$song").Hash) {
            throw "Glass Garden demo mismatch $song"
        }
    }
    foreach ($file in $files) {
        $expected = (Get-FileHash -LiteralPath $file).Hash
        if ((Get-FileHash -LiteralPath (Join-Path 'build/OtoRoom' $file)).Hash -ne $expected) {throw "App plugin file mismatch $file"}
        foreach ($zip in $archive,$kit) {
            $stream = $zip.GetEntry($file).Open()
            try { $digest = (Get-FileHash -InputStream $stream).Hash } finally { $stream.Dispose() }
            if ($digest -ne $expected) { throw "Plugin kit mismatch $file" }
        }
    }
    Write-Output 'OK   .otoroomp examples, specification, schema and PDF in plugin kit, source and application'
    foreach ($name in 'README.md','TERMS.md') {
        $entry = $archive.GetEntry($name)
        if (!$entry) { throw "Missing $name in the source archive" }
        $stream = $entry.Open()
        try { $digest = (Get-FileHash -InputStream $stream).Hash } finally { $stream.Dispose() }
        if ($digest -ne (Get-FileHash -LiteralPath $name).Hash -or
            $digest -ne (Get-FileHash -LiteralPath (Join-Path 'build/OtoRoom' $name)).Hash) {
            throw "Document differs between source, archive and installer payload: $name"
        }
    }
    Write-Output "OK   documentation and terms in app and source archive"
} finally { $archive.Dispose(); $kit.Dispose() }
foreach ($file in '図解ガイド.html','リリースノート.md') {
    $path=(Resolve-Path -LiteralPath "dist/OtoRoom-$version-$file").Path
    Confirm-OtoRoomPackage $path
    if ((Get-FileHash -LiteralPath $path).Hash -ne (Get-FileHash -LiteralPath "build/OtoRoom/$file").Hash) { throw "Installed document differs from standalone document $file" }
}
$guide=Get-Content -Raw -LiteralPath 'build/OtoRoom/図解ガイド.html'
if ($guide.Contains('{{') -or $guide -match 'src="(?!data:image/png;base64,)' -or
        ([regex]::Matches($guide,'data:image/png;base64,').Count -ne 37) -or
        ([regex]::Matches($guide,'data-area=').Count -ne 108) -or
        -not $guide.Contains('id="PitchRoll"') -or -not $guide.Contains('id="HumDialog"') -or
        -not $guide.Contains('id="AutoTuning"') -or -not $guide.Contains('id="ToVocaloid"') -or
        -not $guide.Contains('id="VocaloidPiano"') -or -not $guide.Contains('id="VocaloidTuning"') -or
        -not $guide.Contains('id="PluginManager"') -or -not $guide.Contains('id="OrganizerGuide"') -or
        -not $guide.Contains('id="AiSetup"') -or -not $guide.Contains('暗号化して保存') -or
        -not $guide.Contains('公開 YouTube') -or -not $guide.Contains('＋ 添付') -or
        -not $guide.Contains("OtoRoom $version")) { throw 'Invalid chapter images or annotations in offline guide' }
Write-Output "OK   $version documentation with 36 embedded screens and 108 controls"
if ((Test-Path -LiteralPath "dist/OtoRoom-$version-ひかりのつぶ.otoroom") -or (Test-Path -LiteralPath "dist/OtoRoom-$version-VOCALOID7-Demo.zip")) {throw "Unexpected demo package"}
if($Rebuild) {
    $fresh = Join-Path (Resolve-Path 'build').Path "SourceCheck-$version"
    if(Test-Path -LiteralPath $fresh) { $fresh = "$fresh-" + [Guid]::NewGuid().ToString('N') }
    [System.IO.Compression.ZipFile]::ExtractToDirectory($source,$fresh)
    Push-Location -LiteralPath $fresh
    try {
        dotnet run --project tests -c Release -- vst
        if ($LASTEXITCODE -ne 0) {throw 'Rebuilding the source archive failed'}
        foreach ($suite in 'extended','mcp','vocaloid7','utau','voice8','project9','roll11','tune11','synth12','studio13','studio14','studio16','studio17','studio18','studio22','dock'){
            dotnet run --project tests -c Release --no-build -- $suite
            if ($LASTEXITCODE -ne 0) {throw "Source archive test failed ($suite)"}
        }
        & '.\installer\WriteGuide.ps1'
        if (-not (Test-Path -LiteralPath 'build/OtoRoom/図解ガイド.html')) {throw 'Could not rebuild offline guide'}
        Write-Output "OK   clean source rebuild and isolated VST tests ($fresh)"
    } finally { Pop-Location }
}
$plugins = [System.IO.Compression.ZipFile]::OpenRead($examples)
try {
    foreach ($name in 'RoomDrive.dll','RoomKeys.vst3/Contents/x86_64-win/RoomKeys.vst3','RoomTrim.vst3/Contents/x86_64-win/RoomTrim.vst3','使い方.txt','VST3.txt') {
        $stream = $plugins.GetEntry($name).Open()
        try { $hash = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash } finally { $stream.Dispose() }
        if ($hash -ne (Get-FileHash -LiteralPath (Join-Path 'build/OtoRoom/VST サンプル' $name)).Hash) { throw "Invalid VST example $name" }
    }
    Write-Output 'OK   checked example instrument, effects, usage notes and license'
} finally { $plugins.Dispose() }
Write-Output "OK   $version installer and sample archive checksums"
$zip = [System.IO.Compression.ZipFile]::OpenRead($samples)
try {
    $names = @(Get-Content -LiteralPath 'checks/Samples/全音色を再生.m3u8' | Where-Object { $_.EndsWith('.wav') })
    if ($names.Count -ne 400 -or $zip.Entries.Count -ne $names.Count + 6) { throw 'Sample count mismatch' }
    $added = @(Get-Content -LiteralPath 'checks/Samples/0.0.16 新楽器を再生.m3u8' | Where-Object { $_.EndsWith('.wav') })
    if ($added.Count -ne 84 -or ($added -join '|') -ne ($names[268..351] -join '|')) { throw 'New instrument playlist mismatch' }
    $session = @(Get-Content -LiteralPath 'checks/Samples/0.0.17 新楽器を再生.m3u8' | Where-Object { $_.EndsWith('.wav') })
    if ($session.Count -ne 48 -or ($session -join '|') -ne ($names[352..399] -join '|')) { throw 'Session instrument playlist mismatch' }
    $synths = @(Get-Content -LiteralPath 'checks/Samples/追加シンセを再生.m3u8' | Where-Object { $_.EndsWith('.wav') })
    if ($synths.Count -ne 56 -or ($synths -join '|') -ne ($names[200..255] -join '|')) { throw 'Added synth playlist mismatch' }
    $drums = @(Get-Content -LiteralPath 'checks/Samples/ドラムを再生.m3u8' | Where-Object { $_.EndsWith('.wav') })
    if ($drums.Count -ne 26 -or ($drums[14..25] -join '|') -ne ($names[256..267] -join '|')) { throw 'Drum playlist mismatch' }
    $hashes = @{}
    foreach ($file in @('全音色を再生.m3u8','追加シンセを再生.m3u8','ドラムを再生.m3u8','0.0.16 新楽器を再生.m3u8','0.0.17 新楽器を再生.m3u8','音色一覧.txt') + $names) {
        $entry = $zip.GetEntry($file)
        if ($null -eq $entry) { throw "Missing $file" }
        $stream = $entry.Open()
        try { $hash = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash } finally { $stream.Dispose() }
        if ($hashes.ContainsKey($hash) -or $hash -ne (Get-FileHash -LiteralPath (Join-Path 'checks/Samples' $file)).Hash) { throw "Duplicate or corrupted file $file" }
        $hashes[$hash] = $file
        if ($file.EndsWith('.wav') -and $entry.Length -ne 44100 * 4 * 2.5 + 46) { throw "WAV length $file" }
    }
    Write-Output "OK   $($names.Count) individually verified, unique stereo WAV samples and matching full, drum and synth playlists"
} finally { $zip.Dispose() }
if (!$Upgrade) { return }
$previous = (Resolve-Path -LiteralPath "dist/OtoLoom-0.0.2-Setup-x64.exe").Path
Confirm-OtoRoomPackage $previous
$last = (Resolve-Path -LiteralPath "dist/OtoRoom-0.0.3-Setup-x64.exe").Path
Confirm-OtoRoomPackage $last
$fourth = (Resolve-Path -LiteralPath "dist/OtoRoom-0.0.4-Setup-x64.exe").Path
Confirm-OtoRoomPackage $fourth
$fifth = (Resolve-Path -LiteralPath "dist/OtoRoom-0.0.5-Setup-x64.exe").Path
Confirm-OtoRoomPackage $fifth
$sixth = (Resolve-Path -LiteralPath "dist/OtoRoom-0.0.6-Setup-x64.exe").Path
Confirm-OtoRoomPackage $sixth
$seventh = (Resolve-Path -LiteralPath "dist/OtoRoom-0.0.7-Setup-x64.exe").Path
Confirm-OtoRoomPackage $seventh
$eighth = (Resolve-Path -LiteralPath "dist/OtoRoom-0.0.8-Setup-x64.exe").Path
Confirm-OtoRoomPackage $eighth
$ninth = (Resolve-Path -LiteralPath "dist/OtoRoom-0.0.9-Setup-x64.exe").Path
Confirm-OtoRoomPackage $ninth
$tenth = (Resolve-Path -LiteralPath "dist/OtoRoom-0.0.10-Setup-x64.exe").Path
Confirm-OtoRoomPackage $tenth
$eleventh = (Resolve-Path -LiteralPath "dist/OtoRoom-0.0.11-Setup-x64.exe").Path
Confirm-OtoRoomPackage $eleventh
$twelfth = (Resolve-Path -LiteralPath "dist/OtoRoom-0.0.12-Setup-x64.exe").Path
Confirm-OtoRoomPackage $twelfth
$thirteenth = (Resolve-Path -LiteralPath "dist/OtoRoom-0.0.13-Setup-x64.exe").Path
Confirm-OtoRoomPackage $thirteenth
$dest = Join-Path (Resolve-Path -LiteralPath 'checks').Path ("Upgrade-" + [Guid]::NewGuid().ToString('N'))
function Install-OtoRoomTestBuild([string] $path, [string] $expected) {
    $brand = if ($path -eq $previous) {'OtoLoom'} else {'OtoRoom'}
    $arguments = @(('/'+$brand+'Smoke=1'),'/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART','/NOCANCEL',('/DIR="' + $dest + '"'))
    $proc = Start-Process -FilePath $path -ArgumentList $arguments -WindowStyle Hidden -Wait -PassThru
    if ($proc.ExitCode -ne 0 -or (Get-Item -LiteralPath (Join-Path $dest ($brand+'.exe'))).VersionInfo.ProductVersion -ne $expected) {
        throw "Installation of $expected failed"
    }
}
$uninstaller = Join-Path $dest 'unins000.exe'
try {
    Install-OtoRoomTestBuild $previous '0.0.2'
    $userSong = Join-Path $dest 'MySong.otoloom'
    Copy-Item -LiteralPath 'tests/fixtures/Legacy-0.0.2.otoloom' -Destination $userSong
    Install-OtoRoomTestBuild $last '0.0.3'
    Install-OtoRoomTestBuild $fourth '0.0.4'
    Install-OtoRoomTestBuild $fifth '0.0.5'
    Install-OtoRoomTestBuild $sixth '0.0.6'
    Install-OtoRoomTestBuild $seventh '0.0.7'
    Install-OtoRoomTestBuild $eighth '0.0.8'
    $oldDemo=Join-Path $dest 'VOCALOID7 サンプル'
    $edited=Join-Path $oldDemo 'ひかりのつぶ - 伴奏.otoroom'
    Add-Content -LiteralPath $edited -Value ' '
    $oldHash=(Get-FileHash -LiteralPath $edited).Hash
    Install-OtoRoomTestBuild $ninth '0.0.9'
    Install-OtoRoomTestBuild $tenth '0.0.10'
    Install-OtoRoomTestBuild $eleventh '0.0.11'
    Install-OtoRoomTestBuild $twelfth '0.0.12'
    Install-OtoRoomTestBuild $thirteenth '0.0.13'
    Install-OtoRoomTestBuild $setup $version
    if((Get-FileHash -LiteralPath $edited).Hash -ne $oldHash -or (Test-Path -LiteralPath (Join-Path $oldDemo 'ひかりのつぶ.mid'))){throw 'Retired sample handling'}
    Write-Output 'OK   preserved edited song and removed unmodified demo'
    if ((Get-FileHash -LiteralPath $userSong).Hash -ne (Get-FileHash -LiteralPath 'tests/fixtures/Legacy-0.0.2.otoloom').Hash) { throw 'User project unexpectedly changed' }
    Remove-Item -LiteralPath $userSong
    foreach ($file in 'OtoLoom.exe','OtoLoom.dll','OtoLoom.runtimeconfig.json','OtoLoom.deps.json'){
        if(Test-Path -LiteralPath (Join-Path $dest $file)){throw "Stale file $file"}
    }
    foreach ($file in @('OtoRoom.exe','OtoRoom.dll','OtoRoom.VstHost.exe','OtoRoom.Video.exe','OtoRoom.Voice.dll','licenses\World.txt','VST サンプル\RoomKeys.vst3\Contents\x86_64-win\RoomKeys.vst3','VST サンプル\RoomTrim.vst3\Contents\x86_64-win\RoomTrim.vst3','licenses\VST3.txt','Fonts\Bravura.otf','licenses\Bravura.txt','README.md')) {
        if ((Get-FileHash -LiteralPath (Join-Path $dest $file)).Hash -ne (Get-FileHash -LiteralPath (Join-Path 'build/OtoRoom' $file)).Hash) { throw "Upgrade did not replace $file" }
    }
    Write-Output "OK   isolated upgrade from OtoLoom 0.0.2 via OtoRoom 0.0.3 / 0.0.4 / 0.0.5 / 0.0.6 / 0.0.7 / 0.0.8 / 0.0.9 / 0.0.10 / 0.0.11 / 0.0.12 / 0.0.13 to OtoRoom $version"
} finally {
    if (Test-Path -LiteralPath $uninstaller) {
        $uninstall = Start-Process -FilePath $uninstaller -ArgumentList '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART' -WindowStyle Hidden -Wait -PassThru
        if ($uninstall.ExitCode -ne 0 -or (Test-Path -LiteralPath (Join-Path $dest 'OtoRoom.exe'))) { throw 'Upgrade cleanup failed' }
        Write-Output 'OK   isolated upgrade uninstall'
    }
}
