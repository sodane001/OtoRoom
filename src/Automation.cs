using static System.Math;
using System.Text.Json.Serialization;
using System.Globalization;
namespace OtoRoom;

// Each point specifies how to move TO the next point. Outside the curve,
// hold the closest end value. All positions are local score ticks, even on
// audio clips. Trimming can leave recoverable points beyond a visible edge.
public enum MotionKind { Linear,Hold,Ease,Accelerate,Decelerate,Curve,Smooth,Repeat,Return,Wave,Steps,Bounce,Random,RandomSmooth }
public sealed record MotionPoint(int Tick,int Value,MotionKind Method=MotionKind.Linear,int Bend=0,int Count=2);
public sealed record MotionLane(string Key,MotionPoint[] Points,bool Enabled=true)
{
    internal bool Valid(Knob? k)
    {
        if(k==null||Points is not {Length:>0 and <=Motion.MaxPoints})return false;
        int last=int.MinValue;
        foreach(var p in Points){
            if(p==null||p.Tick is < -Motion.Limit or >Motion.Limit||p.Tick<=last||
               p.Value<k.Low||p.Value>k.High||!Enum.IsDefined(p.Method)||p.Bend is < -100 or >100||p.Count is <1 or >128)return false;
            last=p.Tick;
        }
        return true;
    }
    internal int Index(double tick)
    {
        int low=0,high=Points.Length;
        while(high>low){int mid=(low+high)>>1;if(Points[mid].Tick<=tick)low=mid+1;else high=mid;}
        return low-1;
    }
    static double Tangent(MotionPoint a,MotionPoint b,MotionPoint c)
    {
        double v=(double)(b.Value-a.Value)/(b.Tick-a.Tick),w=(double)(c.Value-b.Value)/(c.Tick-b.Tick);
        return v*w>0?2*v*w/(v+w):0;
    }
    // Address the same sequence by subdivision so seeking and offline rendering
    // reproduce the exact same irregular motion. Do not store mutable RNG state.
    static double Variable(double u,int count,bool smooth)
    {
        static double Target(int i,int divisions){
            if(i<=0)return 0;
            if(i>=divisions)return 1;
            uint n=unchecked((uint)(i*173173+divisions*131));
            n=unchecked((n^(n>>16))*0x7feb352du);
            n=unchecked((n^(n>>15))*0x846ca68bu);
            return .04+.92*((n^(n>>16))/(double)uint.MaxValue);
        }
        double pos=u*count;
        int left=(int)pos;
        double a=Target(left,count);
        if(!smooth)return a;
        double t=pos-left;
        return a+(Target(left+1,count)-a)*t*t*(3-2*t);
    }
    internal double Value(double tick)
    {
        if(tick<=Points[0].Tick)return Points[0].Value;
        if(tick>=Points[^1].Tick)return Points[^1].Value;
        int i=Index(tick);
        var p=Points[i];var q=Points[i+1];
        double u=(tick-p.Tick)/(q.Tick-p.Tick),v=1-u;
        // Monotone Hermite tangents avoid overshooting a normalized plug-in
        // parameter or introducing a new extremum between adjacent points.
        if(p.Method==MotionKind.Smooth){
            double d=q.Tick-p.Tick,left=i==0?0:d*Tangent(Points[i-1],p,q);
            double right=i+2>=Points.Length?0:d*Tangent(p,q,Points[i+2]);
            return Clamp(p.Value+(q.Value-p.Value)*u*u*(3-2*u)+u*v*(v*left-u*right),
                Min(p.Value,q.Value),Max(p.Value,q.Value));
        }
        double x=p.Method switch{
            MotionKind.Hold=>0,
            MotionKind.Ease=>.5-.5*Cos(PI*u),
            MotionKind.Accelerate=>u*u,
            MotionKind.Decelerate=>1-v*v,
            MotionKind.Curve=>p.Bend>0?Pow(u,1+p.Bend*.05):1-Pow(v,1-p.Bend*.05),
            MotionKind.Repeat=>u*p.Count%1,
            MotionKind.Return=>1-Abs((u*(2*p.Count-1))%2-1),
            MotionKind.Wave=>.5-.5*Cos(PI*u*(2*p.Count-1)),
            MotionKind.Steps=>Floor(u*p.Count)/p.Count,
            MotionKind.Bounce=>1-v*v*Abs(Cos(PI*u*p.Count)),
            MotionKind.Random=>Variable(u,p.Count,false),
            MotionKind.RandomSmooth=>Variable(u,p.Count,true),
            _=>u
        };
        return p.Value+(q.Value-p.Value)*x;
    }
    internal MotionLane WithPoint(MotionPoint point,int? replace=null)=>this with{
        Points=Points.Where(p=>p.Tick!=replace&&p.Tick!=point.Tick).Append(point).OrderBy(p=>p.Tick).ToArray()
    };
}

