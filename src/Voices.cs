using System.Numerics;
using static System.Math;
namespace OtoRoom;

// Building blocks for the stateful instrument voices. Every voice is deterministic:
// noise comes from a seeded generator, so a song always renders the same samples.
struct Rng
{
    uint s;
    public Rng(uint seed){s=seed*2654435761u|1;Next();Next();}
    public double Next(){s^=s<<13;s^=s>>17;s^=s<<5;return s*(2.0/uint.MaxValue)-1;}
}

// Topology-preserving state-variable filter (Zavalishin / Simper).
// Schroeder all-pass section: flat magnitude, smeared phase. Used to diffuse short resonances.
sealed class Allpass(int length,double g)
{
    readonly double[] buf=new double[Math.Max(1,length)];int pos;
    public double Run(double x)
    {
        double d=buf[pos],y=d-g*x;
        buf[pos]=x+g*y;if(++pos==buf.Length)pos=0;
        return y;
    }
}

struct Svf
{
    double ic1,ic2,a1,a2,a3;
    public double K;
    public void Set(double hz,double q)
    {
        double g=Tan(PI*Clamp(hz,8,Dsp.Rate*.46)/Dsp.Rate);K=1/Max(.06,q);
        a1=1/(1+g*(g+K));a2=g*a1;a3=g*a2;
    }
    public void Step(double v0,out double low,out double band)
    {
        double v3=v0-ic2,v1=a1*ic1+a2*v3,v2=ic2+a2*ic1+a3*v3;
        ic1=2*v1-ic1;ic2=2*v2-ic2;low=v2;band=v1;
    }
    public double Low(double v){Step(v,out double l,out _);return l;}
    public double Band(double v){Step(v,out _,out double b);return b*K;}
    public double High(double v){Step(v,out double l,out double b);return v-K*b-l;}
    public double Notch(double v){Step(v,out _,out double b);return v-K*b;}
    public void Reset(){ic1=ic2=0;}
}

struct Biquad
{
    double b0,b1,b2,a1,a2,z1,z2;
    static Biquad Make(double b0,double b1,double b2,double a0,double a1,double a2)=>
        new(){b0=b0/a0,b1=b1/a0,b2=b2/a0,a1=a1/a0,a2=a2/a0};
    static double W(double hz)=>Tau*Clamp(hz,5,Dsp.Rate*.46)/Dsp.Rate;
    public static Biquad Peak(double hz,double db,double q)
    {
        double A=Pow(10,db/40),w=W(hz),al=Sin(w)/(2*q),c=Cos(w);
        return Make(1+al*A,-2*c,1-al*A,1+al/A,-2*c,1-al/A);
    }
    public static Biquad Band(double hz,double q)
    {
        double w=W(hz),al=Sin(w)/(2*q),c=Cos(w);
        return Make(al,0,-al,1+al,-2*c,1-al);
    }
    public static Biquad Low(double hz,double q=.7071)
    {
        double w=W(hz),al=Sin(w)/(2*q),c=Cos(w);
        return Make((1-c)/2,1-c,(1-c)/2,1+al,-2*c,1-al);
    }
    public static Biquad High(double hz,double q=.7071)
    {
        double w=W(hz),al=Sin(w)/(2*q),c=Cos(w);
        return Make((1+c)/2,-1-c,(1+c)/2,1+al,-2*c,1-al);
    }
    public static Biquad Notch(double hz,double q)
    {
        double w=W(hz),al=Sin(w)/(2*q),c=Cos(w);
        return Make(1,-2*c,1,1+al,-2*c,1-al);
    }
    public static Biquad AllPass(double hz,double q)
    {
        double w=W(hz),al=Sin(w)/(2*q),c=Cos(w);
        return Make(1-al,-2*c,1+al,1+al,-2*c,1-al);
    }
    public static Biquad Shelf(double hz,double db,bool high)
    {
        double A=Pow(10,db/40),w=W(hz),c=Cos(w),al=Sin(w)/2*Sqrt(2),s=2*Sqrt(A)*al;
        return high?Make(A*((A+1)+(A-1)*c+s),-2*A*((A-1)+(A+1)*c),A*((A+1)+(A-1)*c-s),(A+1)-(A-1)*c+s,2*((A-1)-(A+1)*c),(A+1)-(A-1)*c-s)
                   :Make(A*((A+1)-(A-1)*c+s),2*A*((A-1)-(A+1)*c),A*((A+1)-(A-1)*c-s),(A+1)+(A-1)*c+s,-2*((A-1)+(A+1)*c),(A+1)+(A-1)*c-s);
    }
    public double Run(double x){double y=b0*x+z1;z1=b1*x-a1*y+z2;z2=b2*x-a2*y;return y;}
    public void Reset(){z1=z2=0;}
    public Complex Response(Complex z)=>(b0+b1*z+b2*z*z)/(1+a1*z+a2*z*z);
    public Biquad Fresh()=>this with{z1=0,z2=0};
    // New coefficients with the running state of an existing filter, so knob moves do not click.
    public Biquad Keep(in Biquad old)=>this with{z1=old.z1,z2=old.z2};
}

