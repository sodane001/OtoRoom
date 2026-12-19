using static System.Math;
namespace OtoRoom;

// Stateful processors for effects that need more than the inline cases in EffectUnit.
// Run returns the fully processed signal; EffectUnit blends it with the dry input by Mix.
abstract class FxDsp
{
    protected const int Rate=Synth.Rate;
    public abstract void Configure(double a,double b);
    public abstract void Run(double l,double r,out double x,out double y);
    public abstract void Clear();
    public static FxDsp? Create(string kind)=>kind switch{
        "room"=>new ReverbFx(.5,.004,3,.62),
        "hall"=>new ReverbFx(1.3,.021,4,.66),
        "plate"=>new ReverbFx(.72,.006,6,.74),
        "shimmer"=>new ReverbFx(1.15,.03,4,.68,shimmer:true),
        "gated"=>new ReverbFx(.6,.003,4,.68,gated:true),
        "spring"=>new SpringFx(),
        "early"=>new EarlyFx(),
        "tapeecho"=>new TapeEchoFx(),
        "lowshelf" or "highshelf" or "lp24"=>new ShelfFx(kind),
        "dj"=>new DjFilterFx(),
        "expand" or "deess" or "glue" or "maximize" or "pump"=>new DynamicsFx(kind),
        "multiband"=>new MultibandFx(),
        "rotary"=>new RotaryFx(),
        "ensemble"=>new EnsembleFx(),
        "autofilter"=>new AutoFilterFx(),
        "pitch" or "harmony" or "suboct" or "doubler"=>new PitchFx(kind),
        "tube" or "tapesat" or "fold" or "amp"=>new SaturateFx(kind),
        "lofi" or "vinyl"=>new LoFiFx(kind),
        "monobass" or "stereoize"=>new StereoFx(kind),
        "formant"=>new FormantFx(),
        "comb" or "resonator"=>new CombFx(kind),
        "stutter" or "reverse"=>new SliceFx(kind),
        "cathedral"=>new ReverbFx(2.2,.045,4,.7),
        "ambience"=>new ReverbFx(.28,.001,4,.55),
        "dubdelay"=>new DubDelayFx(),
        "dimension"=>new DimensionFx(),
        "jet"=>new JetFlangerFx(),
        "air"=>new AirFx(),
        "bassenh"=>new BassEnhanceFx(),
        "freqshift"=>new FreqShiftFx(),
        "bbd"=>new BbdChorusFx(),
        "swell"=>new SwellFx(),
        "leveler"=>new LevelerFx(),
        "phone"=>new PhoneFx(),
        "duckverb"=>new DuckVerbFx(),
        "dist"=>new DistortionFx(),
        _=>ExpandedEffects.Make(kind)
    };
}

sealed class DelayLine
{
    readonly double[] buf;readonly int mask;int pos;
    public DelayLine(int maxSamples){int n=1;while(n<maxSamples+4)n<<=1;buf=new double[n];mask=n-1;}
    public void Write(double x){buf[pos&mask]=x;pos++;}
    // Delay measured from the most recent Write.
    public double Read(int d)=>buf[(pos-1-d)&mask];
    public double ReadFrac(double d)
    {
        double at=pos-1-d;int i=(int)Floor(at);double f=at-i;
        return buf[i&mask]*(1-f)+buf[(i+1)&mask]*f;
    }
    public double ReadCubic(double d)
    {
        double at=pos-1-d;int i=(int)Floor(at);double f=at-i;
        double y0=buf[(i-1)&mask],y1=buf[i&mask],y2=buf[(i+1)&mask],y3=buf[(i+2)&mask];
        double c1=.5*(y2-y0),c2=y0-2.5*y1+2*y2-.5*y3,c3=.5*(y3-y0)+1.5*(y1-y2);
        return ((c3*f+c2)*f+c1)*f+y1;
    }
    public void Clear(){Array.Clear(buf);pos=0;}
}

// Schroeder all-pass diffuser.
sealed class Diffuser(int length,double gain)
{
    readonly DelayLine line=new(length+2);
    public double Run(double x)
    {
        double d=line.Read(length-1),v=x+gain*d;
        // Long pauses between phrases should not leave denormal feedback.
        if(Abs(v)<1e-26)v=0;
        line.Write(v);return d-gain*v;
    }
    public void Clear()=>line.Clear();
}

// Granular pitch shifter: two read heads sweep through a short buffer and cross-fade.
sealed class Shifter
{
    readonly DelayLine line=new(Synth.Rate/4);
    double phase,ratio=1,size=2000;
    public void Set(double semitones,double windowMs){ratio=Pow(2,semitones/12);size=Clamp(windowMs,10,200)*Synth.Rate/1000;}
    public double Run(double x)
    {
        line.Write(x);
        phase+=(1-ratio)/size;phase-=Floor(phase);
        double p2=phase+.5;if(p2>=1)p2-=1;
        double w1=Sin(PI*phase),w2=Sin(PI*p2);
        return line.ReadFrac(phase*size+1)*w1*w1+line.ReadFrac(p2*size+1)*w2*w2;
    }
    public void Clear(){line.Clear();phase=0;}
}

