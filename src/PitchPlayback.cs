using System.Runtime.CompilerServices;
using static System.Math;
namespace OtoRoom;

// Pitch-synchronous overlap/add. Intervals are measured in source frames,
// never in score ticks. Each synthesis pulse chooses the closest period
// of the original recording, using the same position for both channels.
// Nothing is resynthesized during rests, breaths or an unedited note.
internal sealed class PitchPlayback
{
    readonly record struct Pulse(double At,double Offset,double Slope);
    readonly record struct Run(int First,int Last,Pulse[] Pulses);
    readonly Run[] runs;
    readonly AudioAsset asset;
    // Share immutable plans across transport refreshes, splits and previews.
    // Undo snapshots can outlive playback, so they retain only a weak cache.
    static readonly ConditionalWeakTable<SingerPitch,WeakReference<Run[]>> compiled=new();
    int current,mark;
    internal PitchPlayback(AudioClip clip,SingerPitch correction)
    {
        asset=clip.Source;
        var reference=compiled.GetValue(correction,static _=>new(null!));
        if(reference.TryGetTarget(out var found)){runs=found;return;}
        var result=new List<Run>();
        var notes=correction.Regions;
        for(int i=0;i<notes.Length;i++){
            var n=notes[i];
            if(!n.Changed)continue;
            int j=i+1;
            while(j<notes.Length&&notes[j-1].End==notes[j].Start&&notes[j].Changed)j++;
            result.Add(Build(correction,i,j));i=j-1;
        }
        runs=[..result];reference.SetTarget(runs);
    }
    // Compile fractional period markers once outside Read. A short blend
    // between adjacent corrections keeps a legato phrase connected.
    static Run Build(SingerPitch pitch,int from,int until)
    {
        var notes=pitch.Regions;
        int first=notes[from].Start,last=notes[until-1].End;
        int size=(last-first)/PitchRegion.Hop;
        var input=new double[size];var output=new double[size];int k=0;
        double Prev(int i)=>notes[i].Corrected(notes[i].Trace.Length-1)-notes[i].Trace[^1];
        for(int i=from;i<until;i++){
            var n=notes[i];
            for(int j=0;j<n.Trace.Length;j++,k++){
                double cents=n.Trace[j],shift=n.Corrected(j)-cents;
                int remaining=n.Trace.Length-j;
                if(i>from&&j<2)shift+=(Prev(i-1)-shift)*(2-j)*.17;
                if(i+1<until&&remaining<=2)shift+=(notes[i+1].Corrected(0)-notes[i+1].Trace[0]-shift)*(3-remaining)*.17;
                input[k]=Synth.Rate/440.0*Pow(2,(6900-cents)/1200);
                output[k]=input[k]*Pow(2,-Clamp(shift,-1200,1200)/1200);
            }
        }
        double Period(double[] table,double pos){
            double f=Clamp((pos-first)/PitchRegion.Hop-.5,0,size-1);
            int left=(int)f;return table[left]+(table[Min(size-1,left+1)]-table[left])*(f-left);
        }
        double Next(double[] table,double pos)=>pos+Period(table,pos+Period(table,pos)*.5);
        double src=first,dest=first,next=Next(input,src);
        var pulses=new List<Pulse>();
        while(true){
            while((src+next)*.5<dest){src=next;next=Next(input,src);}
            // A very large downward shift would repeat two periods inside
            // each analysis window. Gradually relax formant locking there.
            double ratio=Period(input,src)/Period(output,dest);
            double slope=(ratio-1)*Clamp((Abs(Log2(ratio))-.30)*1.65,0,1);
            pulses.Add(new(dest,src-dest,slope));
            if(dest>=last)break;
            dest=Next(output,dest);
        }
        return new(first,last,[..pulses]);
    }
    (double L,double R) ReadAt(double x,int lo,int hi)
    {
        int at=(int)x;
        if(at<lo+1||at>=hi-2)return asset.Stereo16(Clamp(at,lo,hi-1));
        var a=asset.Stereo16(at-1);var b=asset.Stereo16(at);
        var c=asset.Stereo16(at+1);var d=asset.Stereo16(at+2);
        double t=x-at;
        double Cubic(double w,double x,double y,double z)=>x+.5*t*(y-w+t*(2*w-5*x+4*y-z+t*(3*(x-y)+z-w)));
        return(Cubic(a.L,b.L,c.L,d.L),Cubic(a.R,b.R,c.R,d.R));
    }
    internal (int L,int R) Read(int frame)
    {
        var dry=asset.Stereo16(frame);
        if(runs.Length==0)return dry;
        if(frame<runs[current].First&&current>0||frame>=runs[current].Last&&current+1<runs.Length){
            if(frame>=runs[current].Last&&frame<runs[current+1].First||
               frame<runs[current].First&&frame>=runs[current-1].Last)return dry;
            int a=0,b=runs.Length-1;
            while(a<b){int m=(a+b)/2;if(frame<runs[m].Last)b=m;else a=m+1;}
            current=a;mark=0;
        }
        var run=runs[current];
        if(frame<run.First||frame>=run.Last)return dry;
        var p=run.Pulses;
        if(frame<p[mark].At||frame>=p[mark+1].At){
            if(mark+2<p.Length&&frame>=p[mark+1].At&&frame<p[mark+2].At)mark++;
            else if(mark>0&&frame<p[mark].At&&frame>=p[mark-1].At)mark--;
            else{
                int a=0,b=p.Length-2;
                while(a<b){int m=(a+b)/2;if(frame<p[m+1].At)b=m;else a=m+1;}
                mark=a;
            }
        }
        var x=p[mark];var y=p[mark+1];
        // Crossfade at the edges of a *correction*, never at a crop or
        // render boundary. A cut through a vowel must not pull it out of tune.
        int lo=run.First,hi=run.Last;
        double px=frame+x.Offset+(frame-x.At)*x.Slope,py=frame+y.Offset+(frame-y.At)*y.Slope;
        var l=ReadAt(px,lo,hi);var r=ReadAt(py,lo,hi);
        double t=(frame-x.At)/(y.At-x.At);
        double w=.5-.5*Cos(PI*t);
        double fade=Clamp(Min(frame-lo,hi-frame-1)/529d,0,1);
        fade*=fade*(3-2*fade);
        int Blend(int d,double a,double b)=>(int)Round(Clamp(d+fade*(a+w*(b-a)-d),-32767,32767));
        return(Blend(dry.L,l.L,r.L),Blend(dry.R,l.R,r.R));
    }
}
