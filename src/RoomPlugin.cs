using System.Text.RegularExpressions;
namespace OtoRoom;

// .otoroomp v1 is data, never a path to an assembly, script or XAML.
// Package IDs identify installed copies. Local IDs survive renaming and reordering.
internal sealed record RoomPlugin
{
    public required int FormatVersion {get;init;}
    public required string Id {get;init;}
    public required string Name {get;init;}
    public required string Version {get;init;}
    public string Author {get;init;}="";
    public string Description {get;init;}="";
    public PluginInstrument[] Instruments {get;init;}=[];
    public PluginEffect[] Effects {get;init;}=[];
    public PluginWindow[] Windows {get;init;}=[];
    internal string Summary=>$"ウィンドウ {Windows.Length}　楽器 {Instruments.Length}　エフェクト {Effects.Length}";
    internal const string Extension=".otoroomp", Category="プラグイン";
    internal static bool IsFile(string path)=>string.Equals(Path.GetExtension(path),Extension,StringComparison.OrdinalIgnoreCase);
    internal static bool Key(string? s)=>s is {Length:>0 and <=48}&&char.IsAsciiLetterLower(s[0])&&
        s.All(c=>char.IsAsciiLetterLower(c)||char.IsAsciiDigit(c)||c is '-' or '.')&&
        char.IsAsciiLetterOrDigit(s[^1])&&!s.Contains("..");
    internal static bool Text(string? s,int max,bool empty=false)=>s!=null&&s.Length<=max&&(empty&&s.Length==0||!string.IsNullOrWhiteSpace(s))&&
        !s.Any(c=>char.IsControl(c)||c is >= '\u202a' and <= '\u202e' or >= '\u2066' and <= '\u2069');
    internal static void Require(bool ok,string message)
    {
        if(!ok)throw new InvalidDataException(message);
    }
    internal void Validate()
    {
        Require(FormatVersion==1,"formatVersion は 1 を指定してください。");
        Require(Key(Id),"id は小文字の英字で始め、英小文字・数字・ハイフン・ピリオドの 48 文字以内で指定してください。");
        Require(Text(Name,48)&&Text(Author,64,true)&&Text(Description,240,true),"name・author・description の文字数や改行を確認してください。");
        Require(Version!=null&&Regex.IsMatch(Version,@"\A[0-9]{1,4}\.[0-9]{1,4}\.[0-9]{1,4}\z"),"version は 1.0.0 の形式です。");
        Require(Instruments.Length<=32&&Effects.Length<=32&&Windows.Length<=8&&Instruments.Length+Effects.Length+Windows.Length>0,
            "楽器は 32 個、エフェクトは 32 個、ウィンドウは 8 個までです。合計 1 個以上を指定してください。");
        HashSet<string> ids=[];
        void Entry(PluginEntry? entry,string where){
            Require(entry!=null&&entry.ValidHeader(),where+" の id、name、tags、description を確認してください。");
            Require(ids.Add(entry!.Id),where+" の id が重複しています。　"+entry.Id);
        }
        for(int i=0;i<Instruments.Length;i++){
            var instrument=Instruments[i];string where=$"instruments[{i}]";
            Entry(instrument,where);
            Require(SynthTone.Supports(instrument.BaseSound),where+".baseSound にシンセの番号を指定してください。");
            Require(instrument.Tone is {Plugin:null} t&&t.Valid()&&(t.Harmonics==null||t.Blend>0),
                where+".tone の値を確認してください。倍音を使う場合は基音と blend を 1 以上にしてください。");
        }
        for(int i=0;i<Effects.Length;i++){
            var effect=Effects[i];string where=$"effects[{i}]";Entry(effect,where);
            if(effect.Problem() is {} error)throw new InvalidDataException(where+"　"+error);
        }
        for(int i=0;i<Windows.Length;i++){
            var window=Windows[i];string where=$"windows[{i}]";Entry(window,where);
            Require(window.Controls is {Length:>0 and <=32},where+".controls は 1〜32 個です。");
            for(int j=0;j<window.Controls.Length;j++){
                var control=window.Controls[j];
                Require(control!=null&&control.Valid(this),$"{where}.controls[{j}] の type、label、target または参照先を確認してください。");
            }
        }
    }
}