internal interface IMotion
{
    MotionLane[]? Automation {get;set;}
}
public sealed partial class MusicItem:IMotion
{
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public MotionLane[]? Automation {get;set;}
    internal bool Audible=>Gain>0||Automation.Active("Gain")!=null;
    internal void TrimMotion(int delta)
    {
        this.ShiftMotion(delta);Generator?.ShiftMotion(delta);
        foreach(var fx in Effects)fx.ShiftMotion(delta);
    }
}
public sealed partial class AudioClip:IMotion
{
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public MotionLane[]? Automation {get;set;}
    internal bool Audible=>Gain>0||Automation.Active("Gain")!=null;
    internal void TrimMotion(int delta)
    {
        this.ShiftMotion(delta);
        foreach(var fx in Effects)fx.ShiftMotion(delta);
    }
}
public sealed partial class Effect:IMotion
{
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public MotionLane[]? Automation {get;set;}
    internal bool Audible=>Mix>0||Automation.Active("Mix")!=null;
}

internal static class Motion
{
    internal const int MaxPoints=16384,MaxLanes=240,Limit=Note.MaxSpan*16;
    internal static readonly string[] Methods=["直線移動","瞬間移動","加減速移動","加速移動","減速移動","曲線移動","滑らかに補間","反復移動","往復移動","振動","階段移動","バウンド","ランダム移動","なめらかランダム"];
    internal static readonly Dictionary<string,Knob> Item=new(){
        ["Gain"]=new("音量",0,200,100," %"),["Pan"]=new("パン",-100,100,0),["Pitch"]=new("音程",-2400,2400,0," ct")
    };
    internal static readonly Dictionary<string,Knob> Synth=new(){
        ["Blend"]=new("波形の混合",0,100,0," %"),["Spread"]=new("広がり",0,48,8," ct"),["Drive"]=new("歪み",0,100,0," %"),
        ["Octave"]=new("オクターブ",-2,2,0),["Fine"]=new("微調整",-100,100,0," ct"),["Volume"]=new("出力",-24,12,0," dB"),
        ["Attack"]=new("立ち上がり",1,4000,5," ms"),["Decay"]=new("減衰時間",1,6000,400," ms"),
        ["Sustain"]=new("持続音量",0,100,80," %"),["Release"]=new("余韻",5,4000,210," ms"),
        ["Cutoff"]=new("カットオフ",30,19000,3800," Hz"),["Resonance"]=new("共鳴",0,100,12," %"),
        ["Rate"]=new("揺れの速さ",1,180,8," Hz",.1),["Depth"]=new("揺れの深さ",0,100,0," %")
    };
    internal static readonly Knob Mix=new("適用量",0,100,100," %");
    internal static readonly Knob Vst=new("VST",0,10000,0," %",.01);
    internal static bool ParameterId(string key,out uint id)
    {
        id=0;
        return key.StartsWith("Vst.",StringComparison.Ordinal)&&uint.TryParse(key.AsSpan(4),NumberStyles.None,CultureInfo.InvariantCulture,out id)
            &&key.Length==4+id.ToString(CultureInfo.InvariantCulture).Length;
    }
    internal static Knob? Definition(IMotion owner,string key)
    {
        if(owner is Effect fx){
            if(key=="Mix")return Mix;
            if(fx.Kind=="vst")return ParameterId(key,out _)?Vst:null;
            if(fx.Program!=null)return key=="A"?fx.Info.A:key=="B"?fx.Info.B:null;
            if(fx.Kind==null||!Effects.ByKey.TryGetValue(fx.Kind,out var info))return null;
            return key=="A"?info.A:key=="B"?info.B:null;
        }
        if(Item.TryGetValue(key,out var field))return field;
        return owner is MusicItem?Synth.GetValueOrDefault(key):null;
    }
    internal static int Initial(IMotion owner,string key)
    {
        if(owner is Effect fx)return key=="Mix"?fx.Mix:key=="A"?fx.A:key=="B"?fx.B:0;
        if(owner is AudioClip clip)return key=="Gain"?clip.Gain:key=="Pan"?clip.Pan:0;
        var m=(MusicItem)owner;
        var t=m.Tone??SynthTone.Original;
        var env=t.Envelope(Patches.All[m.Sound]);
        int value=key switch{
            "Gain"=>m.Gain,"Pan"=>m.Pan,"Blend"=>t.Blend,"Spread"=>t.Spread,"Drive"=>t.Drive,
            "Octave"=>t.Octave,"Fine"=>t.Fine,"Volume"=>t.Volume,"Attack"=>(int)Round(env.Attack*1000),
            "Decay"=>(int)Round(env.Decay*1000),"Sustain"=>(int)Round(env.Sustain*100),"Release"=>(int)Round(env.Release*1000),
            "Cutoff"=>t.Cutoff,"Resonance"=>t.Resonance,"Rate"=>t.Rate,"Depth"=>t.Depth,_=>0
        };
        var spec=Definition(owner,key);
        return spec==null?value:Clamp(value,spec.Low,spec.High);
    }
    internal static bool ValidMotion(this IMotion owner)
    {
        var lanes=owner.Automation;
        if(lanes==null)return true;
        if(lanes.Length>MaxLanes)return false;
        var used=new HashSet<string>(StringComparer.Ordinal);
        return lanes.All(l=>l?.Key is {Length:>0 and <=32}&&used.Add(l.Key)&&l.Valid(Definition(owner,l.Key)));
    }
    internal static MotionLane[]? CopyLanes(this MotionLane[]? lanes)=>lanes?.Select(l=>l with{Points=[..l.Points]}).ToArray();
    internal static MotionLane? Active(this MotionLane[]? lanes,string key)
    {
        if(lanes!=null)foreach(var l in lanes)if(l.Enabled&&l.Key==key)return l;
        return null;
    }
    internal static void ShiftMotion(this IMotion owner,int delta)
    {
        if(delta==0||owner.Automation==null)return;
        owner.Automation=owner.Automation.Select(l=>l with{
            Points=l.Points.Select(p=>p with{Tick=Clamp(p.Tick+delta,-Limit,Limit)}).DistinctBy(p=>p.Tick).ToArray()
        }).ToArray();
    }
    internal static void SetLane(this IMotion owner,string key,MotionLane? lane)
    {
        var list=owner.Automation?.Where(x=>x.Key!=key).ToList()??[];
        if(lane!=null&&lane.Points.Length>0){
            if(lane.Key!=key||!lane.Valid(Definition(owner,key))||list.Count>=MaxLanes)
                throw new InvalidDataException("中間点の位置・数値・個数を確認してください。");
            list.Add(lane);
        }
        owner.Automation=list.Count>0?list.ToArray():null;
    }
    internal static double LocalTick(TempoClock clock,int frame,int start)
    {
        double t=clock.Tick(frame),i=Round(t);
        return Abs(t-i)<.007&&clock.Frame((int)i)==frame?i-start:t-start;
    }
}