// Eight-line feedback delay network with a Householder matrix, input diffusion,
// pre-delay, in-loop high-frequency damping and slow modulation of two lines.
sealed class ReverbFx:FxDsp
{
    const int N=8;
    static readonly int[] Primes=[1031,1327,1523,1871,2053,2311,2539,2803];
    static readonly int[] Diffusion=[142,107,379,277,211,331];
    readonly DelayLine[] lines=new DelayLine[N];
    readonly double[] len=new double[N],g=new double[N],z=new double[N],o=new double[N];
    readonly Diffuser[] diffL,diffR;
    readonly DelayLine pre;
    readonly double scale,preDelay,density;
    readonly bool shimmer,gated;
    readonly Shifter shiftL=new(),shiftR=new();
    double damp,lfo,inGain,outGain,gateEnv,gateLevel;
    int gateHold,gateLength,tailLength,remaining;
    Biquad lowCutL,lowCutR;
    public ReverbFx(double scale,double preDelay,int diffusers,double density,bool shimmer=false,bool gated=false)
    {
        this.scale=scale;this.preDelay=preDelay;this.density=density;this.shimmer=shimmer;this.gated=gated;
        for(int i=0;i<N;i++){len[i]=Primes[i]*scale;lines[i]=new((int)len[i]+40);}
        diffL=Diffusion.Take(diffusers).Select((d,i)=>new Diffuser((int)(d*Max(.6,scale)),density)).ToArray();
        diffR=Diffusion.Take(diffusers).Select((d,i)=>new Diffuser((int)(d*Max(.6,scale)*1.07)+3,density)).ToArray();
        pre=new((int)(Rate*.12));
        shiftL.Set(12,90);shiftR.Set(12,110);
        lowCutL=Biquad.High(110);lowCutR=Biquad.High(110);
    }
    public override void Configure(double a,double b)
    {
        double size=a*.01,bright=b*.01;
        double rt=gated?1.6:scale switch{<.55=>.25+2.3*Pow(size,1.5),<.8=>.45+4.5*Pow(size,1.5),_=>.9+7.5*Pow(size,1.6)};
        if(shimmer)rt=2+8*size;
        // Bound the work per item during long gaps. Leave over three
        // 60 dB decay periods plus pre-delay and diffusion before idling.
        tailLength=(int)Ceiling((3.5*rt+.45)*Rate);
        if(remaining>0)remaining=Max(remaining,tailLength);
        for(int i=0;i<N;i++)g[i]=Pow(10,-3*len[i]/(rt*Rate))*(shimmer?.985:1);
        double fc=900*Pow(2,bright*4.2);
        damp=1-Exp(-Tau*fc/Rate);
        inGain=.36;outGain=gated?.7:shimmer?.4:scale>1?.9:.55;
        gateLength=(int)(Rate*(.08+.004*a));
    }
    public override void Run(double l,double r,out double x,out double y)
    {
        lfo+=Tau*.6/Rate;if(lfo>Tau)lfo-=Tau;
        if(!shimmer){
            if(l!=0||r!=0)remaining=tailLength;
            else if(remaining>0)remaining--;
            else{x=y=0;return;}
        }
        pre.Write((l+r)*.5);
        double input=pre.Read((int)(preDelay*Rate));
        double inL=input,inR=input;
        for(int i=0;i<diffL.Length;i++){inL=diffL[i].Run(inL);inR=diffR[i].Run(inR);}
        double sum=0;
        for(int i=0;i<N;i++)
        {
            double v=i<2?lines[i].ReadFrac(len[i]+(6+i*3)*Sin(lfo+i*1.7)):lines[i].Read((int)len[i]);
            z[i]+=damp*(v-z[i]);
            o[i]=z[i]*g[i];sum+=o[i];
        }
        sum*=2.0/N;
        double fbL=0,fbR=0;
        // The octave-up feedback is saturated and kept small so the loop gain stays below one.
        if(shimmer){fbL=Tanh(shiftL.Run(o[0]+o[2])*.5)*.16;fbR=Tanh(shiftR.Run(o[1]+o[3])*.5)*.16;}
        for(int i=0;i<N;i++)lines[i].Write(o[i]-sum+((i&1)==0?inL+fbL:inR+fbR)*inGain+1e-18);
        double wl=o[0]-o[2]+o[4]-o[6]+.6*(o[1]+o[5]);
        double wr=o[1]-o[3]+o[5]-o[7]+.6*(o[2]+o[6]);
        wl=lowCutL.Run(wl)*outGain;wr=lowCutR.Run(wr)*outGain;
        if(gated)
        {
            double level=Max(Abs(l),Abs(r));
            gateLevel=Max(level,gateLevel*.9995);
            if(level>.05){gateHold=gateLength;}
            double target=gateHold-->0?1:0;
            gateEnv+=(target-gateEnv)*(target>gateEnv?.02:.0025);
            wl*=gateEnv;wr*=gateEnv;
        }
        x=l+wl;y=r+wr;
    }
    public override void Clear()
    {
        foreach(var line in lines)line.Clear();
        foreach(var d in diffL)d.Clear();foreach(var d in diffR)d.Clear();
        pre.Clear();shiftL.Clear();shiftR.Clear();Array.Clear(z);lowCutL.Reset();lowCutR.Reset();gateEnv=gateLevel=lfo=0;gateHold=remaining=0;
    }
}

