using static System.Math;
namespace OtoRoom;

// VCV samples contain the outgoing vowel. WORLD starts a new pulse train
// for each take, so a straight crossfade can cancel the same vowel against
// itself. Estimate the alignment over the overlap, away from edge transients.
// Never resample the signal or change a cached take shared by other notes.
internal readonly record struct VocalJoin(int Delay,double Compensation)
{
    internal static VocalJoin Measure(float[] outgoing,int at,float[] incoming,int overlap,double hz,int incomingAt=0)
    {
        if(overlap<560||at<0||at+overlap>outgoing.Length||incomingAt<0||incomingAt>incoming.Length-overlap||
            hz<65||hz>1350||!double.IsFinite(hz))return default;
        int period=(int)Ceiling(Synth.Rate/hz);
        int limit=Min(Min(period+2,overlap/4),VocalTake.Ms(7));
        int begin=Max(limit+75,overlap/3),end=overlap*5/6;
        if(end-begin<Max(150,period*2/3))return default;
        double reference=0;
        for(int i=begin;i<end;i+=3){
            double y=outgoing[at+i];reference+=y*y;
        }
        if(reference<.002)return default;
        double Similarity(int lag)
        {
            double energy=0,product=0;
            for(int i=begin;i<end;i+=3){
                double v=incoming[incomingAt+i-lag];energy+=v*v;product+=v*outgoing[at+i];
            }
            return energy<.002?0:product/Sqrt(energy*reference);
        }
        double original=Similarity(0),best=original;
        int delay=0;
        for(int lag=3;lag<=limit;lag+=3){
            double c=Similarity(lag);
            if(c>best){best=c;delay=lag;}
        }
        int near=delay;
        for(int lag=Max(1,near-2);lag<=Min(limit,near+2);lag++){
            double c=Similarity(lag);
            if(c>best){best=c;delay=lag;}
        }
        // A consonant has no stable phase. Do not move it to chase a
        // random correlation peak. Prefer the original timing on close ties.
        if(best<.48||best-original<.036){best=original;delay=0;}
        double correction=Min(.34,Sqrt(2/(1+Clamp(best,0,1)))-1);
        return new(delay,correction);
    }
    internal static double Fade(double phase,double correction)
    {
        double u=VoiceCurve.Ease(phase);
        return u*(1+correction*4*u*(1-u));
    }
}
