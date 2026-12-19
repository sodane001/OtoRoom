using static System.Math;
namespace OtoRoom;

// WORLD works on bounded windows. Extend a performance without growing
// the native analysis matrices or repeating a bend from an earlier beat.
internal sealed partial class VocalTake
{
    const int Window=12*Rate;
    internal const int Capacity=3*Window;
    // A looping middle must not repeat an emotion sweep or a manual bend.
    // For authored envelopes, cover up to four minutes with the same small
    // synthesis windows. Extremely long drones retain the bounded loop path.
    internal static int RenderLength(int total,VoiceCurve curve)=>
        total<=20*Window&&(curve.Morphing||curve.PitchMotion!=null||curve.Tune.Pitch!=null)
            ?total:Min(Capacity,total);
    internal static double Age(double sample,int extra)=>sample<Capacity/2?sample:sample+extra;
    bool Synthesize(float[] parameters,int rows,double[] source,double[] pitch,float[] output,double[]? air,double[]? tract)
    {
        int count=output.Length;
        if(count<=Window)return RenderStyledVoice(parameters,rows,fft,source,pitch,source.Length,output,count,air,tract)==1;
        // The final window must have enough room to settle. Align block
        // boundaries to analysis frames and include the previous overlap.
        int parts=(int)Ceiling(count/(11.0*Rate));
        int stride=count/parts/441*441;
        const int overlap=Rate/20;
        for(int j=0;j<parts;j++){
            int offset=stride*j;
            int length=j==parts-1?count-offset:stride+overlap;
            int at=(int)(offset/Step),n=1+(int)Ceiling(length/Step);
            var wave=new float[length];
            if(RenderStyledVoice(parameters,rows,fft,source[at..(at+n)],pitch[at..(at+n)],n,wave,length,air?[at..(at+n)],tract?[at..(at+n)])!=1)return false;
            if(j==0){wave.CopyTo(output,0);continue;}
            int aligned=VocalSustain.Stitch(output,offset,wave,0,pitch[at+5]);
            Array.Copy(wave,aligned,output,offset+aligned,length-aligned);
        }
        return true;
    }
}

// Long, unmodulated notes use a loop. Keep the real attacks and
// releases, including their automation. Repeat a phase-matched interval
// in the middle, where a sustained vowel changes most slowly.
internal sealed class VocalSustain
{
    const int Rate=Synth.Rate,Blend=Rate/20,End=VocalTake.Capacity/2-Rate/10;
    const int Restart=VocalTake.Capacity/2+Rate/10;
    readonly float[] wave,exit;
    readonly int skip,loop;
    readonly double lift;
    internal VocalSustain(float[] wave,RenderKey key)
    {
        this.wave=wave;
        var c=key.Curve;
        skip=key.Early+c.Duration-wave.Length;
        int period=(int)Round(Round(2*c.Speed)*Rate/c.Speed);
        int at=End-Blend;
        double hz=c.Hertz((at+Blend*.5-key.Early)/Rate,true);
        var join=VocalJoin.Measure(wave,at,wave,Blend,hz,at-period);
        loop=period+join.Delay;lift=join.Compensation;
        exit=new float[Settle];
        for(int i=0;i<Blend;i++)exit[i]=Repeat(skip+Restart+i);
        hz=c.Hertz((skip+Restart+Blend*.5-key.Early)/Rate,true);
        Stitch(exit,0,wave,Restart,hz);
    }
    float Repeat(int age)
    {
        if(age>=End)age=End-loop+(age-End)%loop;
        if(age<=End-Blend)return wave[age];
        double phase=(age-End+Blend)/(double)Blend;
        return (float)(wave[age]*VocalJoin.Fade(1-phase,lift)+wave[age-loop]*VocalJoin.Fade(phase,lift));
    }
    internal float Sample(int age)
    {
        int index=age-skip;
        if(index<Restart)return Repeat(age);
        if(index<Restart+Settle)return exit[index-Restart];
        return wave[index];
    }

    // Crossfade on matching pulses. Recover the fractional delay gradually
    // and land back on the exact musical clock before the next window.
    const int Settle=4*Rate;
    internal static int Stitch(float[] output,int first,float[] input,int start,double hz)
    {
        var join=VocalJoin.Measure(output,first,input,Blend,hz,start);
        for(int i=0;i<Settle;i++){
            double delay=i<Blend?join.Delay:join.Delay*(1-VoiceCurve.Ease((i-Blend)/(double)(Settle-Blend)));
            double p=start+i-delay;
            int at=(int)Floor(p);
            double v;
            if(at<start)v=0;
            else if(i<Blend||delay==0)v=input[at];
            else{
                double t=p-at,a=input[at-1],b=input[at],c=input[at+1],d=input[at+2];
                v=b+.5*t*(c-a+t*(2*a-5*b+4*c-d+t*(3*(b-c)+d-a)));
            }
            if(i<Blend){
                double u=Clamp((i-join.Delay)/(double)(Blend-join.Delay),0,1);
                v=v*VocalJoin.Fade(u,join.Compensation)+output[first+i]*VocalJoin.Fade(1-u,join.Compensation);
            }
            output[first+i]=(float)v;
        }
        return Settle;
    }
}