// Spring tank: a dispersive all-pass chain (the "boing" chirp) inside a feedback loop.
sealed class SpringFx:FxDsp
{
    readonly double[] apL=new double[16],apR=new double[16];
    readonly DelayLine lineL=new(Rate/10),lineR=new(Rate/10);
    double fb,lpL,lpR,lfo,tone;
    Biquad hpL=Biquad.High(180),hpR=Biquad.High(180);
    public override void Configure(double a,double b){fb=.55+.0042*a;tone=1-Exp(-Tau*(1500+40*b)/Rate);}
    static double Chain(double[] state,double x,double c)
    {
        for(int i=0;i<state.Length;i++){double v=state[i]-c*x;double y=x+c*v;state[i]=y;x=v;}
        return x;
    }
    public override void Run(double l,double r,out double x,out double y)
    {
        lfo+=Tau*.9/Rate;
        double dl=lineL.ReadFrac(1420+8*Sin(lfo)),dr=lineR.ReadFrac(1597+8*Sin(lfo+2));
        lpL+=tone*(dl-lpL);lpR+=tone*(dr-lpR);
        double inL=Chain(apL,(l+r)*.5*.5+lpL*fb,.62),inR=Chain(apR,(l+r)*.5*.5+lpR*fb,.6);
        lineL.Write(Tanh(inL)+1e-18);lineR.Write(Tanh(inR)+1e-18);
        x=l+hpL.Run(lpL)*2.6;y=r+hpR.Run(lpR)*2.6;
    }
    public override void Clear(){Array.Clear(apL);Array.Clear(apR);lineL.Clear();lineR.Clear();lpL=lpR=lfo=0;hpL.Reset();hpR.Reset();}
}

// Early reflections only: a sense of room without a long tail.
sealed class EarlyFx:FxDsp
{
    // Separate, irregular reflection patterns for each side give a wide but uncoloured room.
    // Later reflections are quieter and darker, like walls further away.
    static readonly (double Ms,double Gain)[][] Taps=[Pattern(1),Pattern(2)];
    static (double,double)[] Pattern(int seed)
    {
        var taps=new (double,double)[22];double energy=0;
        for(int i=0;i<taps.Length;i++)
        {
            double ms=3.1+2.6*i+.075*i*i+1.3*Sin(i*12.9898+seed*78.233);
            double g=Exp(-ms/26)*((i*7+seed)%3==1?-1:1);
            taps[i]=(ms,g);energy+=g*g;
        }
        double norm=Sqrt(.92/energy);
        return taps.Select(t=>(t.Item1,t.Item2*norm)).ToArray();
    }
    readonly DelayLine line=new(Rate/4);
    readonly int[][] at=[new int[22],new int[22]];
    Svf toneL,toneR,farL,farR;
    public override void Configure(double a,double b)
    {
        double size=.4+a*.016;
        for(int c=0;c<2;c++)for(int i=0;i<22;i++)at[c][i]=(int)(Taps[c][i].Ms*size*Rate/1000);
        double hz=1500*Pow(2,b*.04);
        toneL.Set(hz,.6);toneR.Set(hz,.6);farL.Set(hz*.45,.6);farR.Set(hz*.45,.6);
    }
    public override void Run(double l,double r,out double x,out double y)
    {
        line.Write((l+r)*.5);
        double nl=0,nr=0,fl=0,fr=0;
        for(int i=0;i<11;i++){nl+=line.Read(at[0][i])*Taps[0][i].Gain;nr+=line.Read(at[1][i])*Taps[1][i].Gain;}
        for(int i=11;i<22;i++){fl+=line.Read(at[0][i])*Taps[0][i].Gain;fr+=line.Read(at[1][i])*Taps[1][i].Gain;}
        x=l+(toneL.Low(nl)+farL.Low(fl))*.55;y=r+(toneR.Low(nr)+farR.Low(fr))*.55;
    }
    public override void Clear(){line.Clear();toneL.Reset();toneR.Reset();farL.Reset();farR.Reset();}
}

