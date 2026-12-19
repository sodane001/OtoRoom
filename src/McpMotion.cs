using System.Text.Json;
using System.Text.Json.Nodes;
using static OtoRoom.McpArgs;
namespace OtoRoom;

public partial class Studio
{
    static readonly JsonSerializerOptions CamelMcp=new(){PropertyNamingPolicy=JsonNamingPolicy.CamelCase};
    static object McpData<T>(T value)=>JsonSerializer.SerializeToNode(value,CamelMcp)!;
    static object? HumanData(VocalHumanize? value)=>value==null?null:McpData(value);
    static object McpPointData(MotionPoint p)=>new{tick=p.Tick,value=p.Value,method=p.Method.ToString().ToLowerInvariant(),bend=p.Bend,count=p.Count};
    static JsonObject McpRow(JsonNode? node,params string[] keys)
    {
        var row=node as JsonObject??throw new ArgumentException("Expected an object");
        foreach(var entry in row)Require(keys.Contains(entry.Key)&&entry.Value!=null,"Invalid entry "+entry.Key);
        return row;
    }
    static T McpChoice<T>(JsonObject a,string key,string fallback) where T:struct,Enum
    {
        string text=a.Str(key,fallback);
        Require(Enum.TryParse<T>(text,true,out var e)&&Enum.IsDefined(e)&&text==e.ToString().ToLowerInvariant(),"Invalid "+key);
        return e;
    }
    static MotionPoint[] McpPoints(JsonObject input,int maxTick,int low,int high,int maxCount)
    {
        var points=input["points"]?.AsArray()??throw new ArgumentException("points is required");
        Require(points.Count>=1&&points.Count<=maxCount,"Too few or too many points");
        int last=-1;
        return points.Select(node=>{
            var p=McpRow(node,"tick","value","method","bend","count");
            int tick=p.Int("tick",-1,last+1,maxTick);
            last=tick;
            return new MotionPoint(tick,p.Int("value",int.MinValue,low,high),McpChoice<MotionKind>(p,"method","linear"),
                p.Int("bend",0,-100,100),p.Int("count",2,1,128));
        }).ToArray();
    }
    void McpTempo(string op,JsonObject a)
    {
        Require(!a.ContainsKey("bar")||!a.ContainsKey("tick"),"Choose either a bar or a tick");
        int at=a.ContainsKey("bar")?Song.Clock.BarStart(a.Int("bar",1,1,MaxBars)-1):a.Int("tick",PositionTick,0,Limit-1);
        bool remove=op=="remove";
        bool bpm=a.ContainsKey("bpm"),meter=a.ContainsKey("numerator");
        Require(meter==a.ContainsKey("denominator"),"Set numerator and denominator together");
        if(op=="clearRange"){
            Require(!meter&&!bpm&&!new[]{"remove","startBpm","shape","interval"}.Any(a.ContainsKey)
                &&(a.ContainsKey("endTick")!=a.ContainsKey("endBar")),"Specify a range only");
            int end=a.ContainsKey("endBar")?Song.Clock.BarStart(a.Int("endBar",1,1,MaxBars)-1):a.Int("endTick",0,0,Limit-1);
            int restore=Song.TempoAt(Math.Max(0,at-1));
            Require(end>at&&ChangeRamp(new(at,end,restore,restore,Clear:true)),"No BPM to remove or invalid range");
            return;
        }
        if(op=="ramp"){
            Require(!meter&&bpm&&!a.ContainsKey("remove")&&(a.ContainsKey("endTick")!=a.ContainsKey("endBar")),"Specify a target BPM and either endTick or endBar");
            int end=a.ContainsKey("endBar")?Song.Clock.BarStart(a.Int("endBar",1,1,MaxBars)-1):a.Int("endTick",0,0,Limit-1);
            var method=a.Str("shape","ease") switch{
                "linear"=>MotionKind.Linear,"ease"=>MotionKind.Ease,"accelerate"=>MotionKind.Accelerate,
                "decelerate"=>MotionKind.Decelerate,_=>throw new ArgumentException("Invalid ramp shape")
            };
            int step=a.Str("interval","fine") switch{"fine"=>0,"beat"=>1,"bar"=>2,_=>throw new ArgumentException("Invalid ramp interval")};
            var change=new TempoRamp(at,end,a.Int("startBpm",Song.TempoAt(at),30,300),a.Int("bpm",0,30,300),method,step);
            Require(end>at&&ChangeRamp(change),"Check start, end, BPM and available project length");
            return;
        }
        Require(!new[]{"endTick","endBar","startBpm","shape","interval"}.Any(a.ContainsKey),"These arguments are for tempo ramps only");
        if(remove){
            Require(!bpm&&!meter&&at!=0,"Cannot delete the initial tempo or set and delete at once");
            string what=a.Str("remove","both");
            Require(ChangeTime(at,null,null,null,what!="meter",what!="tempo"),"No change or project length exceeded");
        }else{
            Require((bpm||meter)&&!a.ContainsKey("remove"),"Specify a BPM or meter");
            int? speed=bpm?a.Int("bpm",0,30,300):null;
            int? n=meter?a.Int("numerator",0,1,16):null,d=meter?a.Int("denominator",0,2,16):null;
            if(meter)Require(Song.MeasureAt(at).Start==at&&ValidMeter(n!.Value,d!.Value),"Specify a supported meter at a bar start");
            var entry=at==0?new TempoChange(0,Song.Bpm,Song.Numerator,Song.Denominator):Song.Changes.FirstOrDefault(p=>p.Tick==at);
            if(entry!=null&&(!bpm||entry.Bpm==speed)&&(!meter||entry.Numerator==n&&entry.Denominator==d))return;
            Require(ChangeTime(at,speed,n,d),"Invalid tempo map or project length limit reached");
        }
    }
    static IMotion MotionTarget(JsonObject a,MusicItem item,AudioClip? clip)
    {
        Require(clip==null||!a.ContainsKey("item"),"Choose a clip or item");
        if(a.Flag("generator")){
            Require(clip==null&&!a.ContainsKey("effect"),"Choose an instrument or effect");
            return item.Generator??throw new ArgumentException("No VST instrument on this item");
        }
        if(a.ContainsKey("effect")){
            var chain=clip?.Effects??item.Effects;return chain[a.Id("effect",chain.Count)];
        }
        return (IMotion?)clip??item;
    }
    object ReadMotion(JsonObject a,MusicItem item,AudioClip? clip)
    {
        var owner=MotionTarget(a,item,clip);
        int first=clip?.Tick??item.From,length=clip!=null?Song.ClipSpan(clip):Math.Max(0,item.End-first);
        var lanes=owner.Automation??[];
        if(a.ContainsKey("key")){
            string key=a.Str("key");
            var lane=lanes.FirstOrDefault(l=>l.Key==key);
            var spec=Motion.Definition(owner,key)??throw new ArgumentException("Invalid parameter");
            return new{first,length,key,initial=Motion.Initial(owner,key),enabled=lane?.Enabled,parameter=McpData(spec),
                points=Page(a,(lane?.Points??[]).Select(McpPointData))};
        }
        IEnumerable<string> fields;
        if(owner is Effect fx){
            var controls=new List<string>{"Mix"};
            if(fx.External==null){controls.Add("A");if(fx.Info.B!=null)controls.Add("B");}
            else if(Audio.Plugins.Get(fx) is {} host)controls.AddRange(host.Controls.Select(p=>"Vst."+p.Id));
            fields=controls;
        }else fields=owner is MusicItem{Vocal:false,Generator:null}&&SynthTone.Supports(item.Sound)?
            Motion.Item.Keys.Concat(Motion.Synth.Keys):Motion.Item.Keys;
        var indexed=lanes.ToDictionary(l=>l.Key);
        return new{first,length,fields=Page(a,fields.Union(indexed.Keys).Select(key=>{
            var lane=indexed.GetValueOrDefault(key);
            return new{key,parameter=McpData(Motion.Definition(owner,key)),initial=Motion.Initial(owner,key),
                enabled=lane?.Enabled,points=lane?.Points.Length??0};
        }))};
    }
    void McpMotion(string op,JsonObject a)
    {
        FocusTarget(a,true);
        var owner=MotionTarget(a,Item,ClipSelection);
        string key=a.Str("key",null,32);
        var spec=Motion.Definition(owner,key)??throw new ArgumentException("Unknown motion key for this item");
        var existing=owner.Automation?.FirstOrDefault(l=>l.Key==key);
        MotionLane? next=null;
        if(op is "set" or "merge"){
            Require(ClipSelection!=null||Item.Listed,"Select an existing item with a duration");
            Require(!Motion.Synth.ContainsKey(key)||CanDesign,"Select an editable synthesizer");
            if(owner is Effect fx&&Motion.ParameterId(key,out uint id))
                Require(Audio.Plugins.Get(fx)?.Controls.Any(c=>c.Id==id)==true||existing!=null,"Choose an available plug-in control");
            int span=TargetLength;
            var points=McpPoints(a,span,spec.Low,spec.High,Motion.MaxPoints);
            if(op=="merge"&&existing!=null){
                var update=points.Select(p=>p.Tick).ToHashSet();
                points=existing.Points.Where(p=>!update.Contains(p.Tick)).Concat(points).OrderBy(p=>p.Tick).ToArray();
            }
            Require(points.Length<=Motion.MaxPoints&&(existing!=null||(owner.Automation?.Length??0)<Motion.MaxLanes),"Motion limit reached");
            next=new(key,points,a.Flag("enabled",existing?.Enabled??true));
        }else{
            Require(!a.ContainsKey("points")&&existing!=null,"Choose a single existing lane");
            if(op=="enable")next=existing! with{Enabled=a.Flag("enabled",true)};
        }
        if(existing!=null&&next!=null&&existing.Enabled==next.Enabled&&existing.Points.SequenceEqual(next.Points))return;
        Edit(()=>owner.SetLane(key,next));
    }
}
