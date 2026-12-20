using static System.Math;
using System.Runtime.CompilerServices;
namespace OtoRoom;

// Single-cycle source waves. Store octave bands so an upper-register note
// never plays the full low-register spectrum at a higher sample rate.
internal enum Shape { Sine, Velvet, Reed, Saw, Hollow, Pulse, Needle, Organ, Wire, Chime, Prism,
    Air, Chip, Fold, Phase, Resonance, Comb, Growl, Vowel, Spark }

internal static class WaveTables
{
    const int Size=2048,Mask=Size-1;
    static readonly int[] bands=[1,2,3,4,6,8,12,16,24,32,48,64,96,128,192,256];
    static readonly double[] sine=Enumerable.Range(0,Size).Select(k=>Sin(Tau*k/Size)).ToArray();
    static readonly float[][][] waves=Enum.GetValues<Shape>().Select(Build).ToArray();
    static WaveTables(){}
    // Called while preparing the patch library, outside the audio callback.
    internal static void Prepare()=>_ = waves.Length;
    internal static int Band(double frequency)
    {
        double limit=19700/frequency;
        int j=bands.Length-1;
        while(j>0&&bands[j]>limit)j--;
        return j;
    }
    internal static float[] Wave(Shape shape,int band)=>waves[(int)shape][band];
    // Prepare authored partials off the audio callback and share them between
    // snapshots and live edits. No plug-in data is kept alive by the cache.
    static readonly ConditionalWeakTable<int[],float[][]> custom=new();
    internal static float[][]? Custom(int[]? harmonics)=>harmonics==null?null:custom.GetValue(harmonics,h=>{
        var partials=new (double,double)[h.Length+1];
        for(int i=0;i<h.Length;i++)partials[i+1]=(h[i],0);
        return Build(partials);
    });
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static double At(float[] table,double phase)
    {
        double x=(phase-Floor(phase))*Size;
        int j=(int)x;
        return table[j]+(x-j)*(table[j+1]-table[j]);
    }
    // The first partial has a shared phase across the bank. This avoids
    // cancelling the fundamental halfway between dissimilar wave shapes.
    static float[][] Build(Shape shape)=>Build(Partials(shape));
    static float[][] Build((double,double)[] partials)
    {
        var result=new float[bands.Length][];
        var temp=new double[Size];
        int next=0;
        for(int h=1;h<=bands[^1];h++){
            var (a,b)=h<partials.Length?partials[h]:default;
            if(Abs(a)+Abs(b)>1e-7)
                for(int k=0;k<Size;k++)temp[k]+=a*sine[(h*k)&Mask]+b*sine[(h*k+Size/4)&Mask];
            if(h!=bands[next])continue;
            if(next>0&&bands[next-1]>=partials.Length-1){result[next]=result[next-1];next++;continue;}
            double gain=.50/Sqrt(temp.Sum(v=>v*v)/Size);
            var data=new float[Size+2];
            for(int k=0;k<Size;k++)data[k]=(float)(temp[k]*gain);
            data[Size]=data[0];data[Size+1]=data[1];
            result[next++]=data;
        }
        return result;
    }
    static (double A,double B)[] Partials(Shape shape)
    {
        var result=new (double,double)[bands[^1]+1];
        if(shape is Shape.Fold or Shape.Phase or Shape.Resonance or Shape.Chip){
            // Project the shaped cycle onto sinusoidal components once. The
            // reconstructed tables omit DC and harmonics above each band.
            var x=new double[Size];
            for(int k=0;k<Size;k++){
                double t=k/(double)Size;
                double warped=t<.106?t*.5/.106:.5+.5*(t-.106)/.894;
                x[k]=shape switch{
                    Shape.Fold=>Sin(4.6*sine[k])+.72*sine[k],
                    Shape.Phase=>Cos(Tau*warped),
                    Shape.Resonance=>Sin(Tau*5.8*t)*(1-t)+.62*sine[k],
                    _=>Round(4*(1-4*Abs(t-.5)))/4
                };
            }
            double phase=0;
            for(int h=1;h<result.Length;h++){
                double a=0,b=0;
                for(int k=0;k<Size;k++){
                    a+=x[k]*sine[(h*k)&Mask];
                    b+=x[k]*sine[(h*k+Size/4)&Mask];
                }
                if(h==1)phase=Atan2(b,a);
                double c=Cos(h*phase)*2/Size,s=Sin(h*phase)*2/Size;
                result[h]=(a*c+b*s,b*c-a*s);
            }
            return result;
        }
        for(int h=1;h<result.Length;h++){
            double r=1d/h;
            bool odd=(h&1)==1;
            double Peak(double n,double width)=>Exp(-.5*Pow((h-n)/width,2));
            double a=shape switch{
                Shape.Sine=>h==1?1:0,
                Shape.Velvet=>h==1?1:h==2?.24:odd?2*r*r:0,
                Shape.Reed=>odd?r:.15*r,
                Shape.Saw=>r,
                Shape.Hollow=>odd&&h%3!=0?Pow(r,.84):0,
                Shape.Pulse=>Sin(PI*h*.29)*r,
                Shape.Needle=>Sin(PI*h*.095)*r,
                Shape.Organ=>h switch{1=>1,2=>.74,3=>.43,4=>.27,6=>.31,8=>.17,_=>0},
                Shape.Wire=>h==1?1:r*1.4*(h%4==2?1:-.3)+.19*Peak(12,1.4),
                Shape.Chime=>h switch{1=>1,3=>.13,5=>.52,8=>.27,13=>.14,21=>.07,_=>0},
                Shape.Prism=>h==1?.84:Peak(4,1.1)*.42+Peak(10,1.3)*.25+Peak(19,2)*.16,
                Shape.Air=>h==1?1:.09*Peak(26,9)+.08*Peak(52,5),
                Shape.Comb=>h==1?1:Pow(r,.63)*(.51+.49*Cos(h*2.56)),
                Shape.Growl=>h==1?.82:Peak(3,.8)*.6+Peak(7,1.8)*.23+Peak(14,2)*.28,
                Shape.Vowel=>h==1?.81:Peak(2.6,.48)*.71+Peak(4.5,.5)*.52+Peak(10,.7)*.23,
                Shape.Spark=>h==1?1:h is 7 or 11 or 16 or 28 or 43?.38*Pow(7*r,.52):0,
                _=>0
            };
            double phase=h==1?0:shape switch{
                Shape.Air=>h*h*1.408,Shape.Prism or Shape.Growl or Shape.Spark=>h*h*.79,
                Shape.Needle or Shape.Pulse=>(h-1)*PI*.5,_=>0
            };
            result[h]=(a*Cos(phase),a*Sin(phase));
        }
        return result;
    }
}

// One, two or four corners share a phase. Movement in X comes from touch,
// an envelope and an LFO. Movement in Y follows a second independent LFO.
internal readonly struct WaveFrame(Shape a,Shape b,Shape c,Shape d,int band,float[]? custom=null)
{
    readonly float[] first=custom??WaveTables.Wave(a,band),second=custom??WaveTables.Wave(b,band),
                     third=WaveTables.Wave(c,band),fourth=WaveTables.Wave(d,band);
    readonly bool vector=c!=a||d!=b;
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal double Sample(double phase,double x,double y)
    {
        double l=WaveTables.At(first,phase);
        l+=x*(WaveTables.At(second,phase)-l);
        if(!vector)return l;
        double r=WaveTables.At(third,phase);
        r+=x*(WaveTables.At(fourth,phase)-r);
        return l+y*(r-l);
    }
}
