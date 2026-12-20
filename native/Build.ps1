param([switch]$Examples)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$vswhere=Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\Installer\vswhere.exe'
$vs=& $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if(!$vs){throw 'Visual Studio x64 C++ build tools are required.'}
$vc=(Get-ChildItem -LiteralPath (Join-Path $vs 'VC\Tools\MSVC') -Directory | Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1).FullName
$sdk=(Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows Kits\Installed Roots').KitsRoot10
$kit=(Get-ChildItem -LiteralPath (Join-Path $sdk 'Include') -Directory | Where-Object {Test-Path (Join-Path $_.FullName 'um\Windows.h')} | Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1).Name
$cl=Join-Path $vc 'bin\Hostx64\x64\cl.exe'
$includes=@("/I$root\vendor","/I$vc\include","/I$sdk\Include\$kit\um","/I$sdk\Include\$kit\shared","/I$sdk\Include\$kit\ucrt","/I$sdk\Include\$kit\winrt")
$lib=@("/LIBPATH:$vc\lib\x64","/LIBPATH:$sdk\Lib\$kit\um\x64","/LIBPATH:$sdk\Lib\$kit\ucrt\x64",'kernel32.lib','user32.lib','gdi32.lib','shell32.lib','ole32.lib','uuid.lib','/DYNAMICBASE','/NXCOMPAT','/HIGHENTROPYVA')
$flags=@('/nologo','/O2','/MT','/std:c++20','/EHsc','/utf-8','/permissive-','/DUNICODE','/D_UNICODE','/DWIN32_LEAN_AND_MEAN','/DNOMINMAX','/DNDEBUG','/W3')
$dest=Join-Path $root 'build\native'
New-Item -ItemType Directory -Path $dest -Force | Out-Null
Push-Location -LiteralPath $dest
try {
    if(!$Examples) {
        & $cl @flags @includes "$PSScriptRoot\Host.cpp" "$PSScriptRoot\Legacy.cpp" "$PSScriptRoot\Modern.cpp" /FeOtoRoom.VstHost.exe /link /SUBSYSTEM:WINDOWS @lib
        if($LASTEXITCODE -ne 0){throw 'VST host build failed'}
        & $cl @flags @includes "$PSScriptRoot\Video.cpp" "$PSScriptRoot\VideoRead.cpp" /FeOtoRoom.Video.exe /link mfplat.lib mfreadwrite.lib mfuuid.lib mf.lib @lib
        if($LASTEXITCODE -ne 0){throw 'Video encoder build failed'}
        $world=Join-Path $root 'vendor\World\src'
        $sources=@(Get-ChildItem -LiteralPath $world -File -Filter '*.cpp' | Sort-Object Name | ForEach-Object FullName)
        & $cl @flags @includes "/I$world" /LD "$PSScriptRoot\Voice.cpp" @sources /FeOtoRoom.Voice.dll /link @lib
        if($LASTEXITCODE -ne 0){throw 'Singing voice library build failed'}
    } else {
        & $cl @flags @includes /LD "$root\tests\ClockInstrument.cpp" "/FeClockInstrument.vst3" /link @lib
        if($LASTEXITCODE -ne 0){throw 'Failed to build test clock'}
        & $cl @flags @includes /LD /DSEQUENCE_TEST "$root\tests\ClockInstrument.cpp" "/FeSequenceInstrument.vst3" /link @lib
        if($LASTEXITCODE -ne 0){throw 'Failed to build test sequencer'}
        foreach($sample in 'RoomTrim','RoomDrive','RoomKeys'){
            $ext=if($sample -ne 'RoomDrive'){'vst3'}else{'dll'}
            & $cl @flags @includes /LD "$PSScriptRoot\$sample.cpp" "/Fe$sample.$ext" /link @lib
            if($LASTEXITCODE -ne 0){throw "Failed to build $sample"}
        }
    }
}finally{Pop-Location}