static class Dsp
{
    public const int Rate=Synth.Rate;
    public const double Inv=1.0/Rate;
    public const double C4=261.6256;
    // Release settings are given as the time to fall by 60 dB; this converts them to a time constant.
    public const double T60=1/6.9078;
    // Linear attack, exponential decay towards the sustain level and an exponential release.
    // Times are time constants in seconds except the attack.
    public static double Adsr(double t,double hold,double a,double d,double s,double r)
    {
        double x=t<=hold?t:hold;
        double v=x<a?x/a:s+(1-s)*Exp(-(x-a)/d);
        return t<=hold?v:v*Exp(-(t-hold)/r);
    }
    public static double Blep(double t,double dt)
    {
        if(t<dt){t/=dt;return t+t-t*t-1;}
        if(t>1-dt){t=(t-1)/dt;return t*t+t+t+1;}
        return 0;
    }
    // Half-band low-pass for 2x oversampled oscillators (Kaiser window, beta 6.5): only the centre
    // tap and odd taps are non-zero. Passes up to about 18 kHz and removes what would fold below 16 kHz.
    public static readonly (int At,double C)[] HalfBand=MakeHalfBand(39);
    public const int HalfBandDelay=19;
    static (int,double)[] MakeHalfBand(int taps)
    {
        int m=taps/2;double beta=6.5,i0b=I0(beta);var list=new List<(int,double)>();
        for(int k=-m;k<=m;k++)
        {
            double h=k==0?.5:k%2==0?0:Sin(PI*k/2)/(PI*k);
            if(h==0)continue;
            double r=(double)k/m;h*=I0(beta*Sqrt(1-r*r))/i0b;
            list.Add((k+m,h));
        }
        double sum=list.Sum(x=>x.Item2);
        return list.Select(x=>(x.Item1,x.Item2/sum)).ToArray();
    }
    static double I0(double x){double s=1,t=1;for(int k=1;k<30;k++){t*=x/(2*k);s+=t*t;}return s;}
    public static uint Seed(int start,int pitch,int salt=0)=>unchecked((uint)(start*7919+pitch*104729+salt*15485863+12345));
    public static (double L,double R) Pan(double pan)
    {
        pan=Clamp(pan,-1,1);
        return (Sqrt(1-pan),Sqrt(1+pan));
    }
    public static Biquad[] Body((double Hz,double Db,double Q)[] spec)=>spec.Select(b=>Biquad.Peak(b.Hz,b.Db,b.Q)).ToArray();
}

abstract class NoteVoice
{
    public bool Done;
    // Note-relative sample at which a newer note silences this one (hi-hat choke).
    public int ChokeAge=int.MaxValue;
    protected int origin;
    internal MotionPatch? Rig;
    internal bool IsLayer;
    protected double PitchRatio(int age)=>Rig?.Multiplier(origin+age)??1;
    protected double Envelope(int age,double t,double hold,double a,double d,double s,double r)=>
        Rig is {ModulateEnvelope:true}?Rig.Envelope(origin+age,t,hold,a,d,s,r):Dsp.Adsr(t,hold,a,d,s,r);
    bool controlsReady;
    internal virtual void Schedule(int start)=>origin=start;
    internal virtual void Sync(TempoClock clock,int tick){}
    // Keep the historic control points on the 512-frame mix grid even when
    // a device requests an odd-sized buffer or a resampler splits a block.
    protected bool ControlFrame(int age)
    {
        if(controlsReady&&(age&7)!=0&&((age+origin)&511)!=0)return false;
        controlsReady=true;return true;
    }
    public abstract void Render(float[] work,int index,int age,int count);
}

abstract class SoundPatch
{
    public double Gain=1;
    internal SoundPatch CopyForTone()=>(SoundPatch)MemberwiseClone();
    // Samples to keep the voice alive after the note ends.
    public abstract int Tail(double hz);
    public virtual bool OneShot=>false;
    public abstract NoteVoice Create(double hz,int pitch,double velocity,int hold,uint seed,double level);
    // Timed patches also receive the score length. Other voices keep their existing rendering path.
    public virtual NoteVoice Begin(double hz,int pitch,double velocity,int hold,uint seed,double level,int ticks)
        =>Create(hz,pitch,velocity,hold,seed,level);
}

static class W{public const int Saw=0,Square=1,Tri=2,Sine=3,Sync=4,Noise=5;}
readonly record struct Osc(int Wave,double Ratio=1,double Cents=0,double Level=1,double Pw=.5,double Decay=0);

// Virtual-analog voice: band-limited oscillators with unison, a resonant filter with
// envelope, LFO and key tracking, breath noise, fixed body resonances or vowel formants.
sealed class AnalogPatch:SoundPatch
{
    public Osc[] Oscs=[new(W.Saw)];
    public int Unison=1;public double Spread,Width;
    // Unison voices are separate players (strings, choir, brass section) with their own vibrato.
    public bool Section;
    // Harder playing raises the upper oscillators (overtones) relative to the fundamental.
    public double VelHarm;
    public double Noise,NoiseHz=2500,NoiseQ=.8,NoiseTrack;public bool NoiseToFilter;
    // How much the bow or breath noise pulses with each period of the wave (0 steady, 1 fully).
    public double NoiseSync;
    public double Chiff,ChiffDecay=.03,ChiffHz=3000;
    public int Filter;// 0 none, 1 low 12 dB, 2 low 24 dB, 3 band, 4 high
    public double Cutoff=18000,KeyTrack=1,Res=.7071,EnvOct,VelOct,FA=.005,FD=.3,FS=1,LfoRate,LfoOct;
    public double A=.005,D=.3,S=1,R=.08;
    public double VibRate=5.2,VibCents,VibDelay=.3,PitchCents,PitchTime=.05,Rise,Drift;
    public double Drive,Steps,Trem,TremRate=5,Rotary,RotaryRate=6.4,PwmRate,PwmDepth;
    public (double Hz,double Db,double Q)[] Body=[];
    public bool Formants;
    public int[] Arp=[];public double ArpRate=19;
    public override int Tail(double hz)=>(int)(R*1.4*Dsp.Rate)+64;
    public override NoteVoice Create(double hz,int pitch,double velocity,int hold,uint seed,double level)=>new AnalogVoice(this,hz,velocity,hold,seed,level);
}

