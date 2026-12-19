using static System.Math;
namespace OtoRoom;

// Immutable automation snapshots on the render side. The editor replaces a
// whole lane at commit so the audio thread never observes half a point move.
internal sealed class MixMotion
{
    readonly TempoClock map;
    readonly IMotion target;
    MotionLane? volume,pan;
    readonly MotionLane? pitch;
    readonly int start,basePan,baseGain,trackPan;
    readonly StreamingPitch? shifter;
    internal readonly ClipPitch? FilePitch;
    internal void KeepReader(Dictionary<IMotion,MixMotion> readers)
    {
        if(FilePitch!=null||shifter!=null)readers[target]=this;
    }
    internal MixMotion(IMotion owner,TempoClock clock,int first,int trackPan=0,MixMotion? prior=null)
    {
        target=owner;start=first;map=clock;this.trackPan=trackPan;
        var list=owner.Automation;
        volume=list.Active("Gain");pan=list.Active("Pan");
        baseGain=Motion.Initial(owner,"Gain");basePan=Motion.Initial(owner,"Pan");
        if(owner is AudioClip or MusicItem{Generator:not null}){
            pitch=list.Active("Pitch");
            if(pitch!=null){
                if(owner is AudioClip clip){
                    if(pitch.Points.Any(p=>p.Value!=0))FilePitch=prior?.FilePitch is {} read&&read.Continues(clip,pitch,clock)?read:new(clip,pitch,clock);
                }else shifter=prior!=null&&prior.map==clock&&prior.start==first&&prior.pitch==pitch?prior.shifter??new():new();
            }
        }
    }
    internal static MixMotion? Create(IMotion target,TempoClock? clock,int start,int trackPan=0,MixMotion? prior=null)=>
        clock!=null&&target.Automation?.Any(l=>l.Enabled&&(l.Key is "Gain" or "Pan"||
            l.Key=="Pitch"&&target is AudioClip or MusicItem{Generator:not null}))==true?new(target,clock,start,trackPan,prior):null;
    // Updated under the synth lock. A level edit leaves the streaming pitch
    // shifter, delay history and playback position intact.
    internal void RefreshLevels(IMotion owner)
    {
        if(owner!=target)return;
        volume=owner.Automation.Active("Gain");pan=owner.Automation.Active("Pan");
    }
    internal void Clear(){shifter?.Clear();FilePitch?.Reset();}
    internal float Level(int sample)=>volume==null?baseGain*.01f:(float)(.01*volume.Value(Motion.LocalTick(map,sample,start)));
    internal double Pan(int sample)=>pan?.Value(Motion.LocalTick(map,sample,start))??basePan;
    internal void Before(float[] data,int count,int frame,bool clip=false)
    {
        for(int i=0;i<count;i+=2,frame++){
            if(shifter!=null)shifter.Next(ref data[i],ref data[i+1],pitch!.Value(Motion.LocalTick(map,frame,start)));
            if(clip){
                float gain=Level(frame);data[i]*=gain;data[i+1]*=gain;
            }else{
                double angle=(Clamp(trackPan+Pan(frame),-100,100)+100)*PI/400;
                data[i]*=(float)Cos(angle);data[i+1]*=(float)Sin(angle);
            }
        }
    }
}