// Tape echo: wow and flutter on the read head, saturation and tone loss in the loop.
sealed class TapeEchoFx:FxDsp
{
    readonly DelayLine lineL=new(Rate*11/10),lineR=new(Rate*11/10);
    double delay,fb,wow,flutter;Svf lpL,lpR;Biquad hpL=Biquad.High(90),hpR=Biquad.High(90);
    public override void Configure(double a,double b){delay=a*Rate/1000;fb=b*.0105;lpL.Set(3200,.6);lpR.Set(3000,.6);}
    public override void Run(double l,double r,out double x,out double y)
    {
        wow+=Tau*.55/Rate;flutter+=Tau*6.3/Rate;if(wow>Tau)wow-=Tau;if(flutter>Tau)flutter-=Tau;
        double mod=delay*(1+.0035*Sin(wow)+.0009*Sin(flutter));
        double dl=lineL.ReadCubic(mod),dr=lineR.ReadCubic(mod*1.004);
        lineL.Write(Tanh(l+hpL.Run(lpL.Low(dl))*fb)+1e-18);lineR.Write(Tanh(r+hpR.Run(lpR.Low(dr))*fb)+1e-18);
        x=l+dl*.8;y=r+dr*.8;
    }
    public override void Clear(){lineL.Clear();lineR.Clear();lpL.Reset();lpR.Reset();hpL.Reset();hpR.Reset();wow=flutter=0;}
}

sealed class ShelfFx(string kind):FxDsp
{
    public Biquad First,Second;
    Biquad aL,aR,bL,bR;double drive;
    public override void Configure(double a,double b)
    {
        switch(kind)
        {
            case "lowshelf":First=Biquad.Shelf(a,b,false);Second=Biquad.Peak(1000,0,1);break;
            case "highshelf":First=Biquad.Shelf(a,b,true);Second=Biquad.Peak(1000,0,1);break;
            default:First=Biquad.Low(a,.54+b*.1);Second=Biquad.Low(a,.54);drive=1+b*.05;break;
        }
        aL=First.Keep(aL);aR=First.Keep(aR);bL=Second.Keep(bL);bR=Second.Keep(bR);
    }
    public override void Run(double l,double r,out double x,out double y)
    {
        if(drive>0){l=Tanh(l*drive)/drive*1.1;r=Tanh(r*drive)/drive*1.1;}
        x=bL.Run(aL.Run(l));y=bR.Run(aR.Run(r));
    }
    public override void Clear(){aL.Reset();aR.Reset();bL.Reset();bR.Reset();}
}

// One-knob DJ filter: negative values sweep a low-pass down, positive values a high-pass up.
sealed class DjFilterFx:FxDsp
{
    Svf l1,r1,l2,r2;double amount;
    public override void Configure(double a,double b)
    {
        amount=a;double q=.6+b*.12;
        double hz=a<0?20000*Pow(2,a*.095):20*Pow(2,a*.085);
        l1.Set(hz,q);r1.Set(hz,q);l2.Set(hz,.6);r2.Set(hz,.6);
    }
    public override void Run(double l,double r,out double x,out double y)
    {
        if(Abs(amount)<1){x=l;y=r;return;}
        if(amount<0){x=l2.Low(l1.Low(l));y=r2.Low(r1.Low(r));}
        else{x=l2.High(l1.High(l));y=r2.High(r1.High(r));}
    }
    public override void Clear(){l1.Reset();r1.Reset();l2.Reset();r2.Reset();}
}

