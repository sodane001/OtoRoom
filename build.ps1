param([string]$Compiler = "$env:ProgramFiles\Inno Setup 7\ISCC.exe")
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
function Confirm-BuildStep {
    if ($LASTEXITCODE -ne 0) { throw "コマンドが終了コード $LASTEXITCODE を返しました。" }
}
foreach ($script in Get-ChildItem -LiteralPath 'tests','native' -File -Filter '*.ps1') {
    $errors = $null
    [void][System.Management.Automation.Language.Parser]::ParseFile($script.FullName,[ref]$null,[ref]$errors)
    if ($errors) { throw ($script.Name + ' ' + ($errors.Message -join ' ')) }
}
dotnet run --project tests -c Release -- samples
Confirm-BuildStep
foreach ($suite in 'extended','mcp','vocaloid7','utau','voice8','dock'){
    dotnet run --project tests -c Release --no-build -- $suite
    Confirm-BuildStep
}
dotnet publish src/OtoRoom.csproj -c Release -r win-x64 --self-contained true -o build/OtoRoom -p:DebugType=None
Confirm-BuildStep
$framework = (Get-Content build/OtoRoom/OtoRoom.runtimeconfig.json -Raw | ConvertFrom-Json).runtimeOptions.includedFrameworks
$repo = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { "$HOME\.nuget\packages" }
$core = "$repo\microsoft.netcore.app.runtime.win-x64\$(($framework | Where-Object name -eq 'Microsoft.NETCore.App').version)"
$desktop = "$repo\microsoft.windowsdesktop.app.runtime.win-x64\$(($framework | Where-Object name -eq 'Microsoft.WindowsDesktop.App').version)"
New-Item -ItemType Directory -Path build/OtoRoom/licenses -Force | Out-Null
Copy-Item -LiteralPath "$core\LICENSE.TXT" -Destination build/OtoRoom/licenses/NET.txt
Copy-Item -LiteralPath "$core\THIRD-PARTY-NOTICES.TXT" -Destination build/OtoRoom/licenses/
Copy-Item -LiteralPath "$desktop\LICENSE" -Destination build/OtoRoom/licenses/WindowsDesktop.txt
Copy-Item -LiteralPath installer/NAudio.txt,installer/NLayer.txt,installer/Bravura.txt -Destination build/OtoRoom/licenses/
Copy-Item -LiteralPath vendor/pluginterfaces/LICENSE.txt -Destination build/OtoRoom/licenses/VST3.txt
Copy-Item -LiteralPath vendor/World/LICENSE.txt -Destination build/OtoRoom/licenses/World.txt
$exampleDir = 'build/OtoRoom/VST サンプル'
New-Item -ItemType Directory -Path $exampleDir -Force | Out-Null
foreach ($name in 'RoomTrim','RoomKeys'){
    $bundle = Join-Path $exampleDir "$name.vst3/Contents/x86_64-win"
    New-Item -ItemType Directory -Path $bundle -Force | Out-Null
    Copy-Item -LiteralPath "build/native/$name.vst3" -Destination $bundle
}
Copy-Item -LiteralPath build/native/RoomDrive.dll,build/OtoRoom/licenses/VST3.txt -Destination $exampleDir
Copy-Item -LiteralPath 'native/Examples.txt' -Destination (Join-Path $exampleDir '使い方.txt')
$vocalDir = 'build/OtoRoom/VOCALOID7 サンプル'
New-Item -ItemType Directory -Path $vocalDir -Force | Out-Null
Copy-Item -LiteralPath 'checks/ひかりのつぶ - 伴奏.otoroom' -Destination $vocalDir
Copy-Item -LiteralPath 'checks/ひかりのつぶ - Vocal.mid' -Destination (Join-Path $vocalDir 'ひかりのつぶ.mid')
Copy-Item -LiteralPath 'assets/Vocaloid7Sample.txt' -Destination (Join-Path $vocalDir '使い方.txt')
Copy-Item -LiteralPath README.md -Destination build/OtoRoom/
& $Compiler /Q installer\OtoRoom.iss
Confirm-BuildStep
$version = (Get-Item build/OtoRoom/OtoRoom.exe).VersionInfo.ProductVersion
$samples = "OtoRoom-$version-Samples.zip"
$names = Get-Content -LiteralPath 'checks/Samples/全音色を再生.m3u8' | Where-Object { $_.EndsWith('.wav') }
$files = @('checks/Samples/全音色を再生.m3u8','checks/Samples/音色一覧.txt') + @($names | ForEach-Object {Join-Path 'checks/Samples' $_})
Compress-Archive -LiteralPath $files -DestinationPath "dist/$samples" -Force
$examples = "OtoRoom-$version-VST-Examples.zip"
$files = @('RoomTrim.vst3','RoomKeys.vst3','RoomDrive.dll','使い方.txt','VST3.txt') | ForEach-Object {Join-Path $exampleDir $_}
Compress-Archive -LiteralPath $files -DestinationPath "dist/$examples" -Force
$vocal = "OtoRoom-$version-VOCALOID7-Demo.zip"
$files = @('ひかりのつぶ - 伴奏.otoroom','ひかりのつぶ.mid','使い方.txt') | ForEach-Object {Join-Path $vocalDir $_}
Compress-Archive -LiteralPath $files -DestinationPath "dist/$vocal" -Force
$source = "OtoRoom-$version-Source.zip"
$zipPath = Join-Path $PSScriptRoot "dist/$source"
$inputs = @(Get-Item -LiteralPath '.gitignore','README.md','build.ps1' -Force)
$inputs += @(Get-ChildItem -LiteralPath 'assets','installer','native','src','tests','tests/fixtures' -File)
$inputs += @(Get-ChildItem -LiteralPath vendor/pluginterfaces,vendor/World -Recurse -File)
$handle = [System.IO.File]::Create($zipPath)
try {
    $archive = [System.IO.Compression.ZipArchive]::new($handle,[System.IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($inputFile in $inputs | Sort-Object FullName) {
            $relative = [System.IO.Path]::GetRelativePath($PSScriptRoot,$inputFile.FullName).Replace('\','/')
            [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive,$inputFile.FullName,$relative)
        }
    } finally { $archive.Dispose() }
} finally { $handle.Dispose() }
$demo = "OtoRoom-$version-ひかりのつぶ.otoroom"
Copy-Item -LiteralPath 'checks/ひかりのつぶ.otoroom' -Destination "dist/$demo"
$packages = @("OtoRoom-$version-Setup-x64.exe",$samples,$examples,$source,$demo,$vocal)
foreach ($file in $packages) {
    $hash = (Get-FileHash -LiteralPath "dist/$file" -Algorithm SHA256).Hash
    "$hash  $file" | Set-Content -LiteralPath "dist/$file.sha256" -Encoding utf8NoBOM
    Write-Output "dist/$file  $hash"
}
