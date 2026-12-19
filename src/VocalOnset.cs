using static System.Math;
namespace OtoRoom;

// Differences from the singer's own stable vowel, in tenths of a cent.
// Values are measured once per take. The absolute recorded key is discarded.
internal readonly record struct VocalOnset(short A,short B,short C,short D,short E,short F)
{
    internal static VocalOnset Measure(float[] data,int stride,int pre,int fixedAt,int tail)
    {
        int start=(int)Round(pre/220.5),last=Min((int)(tail/220.5),data.Length/stride-1);
        int settled=Max(start+6,(int)Round(fixedAt/220.5));
        int stop=Min(last,settled+44);
        if(stop-settled<6)return default;
        bool Reliable(int i)=>data[i*stride] is >=75 and <=980&&data[i*stride+1+stride/2]<.90;
        var body=Enumerable.Range(settled,stop-settled).Where(Reliable).Select(i=>data[i*stride]).Order().ToArray();
        if(body.Length<5)return default;
        double center=body[body.Length/2];
        if(body.Count(f=>Abs(f-center)<center*.05)<body.Length*.72)return default;
        short Read(int frame)
        {
            Span<double> current=stackalloc double[7];int count=0;
            for(int i=Max(0,start+frame-3);i<=Min(last,start+frame+3);i++){
                if(!Reliable(i))continue;
                double deviation=1200*Log2(data[i*stride]/center);
                if(Abs(deviation)<205)current[count++]=deviation;
            }
            if(count<4)return 0;
            current[..count].Sort();
            double value=current[count/2];
            // Uncertain pitch around the consonant should not alter a note.
            if(current[count-2]-current[1]>112)return 0;
            return (short)Round(180*Tanh(value/68));
        }
        return new(Read(4),Read(8),Read(12),Read(16),Read(20),Read(24));
    }
    double Knot(int i)=>.1*(i switch{1=>A,2=>B,3=>C,4=>D,5=>E,6=>F,_=>0});
    internal double Value(double seconds)
    {
        if(seconds<=0||seconds>=.14)return 0;
        double j=seconds*50;
        int i=(int)j;
        double u=j-i;
        // A uniform cubic spline avoids sharp bends at the sampling knots.
        double a=Knot(i-1),b=Knot(i),c=Knot(i+1),d=Knot(i+2);
        return (b+.5*u*(c-a+u*(2*a-5*b+4*c-d+u*(-a+3*b-3*c+d))))
            *VoiceCurve.Ease(seconds/.016)*VoiceCurve.Ease((.14-seconds)/.026);
    }
}
internal readonly partial record struct VoiceCurve
{
    internal double RecordedCents(double seconds)
    {
        if(!Phrased||Held||Slide!=0||Tune.NoScoop||Tune.AttackMs.HasValue||CustomPitch||Recorded==default)return 0;
        double t=seconds-VowelStart;
        if(t<=0||t>=.14||seconds>=Length*.50)return 0;
        double amount=Min(1.18,Auto)*Ease((Body-.070)/.16)*Ease((Length*.50-seconds)/.038);
        return Clamp(Recorded.Value(t)*amount,-20,20);
    }
}