// A continuously varying shift for stereo output from a live plug-in. Two heads share a delay and crossfade as it approaches
// a wrap. Match the next head to the waveform before each hand-off.
internal sealed class StreamingPitch
{
    const int Size=8192,Mask=Size-1,Cross=320,Span=1750;
    readonly float[] l=new float[Size],r=new float[Size];
    int cursor,valid;
    double delay,nextDelta,fade,amount;
    public void Clear(){cursor=valid=0;delay=nextDelta=fade=amount=0;Array.Clear(l);Array.Clear(r);}
    static double Read(float[] b,double index)
    {
        int i=(int)Floor(index);double f=index-i;
        double a=b[(i-1)&Mask],c=b[i&Mask],d=b[(i+1)&Mask],e=b[(i+2)&Mask];
        return c+.5*f*(d-a+f*(2*a-5*c+4*d-e+f*(3*(c-d)+e-a)));
    }
    int Match(int lag,bool up)
    {
        int max=Min(Span+550,up?valid-lag-200:lag-12);
        if(max<500)return Min(Span,Max(16,max));
        double best=double.NegativeInfinity;
        int found=Min(max,Span),pos=cursor-lag;
        double power=1e-12;
        for(int i=0;i<192;i+=4)power+=l[(pos-i)&Mask]*l[(pos-i)&Mask]+r[(pos-i)&Mask]*r[(pos-i)&Mask];
        if(power<1e-9)return found;
        double Quality(int step){
            double ab=0,bb=1e-12;
            for(int i=0;i<192;i+=4){
                int h=(pos-i)&Mask,j=(h+(up?-step:step))&Mask;
                ab+=l[h]*l[j]+r[h]*r[j];bb+=l[j]*l[j]+r[j]*r[j];
            }
            return ab/Sqrt(power*bb)-.000042*Abs(step-Span);
        }
        for(int d=Min(600,max-100);d<=max;d+=5){
            double score=Quality(d);
            if(score>best){found=d;best=score;}
        }
        int guess=found;
        for(int d=guess-4;d<=Min(max,guess+4);d++){
            double score=Quality(d);
            if(score>best){found=d;best=score;}
        }
        return found;
    }
    internal void Next(ref float left,ref float right,double cents)
    {
        l[cursor]=left;r[cursor]=right;valid=Min(valid+1,Size);
        double step=1-Pow(2,cents/1200);
        if(amount==0&&Abs(cents)<.001){cursor=(cursor+1)&Mask;return;}
        if(valid==1||amount==0)delay=step<0?Span+Cross:4;
        double speed=Max(1,Abs(step));
        // Keep an unmodulated zero setting bit transparent.
        amount=Clamp(amount+(Abs(cents)>.001?.005:-.005),0,1);
        if(amount==0)fade=0;
        if(fade<=0&&(step<0&&delay<2*Cross+10||step>0&&delay>Span+Cross+10)){
            bool up=step<0;
            nextDelta=(up?1:-1)*(valid<Span+2*Cross+200?Span:Match((int)Round(delay),up));
            fade=1;
        }
        double x=Read(l,cursor-delay),y=Read(r,cursor-delay);
        if(fade>0){
            double weight=.5+.5*Cos(PI*fade);
            x+=(Read(l,cursor-delay-nextDelta)-x)*weight;
            y+=(Read(r,cursor-delay-nextDelta)-y)*weight;
            fade-=speed/Cross;
            if(fade<=0)delay+=nextDelta;
        }
        left+=(float)((x-left)*amount);right+=(float)((y-right)*amount);
        delay=Clamp(delay+step,3,Size-Span-800);cursor=(cursor+1)&Mask;
    }
}

internal sealed partial class EffectUnit
{
    MotionLane? automatedA,automatedB,automatedMix;
    TempoClock? automationClock;
    double initialA,initialB,initialWet;
    int originTick,updateAt;
    internal void Automate(Effect e,TempoClock? clock,int start)
    {
        var lanes=e.Automation;
        automatedA=lanes.Active("A");automatedB=lanes.Active("B");automatedMix=lanes.Active("Mix");
        automationClock=clock!=null&&(automatedA!=null||automatedB!=null||automatedMix!=null)?clock:null;
        originTick=start;updateAt=-1;
    }
    void Movement(TempoClock clock,int frame)
    {
        bool update=frame!=updateAt||(frame&15)==0;
        updateAt=frame+1;
        if(!update&&automatedMix==null)return;
        double tick=Motion.LocalTick(clock,frame,originTick);
        if(automatedMix!=null)wet=automatedMix.Value(tick)*.01;
        if(!update)return;
        double a1=automatedA?.Value(tick)??initialA,b1=automatedB?.Value(tick)??initialB;
        if(a!=a1||b!=b1)SetValues(a1,b1);
    }
}
