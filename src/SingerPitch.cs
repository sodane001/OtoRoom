using System.Collections.Immutable;
using System.Runtime.InteropServices;
using System.Text.Json.Serialization;
using static System.Math;
namespace OtoRoom;

// Pitch positions stay in decoded source coordinates. All edits replace
// immutable regions. Undo, duplicates and split clips share the analysis.
public sealed record PitchRegion(int Start,ImmutableArray<short> Trace,int Center,int Shift=0,int Strength=0)
{
    internal const int Hop=Synth.Rate/100;
    internal int End=>Start+Trace.Length*Hop;
    internal int Target=>Center+Shift;
    internal bool Changed=>Shift!=0||Strength!=0;
    internal bool Meets(AudioClip clip)=>Start<clip.In+clip.Frames&&End>clip.In;
    internal double Corrected(int i)=>Trace[i]+Shift+(Center-Trace[i])*Strength*.01;
    internal PitchRegion Slice(int first,int length)
    {
        var t=Trace.Slice(first,length);
        int midpoint=Median(t);
        int shift=Shift+(int)Round((Center-midpoint)*Strength*.01);
        return new(Start+first*Hop,t,midpoint,Clamp(shift,-1200,1200),Strength);
    }
    internal static int Median(ImmutableArray<short> t)
    {
        int margin=Min(7,t.Length/5);
        var a=t.AsSpan(margin,t.Length-2*margin).ToArray();
        Array.Sort(a);return (a[(a.Length-1)/2]+a[a.Length/2]+1)/2;
    }
    internal PitchRegion Tune(ScaleGuide? scale,int amount,int stabilize)
    {
        int key=Clamp((int)Round(Center/100d,MidpointRounding.AwayFromZero),0,127);
        if(scale!=null){
            int top=scale.Nearest(key,1),bottom=scale.Nearest(key,-1);
            key=Abs(top*100-Center)<Abs(bottom*100-Center)?top:bottom;
        }
        return this with{Shift=(int)Round((key*100-Center)*Clamp(amount,0,100)*.01),Strength=Clamp(stabilize,0,100)};
    }
}

public sealed record SingerPitch(ImmutableArray<PitchRegion> Regions,bool Bypass=false)
{
    internal bool Audible=>!Bypass&&Regions.Any(n=>n.Changed);
    internal bool Valid(int frames)
    {
        if(Regions.IsDefaultOrEmpty||Regions.Length>100000)return false;
        int prev=0;
        foreach(var n in Regions){
            if(n is null||n.Start<prev||n.Trace.IsDefault||n.Trace.Length is <3 or >600000||
               n.Start>frames-n.Trace.Length*PitchRegion.Hop||n.Center is <3300 or >8600||
               n.Shift is < -1200 or >1200||n.Strength is <0 or >100||
               n.Trace.Any(v=>v is <3300 or >8600))return false;
            prev=n.End;
        }
        return true;
    }
    internal SingerPitch Edit(HashSet<int> selected,AudioClip clip,Func<PitchRegion,PitchRegion> edit)=>
        this with{Regions=[..Regions.Select((n,i)=>n.Meets(clip)&&(selected.Count==0||selected.Contains(i))?edit(n):n)]};
    internal SingerPitch? Split(int id,int frame)
    {
        if(id<0||id>=Regions.Length)return null;
        var n=Regions[id];
        int first=(int)Round((frame-n.Start)/(double)PitchRegion.Hop);
        if(first<3||n.Trace.Length-first<3)return null;
        return this with{Regions=Regions.SetItem(id,n.Slice(0,first)).Insert(id+1,n.Slice(first,n.Trace.Length-first))};
    }
}

public sealed partial class AudioClip
{
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public SingerPitch? Correction {get;set;}
}