sealed class AnalogVoice:NoteVoice
{
    readonly AnalogPatch p;
    readonly double hz,vel,amp,norm,holdT,lfoPhase,vibPhase;
    double dcL,dcR,dcXL,dcXR;
    readonly int units,oscs;
    readonly double[] phase,slave,inc,panL,panR,level,pw;
    Svf f1L,f1R,f2L,f2R,noise,chiff;
    readonly Biquad[] bodyL,bodyR;
    readonly double[] formGain;
    Rng rng;
    double pitchMul=1,trem=1,rotL=1,rotR=1;
    // Each unison player gets a slightly different vibrato speed and phase, like a real section.
    readonly double[] unitMul,unitVibPhase,unitVibRate,harmGain;
    // Band-limited waves are generated at twice the rate and decimated, which keeps
    // the remaining aliasing of the polynomial BLEP steps and hard sync out of the audible band.
    readonly bool over,smooth;
    readonly bool[] limited;
    readonly double[] smoothL=new double[16],smoothR=new double[16];
    int smoothAt;
    readonly double[] histL=new double[64],histR=new double[64];
    int histAt;
    public AnalogVoice(AnalogPatch patch,double hz,double vel,int hold,uint seed,double level)
    {
        p=patch;this.hz=hz;this.vel=vel;holdT=hold*Dsp.Inv;rng=new(seed);
        units=Max(1,p.Unison);oscs=p.Oscs.Length;
        phase=new double[units*oscs];slave=new double[units*oscs];inc=new double[units*oscs];
        panL=new double[units];panR=new double[units];this.level=new double[oscs];pw=new double[oscs];
        for(int u=0;u<units;u++)
        {
            double spread=units==1?0:u/(units-1.0)*2-1;
            // Pan positions are a shuffled copy of the detune positions, so the stereo
            // image stays centred while neighbouring detunes land on different sides.
            int slot=units==1?0:(u*(units-1)+units/2)%units;
            var (l,r)=Dsp.Pan(p.Width*(units==1?0:slot/(units-1.0)*2-1));
            panL[u]=l;panR[u]=r;
            for(int o=0;o<oscs;o++)
            {
                var osc=p.Oscs[o];
                inc[u*oscs+o]=hz*osc.Ratio*Pow(2,(osc.Cents+p.Spread*spread)/1200)*Dsp.Inv;
                phase[u*oscs+o]=units==1&&osc.Wave!=W.Sine?0:(rng.Next()+1)*.5;
            }
        }
        harmGain=p.Oscs.Select(o=>p.VelHarm==0||o.Ratio<=1?1:Min(2,Pow(Max(vel,.05)/.79,p.VelHarm*Log2(o.Ratio)))).ToArray();
        unitMul=new double[units];unitVibPhase=new double[units];unitVibRate=new double[units];
        for(int u=0;u<units;u++){unitMul[u]=1;unitVibPhase[u]=(rng.Next()+1)*PI;unitVibRate[u]=1+.09*rng.Next();}
        limited=p.Oscs.Select(o=>o.Wave is W.Saw or W.Square or W.Tri or W.Sync).ToArray();
        over=limited.Any(x=>x);smooth=limited.Any(x=>!x);
        double sum=p.Oscs.Sum(o=>Abs(o.Level));
        norm=1/(Max(.3,sum)*Sqrt(units));amp=level;
        lfoPhase=(rng.Next()+1)*PI;vibPhase=(rng.Next()+1)*PI;
        noise.Set(p.NoiseHz*Pow(hz/Dsp.C4,p.NoiseTrack),p.NoiseQ);
        chiff.Set(p.ChiffHz,1.2);
        bodyL=p.Formants?p.Body.Select(b=>Biquad.Band(b.Hz,b.Q)).ToArray():Dsp.Body(p.Body);
        bodyR=bodyL.Select(b=>b.Fresh()).ToArray();
        formGain=p.Body.Select(b=>Pow(10,b.Db/20)).ToArray();
    }
    void Control(double t)
    {
        double cents=p.PitchCents*Exp(-t/p.PitchTime)+p.Rise*t;
        bool ensemble=p.Section&&units>1&&p.VibCents!=0;
        double vibFade=Clamp((t-p.VibDelay)/.35,0,1);
        if(p.VibCents!=0&&!ensemble)cents+=p.VibCents*vibFade*Sin(Tau*p.VibRate*t+vibPhase);
        if(p.Drift!=0)cents+=p.Drift*Sin(Tau*.31*t+lfoPhase)+.5*p.Drift*Sin(Tau*.73*t);
        if(p.Arp.Length>0)cents+=100*p.Arp[(int)(t*p.ArpRate)%p.Arp.Length];
        if(p.Rotary!=0)
        {
            double rot=Tau*p.RotaryRate*t;
            cents+=p.Rotary*6*Sin(rot);
            rotL=1+.42*p.Rotary*Sin(rot);rotR=1+.42*p.Rotary*Sin(rot+PI*.6);
        }
        pitchMul=Pow(2,cents/1200);
        // A sustained riser must stop climbing before its phase step can overflow.
        if(p.Rise>0)pitchMul=Min(pitchMul,17700/hz);
        if(ensemble)
            for(int u=0;u<units;u++)
                unitMul[u]=Pow(2,p.VibCents*vibFade*Sin(Tau*p.VibRate*unitVibRate[u]*t+unitVibPhase[u])/1200);
        for(int o=0;o<oscs;o++)
        {
            var osc=p.Oscs[o];
            level[o]=osc.Level*harmGain[o]*(osc.Decay>0?Exp(-t/osc.Decay):1);
            pw[o]=Clamp(osc.Pw+p.PwmDepth*Sin(Tau*p.PwmRate*t+lfoPhase)*.5,.04,.96);
        }
        trem=p.Trem==0?1:1-p.Trem*(.5+.5*Sin(Tau*p.TremRate*t+vibPhase));
        if(p.Filter!=0)
        {
            double fenv=p.EnvOct==0?0:Dsp.Adsr(t,holdT,p.FA,p.FD,p.FS,p.R*Dsp.T60);
            double oct=p.EnvOct*fenv+p.VelOct*(vel-.75)+(p.LfoOct==0?0:p.LfoOct*Sin(Tau*p.LfoRate*t+lfoPhase));
            double cut=Clamp(p.Cutoff*Pow(hz/Dsp.C4,p.KeyTrack)*Pow(2,oct),25,19000);
            f1L.Set(cut,p.Res);f1R.Set(cut,p.Res);
            if(p.Filter==2){f2L.Set(cut,.6);f2R.Set(cut,.6);}
        }
    }
    double Filter(ref Svf a,ref Svf b,double x)=>p.Filter switch{
        1=>a.Low(x),2=>b.Low(a.Low(x)),3=>a.Band(x),4=>a.High(x),_=>x};
    // which: 0 every oscillator, 1 only waves with steps (oversampled), 2 only the smooth ones.
    void Oscillators(double step,int which,out double l,out double r)
    {
        l=0;r=0;
        for(int u=0;u<units;u++)
        {
            double s=0;
            for(int o=0;o<oscs;o++)
            {
                if(which!=0&&limited[o]!=(which==1))continue;
                int k=u*oscs+o;
                double dt=inc[k]*pitchMul*unitMul[u]*step;
                if(Rig!=null)dt=Min(dt,.46);
                double ph=phase[k]+dt;
                bool wrap=ph>=1;if(wrap)ph-=1;
                phase[k]=ph;
                var osc=p.Oscs[o];
                double v;
                switch(osc.Wave)
                {
                    case W.Saw:v=2*ph-1-Dsp.Blep(ph,dt);break;
                    case W.Square:
                        double q=ph-pw[o];if(q<0)q+=1;
                        v=(ph<pw[o]?1:-1)+Dsp.Blep(ph,dt)-Dsp.Blep(q,dt)-(2*pw[o]-1);break;
                    case W.Tri:v=1-4*Abs(ph-.5);break;
                    case W.Sync:
                        double sp=wrap?ph*osc.Pw:slave[k]+dt*osc.Pw;
                        if(sp>=1)sp-=Floor(sp);
                        v=2*sp-1-Dsp.Blep(sp,dt*osc.Pw);
                        if(wrap)
                        {
                            // Smooth the reset of the slave wave after the master wraps (trailing half of a BLEP).
                            double before=slave[k]+(dt-ph)*osc.Pw;before-=Floor(before);
                            double x=ph/dt,jump=2*(sp-before);
                            v-=jump*.5*(1-x)*(1-x);
                        }
                        slave[k]=sp;break;
                    case W.Noise:v=rng.Next();break;
                    default:v=Sin(Tau*ph);break;
                }
                s+=v*level[o]*(Rig==null?1:Clamp((.46-dt/step)*12,0,1));
            }
            l+=s*panL[u];r+=s*panR[u];
        }
    }
    public override void Render(float[] work,int index,int age,int count)
    {
        for(int n=0;n<count;n++,index+=2)
        {
            double t=(age+n)*Dsp.Inv;
            if(ControlFrame(age+n)){
                Control(t);if(Rig!=null)pitchMul=Min(pitchMul*PitchRatio(age+n),17700/hz);
            }
            double env=Envelope(age+n,t,holdT,p.A,p.D,p.S,p.R*Dsp.T60);
            if(t>holdT&&env<3e-5&&Rig is not {ModulateEnvelope:true}){Done=true;return;}
            double l,r;
            if(!over)Oscillators(1,0,out l,out r);
            else
            {
                Oscillators(.5,1,out double a1,out double b1);
                histAt=(histAt+1)&63;histL[histAt]=a1;histR[histAt]=b1;
                Oscillators(.5,1,out a1,out b1);
                histAt=(histAt+1)&63;histL[histAt]=a1;histR[histAt]=b1;
                l=0;r=0;
                foreach(var (at,c) in Dsp.HalfBand){int i=(histAt-at)&63;l+=histL[i]*c;r+=histR[i]*c;}
                if(smooth)
                {
                    // Sines and noise need no oversampling; delay them to line up with the filtered waves.
                    Oscillators(1,2,out a1,out b1);
                    smoothAt=(smoothAt+1)&15;smoothL[smoothAt]=a1;smoothR[smoothAt]=b1;
                    int d=(smoothAt-Dsp.HalfBandDelay/2)&15;
                    l+=smoothL[d];r+=smoothR[d];
                }
            }
            l*=norm;r*=norm;
            double breath=0;
            if(p.Noise!=0||p.Chiff!=0)
            {
                double z=rng.Next();
                if(p.Noise!=0)
                {
                    breath=noise.Band(z)*p.Noise*2.2;
                    if(p.NoiseSync>0)
                    {
                        double w=Sin(PI*phase[0]);w*=w;w*=w;
                        breath*=1-p.NoiseSync+p.NoiseSync*1.9*w;
                    }
                }
                if(p.Chiff!=0)breath+=chiff.Band(z)*p.Chiff*3*Exp(-t/p.ChiffDecay);
                if(p.NoiseToFilter){l+=breath;r+=breath;breath=0;}
            }
            l=Filter(ref f1L,ref f2L,l);r=Filter(ref f1R,ref f2R,r);
            l+=breath;r+=breath;
            if(bodyL.Length>0)
            {
                if(p.Formants)
                {
                    double fl=0,fr=0;
                    for(int b=0;b<bodyL.Length;b++){fl+=bodyL[b].Run(l)*formGain[b];fr+=bodyR[b].Run(r)*formGain[b];}
                    l=fl*1.6;r=fr*1.6;
                }
                else for(int b=0;b<bodyL.Length;b++){l=bodyL[b].Run(l);r=bodyR[b].Run(r);}
            }
            if(p.Drive>0)
            {
                double g=1+p.Drive,norm=1/Tanh(g);
                l=Tanh(l*g)*norm;r=Tanh(r*g)*norm;
            }
            if(p.Steps>0){l=Round(l*p.Steps)/p.Steps;r=Round(r*p.Steps)/p.Steps;}
            // Remove the offset left by asymmetric waves after saturation.
            double hl=l-dcXL+.9978*dcL,hr=r-dcXR+.9978*dcR;dcXL=l;dcXR=r;dcL=hl;dcR=hr;l=hl;r=hr;
            double gain=env*amp*trem;
            work[index]+=(float)(l*gain*rotL);work[index+1]+=(float)(r*gain*rotR);
        }
    }
}

