using System.Buffers;
using static System.Math;
namespace OtoRoom;

// Dry, non-causal split on the prepared waveform. A short look-ahead keeps
// the first few milliseconds of a loud fricative from escaping the envelope.
// All work runs during voice preparation, never on the device callback.
internal static class VocalSibilance
{
    const int Radius=12,Step=110;
    static readonly double[] lowPass=Filter();
    static double[] Filter()
    {
        double edge=2*PI*6100/Synth.Rate;
        var weights=new double[Radius+1];weights[0]=edge/PI;
        for(int k=1;k<=Radius;k++){
            double angle=k*PI/Radius;
            weights[k]=Sin(edge*k)/(k*PI)*(.42+.5*Cos(angle)+.08*Cos(2*angle));
        }
        double sum=2*weights.Sum()-weights[0];
        return weights.Select(v=>v/sum).ToArray();
    }
    internal static void Soften(float[] wave,VoiceCurve curve)
    {
        if(curve.Auto<=0||wave.Length<Step)return;
        double weight=Min(1,curve.Auto);
        double threshold=.073*Clamp((curve.LocalPower??100)/100.0,.66,1.28);
        // A second difference is a cheap rejection test for quiet, pitched vowels.
        bool needed=false;
        for(int first=1;first<wave.Length-1;first+=Step){
            int end=Min(wave.Length-1,first+Step);
            double energy=0;
            for(int i=first;i<end;i++){
                double v=wave[i-1]+wave[i+1]-2*wave[i];energy+=v*v;
            }
            if(energy>threshold*threshold*(end-first)*.8){needed=true;break;}
        }
        if(!needed)return;
        int n=(wave.Length+Step-1)/Step;
        var array=ArrayPool<float>.Shared.Rent(wave.Length+n);
        try{
            var high=array.AsSpan(0,wave.Length);
            var reduce=array.AsSpan(wave.Length,n);
            for(int frame=0;frame<n;frame++){
                int first=frame*Step,end=Min(wave.Length,first+Step);
                double band=0,total=0;
                for(int i=first;i<end;i++){
                    double sample=wave[i],sum=sample*lowPass[0];
                    for(int k=1;k<=Radius;k++)
                        sum+=lowPass[k]*(wave[Max(0,i-k)]+wave[Min(wave.Length-1,i+k)]);
                    double bright=sample-sum;
                    high[i]=(float)bright;band+=bright*bright;total+=sample*sample;
                }
                double rms=Sqrt(band/(end-first));
                double contrast=VoiceCurve.Ease((band/Max(1e-10,total)-.045)/.27);
                double attenuation=Min(.55,1-Pow(threshold/Max(threshold,rms),.72));
                reduce[frame]=(float)(weight*contrast*attenuation);
            }
            for(int i=n-2;i>=0;i--)reduce[i]=Max(reduce[i],reduce[i+1]*.60f);
            for(int i=1;i<n;i++)reduce[i]=Max(reduce[i],reduce[i-1]*.89f);
            for(int frame=0;frame<n;frame++){
                int first=frame*Step,end=Min(wave.Length,first+Step);
                float value=reduce[frame],next=reduce[Min(n-1,frame+1)];
                if(value+next<=1e-5)continue;
                float slope=(next-value)/(end-first);
                for(int i=first;i<end;i++)wave[i]-=high[i]*(value+slope*(i-first));
            }
        }finally{ArrayPool<float>.Shared.Return(array);}
    }
}
