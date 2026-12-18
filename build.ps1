param([string]$Compiler = "$env:ProgramFiles\Inno Setup 7\ISCC.exe")
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
function Confirm-BuildStep {
    if ($LASTEXITCODE -ne 0) { throw "コマンドが終了コード $LASTEXITCODE を返しました。" }
}
dotnet run --project tests -c Release -- samples
Confirm-BuildStep
dotnet publish src/OtoLoom.csproj -c Release -r win-x64 --self-contained true -o build/app -p:DebugType=None
Confirm-BuildStep
$framework = (Get-Content build/app/OtoLoom.runtimeconfig.json -Raw | ConvertFrom-Json).runtimeOptions.includedFrameworks
$repo = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { "$HOME\.nuget\packages" }
$core = "$repo\microsoft.netcore.app.runtime.win-x64\$(($framework | Where-Object name -eq 'Microsoft.NETCore.App').version)"
$desktop = "$repo\microsoft.windowsdesktop.app.runtime.win-x64\$(($framework | Where-Object name -eq 'Microsoft.WindowsDesktop.App').version)"
New-Item -ItemType Directory -Path build/app/licenses -Force | Out-Null
Copy-Item -LiteralPath "$core\LICENSE.TXT" -Destination build/app/licenses/NET.txt
Copy-Item -LiteralPath "$core\THIRD-PARTY-NOTICES.TXT" -Destination build/app/licenses/
Copy-Item -LiteralPath "$desktop\LICENSE" -Destination build/app/licenses/WindowsDesktop.txt
Copy-Item -LiteralPath installer/NAudio.txt,installer/NLayer.txt,installer/Bravura.txt -Destination build/app/licenses/
Copy-Item -LiteralPath README.md -Destination build/app/
& $Compiler /Q installer\OtoLoom.iss
Confirm-BuildStep
$version = (Get-Item build/app/OtoLoom.exe).VersionInfo.ProductVersion
$samples = "OtoLoom-$version-Samples.zip"
$names = Get-Content -LiteralPath 'checks/Samples/全音色を再生.m3u8' | Where-Object { $_.EndsWith('.wav') }
$files = @('checks/Samples/全音色を再生.m3u8','checks/Samples/音色一覧.txt') + @($names | ForEach-Object {Join-Path 'checks/Samples' $_})
Compress-Archive -LiteralPath $files -DestinationPath "dist/$samples" -Force
foreach ($file in "OtoLoom-$version-Setup-x64.exe",$samples) {
    $hash = (Get-FileHash -LiteralPath "dist/$file" -Algorithm SHA256).Hash
    "$hash  $file" | Set-Content -LiteralPath "dist/$file.sha256" -Encoding ascii
    Write-Output "dist/$file  $hash"
}