sealed class DynamicsFx(string kind):FxDsp
{
    double a,b,env=0,gain=1,phase,attack,release,threshold,ratio,makeup;
    Svf splitL,splitR;
    public override void Configure(double a,double b)
    {
        this.a=a;this.b=b;
        switch(kind)
        {
            case "expand":threshold=a;ratio=b;attack=Coef(.001);release=Coef(.12);break;
            case "deess":splitL.Set(a,.7);splitR.Set(a,.7);threshold=b;attack=Coef(.0008);release=Coef(.06);break;
            case "glue":threshold=a;ratio=b*.1;attack=Coef(.03);release=Coef(.3);makeup=Pow(10,-threshold*(1-1/ratio)*.4/20);break;
            case "maximize":makeup=Pow(10,a/20);threshold=Pow(10,b/20);release=Coef(.08);break;
        }
    }
    static double Coef(double seconds)=>1-Exp(-1/(seconds*Rate));
    public override void Run(double l,double r,out double x,out double y)
    {
        switch(kind)
        {
            case "expand":
            {
                double level=Max(Abs(l),Abs(r));
                env+=(level-env)*(level>env?attack:release);
                double db=20*Log10(env+1e-9),target=db<threshold?Pow(10,(db-threshold)*(ratio-1)/20):1;
                gain+=(Max(target,1e-4)-gain)*(target>gain?.01:.002);
                x=l*gain;y=r*gain;break;
            }
            case "deess":
            {
                double hl=splitL.High(l),hr=splitR.High(r);
                double level=Max(Abs(hl),Abs(hr));
                env+=(level-env)*(level>env?attack:release);
                double db=20*Log10(env+1e-9),over=db-threshold;
                double target=over>0?Pow(10,-over*.75/20):1;
                gain+=(target-gain)*.02;
                x=l-hl*(1-gain);y=r-hr*(1-gain);break;
            }
            case "glue":
            {
                double level=(l*l+r*r)*.5;
                env+=(level-env)*(level>env?attack:release);
                double db=10*Log10(env+1e-12),over=db-threshold,knee=6;
                double reduce=over<-knee/2?0:over>knee/2?over*(1-1/ratio):(1-1/ratio)*Pow(over+knee/2,2)/(2*knee);
                gain=Pow(10,-reduce/20)*makeup;
                x=l*gain;y=r*gain;break;
            }
            case "maximize":
            {
                double il=l*makeup,ir=r*makeup,peak=Max(Abs(il),Abs(ir));
                double target=peak>threshold?threshold/peak:1;
                gain=target<gain?target:gain+(target-gain)*release;
                il*=gain;ir*=gain;
                x=threshold*Tanh(il/threshold);y=threshold*Tanh(ir/threshold);break;
            }
            default:
            {
                // Pump: a side-chain style dip at a steady rate.
                phase+=a*.1/Rate;if(phase>=1)phase-=1;
                double shape=1-Exp(-phase*9);
                double g=1-b*.01*(1-shape);
                x=l*g;y=r*g;break;
            }
        }
    }
    public override void Clear(){env=0;gain=1;phase=0;splitL.Reset();splitR.Reset();}
}

// Three-band compressor with fixed crossovers at 200 Hz and 3 kHz.
sealed class MultibandFx:FxDsp
{
    Svf lowL,lowR,highL,highR;
    readonly double[] env=new double[3];
    double threshold,ratio,makeup;
    public override void Configure(double a,double b)
    {
        threshold=a;ratio=b;makeup=Pow(10,-a*(1-1/b)*.35/20);
        lowL.Set(200,.5);lowR.Set(200,.5);highL.Set(3000,.5);highR.Set(3000,.5);
    }
    double Band(int i,double l,double r)
    {
        double level=(l*l+r*r)*.5;
        double att=i==0?.0012:.004,rel=i==0?.00012:.0004;
        env[i]+=(level-env[i])*(level>env[i]?att:rel);
        double over=10*Log10(env[i]+1e-12)-threshold;
        return over>0?Pow(10,-over*(1-1/ratio)/20):1;
    }
    public override void Run(double l,double r,out double x,out double y)
    {
        double ll=lowL.Low(l),lr=lowR.Low(r),hl=highL.High(l),hr=highR.High(r);
        double ml=l-ll-hl,mr=r-lr-hr;
        double g0=Band(0,ll,lr),g1=Band(1,ml,mr),g2=Band(2,hl,hr);
        x=(ll*g0+ml*g1+hl*g2)*makeup;y=(lr*g0+mr*g1+hr*g2)*makeup;
    }
    public override void Clear(){Array.Clear(env);lowL.Reset();lowR.Reset();highL.Reset();highR.Reset();}
}

// Rotating speaker: the horn (above 800 Hz) and drum spin at different speeds, giving
// Doppler vibrato, amplitude motion and stereo movement.
sealed class RotaryFx:FxDsp
{
    readonly DelayLine hornL=new(400),hornR=new(400);
    Svf split;double horn,drum,speed,depth;
    public override void Configure(double a,double b){speed=a*.1;depth=b*.01;split.Set(800,.6);}
    public override void Run(double l,double r,out double x,out double y)
    {
        double m=(l+r)*.5,lo=split.Low(m),hi=m-lo;
        horn+=Tau*speed/Rate;drum+=Tau*speed*.83/Rate;
        if(horn>Tau)horn-=Tau;if(drum>Tau)drum-=Tau;
        hornL.Write(hi);hornR.Write(hi);
        double hl=hornL.ReadFrac(40+28*depth*(1+Sin(horn)))*(1+.5*depth*Sin(horn));
        double hr=hornR.ReadFrac(40+28*depth*(1+Sin(horn+PI)))*(1+.5*depth*Sin(horn+PI));
        double dl=lo*(1+.25*depth*Sin(drum)),dr=lo*(1+.25*depth*Sin(drum+PI));
        x=dl+hl;y=dr+hr;
    }
    public override void Clear(){hornL.Clear();hornR.Clear();split.Reset();horn=drum=0;}
}

