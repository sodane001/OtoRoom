# Optional CV test. Creates temporary kana with an installed offline Japanese
# speech synthesizer. Its output stays in checks and is never packaged.
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
Add-Type -AssemblyName System.Speech
$engine = [System.Speech.Synthesis.SpeechSynthesizer]::new()
$dir = Join-Path (Resolve-Path checks).Path ('CV-'+[Guid]::NewGuid().ToString('N'))
try {
    $voice = $engine.GetInstalledVoices() | Where-Object { $_.Enabled -and $_.VoiceInfo.Culture.Name -eq 'ja-JP'} | Select-Object -First 1
    if (!$voice) {throw 'An installed Japanese voice is required for this optional test.'}
    $engine.SelectVoice($voice.VoiceInfo.Name)
    $engine.Rate = -2
    $fmt = [System.Speech.AudioFormat.SpeechAudioFormatInfo]::new(44100,[System.Speech.AudioFormat.AudioBitsPerSample]::Sixteen,[System.Speech.AudioFormat.AudioChannel]::Mono)
    New-Item -ItemType Directory -Path $dir | Out-Null
    $ali = foreach ($char in 'ひかりのつぶをつないだらちいさなうたがそらにまうきみのまどまでかぜにのせあしたのいろをとどけよう'.ToCharArray() | Sort-Object -Unique){
        $name = (Join-Path $dir "$char.wav")
        $engine.SetOutputToWaveFile($name,$fmt)
        $engine.Speak([string]$char)
        $engine.SetOutputToNull()
        $pcm = [System.IO.File]::ReadAllBytes($name)
        $first=46
        $last=$pcm.Length-2
        while($first -lt $last -and [Math]::Abs([int][BitConverter]::ToInt16($pcm,$first)) -lt 330){ $first+=2 }
        while($last -gt $first -and [Math]::Abs([int][BitConverter]::ToInt16($pcm,$last)) -lt 330){ $last-=2 }
        $offset=[Math]::Max(0,[int](($first-46)/88.2)-8)
        $size=[Math]::Max(70,[int](($last-$first)/88.2)+20)
        "$char.wav=$char,$offset,92,-$size,52,15"
    }
    $ali | Set-Content -LiteralPath (Join-Path $dir 'oto.ini') -Encoding utf8NoBOM
    'name=日本語 CV サンプル検証' | Set-Content -LiteralPath (Join-Path $dir 'character.txt') -Encoding utf8NoBOM
} finally { $engine.Dispose() }
dotnet run --project tests -c Release -- bank "$dir" pressure
if($LASTEXITCODE -ne 0){throw 'Japanese CV test failed'}
