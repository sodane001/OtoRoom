using static System.Math;
using System.Text.Json.Serialization;
namespace OtoRoom;

// The two ends of a transition control a single vocal tract and a single
// oscillator. The style changes over *note* time. Vibrato still runs on the
// held syllable's clock, even if that syllable spans several written pitches.
internal readonly record struct VoiceMood(
    double Rate,double Shape,double Launch,double Drop,double Attack,double Glide,double Delay,
    double Rise,double Stress,double Opening,double Shade,double Tail,double Air=0)
{
    internal static VoiceMood For(VoiceStyle style)=>style switch{
        //                         Hz   pitch  cent  fall   scoop glide  vib    rise accent start   shelf  end   air
        VoiceStyle.Soft=>     new(4.85,  .79,  -26,  1,    .113, 1.13, .58,  .100, .130, -.190, -.220, .116),
        VoiceStyle.Strong=>   new(5.80, 1.18,  -39,  1,    .069,  .83, .39,  .038, .285,  .064,  .025, .054),
        VoiceStyle.Whisper=>  new(4.60,  .43,  -32,  1,    .121, 1.17, .69,  .126, .104, -.165, -.045, .144,1),
        VoiceStyle.Emotional=>new(5.48, 1.23,  -32,  1,    .119, 1.12, .405, .096, .296, -.118, -.078, .112),
        VoiceStyle.Sad=>      new(4.54, 1.12,  -27,  1.54, .135, 1.26, .50,  .127, .139, -.165, -.174, .157,.38),
        VoiceStyle.Happy=>    new(5.94,  .84,  -35,   .36, .073,  .91, .43,  .061, .303,  .015,  .030, .078),
        VoiceStyle.Wistful=>  new(5.05, 1.32,  -46,  1.20, .143, 1.17, .33,  .118, .236, -.137, -.106, .135,.26),
        VoiceStyle.Angry=>    new(6.12,  .91,  -58,   .67, .052,  .72, .54,  .039, .398,  .097,  .066, .046),
        _=>                   new(5.30, 1.00,  -32,  1,    .092, 1.00, .49,  .064, .203, -.064, -.092, .083)
    };
}

