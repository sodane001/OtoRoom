using static System.Math;
namespace OtoRoom;

public sealed partial class AudioAsset
{
    internal (int L,int R) Stereo16(int index)
    {
        var samples=audio[index/Page];int offset=(index%Page)*2;
        return (samples[offset],samples[offset+1]);
    }
    internal short[]? Contiguous(int first,int count,out int offset)
    {
        offset=(first%Page)*2;
        return first%Page+count<=Page?audio[first/Page]:null;
    }
}

// A decoded clip can look ahead. Keep the two stereo reads on opposite
// sides of score time rather than feeding a delay line. Re-anchor on
// attacks so even a short isolated hit survives a downward pitch shift.
internal sealed class ClipPitch
{
    const int Hop=64,Look=3456,Drift=770,Radius=24,Taps=Radius*2,Phases=128;
    readonly ClipSamples source;
    readonly int begin,size;
    readonly MotionLane lane;
    readonly TempoClock clock;
    readonly int origin;
    int expected=-1,boundary,attack,scanned,overlap,remaining;
    double envelope,edgeEnergy,position,shift;
    static readonly float[] kernels=Filters();
    internal ClipPitch(AudioClip clip,MotionLane line,TempoClock map)
    {
        source=new(clip);begin=clip.In;size=clip.Frames;lane=line;clock=map;origin=clip.Tick;
        _=kernels.Length;
    }
    internal bool Continues(AudioClip clip,MotionLane line,TempoClock map)=>
        clock==map&&begin==clip.In&&source.Matches(clip)&&size==clip.Frames&&origin==clip.Tick&&
        (lane==line||lane.Points.SequenceEqual(line.Points));
    internal void Reset()=>expected=-1;
    void Restart(int at)
    {
        expected=at;attack=0;boundary=size;edgeEnergy=envelope=shift=remaining=0;position=at;
        scanned=Max(0,at-3072)/Hop*Hop;
        Detect(at);
    }
    int Peak(int sample,bool treble)
    {
        var a=source.Stereo16(begin+sample);
        if(!treble||sample<2)return Max(Abs(a.L),Abs(a.R));
        var b=source.Stereo16(begin+sample-1);
        var c=source.Stereo16(begin+sample-2);
        return Max(Abs(a.L-2*b.L+c.L),Abs(a.R-2*b.R+c.R));
    }
    void Detect(int at)
    {
        if(boundary<size)return;
        while(scanned<size&&at+Look>=scanned){
            int start=scanned,stop=Min(size,start+Hop);
            int peak=0,high=0;
            var prior2=source.Stereo16(begin+Max(0,start-2));
            var prior1=source.Stereo16(begin+Max(0,start-1));
            for(int i=start;i<stop;i++){
                var v=source.Stereo16(begin+i);
                peak=Max(peak,Max(Abs(v.L),Abs(v.R)));
                // A high hat can be much quieter than the bass underneath it.
                high=Max(high,Max(Abs(v.L-2*prior1.L+prior2.L),Abs(v.R-2*prior1.R+prior2.R)));
                prior2=prior1;prior1=v;
            }
            scanned=stop;
            double prior=envelope,priorHigh=edgeEnergy;
            envelope=Max(peak,prior*.905);
            edgeEnergy=Max(high,priorHigh*.93);
            bool treble=high>priorHigh*3.85+156&&peak>90;
            if(start-attack<1070||!treble&&peak<3.15*prior+105)continue;
            if(treble){peak=high;prior=priorHigh;}
            int p=start,threshold=Max(20,(int)Max(prior*1.45,peak*.10));
            while(p+1<stop&&Peak(p,treble)<threshold)p++;
            while(p>start-10&&p>0&&Peak(p-1,treble)>prior*.12+6)p--;
            if(p<=at){attack=p;continue;}
            boundary=p;break;
        }
    }
    // Blackman-windowed sinc table in half-semitones, interpolated along
    // the pitch axis. Stereo shares the time and anti-alias cutoff.
    static float[] Filters()
    {
        var bank=new float[49*Phases*Taps];
        for(int pitch=0;pitch<=48;pitch++){
            double cutoff=1/Pow(2,pitch/24d)-.043;
            for(int phase=0;phase<Phases;phase++){
                int offset=(pitch*Phases+phase)*Taps;
                double total=0;
                for(int tap=0;tap<Taps;tap++){
                    double x=tap-Radius+1-(double)phase/Phases,w=PI*x/Radius;
                    double h=x==0?cutoff:Sin(PI*x*cutoff)/(PI*x);
                    h*=.42+.50*Cos(w)+.08*Cos(2*w);
                    total+=h;bank[offset+tap]=(float)h;
                }
                for(int j=0;j<Taps;j++)bank[offset+j]/=(float)total;
            }
        }
        return bank;
    }
    (double L,double R) Sample(double pos,double cents,bool anchored=false)
    {
        int i=(int)Floor(pos);
        if(i<attack||i>=boundary)return (0,0);
        if(cents==0&&pos==i)return source.Stereo16(begin+i);
        int phase=(int)Round((pos-i)*Phases);
        if(phase>=Phases){i++;phase=0;}
        double key=Clamp(cents/50,0,48);
        int pitch=Min((int)key,47);
        float u=(float)(key-pitch);
        int offset=(pitch*Phases+phase)*Taps;
        int first=i+1-Radius;
        int index=0;
        // A free-running read may arrive early. Its interpolation taps
        // must not leak the next attack into an otherwise silent region.
        int end=anchored?size:boundary;
        var page=first>=0&&first+Taps<=end?source.Contiguous(first+begin,Taps,out index):null;
        double l=0,r=0;
        if(page!=null){
            for(int j=0;j<Taps;j++,index+=2){
                int k=offset+j;
                float a=kernels[k],w=a+(kernels[k+Phases*Taps]-a)*u;
                l+=page[index]*w;r+=page[index+1]*w;
            }
        }else{
            for(int j=Max(0,-first);j<Min(Taps,end-first);j++){
                int k=offset+j;
                float a=kernels[k],w=a+(kernels[k+Phases*Taps]-a)*u;
                var pair=source.Stereo16(begin+first+j);
                l+=pair.L*w;r+=pair.R*w;
            }
        }
        return (l,r);
    }
    // Maximise normalized cross-correlation near the middle of the
    // handoff. Fixed limits make work independent of clip length.
    double Match(int direction,int limit,int width)
    {
        int upper=Min(2210,limit);
        if(upper<380)return Max(0,upper);
        int lower=Min(490,upper-140),baseAt=(int)Round(position);
        int anchor=baseAt+width/2-85;
        anchor=Clamp(anchor,attack+Max(0,-direction*upper),boundary-176-Max(0,direction*upper));
        int target=Min(upper,1500);
        double norm=1;
        for(int j=0;j<176;j+=4){
            var a=source.Stereo16(begin+anchor+j);
            norm+=(double)a.L*a.L+(double)a.R*a.R;
        }
        if(norm<128)return target;
        double Quality(int lag){
            double cross=0,energy=1;
            int other=begin+anchor+lag*direction;
            for(int j=0;j<176;j+=4){
                var a=source.Stereo16(begin+anchor+j);var b=source.Stereo16(other+j);
                cross+=(double)a.L*b.L+(double)a.R*b.R;
                energy+=(double)b.L*b.L+(double)b.R*b.R;
            }
            return cross/Sqrt(energy*norm)-.000032*Abs(lag-target);
        }
        int best=target;double q=Quality(best);
        for(int lag=lower;lag<=upper;lag+=5){
            double value=Quality(lag);
            if(value>q){best=lag;q=value;}
        }
        int center=best;
        for(int lag=Max(lower,center-5);lag<=Min(upper,center+5);lag++){
            double value=Quality(lag);
            if(value>q){best=lag;q=value;}
        }
        if(best==lower||best==upper)return best;
        double l=Quality(best-1),r=Quality(best+1);
        return best+Clamp(.5*(r-l)/Max(1e-10,2*q-l-r),-.5,.5);
    }
    void Follow(int t,double speed)
    {
        if(remaining>0)return;
        double drift=position-t;
        if(speed==1&&Abs(drift)<1e-7){position=t;return;}
        int count=Min(384,(int)Round(384/speed));
        int width=(int)Ceiling(count*speed);
        int left=boundary-t;
        if(left<2||boundary-attack<Half)return;
        if(speed==1){
            shift=t-position;
            remaining=overlap=Min(count,Min(left-1,Max(2,(int)(boundary-position)-1)));
            return;
        }
        int direction;
        if(drift>Drift)direction=-1;
        else if(drift< -Drift)direction=1;
        else if(drift>=0&&position+width+10>=boundary&&left>count+2)direction=-1;
        else return;
        int elapsed=t-attack;
        int protect=Min(480,elapsed/2+16);
        int limit=direction>0?(int)(boundary-position)-Max(198,width+12):(int)(position-attack)-protect;
        if(limit<220||boundary-attack<400)return;
        // If close to an edge, choose a shorter search that still has a
        // complete correlation window on both heads.
        shift=direction*Match(direction,Min(boundary-attack-180,limit),width);
        if(shift==0)return;
        overlap=remaining=count;
    }
    const int Half=192;
    internal void Mix(AudioClip clip,float[] dest,int frame,int local,int count)
    {
        if(expected!=local)Restart(local);
        int fadeIn=(int)(clip.FadeIn*44.1),fadeOut=(int)(clip.FadeOut*44.1);
        float gain=clip.Gain/100f/32767;
        for(int i=0;i<count;i++,frame++){
            int t=local+i;
            if(t==boundary){attack=t;boundary=size;position=t;remaining=0;}
            Detect(t);
            double cents=lane.Value(Motion.LocalTick(clock,frame,origin));
            double speed=Pow(2,cents/1200);
            Follow(t,speed);
            var (l,r)=Sample(position,cents);
            if(remaining>0){
                var next=Sample(position+shift,cents);
                double w=.5+.5*Cos(PI*remaining/overlap);
                l+=(next.L-l)*w;r+=(next.R-r)*w;
                if(--remaining==0)position+=shift;
            }
            int left=boundary-t;
            // Bring both channels back to the exact cut or attack with
            // the slope of the current transposition. No look-through.
            if(left<=Half&&boundary-attack>2*Half&&Abs(cents)>.0001){
                var end=Sample(boundary<size?boundary-left*speed:boundary-1-(left-1)*speed,cents,true);
                double w=.5+.5*Cos(PI*(left-1)/Half);
                l+=(end.L-l)*w;r+=(end.R-r)*w;
            }
            float level=gain;
            if(t<fadeIn)level*=t/(float)fadeIn;
            if(size-t<=fadeOut)level*=(size-t-1)/(float)fadeOut;
            dest[2*i]=(float)l*level;dest[2*i+1]=(float)r*level;
            position+=speed;
        }
        expected=local+count;
    }
}
