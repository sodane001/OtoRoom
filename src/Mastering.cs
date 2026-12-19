using System.Text.Json.Serialization;
using static System.Math;
namespace OtoRoom;

public sealed record MasterTone(bool Enabled=true,int HighPass=22,int Low=0,int Mid=0,int High=0,int Width=100,
    int BassMono=0,int Threshold=-16,int Ratio=16,int Attack=24,int Release=160,int Drive=0,int Gain=12,int Ceiling=-10)
{
    internal bool Valid()=>HighPass is >=0 and <=160&&Low is >=-120 and <=120&&Mid is >=-120 and <=120&&High is >=-120 and <=120&&
        Width is >=0 and <=180&&BassMono is >=0 and <=350&&Threshold is >=-48 and <=0&&Ratio is >=10 and <=100&&
        Attack is >=1 and <=100&&Release is >=20 and <=1200&&Drive is >=0 and <=100&&Gain is >=-180 and <=240&&Ceiling is >=-180 and <=0;
    internal static readonly MasterTone Flat=new(HighPass:0,Ratio:10,Gain:0,Ceiling:0);
}
public sealed partial class Song
{
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public MasterTone? Mastering {get;set;}
}

// Stereo-linked dynamics use a common gain so a transient on either side
// cannot shift the stereo image. No lookahead or hidden transport delay.
internal sealed class MasterBus
{
    Biquad cutL,cutR,loL,loR,midL,midR,hiL,hiR,sideCut;
    MasterTone settings=null!;
    double width,attack,release,compression,limit,gain,drive,softness;
    double detector,compressor=1,limiter=1;
    internal double Reduction {get;private set;}
    internal MasterBus(MasterTone tone)=>Configure(tone);
    internal void Configure(MasterTone tone)
    {
        settings=tone;
        cutL=Biquad.High(Max(tone.HighPass,8)).Keep(cutL);cutR=cutL.Keep(cutR);
        loL=Biquad.Shelf(118,tone.Low*.1,false).Keep(loL);loR=loL.Keep(loR);
        midL=Biquad.Peak(1150,tone.Mid*.1,.8).Keep(midL);midR=midL.Keep(midR);
        hiL=Biquad.Shelf(6600,tone.High*.1,true).Keep(hiL);hiR=hiL.Keep(hiR);
        sideCut=Biquad.High(Max(tone.BassMono,8)).Keep(sideCut);
        width=tone.Width*.01;attack=1-Exp(-1000d/(Synth.Rate*tone.Attack));release=1-Exp(-1000d/(Synth.Rate*tone.Release));
        compression=1-10d/tone.Ratio;
        gain=Pow(10,tone.Gain/200d);limit=Pow(10,tone.Ceiling/200d);
        drive=1+.042*tone.Drive;softness=tone.Drive*.01;
    }
    internal void Clear()
    {
        cutL.Reset();cutR.Reset();loL.Reset();loR.Reset();midL.Reset();midR.Reset();hiL.Reset();hiR.Reset();sideCut.Reset();
        compressor=limiter=1;detector=Reduction=0;
    }
    internal void Process(float[] output,int offset,int count,float level)
    {
        double reduction=0;
        for(int i=offset;i<offset+count;i+=2){
            double a=output[i]*level,b=output[i+1]*level;
            if(!double.IsFinite(a)||!double.IsFinite(b))a=b=0;
            if(settings.HighPass>0){a=cutL.Run(a);b=cutR.Run(b);}
            if(settings.Low!=0){a=loL.Run(a);b=loR.Run(b);}
            if(settings.Mid!=0){a=midL.Run(a);b=midR.Run(b);}
            if(settings.High!=0){a=hiL.Run(a);b=hiR.Run(b);}
            if(settings.Width!=100||settings.BassMono>0){
                double center=(a+b)*.5,side=(a-b)*.5;
                if(settings.BassMono>0)side=sideCut.Run(side);
                side*=width;a=center+side;b=center-side;
            }
            double peak=Max(Abs(a),Abs(b));
            detector+=(peak-detector)*(peak>detector?.07:.0008);
            double wish=1;
            if(compression>0){
                double above=20*Log10(detector+1e-15)-settings.Threshold;
                if(above> -3){
                    double amount=above<3?(above+3)*(above+3)/12:above;
                    wish=Pow(10,-compression*amount/20);
                }
            }
            compressor+=(wish-compressor)*(wish<compressor?attack:release);
            a*=compressor*gain;b*=compressor*gain;
            if(softness>0){
                a+=(Tanh(a*drive)/Sqrt(drive)-a)*softness;
                b+=(Tanh(b*drive)/Sqrt(drive)-b)*softness;
            }
            peak=Max(Abs(a),Abs(b));
            limiter=Min(peak>limit?limit/peak:1,limiter+(1-limiter)*.00026);
            reduction=Max(reduction,1-compressor*limiter);
            output[i]=(float)(a*limiter);output[i+1]=(float)(b*limiter);
        }
        Reduction=-20*Log10(Max(.000001,1-reduction));
    }
}