// Three-voice chorus with slow and fast modulation, as in classic string ensembles.
sealed class EnsembleFx:FxDsp
{
    readonly DelayLine lineL=new(2048),lineR=new(2048);
    double slow,fast,rate,depth;
    public override void Configure(double a,double b){rate=a*.1;depth=b*.01;}
    public override void Run(double l,double r,out double x,out double y)
    {
        lineL.Write(l);lineR.Write(r);
        slow+=Tau*rate/Rate;fast+=Tau*6.1/Rate;if(slow>Tau)slow-=Tau;if(fast>Tau)fast-=Tau;
        double sl=0,sr=0;
        for(int i=0;i<3;i++)
        {
            double ph=i*Tau/3;
            double m=(Sin(slow+ph)*.8+Sin(fast+ph)*.2)*depth;
            sl+=lineL.ReadFrac(440+300*m);sr+=lineR.ReadFrac(440-300*m);
        }
        x=sl/3*1.8;y=sr/3*1.8;
    }
    public override void Clear(){lineL.Clear();lineR.Clear();slow=fast=0;}
}

sealed class AutoFilterFx:FxDsp
{
    Svf fl,fr;double phase,rate,depth;int tick;
    public override void Configure(double a,double b){rate=a*.1;depth=b*.01;}
    public override void Run(double l,double r,out double x,out double y)
    {
        phase+=Tau*rate/Rate;if(phase>Tau)phase-=Tau;
        if((tick++&7)==0)
        {
            double hz=220*Pow(2,depth*6*(.5+.5*Sin(phase)));
            fl.Set(hz,2.2);fr.Set(hz*1.05,2.2);
        }
        x=fl.Low(l);y=fr.Low(r);
    }
    public override void Clear(){fl.Reset();fr.Reset();phase=0;tick=0;}
}

sealed class PitchFx(string kind):FxDsp
{
    readonly Shifter left=new(),right=new();
    readonly DelayLine dl=new(Rate/10),dr=new(Rate/10);
    double level=1,delay;Svf toneL,toneR;
    public override void Configure(double a,double b)
    {
        switch(kind)
        {
            case "pitch":left.Set(a,b);right.Set(a,b);break;
            case "harmony":left.Set(a,60);right.Set(a,66);level=b*.01;break;
            case "suboct":left.Set(-12,70);right.Set(-12,70);level=a*.01;toneL.Set(b,.6);toneR.Set(b,.6);break;
            default:left.Set(a*.01,30);right.Set(-a*.01,34);delay=b*Rate/1000;break;
        }
    }
    public override void Run(double l,double r,out double x,out double y)
    {
        switch(kind)
        {
            case "pitch":x=left.Run(l);y=right.Run(r);break;
            case "harmony":x=l+left.Run(l)*level;y=r+right.Run(r)*level;break;
            case "suboct":x=l+toneL.Low(left.Run(l))*level*1.6;y=r+toneR.Low(right.Run(r))*level*1.6;break;
            default:
                dl.Write(l);dr.Write(r);
                x=l*.8+left.Run(dl.Read((int)delay))*.7;y=r*.8+right.Run(dr.Read((int)(delay*1.3)))*.7;break;
        }
    }
    public override void Clear(){left.Clear();right.Clear();dl.Clear();dr.Clear();toneL.Reset();toneR.Reset();}
}