// Struck or plucked resonators: a bank of decaying sinusoids. Each partial has its own
// decay, strings can be doubled for beating and two-stage decay, and the strike
// position, hammer noise and velocity-dependent brightness shape the attack.
sealed class ModalPatch:SoundPatch
{
    public double[]? Ratios,Amps,Decays;
    public int Count=16;
    public double B,Rolloff=1,Strike,Decay=2,DecayPow=1,KeyDecay=.5,Bright=1,DecayMin=.015;
    public int Strings=1;public double Detune,Second=2.5,SecondLevel=1;
    public double Hammer,HammerHz=1500,HammerDecay=.012,HammerQ=.8;
    public double Release=.1,Attack=.0012,Trem,TremRate=5,Spread,Pickup,Lowpass,MaxHz=17500;
    public bool AutoPan;
    // Stereo width of the partials: paired strings and alternate modes sit at slightly
    // different positions, as a close microphone pair would hear them.
    public double Stereo=.35;
    // Soundboard: a short diffuse resonance mixed with the strings (0 none).
    public double Board;
    public (double Hz,double Db,double Q)[] Body=[];
    public override int Tail(double hz)=>(int)(Release*7*Dsp.Rate)+64;
    public override NoteVoice Create(double hz,int pitch,double velocity,int hold,uint seed,double level)=>new ModalVoice(this,hz,pitch,velocity,hold,seed,level,0);
}

