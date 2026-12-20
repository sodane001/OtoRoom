using System.Text.Json;
using System.Text.Json.Serialization;
using static System.Math;
namespace OtoRoom;

internal enum PresetKind{Synth,Chain,Master}
internal sealed record UserPreset
{
    public int Version {get;init;}=1;
    public string Name {get;init;}="";
    public PresetKind Kind {get;init;}
    public int Sound {get;init;}=-1;
    public int Ticks {get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public SynthTone? Tone {get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public MotionLane[]? Lanes {get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public Effect[]? Chain {get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public MasterTone? Master {get;init;}
    internal bool Valid()
    {
        if(Version!=1||string.IsNullOrWhiteSpace(Name)||Name.Length>80||Name.Any(char.IsControl)||Ticks is <0 or >Note.MaxSpan)return false;
        return Kind switch{
            PresetKind.Synth=>Master==null&&Chain==null&&SynthTone.Supports(Sound)&&Tone?.Valid()==true&&
                (Lanes==null||new MusicItem{Automation=Lanes}.ValidMotion()&&Lanes.All(l=>Motion.Synth.ContainsKey(l.Key))),
            PresetKind.Chain=>Master==null&&Tone==null&&Lanes==null&&Chain is {Length:>=1 and <=32}&&
                Chain.All(e=>e!=null&&e.Valid()&&e.External?.Instrument!=true),
            PresetKind.Master=>Chain==null&&Tone==null&&Lanes==null&&Master?.Valid()==true,
            _=>false
        };
    }
    internal bool Moves=>Lanes?.Length>0||Chain?.Any(e=>e.Automation?.Length>0)==true;
    internal string Description=>Kind switch{
        PresetKind.Chain=>string.Join(" → ",Chain!.Select(e=>e.Info.Name)),
        PresetKind.Synth=>(Tone!.Plugin?.Name??Sounds[Sound])+"  /  "+(Tone.Harmonics==null?SynthDesigner.WaveNames[Tone.Wave]:"倍音合成")+"  ・  "+SynthDesigner.Filters[Tone.Filter],
        _=>$"幅 {Master!.Width}%  ・  出力 {Master.Gain*.1:0.0} dB  ・  上限 {Master.Ceiling*.1:0.0} dB"
    };
    // Curves use relative ticks in a project. Recalling a preset can map
    // the same gesture to a shorter/longer destination without moving notes.
    internal MotionLane[]? Adapt(MotionLane[]? lanes,int length,bool resize)
    {
        if(!resize||length<=0||Ticks<=0||Ticks==length)return lanes.CopyLanes();
        return lanes?.Select(l=>l with{Points=l.Points.Select(p=>p with{
            Tick=(int)Clamp(Round((double)p.Tick*length/Ticks),-Motion.Limit,Motion.Limit)
        }).GroupBy(p=>p.Tick).Select(g=>g.Last()).ToArray()}).ToArray();
    }
}

internal sealed record PresetEntry(Guid Id,PresetKind Kind,string Name,string Description,bool Moves,DateTime Modified);
internal static class PresetFiles
{
    internal const string Suffix=".otopreset";
    internal static string Root=>Path.Combine(Studio.SettingsFolder,"Presets");
    internal static string Location(Guid id)=>Path.Combine(Root,id.ToString("N")+Suffix);
    const int Limit=64*1024*1024;
    internal static UserPreset Read(string path)
    {
        using var stream=File.OpenRead(path);
        if(stream.Length is <2 or >Limit)throw new InvalidDataException("プリセットの容量は 64 MB までです。");
        UserPreset? patch;
        try{patch=JsonSerializer.Deserialize<UserPreset>(stream);}
        catch(JsonException ex){throw new InvalidDataException("プリセットの形式が違います。",ex);}
        if(patch==null||!patch.Valid())throw new InvalidDataException("音色、エフェクト、パラメーターの値を確認してください。");
        return patch;
    }
    internal static UserPreset Load(Guid id)=>Read(Location(id));
    internal static IEnumerable<PresetEntry> List()
    {
        if(!Directory.Exists(Root))yield break;
        foreach(string path in Directory.EnumerateFiles(Root,"*"+Suffix)){
            if(!Guid.TryParseExact(Path.GetFileNameWithoutExtension(path),"N",out var id))continue;
            UserPreset preset;
            try{preset=Read(path);}
            catch(Exception ex)when(ex is IOException or UnauthorizedAccessException or InvalidDataException){continue;}
            yield return new(id,preset.Kind,preset.Name,preset.Description,preset.Moves,File.GetLastWriteTimeUtc(path));
        }
    }
    internal static void Write(string path,UserPreset patch)
    {
        if(!patch.Valid())throw new InvalidDataException("プリセット名と設定値を確認してください。");
        Atomic(path,tmp=>{
            using var stream=File.Create(tmp);JsonSerializer.Serialize(stream,patch);
            if(stream.Length>Limit)throw new InvalidDataException("プリセットに含まれるデータが 64 MB を超えています。");
        });
    }
    internal static Guid Save(UserPreset patch,Guid? replace=null)
    {
        Directory.CreateDirectory(Root);
        Guid id=replace??Guid.NewGuid();
        Write(Location(id),patch);return id;
    }
    internal static void Remove(Guid id)=>File.Delete(Location(id));
}

public partial class Studio
{
    internal PresetShelf Shelf {get;private set;}=null!;
    void BuildShelf()
    {
        Shelf=new(this);
        Workspace.AddTool("presets","マイプリセット","\uE8B7",Shelf);
        ModelChanged+=Shelf.Sync;
    }
    internal void OpenShelf(PresetKind kind,bool save=false)
    {
        Workspace.Activate("presets");Shelf.Select(kind);
        if(save)Shelf.Save();
    }
    internal int TargetLength=>ClipSelection is {} c?Song.ClipSpan(c):Max(0,Item.End-Item.From);
    internal UserPreset CapturePreset(PresetKind kind,string name,bool include)
    {
        var preset=new UserPreset{Kind=kind,Name=name.Trim(),Ticks=TargetLength};
        switch(kind){
            case PresetKind.Chain:
                if(Chain.Count==0)throw new InvalidDataException("保存するエフェクトを追加してください。");
                if(!FlushVst())throw new IOException(CaptureIssue);
                var list=Chain.Select(f=>f.Copy()).ToArray();
                if(!include)foreach(var e in list)e.Automation=null;
                return preset with{Chain=list};
            case PresetKind.Synth:
                if(!CanDesign)throw new InvalidDataException("保存するシンセアイテムを選択してください。");
                return preset with{Sound=Item.Sound,Tone=Item.Tone??SynthTone.Original,
                    Lanes=include?Item.Automation?.Where(l=>Motion.Synth.ContainsKey(l.Key)).ToArray().CopyLanes():null};
            default:return preset with{Ticks=0,Master=(Song.Mastering??new MasterTone()) with{Enabled=true}};
        }
    }
    internal bool RecallPreset(UserPreset preset,bool extra=false,bool resize=true)
    {
        if(!preset.Valid())throw new InvalidDataException("プリセットの値を確認してください。");
        string message="「"+preset.Name+"」を適用しました。";
        int length=TargetLength;
        switch(preset.Kind){
            case PresetKind.Chain:{
                if((extra?Chain.Count:0)+preset.Chain!.Length>32){Status("エフェクトは合計 32 個までです。");return false;}
                if(!extra&&Chain.Any(f=>f.External!=null)&&!FlushVst())return false;
                var list=preset.Chain.Select(f=>f.Copy()).ToList();
                foreach(var e in list)e.Automation=preset.Adapt(e.Automation,length,resize);
                int missing=list.Count(f=>f.External!=null&&Audio.Plugins.Catalog.Find(f.External.Id)==null);
                if(missing!=0)message+=$"　未登録の VST {missing} 件はファイルから登録してください。";
                CloseEffectsList();
                Edit(()=>{if(!extra)Chain.Clear();Chain.AddRange(list);SelectedEffect=list[0];});
                break;
            }
            case PresetKind.Synth:{
                Audio.StopPreview();
                if(extra||ClipSelection!=null||Item.Vocal||Item.Generator!=null||Item.Drums){
                    int tick=Min(Limit-1,Song.GridAt(PositionTick,GridTicks));
                    int span=Min(Limit-tick,Song.BarSpan(tick,Prefs.ItemBars));
                    AddPart(new MusicItem{Sound=preset.Sound,Tone=preset.Tone,Name=preset.Name,
                        Automation=preset.Adapt(preset.Lanes,span,resize),Span=span},tick);
                    message="シンセアイテム「"+preset.Name+"」を追加しました。";
                }else{
                    var lanes=preset.Adapt(preset.Lanes,length,resize);
                    Edit(()=>{
                        Item.Sound=preset.Sound;Item.Tone=preset.Tone;
                        var retained=Item.Automation?.Where(l=>!Motion.Synth.ContainsKey(l.Key)).ToList()??[];
                        if(lanes!=null)retained.AddRange(lanes);
                        Item.Automation=retained.Count>0?retained.ToArray():null;
                    });
                }
                Designer.Refresh(true);break;
            }
            case PresetKind.Master:Edit(()=>Song.Mastering=preset.Master);break;
        }
        Status(message);return true;
    }
}
