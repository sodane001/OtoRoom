param([string]$Output = 'build/OtoRoom/図解ガイド.html')
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$template=Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'Guide.template.html')
$version=([xml](Get-Content -Raw -LiteralPath (Join-Path $root 'src/OtoRoom.csproj'))).Project.PropertyGroup.Version
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'Expected a three-part OtoRoom version.' }
$template=$template.Replace('{{AppVersion}}',$version)
# Capture only fixed test scenes created with isolated test profiles.
# Record shows the generated input test, never an actual recording device.
$allowed='Logo','NewInstruments','Tempo','RampSettings','Scale','Progression','Backing','DrumRoll','Motion','MotionSynth','MotionPen','MotionRange','Presets','Expression','Breaths','Chorus','Humanize','Record','Master','Visualizer','LyricsFilm','ExportFilm'
$session='Pitch','VoiceProperties','Lyrics','Theme3','History','Monitor','AiSetup'
$extensions='PluginManager','OrganizerGuide'
$voice='VocaloidPiano','VocaloidTuning'
$singing='PitchRoll','HumDialog','AutoTuning','ToVocaloid'
$allowed += $session + $extensions + $voice + $singing
$seen=[Collections.Generic.HashSet[string]]::new()
$document=[regex]::Replace($template,'\{\{(\w+)\}\}',[Text.RegularExpressions.MatchEvaluator]{
    param($match)
    $name=$match.Groups[1].Value
    if($name -notin $allowed -or !$seen.Add($name)) {throw "Unknown or duplicate illustration $name"}
    $asset=if ($name -eq 'Logo') {'assets/OtoRoom.png'} elseif ($name -in $singing) {"checks/Studio022/$name.png"} elseif ($name -in $voice) {"checks/Studio021/$name.png"} elseif ($name -in $extensions) {"checks/Studio018/$name.png"} elseif ($name -in $session) {"checks/Studio017/$name.png"} else {"checks/Studio016/$name.png"}
    $bytes=[IO.File]::ReadAllBytes((Join-Path $root $asset))
    if ($bytes.Length -lt 1000 -or [BitConverter]::ToString($bytes,0,8) -ne '89-50-4E-47-0D-0A-1A-0A') { throw "Expected a PNG for $name" }
    return 'data:image/png;base64,'+[Convert]::ToBase64String($bytes)
})
if ($seen.Count -ne $allowed.Count -or $document.Contains('{{')) { throw 'Missing illustrations in the offline guide.' }
$file=[IO.Path]::GetFullPath($Output,$root)
[void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($file))
[IO.File]::WriteAllText($file,$document,[Text.UTF8Encoding]::new($false))
Write-Output "Guide  $file  $($seen.Count - 1) chapters"