sealed class ModalVoice:NoteVoice
{
    readonly ModalPatch p;
    readonly double[] c,s,cw,sw,a,d,pl,pr,angular;
    double[]? bandwidth;
    readonly int count,hold;
    readonly double vel,rel,gainL,gainR,attack;
    readonly double hammerLevel;
    readonly Biquad[] body,bodyR;
    Svf hammer,hammerTop,lowL,lowR;
    readonly Allpass[]? boardL,boardR;
    Rng rng;
    bool released,begun;
    public ModalVoice(ModalPatch patch,double hz,int pitch,double vel,int hold,uint seed,double level,int unused)
    {
        p=patch;this.vel=vel;this.hold=hold;rng=new(seed);
        var parts=new List<(double W,double A,double D,double Pan)>();
        double keyScale=Clamp(Pow(Dsp.C4/hz,p.KeyDecay),.12,8),norm=0;
        int modes=p.Ratios?.Length??p.Count;
        for(int k=0;k<modes;k++)
        {
            int n=k+1;
            double ratio=p.Ratios?[k]??n*Sqrt(1+p.B*n*n);
            double f=hz*ratio;
            if(f>Min(p.MaxHz,Dsp.Rate*.45))continue;
            double amp=p.Amps?[k]??1/Pow(n,p.Rolloff);
            if(p.Strike>0&&p.Ratios==null)amp*=.08+.92*Abs(Sin(PI*n*p.Strike));
            // Upper partials of long harmonic series use one string to save work.
            int strings=k<16||p.Ratios!=null?Max(1,p.Strings):1;
            double weight=strings==1&&p.Strings>1?1+p.SecondLevel:1;
            norm+=amp*amp*weight*weight*strings;
            amp*=Pow(Max(vel,.05),p.Bright*Log2(Max(1,ratio)));
            double decay=Max(p.DecayMin,(p.Decays?[k]??p.Decay/Pow(n,p.DecayPow))*keyScale);
            for(int str=0;str<strings;str++)
            {
                double cents=strings<2?0:p.Detune*(str/(strings-1.0)-.5)*2;
                double w=Tau*f*Pow(2,cents/1200)/Dsp.Rate;
                double side=strings>1?(str==0?-1:1):(k%2==0?-.5:.5);
                parts.Add((w,(str==0?amp:amp*p.SecondLevel)*weight,str==0?decay:decay*p.Second,side*p.Stereo));
            }
        }
        count=parts.Count;
        c=new double[count];s=new double[count];cw=new double[count];sw=new double[count];a=new double[count];d=new double[count];
        pl=new double[count];pr=new double[count];angular=new double[count];
        double scale=level*.75/Max(.2,Sqrt(norm));
        for(int i=0;i<count;i++)
        {
            angular[i]=parts[i].W;cw[i]=Cos(parts[i].W);sw[i]=Sin(parts[i].W);
            c[i]=1;s[i]=0;a[i]=parts[i].A*scale;d[i]=Exp(-1/(parts[i].D*Dsp.Rate));
        }
        rel=Exp(-1/(p.Release*Dsp.Rate));
        double pan=p.Spread*Clamp((pitch-64)/36.0,-1,1);
        (gainL,gainR)=Dsp.Pan(pan);
        for(int i=0;i<count;i++)(pl[i],pr[i])=Dsp.Pan(parts[i].Pan);
        attack=Max(1,p.Attack*Dsp.Rate);
        hammerLevel=p.Hammer*Pow(vel,1.5)*level*1.5;
        hammer.Set(p.HammerHz,p.HammerQ);
        // Keep the felt noise below the hiss range; harder blows reach higher.
        hammerTop.Set(Min(16000,p.HammerHz*(2.5+3*vel)),.6);
        if(p.Board>0)
        {
            boardL=[new(53,.62),new(131,.6),new(229,.56),new(347,.5)];
            boardR=[new(67,.62),new(149,.6),new(211,.56),new(373,.5)];
        }
        if(p.Lowpass>0){lowL.Set(p.Lowpass*(.55+.6*vel),.6);lowR=lowL;}
        body=Dsp.Body(p.Body);bodyR=body.Select(b=>b.Fresh()).ToArray();
    }
    void Skip(int age)
    {
        for(int i=0;i<count;i++)
        {
            double ph=Atan2(sw[i],cw[i])*age;
            c[i]=Cos(ph);s[i]=Sin(ph);
            a[i]*=Pow(d[i],Min(age,hold));
            if(age>hold)a[i]*=Pow(d[i]*rel,age-hold);
        }
        if(age>hold)Release();
    }
    void Release(){released=true;for(int i=0;i<count;i++)d[i]*=rel;}
    public override void Render(float[] work,int index,int age,int count)
    {
        if(!begun){begun=true;if(age>0)Skip(age);}
        for(int n=0;n<count;n++,index+=2)
        {
            int at=age+n;
            if(at==hold&&!released)Release();
            if(Rig!=null&&(bandwidth==null||(at&15)==0)){
                bandwidth??=new double[this.count];
                double ratio=PitchRatio(at);
                for(int i=0;i<this.count;i++){
                    double w=angular[i]*ratio;
                    (sw[i],cw[i])=SinCos(w);
                    bandwidth[i]=Clamp((PI*.92-w)*3,0,1);
                }
            }
            double sl=0,sr=0;
            for(int i=0;i<this.count;i++)
            {
                double nc=c[i]*cw[i]-s[i]*sw[i];
                s[i]=c[i]*sw[i]+s[i]*cw[i];c[i]=nc;
                double v=s[i]*a[i]*(bandwidth?[i]??1);sl+=v*pl[i];sr+=v*pr[i];a[i]*=d[i];
            }
            if(at<attack){sl*=at/attack;sr*=at/attack;}
            double t=at*Dsp.Inv;
            if(hammerLevel>0&&t<p.HammerDecay*9){double h=hammerTop.Low(hammer.Band(rng.Next()))*hammerLevel*Exp(-t/p.HammerDecay);sl+=h;sr+=h;}
            if(p.Pickup>0)
            {
                double k=p.Pickup*vel;
                sl=(sl+k*sl*Abs(sl)*3)/(1+k);sr=(sr+k*sr*Abs(sr)*3)/(1+k);
            }
            if(boardL!=null)
            {
                double bl=sl,br=sr;
                foreach(var f in boardL)bl=f.Run(bl);
                foreach(var f in boardR!)br=f.Run(br);
                sl+=(bl-sl)*p.Board;sr+=(br-sr)*p.Board;
            }
            for(int b=0;b<body.Length;b++){sl=body[b].Run(sl);sr=bodyR[b].Run(sr);}
            if(p.Lowpass>0){sl=lowL.Low(sl);sr=lowR.Low(sr);}
            double l=sl*gainL,r=sr*gainR;
            if(p.Trem>0)
            {
                double m=Sin(Tau*p.TremRate*t);
                if(p.AutoPan){l*=1+p.Trem*m;r*=1-p.Trem*m;}
                else{double g=1-p.Trem*(.5+.5*m);l*=g;r*=g;}
            }
            work[index]+=(float)l;work[index+1]+=(float)r;
            if((at&1023)==1023)
            {
                double total=0;
                for(int i=0;i<this.count;i++)
                {
                    double m=1/Sqrt(c[i]*c[i]+s[i]*s[i]);c[i]*=m;s[i]*=m;total+=a[i];
                }
                if(total<2e-5&&t>p.HammerDecay*9){Done=true;return;}
            }
        }
    }
}

