using System.Text.Json.Serialization;

namespace OtoRoom;

// Horizontal positions are thousandths of the note length. Pitch corrections
// stay attached to the note on a tempo change, move, transpose or resize.
public readonly record struct PitchPoint(int At,int Cents);
public sealed class PitchEnvelope:IEquatable<PitchEnvelope>
{
    public const int MaxPoints=128;
    public IReadOnlyList<PitchPoint> Points {get;}
    readonly PitchPoint[] samples;
    readonly int hash;
    [JsonConstructor]
    public PitchEnvelope(IReadOnlyList<PitchPoint> points)
    {
        if(points==null||points.Count is <1 or >MaxPoints)throw new InvalidDataException("ピッチの制御点は 1〜128 個にしてください。");
        int prev=-1;
        var value=new HashCode();
        foreach(var p in points){
            if(p.At<=prev||p.At>1000||p.Cents is <-1200 or >1200)
                throw new InvalidDataException("ピッチの制御点は時間順に、±1200 cent 以内で指定してください。");
            prev=p.At;value.Add(p);
        }
        hash=value.ToHashCode();
        Points=Array.AsReadOnly(points.ToArray());
        var v=Points.ToList();
        if(v[0].At>0)v.Insert(0,new(0,0));
        if(v[^1].At<1000)v.Add(new(1000,0));
        samples=v.ToArray();
    }
    public bool Equals(PitchEnvelope? other)=>ReferenceEquals(this,other)||other!=null&&hash==other.hash&&Points.SequenceEqual(other.Points);
    public override bool Equals(object? obj)=>obj is PitchEnvelope e&&Equals(e);
    public override int GetHashCode()=>hash;
    internal double Evaluate(double phase)
    {
        double x=Math.Clamp(phase*1000,0,1000);
        int left=0,right=samples.Length-1;
        while(right-left>1){
            int mid=(left+right)/2;
            if(samples[mid].At<=x)left=mid;else right=mid;
        }
        var a=samples[left];var b=samples[right];
        return a.Cents+(b.Cents-a.Cents)*VoiceCurve.Ease((x-a.At)/(b.At-a.At));
    }
}

// The voice cache, history and clipboard can share this immutable data.
// An unset option follows the current style. A manual zero suppresses the
// corresponding automatic effect without affecting the other parameters.
public sealed record NoteTuning
{
    public int? StartPercent {get;init;}
    public int? RateTenths {get;init;}
    public int? AttackMs {get;init;}
    public int? Fall {get;init;}
    public bool Straight {get;init;}
    public bool NoScoop {get;init;}
    public PitchEnvelope? Pitch {get;init;}
    // Per-syllable expression transferred between engines. 50 is neutral.
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public int? StartPower {get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public int? EndPower {get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public int? LeadingDepth {get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public int? FollowingDepth {get;init;}
    internal static readonly NoteTuning Default=new();
    internal bool Valid()=>(StartPercent is null or >=0 and <=100)&&(RateTenths is null or >=20 and <=120)
            &&(AttackMs is null or >=10 and <=500)&&(Fall is null or >=-1200 and <=1200)
            &&(StartPower is null or >=0 and <=100)&&(EndPower is null or >=0 and <=100)
            &&(LeadingDepth is null or >=0 and <=100)&&(FollowingDepth is null or >=0 and <=100);
}
public sealed partial class Note
{
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public NoteTuning? Tuning {get;set;}
    [JsonIgnore] internal NoteTuning Tune=>Tuning??NoteTuning.Default;
    internal void ApplyTuning(NoteTuning options)=>Tuning=options==NoteTuning.Default?null:options;
    internal void ClearTuning(){Tuning=null;Detune=Slide=Vibrato=0;}
}
