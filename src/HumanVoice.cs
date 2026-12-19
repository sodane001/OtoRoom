using System.Text.Json.Serialization;
using static System.Math;
namespace OtoRoom;

// Variation is stored as musical intent, never as displaced MIDI notes.
// Seeded values are local to a syllable. Seeking, background renders and
// exporting stems must all hear the same performance.
public sealed record VocalHumanize(int Timing=13,int Pitch=8,int Seed=1)
{
    internal bool Valid()=>Timing is >=0 and <=55&&Pitch is >=0 and <=40&&Seed is >=0 and <=99999;
    internal string Hint=>$"タイミング ±{Timing} ms　音程 ±{Pitch} cent　パターン {Seed}";
}
public sealed partial class Note
{
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public VocalHumanize? Humanize {get;set;}
}
public sealed partial class MusicItem
{
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public VocalHumanize? Humanize {get;set;}
}

internal readonly record struct VocalTiming(int Start,int End,int Shift,int Pitch,int Seed)
{
    internal int Span=>End-Start;
    // An ordinary deterministic integer mixer. Unlike HashCode, it does not
    // change with the process. No global random stream couples adjacent voices.
    internal static double Random(int n)
    {
        uint v=unchecked((uint)n+0x9e3779b9);
        v=unchecked((v^(v>>16))*0x7feb352d);
        v=unchecked((v^(v>>15))*0x846ca68b);
        return ((v^(v>>16))&0xffffff)/8388607.5-1;
    }
    internal static VocalTiming[] Plan(MusicItem item,Note[] notes,Func<int,int> clock)
    {
        var plan=new VocalTiming[notes.Length];
        var metre=clock.Target switch{Song song=>song.Clock,TempoClock c=>c,_=>null};
        int from=item.From;
        int anchor=clock(from),key=0;
        for(int i=0;i<notes.Length;i++){
            var n=notes[i];
            int at=clock(n.Tick),end=clock(n.End);
            plan[i]=new(at,end,0,0,0);
            if(VoiceCurve.Rest(n)||VocalPhrasing.Stop(n)||VocalBreath.Is(n))continue;
            var controls=n.Humanize??item.Humanize;
            bool linked=i>0&&VoiceCurve.Linked(notes[i-1],n,clock)&&!VocalPhrasing.Stop(notes[i-1]);
            bool tied=linked&&VocalPhrasing.Tie(n);
            if(!tied)key=unchecked((n.Tick-from)*63647+n.Pitch*571);
            if(controls==null||controls.Pitch+controls.Timing==0)continue;
            int seed=unchecked(key+controls.Seed*16807);
            int offset=0;
            if(controls.Timing>0&&!tied){
                int accent=metre?.At(n.Tick).AccentAt(n.Tick)??((n.Tick-from)%Beat==0?2:0);
                // Downbeats stay steadier. Away from a pulse there is a
                // gentle push after an upward leap and room for a release.
                double push=linked?Clamp((notes[i-1].Pitch-n.Pitch)*.031,-.18,.18):.19;
                double amount=Clamp(.82*Random(seed)+push,-1,1)*(accent switch{3=>.54,2=>.68,1=>.80,_=>1});
                int limit=Min(VocalTake.Ms(controls.Timing),Max(0,(end-at)/5));
                int earliest=anchor;
                if(i>0){
                    var preceding=plan[i-1];
                    earliest=linked?preceding.Start+Max(1,preceding.Span*4/5):preceding.End;
                }
                int latest=i+1<notes.Length?Min(end-1,clock(notes[i+1].Tick)-1):end-1;
                if(earliest<=at&&latest>=at)offset=Clamp((int)Round(amount*limit),earliest-at,latest-at);
                // Preserve the original overlap or separation at the shared
                // boundary, including the few ticks of an imported legato.
                if(linked&&offset!=0){
                    var previous=plan[i-1];
                    if(previous.Span+offset>0)plan[i-1]=previous with{End=previous.End+offset};
                    else offset=0;
                }
            }
            plan[i]=new(at+offset,end,offset,controls.Pitch,seed);
        }
        return plan;
    }
}

internal readonly partial record struct VoiceCurve
{
    double HumanCents(double seconds)
    {
        if(Wander==0||Breath||Tune.Pitch!=null)return 0;
        double age=(Phrase.Active?Phrase.Age:0)+seconds;
        double span=Phrase.Active?Phrase.Duration:Length;
        // A stable centre with slowly wandering intonation and a smaller,
        // faster fluctuation. No periodic LFO and no sudden pitch steps.
        double position=age*3.38,inner=age*9.31;
        int i=(int)Floor(position),j=(int)Floor(inner);
        static double SpanAt(int key,int n,double t)
        {
            double a=VocalTiming.Random(unchecked(key+n)),b=VocalTiming.Random(unchecked(key+n+1));
            return a+(b-a)*Ease(t-n);
        }
        double cent=.38*VocalTiming.Random(unchecked(WanderSeed-121))+ .46*SpanAt(WanderSeed+37,i,position)+
            .16*SpanAt(WanderSeed-317,j,inner);
        double edge=Ease(age/.026)*Ease((span-age)/.037);
        return Wander*edge*cent;
    }
}