// Extended Karplus-Strong string: fractional tuning, frequency-dependent loss, pick
// position, a shaped excitation, optional second string, bridge buzz and a body.
sealed class PluckPatch:SoundPatch
{
    public double Decay=3,KeyDecay=.5,Damp=.25,Pick=.15,ExcBright=.6,Soft,Release=.1;
    public int Strings=1;public double Detune,Ratio2=1,Level2=.8,Width;
    public double Buzz,Pop,PopHz=2500,Drive,PostLp,PostHp;
    public double VibRate=5.5,VibCents,VibDelay=.25,Slide,SlideTime=.08;
    // Wooden body: a short diffuse resonance, different on each side (0 none).
    public double Board;
    public (double Hz,double Db,double Q)[] Body=[];
    public override int Tail(double hz)=>(int)(Release*1.1*Dsp.Rate)+256;
    public override NoteVoice Create(double hz,int pitch,double velocity,int hold,uint seed,double level)=>new PluckVoice(this,hz,velocity,hold,seed,level);
}

sealed class PluckString
{
    readonly double[] buf;
    readonly int mask;
    readonly double damp,g,gRelease,eta,period;
    public readonly double T60,ReleaseT60;
    readonly int delay;
    readonly bool smooth;
    int pos;
    double prev,apX,apY;
    public PluckString(PluckPatch p,double hz,double vel,ref Rng rng,bool modulated,double amplitude)
    {
        smooth=modulated;
        period=Max(3,Dsp.Rate/hz);
        damp=Clamp(p.Damp*(1.15-.3*vel),0,.5);
        double d=period-damp;
        delay=Max(1,(int)Floor(d-.5));
        double frac=d-delay;
        eta=(1-frac)/(1+frac);
        int size=1;while(size<period*(smooth?4.5:1.3)+8)size<<=1;
        buf=new double[size];mask=size-1;
        double t60=Clamp(p.Decay*Pow(Dsp.C4/hz,p.KeyDecay),.05,40);
        T60=t60;ReleaseT60=Min(t60,Max(.01,p.Release));
        g=Pow(.001,1/(t60*hz));
        gRelease=Min(g,Pow(.001,1/(Max(.01,p.Release)*hz)));
        int n=Max(2,(int)Round(period));
        var e=new double[n];
        int pick=Clamp((int)Round(p.Pick*n),1,n-1);
        double coef=Clamp(.04+.96*p.ExcBright*(.35+.65*vel),.02,1),y=0;
        for(int i=0;i<n;i++){y+=coef*(rng.Next()-y);e[i]=y;}
        var shaped=new double[n];
        for(int i=0;i<n;i++)shaped[i]=e[i]-(i>=pick?e[i-pick]:0);
        for(int i=0;i<n;i++)
        {
            double tri=i<pick?i/(double)pick:(n-i)/(double)(n-pick);
            shaped[i]=p.Soft*tri+(1-p.Soft)*shaped[i];
        }
        double mean=shaped.Average(),peak=1e-9;
        for(int i=0;i<n;i++){shaped[i]-=mean;peak=Max(peak,Abs(shaped[i]));}
        for(int i=0;i<n;i++)buf[(i-n)&mask]=shaped[i]/peak*amplitude;
    }
    public double Step(bool released,double buzz,double bend)
    {
        double y;
        if(smooth)
        {
            double at=pos-Max(2,period*bend-damp);
            int i=(int)Floor(at);double f=at-i;
            y=buf[i&mask]*(1-f)+buf[(i+1)&mask]*f;
        }
        else y=buf[(pos-delay)&mask];
        double lp=(1-damp)*y+damp*prev;prev=y;
        double fb;
        if(smooth)fb=lp;
        else{fb=eta*lp+apX-eta*apY;apX=lp;apY=fb;}
        fb*=released?gRelease:g;
        if(buzz>0)fb-=buzz*fb*Min(1,Abs(fb)*2.5);
        buf[pos&mask]=fb;pos++;
        return y;
    }
}

