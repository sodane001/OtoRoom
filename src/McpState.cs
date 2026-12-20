using System.Text.Json;
using System.Text.Json.Nodes;
using static OtoRoom.McpArgs;
namespace OtoRoom;

public partial class Studio
{
    internal Task<object> McpRun(McpTransport source,string name,JsonObject args,CancellationToken token)
    {
        if(bridge==null||bridge!=source||Access==null)throw new InvalidOperationException("Disconnected");
        return RunAiTool(Access,name,args,token);
    }
    internal async Task<object> RunAiTool(AiAccess access,string name,JsonObject args,CancellationToken request)
    {
        Dispatcher.VerifyAccess();
        access.Check();
        using var linked=CancellationTokenSource.CreateLinkedTokenSource(access.Token,request);
        var token=linked.Token;
        token.ThrowIfCancellationRequested();
        Require(!mcpBusy&&loading==null,"OtoRoom is busy");
        Require(McpCatalog.Known.Contains(name),"Unknown tool");
        McpCatalog.Validate(name,args);
        // Materialize all lazy results before handing them to a transport.
        if(name=="otoroom_state")return JsonSerializer.SerializeToNode(McpRead(args))!;
        if(name=="otoroom_catalog")return JsonSerializer.SerializeToNode(McpLibrary(args))!;
        Require(access.Write,"Read-only. Enable 全操作 in AI連携.");
        Require(IsEnabled&&rendering==null&&!editingVst&&!Recorder.Active&&Mouse.Captured==null,"Finish the current dialog, gesture, recording or export first");
        mcpBusy=true;
        try{
            var result=await ExecuteAiTool(access,name,args,token);
            token.ThrowIfCancellationRequested();
            access.Check();
            return JsonSerializer.SerializeToNode(result)!;
        }finally{mcpBusy=false;}
    }
    async Task<object> ExecuteAiTool(AiAccess access,string name,JsonObject args,CancellationToken token)
    {
        string op=args.Str("action","set");
        switch(name){
            case "otoroom_tempo":McpTempo(op,args);break;
            case "otoroom_motion":McpMotion(op,args);break;
            case "otoroom_arrange":McpArrange(op,args);break;
            case "otoroom_sing":return await McpSing(op,args,token);
            case "otoroom_mastering":return await McpMaster(op,args,token);
            case "otoroom_visualizer":SetVisualStyle(McpVisuals(args));break;
            case "otoroom_shelf":return McpShelf(access,op,args);
            case "otoroom_track":McpTrack(op,args);break;
            case "otoroom_item":McpItem(op,args);break;
            case "otoroom_audio":McpAudio(op,args);break;
            case "otoroom_pitch":await McpPitch(op,args,token);break;
            case "otoroom_history":McpHistory(op,args);break;
            case "otoroom_notes":McpNotes(op,args);break;
            case "otoroom_compose":await McpCompose(op,args,token);break;
            case "otoroom_effect":McpEffect(op,args);break;
            case "otoroom_plugin":await McpPlugin(op,args,token);break;
            case "otoroom_material":McpMaterial(op,args);break;
            case "otoroom_file":return await McpFile(access,op,args,token);
            case "otoroom_window":WithLocalLayout(()=>McpWindow(op,args));break;
            case "otoroom_transport":McpPlay(op,args);break;
            case "otoroom_song":McpSong(op,args);break;
            case "otoroom_settings":WithLocalPreferences(()=>McpSettings(args));break;
            case "otoroom_command":WithLocalLayout(()=>WithLocalPreferences(()=>McpCommand(args)));break;
            case "otoroom_library":McpLabels(args);break;
            default:throw new InvalidOperationException("Unknown tool");
        }
        return new{ok=true,selection=McpSelection(),revision,playing=Audio.Playing,tick=PositionTick,warning=Audio.VoiceWarning};
    }
    object McpSelection()=>new{track=Index,item=ClipSelection==null?Current.ActiveItem:-1,clip=ClipSelection==null?-1:Current.Clips.IndexOf(ClipSelection),
        notes=Item.Notes.Select((n,i)=>(n,i)).Where(x=>Selected.Contains(x.n)).Take(2048).Select(x=>x.i).ToArray(),selectedCount=Selected.Count,
        effect=SelectedEffect==null?-1:Chain.IndexOf(SelectedEffect),itemFocus=ItemFocus};
    static object Page(JsonObject args,IEnumerable<object> rows)
    {
        int skip=args.Int("offset",0),take=args.Int("count",160,1,2000);
        var list=rows.Skip(skip).Take(take+1).ToArray();
        return new{offset=skip,more=list.Length>take,entries=list.Take(take).ToArray()};
    }
    static object EffectData(Effect f,int i)=>new{effect=i,key=f.Kind,name=f.Info.Name,enabled=f.Enabled,mix=f.Mix,a=f.A,b=f.B,tags=f.Labels,plugin=f.External?.Id};
    object McpRead(JsonObject a)
    {
        int ti=a.Id("track",Song.Tracks.Count,Index);var t=Song.Tracks[ti];
        int part=a.Id("item",t.Items.Count,t.ActiveItem);var m=t.Items[part];
        var clip=a.ContainsKey("clip")?t.Clips[a.Id("clip",t.Clips.Count)]:!a.ContainsKey("track")&&!a.ContainsKey("item")?ClipSelection:null;
        var rack=clip?.Effects??m.Effects;
        switch(a.Str("section","project")){
            case "tempo":return Page(a,new[]{new TempoChange(0,Song.Bpm,Song.Numerator,Song.Denominator)}.Concat(Song.Changes).Select(p=>
                new{tick=p.Tick,bar=Song.MeasureAt(p.Tick).Index+1,frame=Song.Frame(p.Tick),bpm=p.Bpm,numerator=p.Numerator,denominator=p.Denominator}));
            case "motion":return ReadMotion(a,m,clip);
            case "pitch":return ReadPitch(a,clip??throw new ArgumentException("Choose an audio clip"));
            case "composition":return new{scale=McpData(Song.Guide),title=Song.Guide.Title,steps=(Song.Progression??[]).Select(p=>
                new{root=p.Root,chordType=p.Type,octave=p.Octave,inversion=p.Inversion,beats=p.Beats,symbol=p.Symbol}),styles=Progressions.Styles};
            case "mastering":return McpData(Song.Mastering??new MasterTone(Enabled:false));
            case "visuals":return McpData(Song.Visuals??new VisualStyle());
            case "project":return new{
                title,version=UI.Version,folderProject=Work!=null,modified=revision!=saved,revision,bpm=Song.Bpm,bars=Song.Bars,numerator=Song.Numerator,denominator=Song.Denominator,
                ticksPerQuarter=Beat,barTicks=Bar,tempoMap=Song.Changes,activeBpm=Song.TempoAt(PositionTick),activeMeter=Song.MeasureAt(PositionTick).Signature,duration=Song.Duration,master=Song.Master,playing=Audio.Playing,loop=Audio.Loop,click=Audio.Click,tick=PositionTick,
                selection=McpSelection(),write=Access?.Write==true,files=Access is {Write:true,Area:not null},saveCurrent=Access is {Write:true,Area.ProjectRoot:true},
                materials=Song.Materials.Count,warning=Audio.VoiceWarning,
                tracks=Song.Tracks.Select((v,i)=>new{track=i,name=v.Name,tags=v.Tags,color=v.Tint,volume=v.Volume,pan=v.Pan,mute=v.Mute,solo=v.Solo,
                    items=v.Items.Count,clips=v.Clips.Count,notes=v.AllNotes.Count(),instruments=v.Items.Select(x=>x.Instrument).Distinct().Take(48).ToArray()}).ToArray()
            };
            case "markers":return Page(a,Song.Markers.Select((v,i)=>new{marker=i,name=v.Name,tick=v.Tick,color=v.Color}));
            case "memo":{
                int start=Math.Min(a.Int("offset",0),Song.LyricMemo.Length),count=a.Int("count",8000,1,64000);
                int end=Math.Min(start+count,Song.LyricMemo.Length);
                if(end<Song.LyricMemo.Length&&char.IsHighSurrogate(Song.LyricMemo[end-1]))end++;
                return new{lyrics=Song.LyricMemo[start..end],offset=start,next=end,more=end<Song.LyricMemo.Length};
            }
            case "synth":{
                var tone=m.Tone??SynthTone.Original;
                return new{editable=!m.Vocal&&m.Generator==null&&SynthTone.Supports(m.Sound),sound=m.Sound,changed=m.Tone!=null,
                    wave=tone.Wave,blend=tone.Blend,spread=tone.Spread,octave=tone.Octave,fine=tone.Fine,filter=tone.Filter,
                    cutoff=tone.Cutoff,resonance=tone.Resonance,rateTenths=tone.Rate,depth=tone.Depth,drive=tone.Drive,
                    volume=tone.Volume,attack=tone.Attack,decay=tone.Decay,sustain=tone.Sustain,release=tone.Release,
                    waves=SynthDesigner.WaveNames,filters=SynthDesigner.Filters};
            }
            case "items":
                return Page(a,t.Items.Select((v,i)=>(object)new{item=i,name=v.Name,tags=v.Tags,tick=v.From,length=v.End-v.From,notes=v.Notes.Count,type=v.Vocal?"voice":v.Generator!=null?"plugin":"instrument",
                        sound=v.Sound,instrument=v.Instrument,singer=v.Singer,voiceStyle=v.VoiceStyle.ToString().ToLowerInvariant(),expression=v.Expression??100,humanize=HumanData(v.Humanize),motion=v.Automation?.Length??0,plugin=v.Generator?.External?.Id,enabled=v.Generator?.Enabled,connected=v.Generator!=null&&Audio.Plugins.Get(v.Generator) is {Healthy:true},followSong=v.WholeSong,viewColor=v.ViewColor,light=v.ViewLight??t.ViewLight,drums=v.Drums,
                        gain=v.Gain,voicePressure=v.VoicePressure,pan=v.Pan,mute=v.Mute,effects=v.Effects.Count})
                    .Concat(t.Clips.Select((c,i)=>new{clip=i,type="audio",name=c.Name,tags=c.Tags,tick=c.Tick,length=Song.ClipSpan(c),frames=c.Frames,@in=c.In,
                        gain=c.Gain,pan=c.Pan,reverse=c.Reverse,voicePressure=c.VoicePressure,pitches=c.Correction?.Regions.Length??0,mute=c.Mute,fadeIn=c.FadeIn,fadeOut=c.FadeOut,seconds=c.Seconds,format=c.Source.Type,sourceFrames=c.Source.Frames,effects=c.Effects.Count})));
            case "notes":return Page(a,m.Notes.Select((n,i)=>new{index=i,tick=n.Tick,pitch=n.Pitch,key=KeyName(n.Pitch,m.Drums),length=n.Length,velocity=n.Velocity,flat=n.Flat,
                    lyric=n.Lyric,longVowel=n.LongVowel,humanize=HumanData(n.Humanize),autoBreath=n.AutoBreath,phraseBreak=n.PhraseBreak,
                    emotion=n.Emotion is {} curve?new{low=curve.Low.ToString().ToLowerInvariant(),high=curve.High.ToString().ToLowerInvariant(),points=curve.Handles.Select(McpPointData),phrase=curve.Range is {} region?new{from=region.From,to=region.To,points=curve.Points.Select(McpPointData)}:null}:null,voiceStyle=n.Delivery?.Style?.ToString().ToLowerInvariant(),expression=n.Delivery?.Strength,power=n.Delivery?.Power,
                    detune=n.Detune,vibrato=n.Vibrato,slide=n.Slide,selected=Selected.Contains(n),
                    vibratoStart=n.Tuning?.StartPercent,rateTenths=n.Tuning?.RateTenths,attackMs=n.Tuning?.AttackMs,fall=n.Tuning?.Fall,
                    straight=n.Tune.Straight,noScoop=n.Tune.NoScoop,pitchPoints=n.Tuning?.Pitch?.Points.Select(p=>new{at=p.At,cents=p.Cents})}));
            case "effects":return Page(a,rack.Select(EffectData));
            case "parameters":{
                var fx=a.ContainsKey("effect")?rack[a.Id("effect",rack.Count)]:m.Generator;
                var host=fx==null?null:Audio.Plugins.Get(fx);
                if(host==null)throw new ArgumentException("No active VST here");
                host.Refresh();
                return Page(a,host.Controls.Select(c=>new{parameter=c.Id,name=c.Title,value=c.Value,display=c.Caption,unit=c.Unit,steps=c.Steps,initial=c.Default}));
            }
            case "materials":return Page(a,Song.Materials.Select((v,i)=>new{material=i,name=v.Name,type=v.Audio?.Source.Type??"MIDI",bpm=v.Audio==null?v.Bpm:0,tempoChanges=v.Timing?.Changes.Length,parts=v.Parts.Count,seconds=v.Audio?.Seconds}));
            case "windows":return new{items=Workspace.All.Select(v=>new{id=v.Id,title=v.Title,visible=Workspace.Visible(v.Id),focusedTab=Workspace.IsCurrent(v.Id),floating=Workspace.Floating(v.Id),enlarged=Workspace.Enlarged(v.Id)}).ToArray(),
                vocaloid=new{connected=VocaloidReady,embedded=vocaloidView.Embedded,external=dockExternal},
                timeline=Timeline.Start,roll=Roll.Start,scoreFirst=Score.FirstBar,scoreParts=Score.StaffNames};
            case "history":return new{undo=past.Count,redo=future.Count,revision,dirty=revision!=saved,
                entries=History().Select(h=>new{revision=h.Id,action=h.Description,track=h.Track,current=h.Id==revision,saved=h.Id==saved})};
            case "selection":return McpSelection();
            case "settings":return JsonSerializer.SerializeToNode(Prefs,new JsonSerializerOptions{PropertyNamingPolicy=JsonNamingPolicy.CamelCase})!;
            default:throw new ArgumentException("Unknown section");
        }
    }
    object McpLibrary(JsonObject a)
    {
        var query=a.Str("query","");
        IEnumerable<object> rows=a.Str("type") switch{
            "sounds"=>Instruments.All.Select((v,i)=>new{sound=i,name=v.Name,category=v.Category,role=v.Role,description=v.Detail,keywords=v.Keywords,drums=v.Kit,tags=Library.Labels.GetValueOrDefault("i."+i),favorite=Library.Stars.Contains("i."+i)}),
            "chords"=>ChordSpec.Kinds.Select((c,i)=>new{chordType=i,name=c.Label,symbol=c.Name,intervals=c.Tones}),
            "arpeggios"=>ArpSettings.Directions.Select((v,i)=>new{order=i,name=v,steps=ArpSettings.Steps}),
            "beats"=>BeatSequence.Presets.Select((name,preset)=>{
                var sequence=BeatSequence.Preset(preset,Song.MeasureAt(PositionTick).Numerator,Song.MeasureAt(PositionTick).Denominator);
                return new{preset,name,steps=BeatSequence.Steps,step=sequence.Step,swing=sequence.Swing,hits=sequence.Count};
            }),
            "drums"=>DrumNames.Select((name,i)=>new{pitch=35+i,name}),
            "effects"=>Effects.All.Select(v=>new{key=v.Key,name=v.Name,category=v.Category,description=v.Description,a=v.A,b=v.B,mix=v.Mix,recipes=new[]{EffectPresets.Pair(v.Key).Item1.Name,EffectPresets.Pair(v.Key).Item2.Name},tags=Library.Labels.GetValueOrDefault("f."+v.Key),favorite=Library.Stars.Contains("f."+v.Key)}),
            "vst"=>Catalog.Items.Select(v=>new{id=v.Id,name=v.Name,format=v.Format,vendor=v.Vendor,instrument=v.Instrument}),
            "singers"=>Singers.Select(v=>new{id=v.Id,name=v.Name,preferred=v.Preferred,stored=v.Stored,waves=v.Waves,aliases=v.AliasCount}),
            "aliases"=>(Item.ResolveVoice()?.Aliases??Array.Empty<string>()).Select(lyric=>new{lyric}),
            "commands"=>Shortcuts.Where(v=>AiCommand(v.Id)).Select(v=>new{id=v.Id,title=v.Title,group=v.Category,gesture=Prefs.Bindings.GetValueOrDefault(v.Id,v.Default)}),
            "presets"=>Library.Presets.Select(k=>new{key=k.Key,count=k.Value.Count}),
            "motion"=>Motion.Methods.Select((name,i)=>new{method=((MotionKind)i).ToString().ToLowerInvariant(),name}),
            "scales"=>ScaleGuide.Scales.Select((v,i)=>new{mode=i,name=v.Name,detail=v.Detail,steps=v.Steps}),
            "progressions"=>Progressions.Templates.Select((v,i)=>new{template=i,name=v.Name,degrees=v.Degrees}),
            "backing"=>BackingOptions.Styles.Select((v,i)=>new{genre=i,name=v.Name,detail=v.Detail}),
            "harmony"=>ChorusOptions.Patterns.Select((v,i)=>new{pattern=i,name=v.Name,degrees=v.Intervals}),
            "mastering"=>MasterPanel.Presets.Select((v,i)=>new{preset=i,name=v.Name,detail=v.Tip,values=McpData(v.Tone)}),
            "visuals"=>VisualStyle.Modes.Select((v,i)=>new{mode=i,scene=i+1,name=v,palettes=VisualStyle.Palettes.Select(p=>p.Name).ToArray()}),
            "layouts"=>LayoutPresets.Factory.Select((l,preset)=>new{preset,name=l.Label,description=l.Hint}),
            "shelf"=>AiPresets(Access?.Write==true?Access.Area:null).Select(v=>new{id=v.Id.ToString("N"),kind=v.Kind.ToString().ToLowerInvariant(),name=v.Name,description=v.Description,motion=v.Moves}),
            _=>throw new ArgumentException("Unknown catalog")
        };
        return Page(a,query==""?rows:rows.Where(r=>r.ToString()?.Contains(query,StringComparison.OrdinalIgnoreCase)==true));
    }
}
