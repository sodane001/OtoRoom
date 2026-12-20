param([string]$App = 'build/OtoRoom/OtoRoom.exe',[string]$PrivateClasses='')
# Start only copies built for this test. Scope every dialog action to the
# exact child process and reject unexpected titles or non-dialog windows.
$ErrorActionPreference='Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location -LiteralPath $root
$exe = (Resolve-Path -LiteralPath $App).Path
if (-not ($exe.StartsWith("$root\build\",[StringComparison]::OrdinalIgnoreCase) -or
          $exe.StartsWith("$root\checks\",[StringComparison]::OrdinalIgnoreCase)) -or
    (Split-Path -Leaf $exe) -ne 'OtoRoom.exe') { throw 'Use an isolated test build only' }
$dest = Split-Path -Parent $exe
$dir = Join-Path $root ('checks\Plugin Open-' + [guid]::NewGuid().ToString('N'))
[void](New-Item -ItemType Directory -Path $dir)
$profilePath = Join-Path $dir '設定'
$basic = Join-Path $dir '最初の 作例.otoroomp'
$garden = Join-Path $dir '硝子の 演奏室.OTOROOMP'
$bad = Join-Path $dir '不正な 例.otoroomp'
$testSong = Join-Path $dir '編集中の曲.otoroom'
$otherSong = Join-Path $dir '別の曲.otoroom'
Copy-Item -LiteralPath (Join-Path $dest 'plugins\FirstStep.otoroomp') -Destination $basic
Copy-Item -LiteralPath (Join-Path $dest 'plugins\GlassGarden.otoroomp') -Destination $garden
'{"formatVersion":999}' | Set-Content -LiteralPath $bad -Encoding utf8NoBOM
$installed = Join-Path $profilePath 'Plugins\pack.example.first-step.otoroomp'
$added = Join-Path $profilePath 'Plugins\pack.example.glass-garden.otoroomp'

if (-not ('OtoRoomShellCheck' -as [type])) {
Add-Type -TypeDefinition @'
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
public static class OtoRoomShellCheck {
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct Exec {
        public int Size,Mask;
        public IntPtr Window;
        public string Verb,File,Parameters,Directory;
        public int Show;
        public IntPtr Instance,IdList,ClassName,ClassKey;
        public int Hotkey;
        public IntPtr Monitor,ProcessHandle;
    }
    [DllImport("shell32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern bool ShellExecuteEx(ref Exec info);
    [DllImport("kernel32.dll")]
    static extern uint GetProcessId(IntPtr handle);
    [DllImport("kernel32.dll")]
    static extern bool CloseHandle(IntPtr handle);
    public static Process Open(string file,string dir,IntPtr key) {
        // CLASSKEY selects the fixture's ProgID directly, without changing HKCR.
        const int ClassKey=3,NoCloseProcess=0x40,NoAsync=0x100,NoUI=0x400;
        var request=new Exec{Size=Marshal.SizeOf<Exec>(),Mask=ClassKey|NoCloseProcess|NoAsync|NoUI,
            File=file,Verb="open",Directory=dir,ClassKey=key,Show=0};
        if(!ShellExecuteEx(ref request))throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        if(request.ProcessHandle==IntPtr.Zero)throw new Exception("No process for the shell open verb");
        try{return Process.GetProcessById((int)GetProcessId(request.ProcessHandle));}
        finally{CloseHandle(request.ProcessHandle);}
    }
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern int GetClassName(IntPtr hWnd,StringBuilder name,int max);
    [DllImport("user32.dll")]
    static extern IntPtr GetDlgItem(IntPtr hWnd, int item);
    [DllImport("user32.dll")]
    static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    public static void Answer(IntPtr hwnd,uint pid,int button){
        var name=new StringBuilder(64);
        GetClassName(hwnd,name,64);
        GetWindowThreadProcessId(hwnd,out var actual);
        IntPtr b=GetDlgItem(hwnd,button);
        // A Windows OK-only message box can expose its sole button as IDCANCEL.
        if(button==1 && b==IntPtr.Zero)b=GetDlgItem(hwnd,2);
        if(actual!=pid || name.ToString()!="#32770" || b==IntPtr.Zero || !PostMessage(b,0x00F5,IntPtr.Zero,IntPtr.Zero)){
            throw new InvalidOperationException($"Expected dialog in {pid}, received {name} in {actual}. Button {button} = {b}.");
        }
    }
}
'@
}
function Start-PluginFixture([string]$file,[switch]$Validate) {
    if ($PrivateClasses) {
        if ($PrivateClasses -cnotmatch '^Software\\OtoRoom-Association-Test-[a-f0-9]{32}\\Classes$' -or
            [Microsoft.Win32.Registry]::GetValue("HKEY_CURRENT_USER\$PrivateClasses\.otoroomp",'','') -cne 'OtoRoom.Plugin' -or
            [Microsoft.Win32.Registry]::GetValue("HKEY_CURRENT_USER\$PrivateClasses\OtoRoom.Plugin\shell\open\command",'','') -cne ('"'+$exe+'" "%1"')) {
            throw 'Expected the isolated OtoRoom file class'
        }
        $key=[Microsoft.Win32.Registry]::CurrentUser.OpenSubKey("$PrivateClasses\OtoRoom.Plugin")
        $previous=$env:OTOROOM_PROFILE
        try {
            $env:OTOROOM_PROFILE=$profilePath
            $child=[OtoRoomShellCheck]::Open($file,$dir,$key.Handle.DangerousGetHandle())
            if ($child.Path -ne $exe) {throw 'Unexpected shell target'}
            return $child
        } finally {
            $env:OTOROOM_PROFILE=$previous
            $key.Dispose()
        }
    }
    $arg = if ($Validate) {'--check-plugin "'+$file+'"'} else {'"'+$file+'"'}
    $options = @{}
    if ($Validate) {
        $options.RedirectStandardOutput = "$file.stdout"
        $options.RedirectStandardError = "$file.stderr"
    }
    return Start-Process -FilePath $exe -ArgumentList $arg -Environment @{ OTOROOM_PROFILE=$profilePath } -WorkingDirectory $dest -WindowStyle Hidden -PassThru @options
}
function Wait-PluginFixtureWindow([Diagnostics.Process]$process,[string]$expected) {
    $deadline = (Get-Date).AddSeconds(25)
    do {
        Start-Sleep -Milliseconds 100
        $process.Refresh()
        if ($process.HasExited) {throw "Unexpected exit $($process.ExitCode) awaiting $expected"}
        if ($process.MainWindowTitle -like $expected -and $process.Responding) {return}
    } while ((Get-Date) -lt $deadline)
    throw "Expected $expected, got $($process.MainWindowTitle)"
}
function Close-PluginFixture([Diagnostics.Process]$process) {
    if ($process -and !$process.HasExited) {
        if (!$process.CloseMainWindow() -or !$process.WaitForExit(7000)) {
            Stop-Process -InputObject $process -Force
            $process.WaitForExit()
            throw 'The isolated test instance did not close normally'
        }
    }
}
function Test-PluginOpen([string]$file,[string]$dialog,[int]$choice,[switch]$ExpectPicker) {
    $test = Start-PluginFixture $file
    try {
        Wait-PluginFixtureWindow $test $dialog
        [OtoRoomShellCheck]::Answer($test.MainWindowHandle,$test.Id,$choice)
        if ($ExpectPicker) {Wait-PluginFixtureWindow $test 'プロジェクト*OtoRoom'}
        elseif (!$test.WaitForExit(10000) -or $test.ExitCode -ne 0) {throw "Unexpected post-dialog state $dialog"}
    } finally {Close-PluginFixture $test}
}

if ($PrivateClasses) {
    Test-PluginOpen $garden 'OtoRoom*専用プラグインの登録' 6 -ExpectPicker
    if ((Get-FileHash -LiteralPath $added).Hash -ne (Get-FileHash -LiteralPath $garden).Hash) {throw 'Invalid shell registration'}
    Write-Output 'OK   Windows ShellExecuteEx open with private ProgID, Unicode paths, confirmation, verified registration and picker'
    return
}
foreach ($file in $basic,$garden,$bad) {
    $rc = if ($file -eq $bad) {1} else {0}
    $test = Start-PluginFixture $file -Validate
    try {
        if (!$test.WaitForExit(15000) -or $test.ExitCode -ne $rc) {throw "Validator result differs for $file"}
        $test.WaitForExit()
        $utf8=[Text.UTF8Encoding]::new($false,$true)
        $stdout=[IO.File]::ReadAllText("$file.stdout",$utf8)
        $stderr=[IO.File]::ReadAllText("$file.stderr",$utf8)
        if (($rc -eq 0 -and ($stdout -notlike 'OK *ウィンドウ 1*' -or $stderr)) -or
            ($rc -eq 1 -and ($stdout -or $stderr -notlike '*行目*'))) {throw "Expected readable UTF-8 diagnostic for $file"}
    } finally {Close-PluginFixture $test}
}
if (Test-Path -LiteralPath $installed) {throw 'CLI check changed plugin state'}
Write-Output 'OK   self-contained plug-in validation, UTF-8 results and errors, exit codes and path quoting'
Test-PluginOpen $bad 'OtoRoom*専用プラグイン' 1
Test-PluginOpen $basic 'OtoRoom*専用プラグインの登録' 7
if (Test-Path -LiteralPath $installed) {throw 'Cancelled installation persisted a plugin'}
Test-PluginOpen $basic 'OtoRoom*専用プラグインの登録' 6 -ExpectPicker
$before = (Get-FileHash -LiteralPath $installed).Hash
if ($before -ne (Get-FileHash -LiteralPath $basic).Hash) {throw 'Registered content differs'}
(Get-Content -Raw -LiteralPath $basic).Replace('"1.0.0"','"1.1.0"') | Set-Content -LiteralPath $basic -Encoding utf8NoBOM
Test-PluginOpen $basic 'OtoRoom*専用プラグインの更新' 7
if ((Get-FileHash -LiteralPath $installed).Hash -ne $before) {throw 'Cancelled update changed the file'}
Test-PluginOpen $basic 'OtoRoom*専用プラグインの更新' 6 -ExpectPicker
if ((Get-FileHash -LiteralPath $installed).Hash -ne (Get-FileHash -LiteralPath $basic).Hash) {throw 'Update failed'}
Write-Output 'OK   invalid, cancel, confirm, update and open project picker from shell'
Copy-Item -LiteralPath 'checks/UIAudio.otoroom' -Destination $testSong
Copy-Item -LiteralPath 'checks/UIAudio.otoroom' -Destination $otherSong
$original = (Get-FileHash -LiteralPath $testSong).Hash
$editor = Start-PluginFixture $testSong
try {
    Wait-PluginFixtureWindow $editor '*編集中の曲*OtoRoom*'
    $prior = $editor.MainWindowHandle
    $otherEditor = Start-PluginFixture $otherSong
    try {
        Wait-PluginFixtureWindow $otherEditor '*別の曲*OtoRoom*'
        Test-PluginOpen $garden 'OtoRoom*専用プラグインの登録' 6
        Start-Sleep -Milliseconds 1100
        Wait-PluginFixtureWindow $otherEditor '*別の曲*OtoRoom*'
    } finally {Close-PluginFixture $otherEditor}
    $otherLayout = Get-Content -LiteralPath (Join-Path $profilePath 'workspace.json') -Raw
    if (!$otherLayout.Contains('plugin:example.glass-garden/garden') -or (Get-FileHash -LiteralPath $otherSong).Hash -ne $original) {
        throw 'The second open editor missed the newly installed plug-in or modified its song'
    }
    Wait-PluginFixtureWindow $editor '*編集中の曲*OtoRoom*'
    if ($editor.MainWindowHandle -ne $prior -or (Get-FileHash -LiteralPath $added).Hash -ne (Get-FileHash -LiteralPath $garden).Hash) {
        throw 'Existing editor or new plugin content changed unexpectedly'
    }
} finally {Close-PluginFixture $editor}
$layout = Get-Content -LiteralPath (Join-Path $profilePath 'workspace.json') -Raw
if (!$layout.Contains('plugin:example.glass-garden/garden') -or (Get-FileHash -LiteralPath $testSong).Hash -ne $original) {
    throw 'The already-running editor did not load the new panel or modified the test song'
}
Write-Output 'OK   both editors receive the plug-in without replacing either open song'