sealed class PluckVoice:NoteVoice
{
    readonly PluckPatch p;
    readonly PluckString[] strings;
    readonly double[] gl,gr;
    readonly double amp,vel,popLevel;
    readonly int hold;
    readonly Biquad[] body;
    Svf post,high,pop;
    readonly Allpass[]? boardL,boardR;
    Rng rng;
    double dcX,dcY,peak,resume=1;
    bool begun;
    public PluckVoice(PluckPatch patch,double hz,double vel,int hold,uint seed,double level,bool moving=false)
    {
        p=patch;this.vel=vel;this.hold=hold;rng=new(seed);
        bool mod=moving||p.VibCents!=0||p.Slide!=0;
        int count=Max(1,p.Strings);
        strings=new PluckString[count];gl=new double[count];gr=new double[count];
        for(int i=0;i<count;i++)
        {
            double f=i==0?hz:hz*p.Ratio2*Pow(2,p.Detune/1200*(i%2==1?1:-1));
            strings[i]=new PluckString(p,f,vel,ref rng,mod,i==0?1:p.Level2);
            (gl[i],gr[i])=Dsp.Pan(count==1?0:p.Width*(i==0?-1:1));
        }
        amp=level*.62/Sqrt(1+(count-1)*p.Level2*p.Level2);
        popLevel=p.Pop*vel*vel;
        pop.Set(p.PopHz,.9);
        body=Dsp.Body(p.Body);
        // Harder picking is brighter.
        if(p.PostLp>0)post.Set(Min(18000,p.PostLp*(.62+.48*vel)),.75);
        if(p.PostHp>0)high.Set(p.PostHp,.7);
        if(p.Board>0)
        {
            boardL=[new(41,.6),new(97,.58),new(173,.55),new(263,.5)];
            boardR=[new(47,.6),new(109,.58),new(157,.55),new(281,.5)];
        }
    }
    public override void Render(float[] work,int index,int age,int count)
    {
        if(!begun)
        {
            // After a seek into a ringing note, start at the level the string would have decayed to.
            begun=true;
            if(age>0)
            {
                var s=strings[0];
                double secs=Min(age,hold)*Dsp.Inv,after=Max(0,age-hold)*Dsp.Inv;
                resume=Pow(.001,secs/s.T60+after/s.ReleaseT60);
                if(resume<1e-4){Done=true;return;}
            }
        }
        for(int n=0;n<count;n++,index+=2)
        {
            int at=age+n;
            double t=at*Dsp.Inv;
            bool released=at>=hold;
            double bend=1;
            if(p.VibCents!=0||p.Slide!=0)
            {
                double cents=p.Slide*Exp(-t/p.SlideTime);
                if(p.VibCents!=0)cents+=p.VibCents*Clamp((t-p.VibDelay)/.3,0,1)*Sin(Tau*p.VibRate*t);
                bend=Pow(2,-cents/1200);
            }
            if(Rig!=null)bend/=PitchRatio(at);
            double l=0,r=0;
            for(int i=0;i<strings.Length;i++)
            {
                double v=strings[i].Step(released,p.Buzz,bend); 
                l+=v*gl[i];r+=v*gr[i];
            }
            double mono=(l+r)*.5,side=(l-r)*.5;
            if(popLevel>0&&t<.03)mono+=pop.Band(rng.Next())*popLevel*Exp(-t/.004)*2;
            for(int b=0;b<body.Length;b++)mono=body[b].Run(mono);
            if(p.Drive>0){double g=1+p.Drive*(.5+.5*vel);mono=Tanh(mono*g)/Tanh(g);}
            if(p.PostHp>0)mono=high.High(mono);
            if(p.PostLp>0)mono=post.Low(mono);
            double dc=mono-dcX+.9985*dcY;dcX=mono;dcY=dc;
            double ml=dc,mr=dc;
            if(boardL!=null)
            {
                double bl=dc,br=dc;
                foreach(var f in boardL)bl=f.Run(bl);
                foreach(var f in boardR!)br=f.Run(br);
                ml+=(bl-dc)*p.Board;mr+=(br-dc)*p.Board;
            }
            double outL=(ml+side)*amp*resume,outR=(mr-side)*amp*resume;
            work[index]+=(float)outL;work[index+1]+=(float)outR;
            peak=Max(peak*.9995,Abs(dc));
            if((at&511)==511&&t>.1&&peak<3e-5){Done=true;return;}
        }
    }
}