public sealed partial class EmotionCurve:IEquatable<EmotionCurve>
{
    // Same motion vocabulary as the item automation editor, with normalized
    // note positions. Never expose the mutable array held by the render key.
    public const int MaxPoints=128;
    public VoiceStyle Low {get;}
    public VoiceStyle High {get;}
    public IReadOnlyList<MotionPoint> Points {get;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public EmotionRange? Range {get;}
    readonly MotionLane lane;
    readonly int hash;
    internal double Rate {get;}
    internal double Delay {get;}
    internal bool HasAir {get;}
    [JsonConstructor]
    public EmotionCurve(VoiceStyle low,VoiceStyle high,IReadOnlyList<MotionPoint> points,EmotionRange? range=null)
    {
        if(!Enum.IsDefined(low)||!Enum.IsDefined(high)||low==VoiceStyle.Manual||high==VoiceStyle.Manual||low==high)
            throw new InvalidDataException("感情カーブには異なる 2 つの歌い方を指定してください。");
        if(points==null||points.Count is <1 or >MaxPoints)
            throw new InvalidDataException("感情カーブには 1 ～ 128 個の点を置けます。");
        if(range?.Valid==false)throw new InvalidDataException("感情カーブの音符の範囲を確認してください。");
        Low=low;High=high;Range=range;
        var key=new HashCode();key.Add(low);key.Add(high);key.Add(range);
        int last=-1;
        foreach(var p in points){
            if(p==null||p.Tick<=last||p.Tick>1000||p.Value is <0 or >100||!Enum.IsDefined(p.Method)||
                p.Bend is < -100 or >100||p.Count is <1 or >128)
                throw new InvalidDataException("感情カーブの点を時間順に、0 ～ 100% の範囲で指定してください。");
            last=p.Tick;key.Add(p);
        }
        hash=key.ToHashCode();
        lane=new("Emotion",points.ToArray());
        Points=Array.AsReadOnly(lane.Points);
        // One common vibrato phase avoids the comb-like cancellations caused
        // by crossfading two independently pitched vowels. A constant curve
        // uses the exact rate and delay of the selected style.
        var a=VoiceMood.For(low);var b=VoiceMood.For(high);
        double mix=0;
        for(int i=0;i<64;i++)mix+=Weight((i+.5)/64)/64;
        Rate=a.Rate+(b.Rate-a.Rate)*mix;Delay=a.Delay+(b.Delay-a.Delay)*mix;
        HasAir=a.Air>0||b.Air>0;
    }
    internal double Weight(double phase)=>lane.Value((Range?.Time(phase)??phase)*1000)*.01;
    internal string Label=>VocalDelivery.Of(Low).Label+" ↔ "+VocalDelivery.Of(High).Label;
    public override int GetHashCode()=>hash;
    public bool Equals(EmotionCurve? other)=>ReferenceEquals(this,other)||other!=null&&hash==other.hash&&
        Low==other.Low&&High==other.High&&Range==other.Range&&Points.SequenceEqual(other.Points);
    public override bool Equals(object? other)=>other is EmotionCurve value&&Equals(value);
    internal static EmotionCurve Rise(VoiceStyle a=VoiceStyle.Whisper,VoiceStyle b=VoiceStyle.Strong)=>
        new(a,b,[new(0,0,MotionKind.Ease),new(1000,100)]);
}

public sealed partial class Note
{
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public EmotionCurve? Emotion {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool AutoBreath {get;set;}
}

internal readonly partial record struct VoiceCurve
{
    internal bool Morphing=>Emotion!=null&&!Breath&&Auto>0;
    VoiceCurve AsLow=>As(Emotion!.Low);
    VoiceCurve AsHigh=>As(Emotion!.High);
    double Cross(double seconds,double a,double b)=>a+(b-a)*Emotion!.Weight(seconds/Length);
    VoiceCurve As(VoiceStyle style)
    {
        var preset=VocalDelivery.Of(style);
        // A singer's local power remains a relative trim on both endpoints.
        int trim=LocalPower??100;
        return this with{Style=style,CycleRate=Emotion!.Rate,CycleDelay=Emotion.Delay,Emotion=null,
            LocalPower=(int)Round(preset.Power*trim*.01),Strength=Min(150,(int)Round(Strength*(preset.Strength??100)*.01))};
    }
    double Intent(double t)
    {
        if(!Phrased||Breath||CustomPitch||Tune.NoScoop||Tune.Fall.HasValue||Slide!=0)return 0;
        double span=Phrase.Duration,age=Phrase.Age+t,u=Clamp(age/span,0,1);
        double a=Max(0,age-Phrase.Lead/Rate);
        double lift=Ease(a/Min(.115,span*.27)),relax=Ease((u-.58)/.42);
        double center=Sin(PI*u);
        double extra=Style switch{
            VoiceStyle.Sad=>-5*center-(Phrase.Cadence?13:6)*relax,
            VoiceStyle.Happy=>(11+6*Phrase.Accent)*lift*(1-Ease((u-.22)/.42))+(Phrase.Cadence?8:5)*relax,
            VoiceStyle.Wistful=>-9*(1-lift)+(13+4*Phrase.Accent)*center-(Phrase.Cadence?22:9)*relax,
            VoiceStyle.Angry=>19*lift*(1-Ease((a-.065)/.155))+4*center+5*Sin(Tau*7.1*age)*center,
            _=>0
        };
        return extra*Auto*Ease((span-.065)/.19);
    }
    double ExpressionVolume(double age,double span)
    {
        double u=Clamp(age/span,0,1),on=Ease(age/Max(.001,Min(.158,span*.30)));
        double arc=Sin(PI*u),leave=Ease((u-.52)/.48);
        return Style switch{
            VoiceStyle.Sad=>-.061+.064*arc-.149*leave,
            VoiceStyle.Happy=>.107*on*(1-Ease((u-.36)/.56))-.052*leave,
            VoiceStyle.Wistful=>-.038+.176*arc*arc-.089*(1-on)-.082*leave,
            VoiceStyle.Angry=>.048+.163*(1-Ease((age-.038)/.131))+.022*Sin(Tau*6.9*age)*arc,
            _=>0
        };
    }
}
