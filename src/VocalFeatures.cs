using static System.Math;
namespace OtoRoom;

// Per-alias landmarks in analysis frames. Distinguish the preceding pitched
// vowel, a closure and the consonant proper, instead of shrinking a recorded
// VCV as one block when the score runs faster than the original take.
internal sealed class VocalFeatures
{
    readonly float[] cents;
    internal readonly int ProtectedFrames;
    internal bool Reliable=>cents.Length!=0;
    internal VocalFeatures(float[] source,int frames,int fft,int pre,int fixedAt,int tail)
    {
        int stride=fft+3,bins=fft/2+1;
        int beat=Clamp((int)Round(pre/220.5),0,frames-1);
        int first=Clamp(Max(beat+9,(int)Round(fixedAt/220.5)),beat,frames-1);
        int last=Clamp((int)(tail/220.5),first,frames-1);
        if(beat>=8){
            int low=Max(1,beat-36),end=Min(frames-1,beat+3);
            bool noise=false;int quiet=0,start=end,bursts=0;
            double peak=1e-10;
            double Power(int i)
            {
                int j=i*stride;double sum=0;
                for(int k=1;k<=bins;k+=2)sum+=source[j+k];
                return sum;
            }
            for(int i=low;i<Min(frames,beat+10);i++)peak=Max(peak,Power(i));
            for(int i=end;i>=low;i--){
                int j=i*stride;
                double v=Power(i),air=source[j+bins+1];
                bool hiss=source[j]==0||air>.72f;
                if(!hiss&&v>peak*.00023){
                    double top=0;
                    for(int k=1+(int)(fft*4600d/Synth.Rate)/2*2;k<=bins;k+=2)top+=source[j+k];
                    hiss=top/v>.41;
                }
                if(hiss&&v>peak*.00032){start=i;noise=true;bursts++;quiet=0;}
                else if(noise&&++quiet>1||!noise&&i<beat-8)break;
            }
            if(bursts>=2&&start<beat-1)ProtectedFrames=Clamp((int)Round(pre-(start-1.5)*220.5),0,pre);
        }
        cents=[];
        if(last-first<12)return;
        bool Voiced(int i)=>source[i*stride] is >=72 and <=970&&source[i*stride+bins+1]<.74;
        var valid=Enumerable.Range(first,last-first+1).Where(Voiced).Select(i=>(double)source[i*stride]).Order().ToArray();
        if(valid.Length<Max(8,(last-first)*.55))return;
        double pitch=valid[valid.Length/2];
        if(valid.Count(y=>Abs(y/pitch-1)<.053)<.72*valid.Length)return;
        cents=new float[frames];
        // Recover deviations from each singer's own median only, never the
        // recorded key. Median rejection keeps creaks and octave flips out.
        Span<double> window=stackalloc double[9];
        for(int i=beat+8;i<=last;i++){
            int fill=0;
            for(int j=Max(i-4,beat+5);j<=Min(last,i+4);j++){
                if(!Voiced(j))continue;
                double value=1200*Log2(source[j*stride]/pitch);
                if(Abs(value)<130)window[fill++]=value;
            }
            if(fill<5)continue;
            var set=window[..fill];set.Sort();
            double hz=set[fill/2],spread=set[^2]-set[1];
            double reliability=1-VoiceCurve.Ease((spread-31)/65);
            double envelope=VoiceCurve.Ease((i-beat-8)/12d)*VoiceCurve.Ease((last-i)/14d);
            cents[i]=(float)(11.5*Tanh(hz/36)*reliability*envelope);
        }
        // Smooth the confidence falloff at a boundary of voiced/unvoiced data.
        for(int i=1;i<last;i++)cents[i]=.36f*cents[i]+.64f*cents[i-1];
        for(int i=last-1;i>0;i--)cents[i]=.36f*cents[i]+.64f*cents[i+1];
    }
    internal double Deviation(double frame)
    {
        if(frame<0||frame>=cents.Length-1)return 0;
        int i=(int)frame;
        return cents[i]+(cents[i+1]-cents[i])*(frame-i);
    }
    internal double Consonant(double progress,double from,double pre,double lead,double automatic)
    {
        progress=Clamp(progress,0,1);
        double span=pre-from,baseTime=from+span*progress;
        if(ProtectedFrames<=0||automatic<=0||span<=lead||lead<VocalTake.Ms(19)||ProtectedFrames>=span*.79)return baseTime;
        // Give the release or fricative a larger share of a compressed
        // pre-utterance. Preserve enough of the prior vowel for the blend.
        double initial=lead*ProtectedFrames/span;
        double need=1-VoiceCurve.Ease((initial-VocalTake.Ms(15))/VocalTake.Ms(47));
        double target=Min(Min(ProtectedFrames*1.04,lead*.65),initial+need*Min(lead*.21,VocalTake.Ms(19)));
        if(target<=initial)return baseTime;
        double split=1-target/lead,mark=pre-ProtectedFrames;
        // Hold the first part steady for a phase-aligned join. Prefer to
        // shorten the quiet closure immediately before the burst.
        double reserve=Min(Min(.36,split*.56),VocalTake.Ms(42)/lead);
        double value=progress<reserve?baseTime:progress<split?
            from+span*reserve+(mark-from-span*reserve)*(progress-reserve)/(split-reserve):
            mark+(pre-mark)*(progress-split)/(1-split);
        return baseTime+(value-baseTime)*Clamp(automatic,0,1);
    }
}

// Map a point on the performance back to the recorded vowel. This object
// travels with the prepared PCM, so the graph displays exactly the residue
// used by the voice engine, including notes longer than one synthesis window.
internal sealed record VowelPath(VocalFeatures Features,int LeadFrames,double Anchor,
    double Transition,double Finish,double Body,double Beat,bool Held,int Early,int Total)
{
    internal double Frame(double age)
    {
        if(Held)return (Anchor+(Finish-Anchor)*Clamp(age/Total,0,1))/220.5;
        double t=age-LeadFrames;
        if(t<=0)return Beat/220.5;
        return (t<Transition?Beat+(Anchor-Beat)*t/Transition:
            Anchor+(Finish-Anchor)*Clamp((t-Transition)/Max(1,Body-Transition),0,1))/220.5;
    }
}
internal readonly partial record struct VoiceCurve
{
    internal double TextureCents(double t)
    {
        if(Vowel==null||!Phrased||Breath||CustomPitch||Tune.Straight||Vibrato!=0||
            Slide!=0||Tune.NoScoop||t<=0||Vowel.Held)return 0;
        double attack=Ease((t-VowelStart-.089)/.091);
        double release=Ease((Length-t)/(EndsPhrase?.137:.194));
        if(attack*release<=0)return 0;
        double y=Vowel.Features.Deviation(Vowel.Frame(Vowel.Early+Rate*t));
        return y*attack*release*Min(1.10,Auto)*Ease((Body-.167)/.196);
    }
}
