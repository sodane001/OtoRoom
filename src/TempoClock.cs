using System.Text.Json.Serialization;
using static System.Math;
namespace OtoRoom;

// Changes use absolute musical time. A meter event opens a new measure, even
// when a MIDI file contains an incomplete pickup. BPM changes need not line
// up with a beat. A null field inherits the last change of that kind.
public sealed record TempoChange(int Tick,int? Bpm=null,int? Numerator=null,int? Denominator=null)
{
    internal bool Valid=>Tick>0&&Tick<MaxBars*16*(Whole/2)&&
        (Bpm==null||Bpm is >=30 and <=300)&&
        (Numerator is int n&&Denominator is int d?ValidMeter(n,d):Numerator==null&&Denominator==null&&Bpm!=null);
}
internal readonly record struct Measure(int Index,int Start,int End,int Numerator,int Denominator)
{
    public int Length=>End-Start;
    public int Pulse=>Whole/Denominator;
    public int BeatAt(int tick)=>Start+Max(0,tick-Start)/Pulse*Pulse;
    // Compound metre groups every three eighths. In an odd metre give
    // 5/8 the natural 3+2 pulse, and 7/8 the common 2+2+3 pulse.
    internal int AccentAt(int tick)
    {
        int offset=tick-Start;
        if(offset==0)return 3;
        if(offset<0||tick>=End||offset%Pulse!=0)return 0;
        int beat=offset/Pulse;
        if(Denominator>=8){
            if(Numerator>=6&&Numerator%3==0)return beat%3==0?2:1;
            if(Numerator==5)return beat==3?2:1;
            if(Numerator==7)return beat is 2 or 4?2:1;
        }
        return Numerator>=4&&Numerator%2==0&&beat==Numerator/2?2:1;
    }
    public string Signature=>$"{Numerator}/{Denominator}";
}