public sealed partial class Synth
{
    MasterBus? masterBus;
    internal void SetMaster(MasterTone? settings)
    {
        lock(gate){
            if(settings is not {Enabled:true})masterBus=null;
            else if(masterBus!=null)masterBus.Configure(settings);
            else masterBus=new(settings);
        }
    }
    // One rolling output tap feeds meters and both visualization windows.
    const int TapSize=16384;
    readonly float[] monitorTap=new float[TapSize];
    int tapHead;
    double reductionDb;
    void MonitorSamples(float[] data,int offset,int count)
    {
        int n=Math.Min(count,TapSize-tapHead);
        Array.Copy(data,offset,monitorTap,tapHead,n);
        if(n<count)Array.Copy(data,offset+n,monitorTap,0,count-n);
        tapHead=(tapHead+count)%TapSize;
        reductionDb=Math.Max(masterBus?.Reduction??0,reductionDb*.93);
    }
    internal double ReadMonitor(float[] destination)
    {
        int count=destination.Length;
        if(count>TapSize)throw new ArgumentOutOfRangeException(nameof(destination));
        lock(gate){
            int at=(tapHead+TapSize-count)%TapSize;
            int first=Math.Min(count,TapSize-at);
            Array.Copy(monitorTap,at,destination,0,first);
            if(first<count)Array.Copy(monitorTap,0,destination,first,count-first);
            return reductionDb;
        }
    }
}

internal readonly record struct MasterReading(double Peak,double Rms,double Loudness,double Correlation)
{
    internal double TruePeak {get;init;}
    internal int PeakFrame {get;init;}
    internal double Range {get;init;}
    internal MasterTrace? Trace {get;init;}
    internal bool Silent=>Peak<=-108;
    internal static double Db(double level)=>20*Log10(Max(.000001,level));
    internal static string Text(double db)=>db<=-108?"−∞":db.ToString("0.0");
}

// Rolling 100 ms energy buckets. Apply absolute and relative gates to
// overlapping 400 ms blocks. A separate inter-sample peak scan runs in parallel.
internal sealed class LoudnessScan
{
    struct Weight
    {
        double v1,v2,w1,w2;
        // Pre-warp both sections at the mixer's native 44.1 kHz sample rate.
        static readonly double k=Tan(PI*1681.974450955533/Synth.Rate),q=.70717523695542,
            h=Pow(10,3.999843853973347/20),b=Pow(h,.499666774154542),
            a0=1+k/q+k*k,b0=(h+b*k/q+k*k)/a0,b1=2*(k*k-h)/a0,b2=(h-b*k/q+k*k)/a0,
            a1=2*(k*k-1)/a0,a2=(1-k/q+k*k)/a0,
            u=Tan(PI*38.13547087602444/Synth.Rate),z=.500327037323877,
            c1=2*(u*u-1)/(1+u/z+u*u),c2=(1-u/z+u*u)/(1+u/z+u*u);
        internal double Apply(double x)
        {
            double v=x*b0+v1;v1=x*b1-a1*v+v2;v2=x*b2-a2*v;
            double y=v+w1;w1=-2*v-c1*y+w2;w2=v-c2*y;return y;
        }
    }
    const int Unit=MasterTrace.Step;
    readonly PeakMeter oversampled=new();
    readonly List<MasterMoment> history=[];
    readonly double[] energy=new double[30];
    double window,intervalPeak;
    readonly List<double> blocks=[];
    readonly double[] recent=new double[4];
    Weight l,r;
    int samples,index;
    double power,peak,left,right,stereo;
    long frames;
    internal void Add(float[] data,int count)
    {
        for(int i=0;i<count;i+=2){
            double a=data[i],b=data[i+1];
            oversampled.Feed(a,b);
            intervalPeak=Max(intervalPeak,Max(Abs(a),Abs(b)));
            peak=Max(peak,intervalPeak);left+=a*a;right+=b*b;stereo+=a*b;
            double x=l.Apply(a),y=r.Apply(b);power+=x*x+y*y;
            if(++samples==Unit){
                double unit=power/Unit;power=0;samples=0;
                window+=unit-energy[index%30];energy[index%30]=unit;
                recent[(index++)&3]=unit;
                double moment=(recent[0]+recent[1]+recent[2]+recent[3])/Min(index,4);
                if(index>=4)blocks.Add(moment);
                history.Add(new(MasterReading.Db(intervalPeak),Loud(moment),Loud(Max(0,window)/Min(index,30))));
                intervalPeak=0;
            }
        }
        frames+=count/2;
    }
    static double Loud(double e)=>Max(-120,-.691+10*Log10(Max(e,1e-15)));
    internal MasterReading Result()
    {
        double average=blocks.Count==0?(recent.Sum()*Unit+power)/Max(1,frames):0;
        if(blocks.Count>0){
            double min=Pow(10,(-70+.691)*.1);
            double first=blocks.Where(v=>v>=min).DefaultIfEmpty().Average();
            average=blocks.Where(v=>v>=Max(min,first*.1)).DefaultIfEmpty().Average();
        }
        var (tp,when)=oversampled.Read();
        MasterMoment[] moments=samples==0?[..history]:[..history,new(MasterReading.Db(intervalPeak),Loud(
            (recent.Sum()*Unit+power)/(Min(index,4)*Unit+samples)),Loud((Max(0,window)*Unit+power)/(Min(index,30)*Unit+samples)))];
        var graph=new MasterTrace((int)frames,moments);
        return new(MasterReading.Db(peak),MasterReading.Db(Sqrt((left+right)/(2*Max(1,frames)))),Loud(average),
            Clamp(stereo/Sqrt(Max(1e-21,left*right)),-1,1)){TruePeak=tp,PeakFrame=when,Trace=graph,Range=graph.Range()};
    }
}