internal static class SingerAnalysis
{
    [DllImport("OtoRoom.Voice.dll",CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32)]
    static extern int MeasureSinger([In]float[] pcm,int count,[Out]float[] hz,int capacity);
    const int Hop=PitchRegion.Hop;
    internal static SingerPitch? Detect(AudioClip clip,CancellationToken token=default,IProgress<int>? progress=null)
    {
        int steps=clip.Frames/Hop;
        if(steps<5)return null;
        const int body=600,padding=28;
        float[] pcm=new float[(body+2*padding)*Hop],hz=new float[body+2*padding];
        var trace=new short[steps];
        for(int begin=0;begin<steps;begin+=body){
            token.ThrowIfCancellationRequested();
            int start=Max(0,begin-padding),end=Min(steps,begin+body+padding);
            int count=(end-start)*Hop,offset=clip.In+start*Hop;
            // Keep the centre when possible. Hard-panned or phase-inverted
            // stereo takes use the stronger side instead of cancelling out.
            double left=0,right=0,mid=0;
            for(int i=0;i<count;i+=4){
                var (l,r)=clip.Source.Stereo16(offset+i);
                left+=(double)l*l;right+=(double)r*r;mid+=(double)(l+r)*(l+r);
            }
            if(Max(left,right)>.08*count){
                bool side=mid<.25*Max(left,right);
                for(int i=0;i<count;i++){
                    var (l,r)=clip.Source.Stereo16(offset+i);
                    pcm[i]=(side?left>right?l:r:(l+r)*.5f)/32768f;
                }
                int measured=MeasureSinger(pcm,count,hz,hz.Length);
                if(measured!=end-start)throw new InvalidDataException("声の高さを解析できませんでした。");
                for(int i=begin;i<Min(steps,begin+body);i++){
                    double f=hz[i-start];
                    if(f is >=61 and <=1100)trace[i]=(short)Round(6900+1200*Log2(f/440));
                }
            }
            progress?.Report(Min(steps,begin+body)*100/steps);
        }
        token.ThrowIfCancellationRequested();
        var notes=Divide(trace,clip.In);
        return notes.Length==0?null:new(notes);
    }

    internal static ImmutableArray<PitchRegion> Divide(short[] trace,int origin)
    {
        // Only bridge single-cycle errors when both neighbours are voiced.
        // Breaths, plosives, sustained slides and natural vibrato survive.
        int count=trace.Length;
        for(int i=1;i<count-1;i++){
            int a=trace[i-1],b=trace[i+1];
            if(a>0&&b>0&&Abs(a-b)<80&&Abs(a-trace[i])>200)trace[i]=(short)((a+b)/2);
        }
        var result=ImmutableArray.CreateBuilder<PitchRegion>();
        void Add(int start,int until)
        {
            if(until-start<5)return;
            var t=ImmutableArray.Create(trace,start,until-start);
            result.Add(new(origin+start*Hop,t,PitchRegion.Median(t)));
        }
        for(int begin=0;begin<count;){
            if(trace[begin]==0){begin++;continue;}
            int end=begin+1;
            while(end<count&&trace[end]!=0)end++;
            int first=begin;
            // Compare adjacent sustained plateaux, not rounded MIDI notes.
            // The inner windows reject a few staggered transition frames.
            for(int i=begin+5;i<=end-5;i++){
                if(i-first<5)continue;
                int gap=Abs(trace[i]-trace[i-1]);
                if(gap>=255){Add(first,i);first=i;continue;}
                int left=Min(10,i-first),right=Min(10,end-i);
                double a=0,b=0;
                for(int j=i-left;j<i;j++)a+=trace[j];
                for(int j=i;j<i+right;j++)b+=trace[j];
                a/=left;b/=right;
                if(Abs(a-b)<77||gap<10)continue;
                double middle=.5*(a+b);
                if((trace[i-1]-middle)*(trace[i]-middle)>0)continue;
                if(Abs(a-b)<135){
                    if(i-first<8||end-i<8||Abs(trace[i-left]-a)>50||Abs(trace[i+right-1]-b)>50)continue;
                    if(gap<23&&Abs(trace[i+2]-trace[i-3])<67)continue;
                }
                Add(first,i);first=i;
            }
            Add(first,end);begin=end;
        }
        return result.ToImmutable();
    }
}