// An immutable clock is shared by a single render. Fractions are accumulated
// in double precision and rounded only at the audio boundary, so no samples
// are gained or lost through a long series of short tempo changes.
internal sealed class TempoClock
{
    readonly record struct Speed(int Tick,double Sample,int Bpm,double Slope);
    readonly record struct Meter(int Tick,int Index,int N,int D)
    {
        internal int Length=>N*(Whole/D);
    }
    readonly Speed[] speeds;
    readonly Meter[] meters;
    readonly int[] boundaries;
    internal bool Variable=>boundaries.Length!=0;
    internal bool MixedMeter=>meters.Length!=1;
    internal bool HasTempo=>speeds.Length!=1;
    internal const int MaxChanges=16384;
    static double Slope(int bpm)=>Synth.Rate*60.0/(Beat*bpm);
    internal TempoClock(int bpm,int n,int d,TempoChange[]? changes=null)
    {
        if(bpm is <30 or >300||!ValidMeter(n,d)||changes?.Length>MaxChanges)
            throw new InvalidDataException("テンポと拍子の範囲を確認してください。");
        List<Speed> speed=[new(0,0,bpm,Slope(bpm))];
        List<Meter> meter=[new(0,0,n,d)];
        boundaries=new int[changes?.Length??0];
        int previous=0;
        for(int i=0;i<boundaries.Length;i++){
            var c=changes![i];
            if(c==null||!c.Valid||c.Tick<=previous)throw new InvalidDataException("テンポマップの位置、BPM、拍子を確認してください。");
            previous=c.Tick;
            var last=speed[^1];
            double sample=last.Sample+(c.Tick-last.Tick)*last.Slope;
            boundaries[i]=(int)Round(sample);
            if(c.Bpm is {} next)speed.Add(new(c.Tick,sample,next,Slope(next)));
            if(c.Numerator is {} count){
                var m=meter[^1];
                int bar=m.Index+(c.Tick-m.Tick+m.Length-1)/m.Length;
                meter.Add(new(c.Tick,bar,count,c.Denominator!.Value));
            }
        }
        speeds=speed.ToArray();meters=meter.ToArray();
    }
    int SpeedAt(double tick)
    {
        int lo=0,hi=speeds.Length;
        while(hi>lo+1){int mid=(lo+hi)/2;if(speeds[mid].Tick<=tick)lo=mid;else hi=mid;}
        return lo;
    }
    int SpeedAtFrame(double frame)
    {
        int lo=0,hi=speeds.Length;
        while(hi>lo+1){int mid=(lo+hi)/2;if(speeds[mid].Sample<=frame)lo=mid;else hi=mid;}
        return lo;
    }
    internal int NextBoundary(int frame)
    {
        if(!Variable)return int.MaxValue;
        int next=Array.BinarySearch(boundaries,frame);
        next=next<0?~next:next+1;
        return next<boundaries.Length?boundaries[next]:int.MaxValue;
    }
    internal int Tempo(int tick)=>speeds[SpeedAt(tick)].Bpm;
    internal double Sample(double tick)
    {
        ref readonly var s=ref speeds[SpeedAt(tick)];
        return s.Sample+(tick-s.Tick)*s.Slope;
    }
    internal int Frame(int tick)=>(int)Round(Sample(tick));
    internal double Tick(double frame)
    {
        ref readonly var s=ref speeds[SpeedAtFrame(frame)];
        return s.Tick+(frame-s.Sample)/s.Slope;
    }
    // At the first sample of a rounded boundary use the new tempo, including
    // when the ideal crossing would be a fraction of a sample later.
    internal int FloorTick(int frame)
    {
        int tick=(int)Floor(Tick(frame));
        return Round(Sample(tick+1))<=frame?tick+1:tick;
    }
    internal int AtOrAfter(double frame)
    {
        int t=(int)Floor(Tick(frame));
        return Round(Sample(t))>=frame?t:t+1;
    }
    internal int ClipEnd(int start,int frames)=>AtOrAfter((double)Frame(start)+frames);
    internal int LastStart(int limit,int frames)=>Max(0,FloorTick(Frame(limit)-frames));
    int ByBar(int index)
    {
        int lo=0,hi=meters.Length;
        while(hi>lo+1){int mid=(lo+hi)/2;if(meters[mid].Index<=index)lo=mid;else hi=mid;}
        return lo;
    }
    int ByTick(int tick)
    {
        int lo=0,hi=meters.Length;
        while(hi>lo+1){int mid=(lo+hi)/2;if(meters[mid].Tick<=tick)lo=mid;else hi=mid;}
        return lo;
    }
    internal int BarStart(int index)
    {
        ref readonly var m=ref meters[ByBar(index)];
        return m.Tick+(index-m.Index)*m.Length;
    }
    internal int BarIndex(int tick)
    {
        ref readonly var m=ref meters[ByTick(tick)];
        return m.Index+Max(0,tick-m.Tick)/m.Length;
    }
    internal Measure At(int tick)
    {
        int i=ByTick(tick);
        ref readonly var m=ref meters[i];
        int delta=Max(0,tick-m.Tick)/m.Length;
        int start=m.Tick+delta*m.Length,end=start+m.Length;
        if(i+1<meters.Length)end=Min(end,meters[i+1].Tick);
        return new(m.Index+delta,start,end,m.N,m.D);
    }
    internal Measure Bar(int index)=>At(BarStart(index));
    internal double Fraction(double tick)
    {
        var b=At((int)tick);
        return b.Index+(tick-b.Start)/b.Length;
    }
    internal double FromFraction(double bar)
    {
        int i=Max(0,(int)Floor(bar));var b=Bar(i);
        return b.Start+(bar-i)*b.Length;
    }
    internal double ShiftPulses(double start,double beats)
    {
        if(!MixedMeter)return start+beats*(Whole/meters[0].D);
        double t=start;
        while(beats>0&&t<=BarStart(MaxBars)){
            var m=At((int)t);
            double take=Min(beats,(m.End-t)/m.Pulse);
            if(take>=beats)return t+beats*m.Pulse;
            beats-=take;t=m.End;
        }
        return t+beats*At((int)t).Pulse;
    }
    internal double BeatsBetween(double start,double end)
    {
        if(!MixedMeter)return (end-start)/(Whole/meters[0].D);
        double count=0;
        while(start<end){
            var m=At((int)start);double next=Min(end,m.End);
            count+=(next-start)/m.Pulse;start=next;
        }
        return count;
    }
    internal int EndBars(int tick,int count)=>(int)Round(FromFraction(Fraction(tick)+count));
    internal int CountTo(int tick)=>tick<=0?0:BarIndex(tick-1)+1;
    internal string Position(int tick)
    {
        var m=At(tick);int t=Max(0,tick-m.Start);
        return $"{m.Index+1:000} . {t/m.Pulse+1} . {t%m.Pulse:00}";
    }
}
public sealed partial class Song
{
    TempoClock? timing;
    int initialTempo=112,initialNumerator=4,initialDenominator=4;
    TempoChange[]? changes;
    public int Bpm {get=>initialTempo;set{if(value!=initialTempo){initialTempo=value;timing=null;}}}
    public int Numerator {get=>initialNumerator;set{if(value!=initialNumerator){initialNumerator=value;timing=null;}}}
    public int Denominator {get=>initialDenominator;set{if(value!=initialDenominator){initialDenominator=value;timing=null;}}}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public TempoChange[]? TempoMap {
        get=>changes==null?null:[..changes];
        set{changes=value is {Length:>0}?[..value]:null;timing=null;}
    }
    internal TempoClock Clock=>timing??=new(Bpm,Numerator,Denominator,changes);
    internal IReadOnlyList<TempoChange> Changes=>changes??Array.Empty<TempoChange>();
    internal int LastChange=>changes==null?0:changes[^1].Tick+1;
    internal int TempoAt(int tick)=>Clock.Tempo(tick);
    internal Measure MeasureAt(int tick)=>Clock.At(tick);
    internal double BarCount(int start,int end)=>Clock.Fraction(end)-Clock.Fraction(start);
    internal int BarSpan(int start,int bars)=>Max(1,Clock.EndBars(start,bars)-start);
    internal int ClipEnd(AudioClip c)=>Clock.ClipEnd(c.Tick,c.Frames);
    internal int ClipSpan(AudioClip c)=>ClipEnd(c)-c.Tick;
    internal int FrameSpan(int start,int end)=>Frame(end)-Frame(start);
    internal string TimeAt(int tick)
    {
        var span=TimeSpan.FromSeconds(Clock.Sample(tick)/Synth.Rate);
        return $"{(int)span.TotalMinutes:00}:{span.Seconds:00}.{span.Milliseconds/10:00}";
    }
    internal Song TimingCopy()=>new(){Bpm=Bpm,Mastering=Mastering,Master=Master,Bars=Bars,Numerator=Numerator,Denominator=Denominator,TempoMap=changes,Tracks=[]};
    internal IEnumerable<int> Beats(int start,int end)
    {
        for(int at=MeasureAt(start).BeatAt(start);at<=end;){
            yield return at;
            var bar=MeasureAt(at);at=Min(bar.End,at+bar.Pulse);
        }
    }
}