internal abstract record PluginEntry
{
    public required string Id {get;init;}
    public required string Name {get;init;}
    public string Tags {get;init;}="";
    public string Description {get;init;}="";
    internal bool ValidHeader()=>RoomPlugin.Key(Id)&&RoomPlugin.Text(Name,40)&&RoomPlugin.Text(Tags,100,true)&&RoomPlugin.Text(Description,180,true);
}
internal sealed record PluginWindow:PluginEntry
{
    public required PluginControl[] Controls {get;init;}
    internal string ToolId(string package)=>"plugin:"+package+"/"+Id;
}
internal sealed record PluginControl(string Type,string Label="",string Target="")
{
    internal bool Valid(RoomPlugin p)=>RoomPlugin.Text(Label,Type=="text"?240:48,true)&&Target!=null&&Type switch{
        "heading" or "text"=>Label!=""&&Target=="",
        "status" or "meter"=>Target==""&&Label=="",
        "instrument" or "preview" or "newInstrument"=>p.Instruments.Any(v=>v.Id==Target),
        "effect"=>p.Effects.Any(v=>v.Id==Target),
        "command"=>Target is "playPause" or "stop",
        "tool"=>Target is "roll" or "arrange" or "mix" or "sounds" or "fx" or "fxpanel" or "track" or "synth" or "utau" or "tune" or "master" or "beat" or "tempo" or "score",
        _=>false
    };
}
internal sealed record PluginInstrument:PluginEntry
{
    public int BaseSound {get;init;}=SynthBank.Start;
    public required SynthTone Tone {get;init;}
    internal SynthTone Patch(string package)=>Tone with{Plugin=new(package,Id,Name)};
}
internal sealed record PluginCredit(string Package,string Id,string Name)
{
    internal bool Valid()=>RoomPlugin.Key(Package)&&RoomPlugin.Key(Id)&&RoomPlugin.Text(Name,40);
    internal string Key=>Package+"/"+Id;
}

internal sealed record PluginStage(string Kind,int? A=null,int? B=null,int? Mix=null)
{
    internal static bool InRange(int? value,Knob? spec)=>value==null||spec!=null&&value>=spec.Low&&value<=spec.High;
    internal bool Valid()=>Kind!=null&&Effects.ByKey.TryGetValue(Kind,out var info)&&
        InRange(A,info.A)&&InRange(B,info.B)&&InRange(Mix,Motion.Mix);
    internal Effect Create()
    {
        var e=Effect.Create(Kind,Mix);
        e.A=A??e.A;e.B=B??e.B;return e;
    }
}
internal sealed record PluginLink(int Stage,string Param,int From,int To);
internal sealed record PluginKnob(string Name,int Initial,PluginLink[] Links)
{
    internal Knob Spec()=>new(Name,0,100,Initial," %");
}
internal sealed record PluginEffect:PluginEntry
{
    public int Mix {get;init;}=100;
    public required PluginStage[] Stages {get;init;}
    public required PluginKnob[] Knobs {get;init;}
    internal string? Problem()
    {
        if(!ValidHeader()||Mix is <0 or >100||Stages is not {Length:>=1 and <=6}||Knobs is not {Length:>=1 and <=2})
            return "mix は 0〜100、stages は 1〜6 段、knobs は 1〜2 個です。";
        for(int i=0;i<Stages.Length;i++)
            if(Stages[i]?.Valid()!=true)return $"stages[{i}] の内蔵エフェクトの種類または設定値が不正です。";
        HashSet<(int,string)> used=[];
        for(int i=0;i<Knobs.Length;i++){
            var k=Knobs[i];
            if(k==null||!RoomPlugin.Text(k.Name,16)||k.Initial is <0 or >100||k.Links is not {Length:>=1 and <=18})
                return $"knobs[{i}] の name、initial、links を確認してください。";
            for(int j=0;j<k.Links.Length;j++){
                var link=k.Links[j];string where=$"knobs[{i}].links[{j}]";
                if(link==null||link.Stage<0||link.Stage>=Stages.Length)return where+" の stage は 0 から数えます。";
                var info=Effects.ByKey[Stages[link.Stage].Kind];
                var spec=link.Param switch{"a"=>info.A,"b"=>info.B,"mix"=>Motion.Mix,_=>null};
                if(spec==null||!used.Add((link.Stage,link.Param)))return where+" の param が存在しないか、重複しています。";
                if(!PluginStage.InRange(link.From,spec)||!PluginStage.InRange(link.To,spec)||link.From==link.To)
                    return $"{where} の from と to は {spec.Low}〜{spec.High} の異なる値を指定してください。";
            }
        }
        return null;
    }
    internal Effect Create(string package)
    {
        var patch=new PluginFxPatch(package,this);
        return new(){Kind="otoroomp",Program=patch,Mix=Mix,A=Knobs[0].Initial,B=Knobs.ElementAtOrDefault(1)?.Initial??0};
    }
}

// A song contains a frozen copy of the sound program. It never installs
// a package or activates a UI when opening an unfamiliar project.
internal sealed record PluginFxPatch(string Package,PluginEffect Definition)
{
    EffectInfo? info;
    internal EffectInfo Info=>info??=new("otoroomp:"+Package+"/"+Definition.Id,Definition.Name,RoomPlugin.Category,
        Definition.Description.Length==0?string.Join(" → ",Definition.Stages.Select(s=>Effects.ByKey[s.Kind].Name)):Definition.Description,
        Definition.Tags,Definition.Mix,Definition.Knobs[0].Spec(),Definition.Knobs.ElementAtOrDefault(1)?.Spec());
    internal bool Valid()=>RoomPlugin.Key(Package)&&Definition!=null&&Definition.Problem()==null;
}