// Two-operator FM pairs summed together.
readonly record struct FmOp(double Car,double Mod,double Index,double IndexDecay,double Level,double Decay,double VelIndex=1);
sealed class FmPatch:SoundPatch
{
    public FmOp[] Ops=[];
    public bool LimitSpectrum;
    public double A=.002,D=1,S=1,R=.2,Trem,TremRate=5,VibCents,VibRate=5.5,VibDelay=.3,PitchCents,PitchTime=.02,Width,Drive;
    public override int Tail(double hz)=>(int)(R*1.4*Dsp.Rate)+64;
    public override NoteVoice Create(double hz,int pitch,double velocity,int hold,uint seed,double level)=>new FmVoice(this,hz,velocity,hold,level);
}
sealed class FmVoice:NoteVoice
{
    readonly FmPatch p;readonly double hz,vel,amp,holdT;
    readonly double[] pc,pm,qc,qm;
    readonly double spreadUp,spreadDown;
    double mul=1;
    public FmVoice(FmPatch patch,double hz,double vel,int hold,double level)
    {
        p=patch;this.hz=hz;this.vel=vel;holdT=hold*Dsp.Inv;
        pc=new double[p.Ops.Length];pm=new double[p.Ops.Length];qc=new double[p.Ops.Length];qm=new double[p.Ops.Length];
        // Width plays the left and right channels a few cents apart, which spreads the sound evenly.
        spreadUp=Pow(2,p.Width*1.1/1200);spreadDown=1/spreadUp;
        amp=level/Max(.3,p.Ops.Sum(o=>o.Level));
    }
    public override void Render(float[] work,int index,int age,int count)
    {
        for(int n=0;n<count;n++,index+=2)
        {
            double t=(age+n)*Dsp.Inv;
            double env=Envelope(age+n,t,holdT,p.A,p.D,p.S,p.R*Dsp.T60);
            if(t>holdT&&env<3e-5&&Rig is not {ModulateEnvelope:true}){Done=true;return;}
            if(ControlFrame(age+n))
            {
                double cents=p.PitchCents*Exp(-t/p.PitchTime);
                if(p.VibCents!=0)cents+=p.VibCents*Clamp((t-p.VibDelay)/.35,0,1)*Sin(Tau*p.VibRate*t);
                mul=Pow(2,cents/1200)*PitchRatio(age+n);
            }
            double l=0,r=0;
            for(int i=0;i<p.Ops.Length;i++)
            {
                var op=p.Ops[i];
                double step=hz*mul*Dsp.Inv;
                pc[i]+=step*op.Car*(p.Width==0?1:spreadDown);pm[i]+=step*op.Mod*(p.Width==0?1:spreadDown);
                if(pc[i]>1)pc[i]-=Floor(pc[i]);if(pm[i]>1)pm[i]-=Floor(pm[i]);
                double index2=op.Index*Pow(vel,op.VelIndex)*(op.IndexDecay>0?Exp(-t/op.IndexDecay):1);
                double level=op.Level*(op.Decay>0?Exp(-t/op.Decay):1);
                if(p.LimitSpectrum){
                    // Reduce sidebands before the upper edge of the spectrum, then fade
                    // the carrier itself. High keys keep their fundamental.
                    double frequency=hz*mul*spreadUp;
                    double room=19700-frequency*op.Car;
                    level*=Clamp(room/3000,0,1);
                    index2*=Clamp((room/(frequency*op.Mod)-.78)/(1+index2*1.4),0,1);
                }
                if(p.Width==0){double v=Sin(Tau*pc[i]+index2*Sin(Tau*pm[i]))*level;l+=v;r+=v;continue;}
                qc[i]+=step*op.Car*spreadUp;qm[i]+=step*op.Mod*spreadUp;
                if(qc[i]>1)qc[i]-=Floor(qc[i]);if(qm[i]>1)qm[i]-=Floor(qm[i]);
                l+=Sin(Tau*qc[i]+index2*Sin(Tau*qm[i]))*level;
                r+=Sin(Tau*pc[i]+index2*Sin(Tau*pm[i]))*level;
            }
            if(p.Drive>0){l=Tanh(l*(1+p.Drive));r=Tanh(r*(1+p.Drive));}
            double g=env*amp*(p.Trem==0?1:1-p.Trem*(.5+.5*Sin(Tau*p.TremRate*t)));
            work[index]+=(float)(l*g);work[index+1]+=(float)(r*g);
        }
    }
}