// Saturation with first-order antiderivative anti-aliasing: a nonlinearity applied to
// the average over each sample interval, which removes most of the aliasing.
sealed class SaturateFx(string kind):FxDsp
{
    double drive,output,prevL,prevR,bias;
    Biquad toneL,toneR,cab1L,cab1R,cab2L,cab2R,bumpL,bumpR,hiL,hiR;
    public override void Configure(double a,double b)
    {
        var old=(toneL,toneR,cab1L,cab1R,cab2L,cab2R,bumpL,bumpR,hiL,hiR);
        output=b*.01;
        switch(kind)
        {
            case "tube":drive=1+a*.09;bias=.18;toneL=toneR=Biquad.Low(9000);bumpL=bumpR=Biquad.Shelf(150,2,false);output=b*.006;break;
            case "tapesat":drive=1+a*.06;bias=0;toneL=toneR=Biquad.Low(18000-b*120,.6);bumpL=bumpR=Biquad.Peak(90,2.5,1);output=1;break;
            case "fold":drive=1+a*.08;bias=0;toneL=toneR=Biquad.Low(12000);bumpL=bumpR=Biquad.Peak(1000,0,1);output=b*.006;break;
            default:
                drive=1+a*.4;bias=.05;
                double bright=b*.01;
                toneL=toneR=Biquad.Shelf(2200,-6+12*bright,true);
                bumpL=bumpR=Biquad.High(80);
                cab1L=cab1R=Biquad.Peak(1600,3,1.2);cab2L=cab2R=Biquad.Low(4600,.9);hiL=hiR=Biquad.Peak(120,3,.9);
                output=.28;break;
        }
        toneL=toneL.Keep(old.toneL);toneR=toneR.Keep(old.toneR);bumpL=bumpL.Keep(old.bumpL);bumpR=bumpR.Keep(old.bumpR);
        cab1L=cab1L.Keep(old.cab1L);cab1R=cab1R.Keep(old.cab1R);cab2L=cab2L.Keep(old.cab2L);cab2R=cab2R.Keep(old.cab2R);hiL=hiL.Keep(old.hiL);hiR=hiR.Keep(old.hiR);
    }
    double F(double x)=>kind switch{
        "fold"=>-Cos(x*PI/2)*2/PI,
        "tapesat"=>Abs(x)<1e-9?0:Abs(x)-Log(1+Abs(x)),
        _=>Abs(x)>20?Abs(x)-Log(2):Log(Cosh(x))};
    double Shape(double x)=>kind switch{"fold"=>Sin(x*PI/2),"tapesat"=>x/(1+Abs(x)),_=>Tanh(x)};
    double Ad(double x,ref double prev)
    {
        double d=x-prev,y=Abs(d)<1e-6?Shape((x+prev)*.5):(F(x)-F(prev))/d;
        prev=x;return y;
    }
    public override void Run(double l,double r,out double x,out double y)
    {
        double il=l*drive+bias,ir=r*drive+bias;
        if(kind=="amp"){il=Tanh(il*.7)*2.2;ir=Tanh(ir*.7)*2.2;}
        double ol=Ad(il,ref prevL)-Shape(bias),or=Ad(ir,ref prevR)-Shape(bias);
        double norm=kind=="tapesat"?(1+drive*.25)/drive:kind=="fold"?1:1/Tanh(Max(1,drive*.5));
        ol*=norm;or*=norm;
        ol=toneL.Run(bumpL.Run(ol));or=toneR.Run(bumpR.Run(or));
        if(kind=="amp"){ol=cab2L.Run(cab1L.Run(hiL.Run(ol)));or=cab2R.Run(cab1R.Run(hiR.Run(or)));}
        x=ol*output;y=or*output;
    }
    public override void Clear(){prevL=prevR=0;toneL.Reset();toneR.Reset();bumpL.Reset();bumpR.Reset();cab1L.Reset();cab1R.Reset();cab2L.Reset();cab2R.Reset();hiL.Reset();hiR.Reset();}
}

sealed class LoFiFx(string kind):FxDsp
{
    readonly DelayLine lineL=new(2048),lineR=new(2048);
    Rng rng=new(77);
    double amount,second,holdL,holdR,count,step,bits,wow,crackle;
    Svf lpL,lpR,hpL,hpR;
    public override void Configure(double a,double b)
    {
        amount=a*.01;second=b*.01;
        if(kind=="lofi")
        {
            step=1+amount*5;bits=Pow(2,16-amount*10);
            lpL.Set(12000*Pow(.25,amount),.7);lpR.Set(12000*Pow(.25,amount),.7);
            hpL.Set(40+amount*120,.7);hpR.Set(40+amount*120,.7);
        }
        else
        {
            lpL.Set(16000*Pow(.35,second),.7);lpR.Set(16000*Pow(.35,second),.7);
            hpL.Set(30+second*250,.7);hpR.Set(30+second*250,.7);
        }
    }
    public override void Run(double l,double r,out double x,out double y)
    {
        wow+=Tau*(kind=="lofi"?.7:.55)/Rate;if(wow>Tau)wow-=Tau;
        lineL.Write(l);lineR.Write(r);
        double depth=kind=="lofi"?second*18:4+second*8;
        double dl=lineL.ReadFrac(30+depth*(1+Sin(wow))),dr=lineR.ReadFrac(30+depth*(1+Sin(wow)));
        if(kind=="lofi")
        {
            if((count+=1)>=step){count-=step;holdL=Round(dl*bits)/bits;holdR=Round(dr*bits)/bits;}
            dl=holdL;dr=holdR;
            double hiss=rng.Next()*.004*amount;
            x=hpL.High(lpL.Low(dl))+hiss;y=hpR.High(lpR.Low(dr))+hiss;
        }
        else
        {
            double z=rng.Next();
            crackle*=.86;
            if(Abs(z)>1-.00035*(.2+amount))crackle+=Sign(z)*(.02+.1*Abs(rng.Next()))*amount;
            double hiss=rng.Next()*.0025*amount;
            x=hpL.High(lpL.Low(dl))+crackle+hiss;y=hpR.High(lpR.Low(dr))+crackle*.9+hiss;
        }
    }
    public override void Clear(){lineL.Clear();lineR.Clear();lpL.Reset();lpR.Reset();hpL.Reset();hpR.Reset();rng=new(77);crackle=holdL=holdR=count=wow=0;}
}

