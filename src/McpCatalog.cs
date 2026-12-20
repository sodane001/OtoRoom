using System.Text.Json.Nodes;
namespace OtoRoom;

internal sealed record AiToolDefinition(string name,string description,object inputSchema,object annotations);

internal static class McpCatalog
{
    public static readonly HashSet<string> Known=[];
    public static readonly List<AiToolDefinition> Tools=[];
    static readonly Dictionary<string,Dictionary<string,string>> types=[];
    static readonly Dictionary<string,List<string>> requiredFields=[];
    public static readonly HashSet<string> ReadOnly=[];
    static McpCatalog()
    {
        void Add(string name,string desc,string fields,bool read=false)
        {
            name="otoroom_"+name;
            var props=new Dictionary<string,object>();var required=new List<string>();var kinds=new Dictionary<string,string>();
            foreach(var f in fields.Split(' ',StringSplitOptions.RemoveEmptyEntries)){
                var pair=f.Split(':');string id=pair[0].TrimEnd('!');
                if(pair[0].EndsWith('!'))required.Add(id);
                string kind=pair.Length==1?"s":pair[1];kinds[id]=kind;
                object schema=kind switch {
                    "i"=>new{type="integer"},"n"=>new{type="number"},"b"=>new{type="boolean"},
                    "a"=>new{type="array",items=new{type="integer"}},
                    "points" or "feel"=>new{type="array",minItems=1,maxItems=kind=="feel"?EmotionCurve.MaxPoints:Motion.MaxPoints,items=new{type="object",
                        properties=new{tick=new{type="integer",minimum=0,maximum=kind=="feel"?1000:Motion.Limit},value=new{type="integer"},
                            method=new{type="string",@enum=Enum.GetNames<MotionKind>().Select(n=>n.ToLowerInvariant()).ToArray()},
                            bend=new{type="integer",minimum=-100,maximum=100},count=new{type="integer",minimum=1,maximum=128}},
                        required=new[]{"tick","value"},additionalProperties=false}},
                    "steps"=>new{type="array",maxItems=1024,items=new{type="object",properties=new{root=new{type="integer",minimum=0,maximum=11},
                        chordType=new{type="integer",minimum=0,maximum=ChordSpec.Kinds.Length-1},octave=new{type="integer",minimum=0,maximum=7},
                        inversion=new{type="integer"},beats=new{type="integer",minimum=-1,maximum=32}},required=new[]{"root","chordType"},additionalProperties=false}},
                    "notes"=>new{type="array",items=new{type="object",properties=new{index=new{type="integer"},tick=new{type="integer"},length=new{type="integer"},pitch=new{type="integer"},velocity=new{type="integer"},lyric=new{type="string"},flat=new{type="boolean"},detune=new{type="integer"},slide=new{type="integer"},vibrato=new{type="integer"},vibratoStart=new{type="integer"},rateTenths=new{type="integer"},attackMs=new{type="integer"},fall=new{type="integer"},pitchPoints=new{type="array",maxItems=128,items=new{type="object",properties=new{at=new{type="integer"},cents=new{type="integer"}},required=new[]{"at","cents"},additionalProperties=false}},resetTuning=new{type="boolean"},voiceStyle=new{type="string",@enum=new[]{"inherit","natural","soft","strong","manual","whisper","emotional","sad","happy","wistful","angry"}},expression=new{type="integer",minimum=0,maximum=150},power=new{type="integer",minimum=20,maximum=150},phraseBreak=new{type="boolean"},longVowel=new{type="boolean"},clearDelivery=new{type="boolean"}},additionalProperties=false}},
                    _=>kind.Contains('|')?new{type="string",@enum=kind.Split('|')}:new{type="string"}
                };
                props[id]=schema;
            }
            types.Add(name,kinds);requiredFields.Add(name,required);Known.Add(name);if(read)ReadOnly.Add(name);
            Tools.Add(new(name,desc,new{type="object",properties=props,required,additionalProperties=false},
                new{readOnlyHint=read,openWorldHint=false,destructiveHint=!read}));
        }
        Add("state","Read live project tempo, meter, transport, zero-based layers and active selection. Use items, synth or notes for a track/item. Markers and memo refer to the song. For plug-in parameters set effect index, or omit for the instrument. Paginate with offset/count.","section:project|items|notes|effects|materials|parameters|windows|settings|selection|history|memo|markers|synth|tempo|motion|composition|mastering|visuals|pitch track:i item:i clip:i effect:i generator:b key offset:i count:i",true);
        Add("catalog","Find built-in instrument numbers, drum pitches, effect keys and raw knob ranges, registered VST plug-ins, singers, tags, command ids, zero-based chord types and arpeggio orders, and beat patterns. Filter with query.","type!:sounds|drums|effects|vst|singers|aliases|commands|presets|chords|arpeggios|beats|motion|scales|progressions|backing|harmony|mastering|visuals|shelf|layouts query offset:i count:i",true);
        Add("tempo","Change the tempo map at an absolute tick or a one-based bar number, default the playhead. BPM 30..300, meter at a bar boundary (supply both numerator and denominator). Use remove to remove tempo, meter or both except at tick 0. For ramp, supply endTick or endBar and the destination bpm. The starting speed defaults to the existing one, override with startBpm. Replace BPMs in the inclusive range, keeping meters intact. Use clearRange with endTick or endBar to remove BPM changes in the inclusive range, keeping the initial BPM. See state/tempo.",
            "action!:set|remove|ramp|clearRange tick:i bar:i bpm:i numerator:i denominator:i remove:tempo|meter|both endTick:i endBar:i startBpm:i shape:linear|ease|accelerate|decelerate interval:fine|beat|bar");
        Add("motion","Automate a selected music item or audio clip in local ticks. Specify effect index for A, B, Mix or Vst.<parameter id>, or generator for the VST instrument. State/motion lists supported keys, initial values and ranges. Set replaces one lane. Merge updates points by tick. Method controls the segment to the next point, bend -100..100 and count 1..128. Catalog/motion lists methods. Remove deletes one lane.",
            "action!:set|merge|enable|remove track:i item:i clip:i generator:b effect:i key! enabled:b points:points");
        Add("arrange","Set scale root C=0..B=11 and mode from catalog/scales, estimate from melody or align selected notes. Progression takes a template index or steps (0 beats=one bar, -1=half bar), place writes it as notes. Backing makes new tracks from a melody track, inclusive one-based firstBar and lastBar, genre from catalog/backing. Set infer to save inferred chord steps instead. Indices in catalog/progressions and state/composition.",
            "action!:scale|estimate|align|progression|place|backing|infer track:i item:i root:i mode:i visible:b snap:b template:i steps:steps sevenths:b tick:i smooth:b style:i separate:b gate:i velocity:i firstBar:i lastBar:i genre:i useGuide:b existing:b halfBar:b chords:b bass:b arpeggio:b drums:b variation:i humanize:i chordSound:i bassSound:i arpSound:i drumSound:i");
        const string styles="natural|soft|strong|whisper|emotional|sad|happy|wistful|angry";
        Add("sing","Direct UTAU vocals on selected notes or scope item. Tune supports both UTAU and editable VOCALOID7 AI parts. Use tune with style (wistful for 切なく, strong for 力強く) and optional strength 1..100. Level, attack, release and depth are 0..100, neutral 50. Scoop and fall -120..120 cents, crescendo -30..30. Preserve existing pitch by default. Emotion blends low to high with points at tick 0..1000 per note (or across a phrase), value 0..100. Humanize timing 0..55 ms and pitch 0..40 cents, seed 0..99999. Breath uses lengthMs 85..620, power 20..150, intervalMs 0..16000. Harmony adds tracks by pattern from catalog/harmony. Use remove to clear emotion, humanize or automatic breaths.",
            "action!:tune|emotion|humanize|breath|harmony style:"+styles+" strength:i preservePitch:b level:i attack:i release:i depth:i scoop:i fall:i crescendo:i track:i item:i scope:selection|item remove:b low:"+styles+" high:"+styles+" points:feel across:b timing:i pitch:i seed:i lengthMs:i power:i intervalMs:i shorten:b alias marksOnly:b adaptive:b pattern:i volume:i spread:i smooth:b followChords:b singer");
        Add("mastering","Set master processing or analyze loudness of playback mix (including effects). EQ, gain, ceiling in tenths of dB, threshold dB, ratio tenths, attack/release ms. Catalog/mastering lists presets. See state/mastering.",
            "action!:set|analyze preset:i enabled:b highPass:i low:i mid:i high:i width:i bassMono:i threshold:i ratio:i attack:i release:i drive:i gain:i ceiling:i");
        Add("visualizer","Choose the project visualizer (mode 0..7, palette 0..9, see catalog/visuals). Sensitivity 10..300, smoothing 0..100, density 12..160. Empty color returns to the palette. Set captions to off, plain or karaoke. captionTrack uses zero-based tracks or -1 for auto. captionText overrides the displayed words, one phrase per line, without changing note lyrics. For MP4 export use file with scene equal to mode + 1.",
            "mode:i palette:i sensitivity:i smoothing:i density:i glow:b particles:b showTitle:b progress:b sections:b title artist color captions:off|plain|karaoke captionTrack:i captionText captionSize:i captionPlate:b");
        Add("shelf","Save a new named preset in the authorized project folder (never overwrites). Recall one by id from catalog/shelf. Extra appends a chain or creates a synth item, resize fits motion to the current length.",
            "action!:save|recall kind:synth|chain|master name id track:i item:i clip:i includeMotion:b extra:b resize:b");
        Add("transport","Control playback, loop, click, live preview, seek in absolute ticks, or adjust the transport. Pulse resolution is 96 ticks per quarter.","action!:play|pause|stop|seek|audition|preview|silence|set tick:i loop:b click:b sound:i pitch:i velocity:i");
        Add("song","Edit tempo, meter, duration in bars and master volume. Only the current project can be edited. Set action to set or omit it.","action bpm:i numerator:i denominator:i bars:i master:i");
        Add("track","Create, select, modify, duplicate, reorder or delete a layer. Volume 0..100, pan -100..100, color #RRGGBB. Instruments belong to items.","action!:add|select|edit|duplicate|move|delete track:i to:i name tags volume:i pan:i color mute:b solo:b");
        Add("item","Edit a music item, not the entire layer. Use type voice with a registered singer id, or type instrument with sound number. Absolute tick, length, gain 0..200, pan -100..100. split uses tick. viewColor -1..15. UTAU voiceStyle, expression 0..150 percent, voicePressure 0..200 percent.","action!:add|select|edit|duplicate|move|delete|split track:i item:i toTrack:i type:instrument|voice sound:i singer voiceStyle:natural|soft|strong|manual|whisper|emotional|sad|happy|wistful|angry expression:i voicePressure:i tick:i length:i name tags gain:i pan:i mute:b viewColor:i light:b");
        Add("notes","Edit a batch of notes on one item in one undo step. add uses absolute tick, pitch, length. edit requires index per entry. delete/select use indices or from/to (end exclusive). replace replaces all. UTAU accepts lyric, detune, vibrato, slide and fall in cents, vibratoStart (0-100%), rateTenths (20-120), attackMs (10-500), pitchPoints (up to 128 ascending {at:0..1000,cents:-1200..1200} offsets on the note; [] clears) and resetTuning. Set per-note voiceStyle, expression 0..150, power 20..150 percent and longVowel (sustain eligible Japanese vowels without editing lyric) or clearDelivery to reset all of these.","action!:add|edit|select|delete|replace|transpose|quantize|humanize|velocity|move track:i item:i notes:notes indices:a from:i to:i delta:i value:i");
        Add("compose","Configure an item synth (ADSR times ms, sustain %, volume dB, fine and spread cents, rateTenths Hz/10, filter and wave ids from state/synth). Add a chord or arpeggio with MIDI root pitch, chordType and inversion or intervals. Step and length in ticks, order from catalog/arpeggios. For a new drum item set preset from catalog/beats, kit from catalog/sounds where drums is true, bars 1-32, optional step, swing 50-75 and separate for a new track. Use scope selection/item/track on batchLyrics for UTAU. memo writes separate free text in lyrics. setMarker appends or edits by marker index from state/markers.",
            "action!:chord|beat|lyrics|arpeggio|synth|batchLyrics|memo|setMarker|deleteMarker|jumpMarker track:i item:i tick:i length:i pitch:i intervals:a lyrics fill:b preset:i kit:i bars:i name color marker:i chordType:i inversion:i step:i order:i octaves:i gate:i swing:i accent:i velocity:i advance:b separate:b "+
            "reset:b wave:i blend:i spread:i octave:i fine:i filter:i cutoff:i resonance:i rateTenths:i depth:i drive:i volume:i attack:i decay:i sustain:i release:i scope:selection|item|track mode:sequence|same|replace find keepRests:b");
        Add("effect","Edit an effect chain on music item or audio clip. add by key, then change raw a, b and mix. Use catalog effects for ranges. select opens the knob panel. recipe applies a factory preset with choice 0 or 1.","action!:add|select|edit|duplicate|move|delete|reset|preset|savePreset|recipe choice:i track:i item:i clip:i effect:i key to:i a:i b:i mix:i enabled:b tags");
        Add("plugin","Use a previously registered Windows VST. Attach as instrument or effect as appropriate. Set public parameter by id (normalized 0..1). Omit effect for instrument. For VOCALOID7 show opens the docked editor and external restores its own window. The plug-in controls the editing tools.","action!:attach|show|external|controls|close|parameter|edit|remove track:i item:i clip:i effect:i id parameter:i value:n enabled:b mix:i duplicate:b");
        Add("material","Place a material by index on a layer at tick, preview or rename an entry or remove from the bin. Existing placements are retained. useTempo on MIDI placement also inserts the source tempo and meter map into the song.","action!:place|preview|rename|remove material!:i track:i tick:i name useTempo:b");
        Add("pitch","Edit recorded vocals. Analyze a monophonic clip first. Reanalyze with replace=true to discard prior edits. Read state/pitch for region indices. Select, tune, shift (absolute -1200..1200 cents), reset or preview specific indices, or omit for the whole clip. Tune amount and tighten 0..100, guide uses the current scale. Split one region at an absolute tick. Bypass true plays the original.",
            "action!:analyze|tune|shift|reset|select|split|preview|bypass track:i clip!:i indices:a amount:i tighten:i cents:i tick:i guide:b enabled:b replace:b");
        Add("history","Undo, redo or go to a revision from state/history in this open project.","action!:undo|redo|goto revision:i");
        Add("audio","Edit placed audio clip. Source in/frames use 44100 Hz frames. Fades in ms. Gain 0..200, pan -100..100, voicePressure 0..200 percent.","action!:select|edit|move|duplicate|delete|split|preview track:i clip!:i toTrack:i tick:i name tags gain:i pan:i mute:b reverse:b voicePressure:i fadeIn:i fadeOut:i in:i frames:i");
        Add("file","Import WAV/MP3/MIDI into bin, load UST into singing item (useTempo imports BPM changes), save a new .otoroom copy or export WAV, MP3, MIDI, UST, MP4, lyrics (.txt/.lrc/.srt/.vtt, optional track and lyrics) or memo (.txt). Only saveCurrent updates the open project (requires state.saveCurrent=true; omit name). MP4 scene 0 piano roll, 1..8 visualizer, aspect 0 wide/1 tall/2 square, size 960/1280/1920, fps 24/30/60. MP4 supports tracks, start, end, tailMs and mastering. WAV and MP3 take optional tracks (zero-based indices mixed together, omit for playback mix), respectMix, start and end ticks (exclusive), tailMs 0..10000, normalize, rate 44100 or 48000, channels 1 or 2. WAV bitDepth 16/24/32 float. MP3 bitRate kbps, 96/128 mono, up to 320 stereo. For separate stems call once per track with a distinct name. vocalMidi saves the selected music item with Japanese lyrics for VOCALOID7. Bare filenames inside the user-selected folder only. Exports require a new filename.","action!:list|import|ust|save|saveCurrent|wav|mp3|midi|vocalMidi|mp4|saveUst|lyrics|memo name useTempo:b track:i lyrics tracks:a respectMix:b start:i end:i tailMs:i normalize:b rate:i channels:i bitDepth:i bitRate:i scene:i aspect:i size:i fps:i onlyCurrent:b mastering:b");
        Add("window","Activate, hide, float or dock a window. Get ids with state/windows. Layout uses a preset from catalog/layouts. Use enlarge on vocaloid with enabled=false to restore the layout. Navigate timeline or piano roll, set score page or zoom, or change piano roll view scope.","action!:show|hide|float|dock|enlarge|showAll|reset|navigate|view|score|layout preset:i id target enabled:b zone:left|right|top|bottom|center tick:i zoom:i top:i single:b page:i clef:i");
        Add("settings","Change editor preferences for the current session. Grid and length in ticks. Wheel mode 0..4. Note tool 0 draw, 1 select, 2 box, 3 time, 4 erase. Width 960/1280/1920. FPS 24/30/60.","grid:i length:i velocity:i itemBars:i rowHeight:i wheel:i noteTool:i follow:b preview:b glow:b lightKeys:b showNames:b viewBeats:i viewRange:i viewBrightness:i scoreAutoScroll:b showGhost:b showLyrics:b autoPanel:b videoWidth:i videoRate:i");
        Add("command","Invoke a listed app command (including undo, redo, clipboard, tools), or assign its shortcut with gesture, e.g. Ctrl+Shift+F. Only the listed current-project commands are available. Use file for exports.","id! gesture");
        Add("library","Tag or favorite a built-in sound or effect. Use id i.<sound number> or f.<effect key>.","id! tags favorite:b");
    }
    internal static string Operation(string name,JsonObject? args)
    {
        string target=name switch{
            "otoroom_state"=>"曲の情報を確認","otoroom_catalog"=>"一覧を取得","otoroom_tempo"=>"テンポマップ",
            "otoroom_motion"=>"中間点","otoroom_arrange"=>"伴奏・コード進行","otoroom_sing"=>"歌唱表現",
            "otoroom_mastering"=>"マスタリング","otoroom_visualizer"=>"ビジュアライザー","otoroom_shelf"=>"プリセット",
            "otoroom_transport"=>"再生・停止","otoroom_song"=>"曲の設定","otoroom_track"=>"トラック","otoroom_item"=>"アイテム",
            "otoroom_notes"=>"音符","otoroom_compose"=>"作曲・歌詞","otoroom_effect"=>"エフェクト","otoroom_plugin"=>"プラグイン",
            "otoroom_material"=>"素材","otoroom_audio"=>"音声クリップ","otoroom_file"=>"ファイル","otoroom_pitch"=>"ピッチ補正",
            "otoroom_history"=>"操作履歴","otoroom_window"=>"ウィンドウ","otoroom_settings"=>"編集設定",
            "otoroom_command"=>"コマンド","otoroom_library"=>"ライブラリ",_=>"不明な操作"
        };
        if(args==null)return target;
        if(name=="otoroom_song"&&args["bpm"] is JsonValue bpm&&bpm.TryGetValue<int>(out int value))return $"曲の設定　{value} BPM";
        if(args["action"] is not JsonValue field||!field.TryGetValue<string>(out var action))return target;
        string detail=action switch{
            "add"=>"追加","edit"=>"編集","delete" or "remove"=>"削除","move"=>"移動","select"=>"選択","split"=>"分割",
            "duplicate"=>"複製","preview"=>"試聴","saveCurrent"=>"上書き保存","save"=>"新規保存","import" or "ust"=>"取り込み",
            "list"=>"一覧","wav"=>"WAV 出力","mp3"=>"MP3 出力","mp4"=>"MP4 出力","midi" or "vocalMidi"=>"MIDI 出力",
            "saveUst"=>"UST 出力","lyrics"=>"歌詞","memo"=>"歌詞メモ","analyze"=>"解析","tune"=>"自動補正","shift"=>"音程移動",
            "undo"=>"元に戻す","redo"=>"やり直す","goto"=>"復元","play"=>"再生","stop"=>"停止","layout"=>"配置変更",_=>""
        };
        return detail==""?target:target+"　"+detail;
    }
    public static void Validate(string name,JsonObject args)
    {
        var fields=types[name];
        foreach(string key in requiredFields[name])if(args[key]==null)throw new ArgumentException("Missing "+key);
        foreach(var (key,value) in args){
            if(!fields.TryGetValue(key,out var type)||value==null)throw new ArgumentException("Invalid argument "+key);
            bool valid=type switch {
                "i"=>key=="parameter"?value.AsValue().TryGetValue<uint>(out _):value.AsValue().TryGetValue<int>(out _),"n"=>value.AsValue().TryGetValue<double>(out _),
                "b"=>value.AsValue().TryGetValue<bool>(out _),"notes" or "a" or "points" or "steps" or "feel"=>value is JsonArray,
                _=>value.AsValue().TryGetValue<string>(out string? str)&&(!type.Contains('|')||type.Split('|').Contains(str))
            };
            if(!valid)throw new ArgumentException("Invalid "+key);
        }
    }
}

internal static class McpArgs
{
    public static string Str(this JsonObject o,string k,string? fallback=null,int len=128)
    {
        var value=o[k]?.GetValue<string>()??fallback??throw new ArgumentException(k+" is required");
        if(value.Length>len||value.Contains('\0'))throw new ArgumentException("Invalid "+k);
        return value;
    }
    public static bool Flag(this JsonObject o,string k,bool fallback=false)=>o[k]?.GetValue<bool>()??fallback;
    public static int Int(this JsonObject o,string k,int fallback,int min=0,int max=int.MaxValue)
    {
        int value=o[k]?.GetValue<int>()??fallback;
        if(value<min||value>max)throw new ArgumentException($"{k} must be {min}..{max}");
        return value;
    }
    public static int Id(this JsonObject o,string key,int count,int fallback=-1)=>o.Int(key,fallback,0,count-1);
    public static void Require(bool ok,string why){if(!ok)throw new InvalidOperationException(why);}
}
