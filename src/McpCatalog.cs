using System.Text.Json.Nodes;
namespace OtoRoom;

internal static class McpCatalog
{
    public static readonly HashSet<string> Known=[];
    public static readonly List<object> Tools=[];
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
                    "notes"=>new{type="array",items=new{type="object",properties=new{index=new{type="integer"},tick=new{type="integer"},length=new{type="integer"},pitch=new{type="integer"},velocity=new{type="integer"},lyric=new{type="string"},flat=new{type="boolean"},detune=new{type="integer"},slide=new{type="integer"},vibrato=new{type="integer"},vibratoStart=new{type="integer"},rateTenths=new{type="integer"},attackMs=new{type="integer"},fall=new{type="integer"},pitchPoints=new{type="array",maxItems=128,items=new{type="object",properties=new{at=new{type="integer"},cents=new{type="integer"}},required=new[]{"at","cents"},additionalProperties=false}},resetTuning=new{type="boolean"},voiceStyle=new{type="string",@enum=new[]{"inherit","natural","soft","strong","manual","whisper","emotional"}},expression=new{type="integer",minimum=0,maximum=150},power=new{type="integer",minimum=20,maximum=150},longVowel=new{type="boolean"},clearDelivery=new{type="boolean"}},additionalProperties=false}},
                    _=>kind.Contains('|')?new{type="string",@enum=kind.Split('|')}:new{type="string"}
                };
                props[id]=schema;
            }
            types.Add(name,kinds);requiredFields.Add(name,required);Known.Add(name);if(read)ReadOnly.Add(name);
            Tools.Add(new{name,description=desc,inputSchema=new{type="object",properties=props,required,additionalProperties=false},
                annotations=new{readOnlyHint=read,openWorldHint=false,destructiveHint=!read}});
        }
        Add("state","Read live project tempo, meter, transport, zero-based layers and active selection. Use items, synth or notes for a track/item. Markers and memo refer to the song. For plug-in parameters set effect index, or omit for the instrument. Paginate with offset/count.","section:project|items|notes|effects|materials|parameters|windows|settings|selection|history|memo|markers|synth track:i item:i clip:i effect:i offset:i count:i",true);
        Add("catalog","Find built-in instrument numbers, drum pitches, effect keys and raw knob ranges, registered VST plug-ins, singers, tags, command ids, zero-based chord types and arpeggio orders, and beat patterns. Filter with query.","type!:sounds|drums|effects|vst|singers|aliases|commands|presets|chords|arpeggios|beats query offset:i count:i",true);
        Add("transport","Control playback, loop, click, live preview, seek in absolute ticks, or adjust the transport. Pulse resolution is 96 ticks per quarter.","action!:play|pause|stop|seek|audition|preview|silence|set tick:i loop:b click:b sound:i pitch:i velocity:i");
        Add("song","Edit tempo, meter, duration in bars and master volume. New requires a saved or clean song.","action:set|new bpm:i numerator:i denominator:i bars:i master:i");
        Add("track","Create, select, modify, duplicate, reorder or delete a layer. Volume 0..100, pan -100..100, color #RRGGBB. Instruments belong to items.","action!:add|select|edit|duplicate|move|delete track:i to:i name tags volume:i pan:i color mute:b solo:b");
        Add("item","Edit a music item, not the entire layer. Use type voice with a registered singer id, or type instrument with sound number. Absolute tick, length, gain 0..200, pan -100..100. split uses tick. viewColor -1..15. UTAU voiceStyle, expression 0..150 percent.","action!:add|select|edit|duplicate|move|delete|split track:i item:i toTrack:i type:instrument|voice sound:i singer voiceStyle:natural|soft|strong|manual|whisper|emotional expression:i tick:i length:i name tags gain:i pan:i mute:b viewColor:i light:b");
        Add("notes","Edit a batch of notes on one item in one undo step. add uses absolute tick, pitch, length. edit requires index per entry. delete/select use indices or from/to (end exclusive). replace replaces all. UTAU accepts lyric, detune, vibrato, slide and fall in cents, vibratoStart (0-100%), rateTenths (20-120), attackMs (10-500), pitchPoints (up to 128 ascending {at:0..1000,cents:-1200..1200} offsets on the note; [] clears) and resetTuning. Set per-note voiceStyle, expression 0..150, power 20..150 percent and longVowel (sustain eligible Japanese vowels without editing lyric) or clearDelivery to reset all of these.","action!:add|edit|select|delete|replace|transpose|quantize|humanize|velocity|move track:i item:i notes:notes indices:a from:i to:i delta:i value:i");
        Add("compose","Configure an item synth (ADSR times ms, sustain %, volume dB, fine and spread cents, rateTenths Hz/10, filter and wave ids from state/synth). Add a chord or arpeggio with MIDI root pitch, chordType and inversion or intervals. Step and length in ticks, order from catalog/arpeggios. For a new drum item set preset from catalog/beats, kit from catalog/sounds where drums is true, bars 1-32, optional step, swing 50-75 and separate for a new track. Use scope selection/item/track on batchLyrics for UTAU. memo writes separate free text in lyrics. setMarker appends or edits by marker index from state/markers.",
            "action!:chord|beat|lyrics|arpeggio|synth|batchLyrics|memo|setMarker|deleteMarker|jumpMarker track:i item:i tick:i length:i pitch:i intervals:a lyrics fill:b preset:i kit:i bars:i name color marker:i chordType:i inversion:i step:i order:i octaves:i gate:i swing:i accent:i velocity:i advance:b separate:b "+
            "reset:b wave:i blend:i spread:i octave:i fine:i filter:i cutoff:i resonance:i rateTenths:i depth:i drive:i volume:i attack:i decay:i sustain:i release:i scope:selection|item|track mode:sequence|same|replace find keepRests:b");
        Add("effect","Edit an effect chain on music item or audio clip. add by key, then change raw a, b and mix. Use catalog effects for ranges. select opens the knob panel. recipe applies a factory preset with choice 0 or 1.","action!:add|select|edit|duplicate|move|delete|reset|preset|savePreset|recipe choice:i track:i item:i clip:i effect:i key to:i a:i b:i mix:i enabled:b tags");
        Add("plugin","Use a previously registered Windows VST. Attach as instrument or effect as appropriate. Set public parameter by id (normalized 0..1). Omit effect for instrument. For VOCALOID7 show opens the docked editor and external restores its own window. The plug-in controls the editing tools.","action!:attach|show|external|controls|close|parameter|edit|remove track:i item:i clip:i effect:i id parameter:i value:n enabled:b mix:i duplicate:b");
        Add("material","Place a material by index on a layer at tick, preview or rename an entry or remove from the bin. Existing placements are retained.","action!:place|preview|rename|remove material!:i track:i tick:i name");
        Add("audio","Edit placed audio clip. Source in/frames use 44100 Hz frames. Fades in ms. Gain 0..200, pan -100..100.","action!:select|edit|move|duplicate|delete|split|preview track:i clip!:i toTrack:i tick:i name tags gain:i pan:i mute:b fadeIn:i fadeOut:i in:i frames:i");
        Add("file","Import WAV/MP3/MIDI into bin, load UST into singing item, open or save an OtoRoom project, or export WAV, MP3, MIDI, UST or MP4. WAV and MP3 take optional tracks (zero-based indices mixed together, omit for playback mix), respectMix, start and end ticks (exclusive), tailMs 0..10000, normalize, rate 44100 or 48000, channels 1 or 2. WAV bitDepth 16/24/32 float. MP3 bitRate kbps, 96/128 mono, up to 320 stereo. For separate stems call once per track with a distinct name. vocalMidi saves the selected music item with Japanese lyrics for VOCALOID7. Bare filenames inside the user-selected folder only. Saves require a new filename.","action!:list|import|ust|open|save|wav|mp3|midi|vocalMidi|mp4|saveUst name tracks:a respectMix:b start:i end:i tailMs:i normalize:b rate:i channels:i bitDepth:i bitRate:i");
        Add("window","Activate, hide, float or dock a window. Get ids with state/windows. Use enlarge on vocaloid with enabled=false to restore the layout. Navigate timeline or piano roll, set score page or zoom, or change piano roll view scope.","action!:show|hide|float|dock|enlarge|showAll|reset|navigate|view|score id target enabled:b zone:left|right|top|bottom|center tick:i zoom:i top:i single:b page:i clef:i");
        Add("settings","Change application preferences. Grid and length in ticks. Wheel mode 0..4. Note tool 0 draw, 1 select, 2 box, 3 time, 4 erase. Width 960/1280/1920. FPS 24/30/60.","grid:i length:i velocity:i itemBars:i rowHeight:i wheel:i noteTool:i follow:b preview:b glow:b lightKeys:b showNames:b viewBeats:i viewRange:i viewBrightness:i scoreAutoScroll:b showGhost:b showLyrics:b autoPanel:b videoWidth:i videoRate:i");
        Add("command","Invoke a listed app command (including undo, redo, clipboard, tools), or assign its shortcut with gesture, e.g. Ctrl+Shift+F. File and plug-in registration commands open a local picker for the user. Use file for unattended exports.","id! gesture");
        Add("library","Tag or favorite a built-in sound or effect. Use id i.<sound number> or f.<effect key>.","id! tags favorite:b");
    }
    public static void Validate(string name,JsonObject args)
    {
        var fields=types[name];
        foreach(string key in requiredFields[name])if(args[key]==null)throw new ArgumentException("Missing "+key);
        foreach(var (key,value) in args){
            if(!fields.TryGetValue(key,out var type)||value==null)throw new ArgumentException("Invalid argument "+key);
            bool valid=type switch {
                "i"=>key=="parameter"?value.AsValue().TryGetValue<uint>(out _):value.AsValue().TryGetValue<int>(out _),"n"=>value.AsValue().TryGetValue<double>(out _),
                "b"=>value.AsValue().TryGetValue<bool>(out _),"notes" or "a"=>value is JsonArray,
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