sealed class StereoFx(string kind):FxDsp
{
    Svf lowL,lowR;readonly DelayLine line=new(Rate/20);double width,delay;
    public override void Configure(double a,double b)
    {
        if(kind=="monobass"){lowL.Set(a,.6);lowR.Set(a,.6);}
        else{width=a*.01;delay=b*Rate/1000;}
    }
    public override void Run(double l,double r,out double x,out double y)
    {
        if(kind=="monobass")
        {
            double ll=lowL.Low(l),lr=lowR.Low(r),mono=(ll+lr)*.5;
            x=l-ll+mono;y=r-lr+mono;
            return;
        }
        double m=(l+r)*.5;line.Write(m);
        double d=line.Read((int)delay)*width;
        x=l+d;y=r-d;
    }
    public override void Clear(){lowL.Reset();lowR.Reset();line.Clear();}
}

// Vowel filter: three formant band-passes morphing through a-e-i-o-u.
sealed class FormantFx:FxDsp
{
    static readonly double[,] Vowels={{800,1150,2900},{400,1700,2600},{300,2200,3000},{450,800,2830},{325,700,2530}};
    readonly Biquad[] bl=new Biquad[3],br=new Biquad[3];
    readonly double[] gains={1,.6,.25};
    public override void Configure(double a,double b)
    {
        double pos=a/100.0;int i=Min(3,(int)pos);double f=pos-i;
        double q=3+b*.12;
        for(int k=0;k<3;k++)
        {
            double hz=Vowels[i,k]*(1-f)+Vowels[i+1,k]*f;
            bl[k]=Biquad.Band(hz,q);br[k]=Biquad.Band(hz,q);
        }
    }
    public override void Run(double l,double r,out double x,out double y)
    {
        x=0;y=0;
        for(int k=0;k<3;k++){x+=bl[k].Run(l)*gains[k];y+=br[k].Run(r)*gains[k];}
        x*=6;y*=6;
    }
    public override void Clear(){for(int k=0;k<3;k++){bl[k].Reset();br[k].Reset();}}
}

sealed class CombFx(string kind):FxDsp
{
    readonly DelayLine[] l=[new(Rate/20),new(Rate/20),new(Rate/20)],r=[new(Rate/20),new(Rate/20),new(Rate/20)];
    readonly double[] delays=new double[3],lp=new double[6];
    double fb;
    public override void Configure(double a,double b)
    {
        double[] ratios=kind=="comb"?[1]:[1,1.5,2];
        for(int i=0;i<3;i++)delays[i]=i<ratios.Length?Rate/(a*ratios[i]):0;
        fb=kind=="comb"?b*.0095:.9+b*.00095;
    }
    public override void Run(double inL,double inR,out double x,out double y)
    {
        x=0;y=0;int n=kind=="comb"?1:3;
        for(int i=0;i<n;i++)
        {
            double dl=l[i].ReadFrac(delays[i]-1),dr=r[i].ReadFrac(delays[i]*1.002-1);
            lp[2*i]+=.6*(dl-lp[2*i]);lp[2*i+1]+=.6*(dr-lp[2*i+1]);
            double cl=kind=="comb"?dl:lp[2*i],cr=kind=="comb"?dr:lp[2*i+1];
            l[i].Write(inL*(kind=="comb"?1:.15)+cl*fb+1e-18);r[i].Write(inR*(kind=="comb"?1:.15)+cr*fb+1e-18);
            x+=dl;y+=dr;
        }
        if(kind=="comb"){x=(inL+x)*.5;y=(inR+y)*.5;}
        else{x=inL+x*.5;y=inR+y*.5;}
    }
    public override void Clear(){foreach(var d in l)d.Clear();foreach(var d in r)d.Clear();Array.Clear(lp);}
}

// Stutter repeats a captured slice; Reverse plays each slice backwards.
sealed class SliceFx(string kind):FxDsp
{
    readonly double[] bufL=new double[Rate],bufR=new double[Rate];
    int length,repeats,pos,cycle;
    public override void Configure(double a,double b)
    {
        int next=Max(64,(int)(a*Rate/1000));
        if(next!=length){length=next;pos=0;cycle=0;}
        repeats=Max(1,(int)b);
    }
    double Fade(int i)=>Min(1,Min(i,length-1-i)/(Rate*.004));
    public override void Run(double l,double r,out double x,out double y)
    {
        if(kind=="reverse")
        {
            // Record the current slice and play the previous one backwards.
            int half=cycle%2;
            int write=half*length+pos,read=(1-half)*length+(length-1-pos);
            bufL[write]=l;bufR[write]=r;
            double f=Fade(pos);
            x=bufL[read]*f;y=bufR[read]*f;
            if(++pos>=length){pos=0;cycle++;}
            return;
        }
        if(cycle==0){bufL[pos]=l;bufR[pos]=r;x=l;y=r;}
        else{double f=Fade(pos);x=bufL[pos]*f;y=bufR[pos]*f;}
        if(++pos>=length){pos=0;cycle=(cycle+1)%(repeats+1);}
    }
    public override void Clear(){Array.Clear(bufL);Array.Clear(bufR);pos=0;cycle=0;}
}
