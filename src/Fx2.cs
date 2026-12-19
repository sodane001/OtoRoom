using static System.Math;
namespace OtoRoom;

// Dub delay: a band-limited, saturating feedback loop that can be pushed past 100 % and
// still stays bounded, with a slow wobble on the delay time.
sealed class DubDelayFx:FxDsp
{
    readonly DelayLine lineL=new(Rate*11/10),lineR=new(Rate*11/10);
    double delay,fb,wobble;
    Biquad hpL=Biquad.High(280,.6),hpR=Biquad.High(280,.6),lpL=Biquad.Low(2600,.6),lpR=Biquad.Low(2600,.6);
    public override void Configure(double a,double b){delay=a*Rate/1000;fb=b*.01;}
    public override void Run(double l,double r,out double x,out double y)
    {
        wobble+=Tau*.35/Rate;if(wobble>Tau)wobble-=Tau;
        double d=delay*(1+.002*Sin(wobble));
        double dl=lineL.ReadCubic(d),dr=lineR.ReadCubic(d*1.5);
        // Cross the repeats so echoes alternate between the sides.
        double back=lpL.Run(hpL.Run(dr)),back2=lpR.Run(hpR.Run(dl));
        lineL.Write(Tanh(l+back*fb*1.1)+1e-18);lineR.Write(Tanh(r*.3+back2*fb*1.1)+1e-18);
        x=l+dl*.85;y=r+dr*.85;
    }
    public override void Clear(){lineL.Clear();lineR.Clear();hpL.Reset();hpR.Reset();lpL.Reset();lpR.Reset();wobble=0;}
}

// Two short modulated delays in opposite phase, each fed partly to the other side:
// a wide, still chorus without obvious wobble.
sealed class DimensionFx:FxDsp
{
    readonly DelayLine lineL=new(1024),lineR=new(1024);
    double phase,depth,cross;
    public override void Configure(double a,double b){depth=.2+a*.018;cross=b*.006;}
    public override void Run(double l,double r,out double x,out double y)
    {
        phase+=Tau*.25/Rate;if(phase>Tau)phase-=Tau;
        double m=Sin(phase)*depth*Rate/1000;
        lineL.Write(l);lineR.Write(r);
        double dl=lineL.ReadCubic(Rate*.006+m),dr=lineR.ReadCubic(Rate*.006-m);
        x=(l*.7+dl*.55-dr*cross)*1.2;y=(r*.7+dr*.55-dl*cross)*1.2;
    }
    public override void Clear(){lineL.Clear();lineR.Clear();phase=0;}
}

// Through-zero style jet flanger: a very short delay swept exponentially with strong feedback.
sealed class JetFlangerFx:FxDsp
{
    readonly DelayLine lineL=new(1024),lineR=new(1024);
    double phase,rate,fb,lastL,lastR;
    public override void Configure(double a,double b){rate=a*.1;fb=b*.0095;}
    public override void Run(double l,double r,out double x,out double y)
    {
        phase+=Tau*rate/Rate;if(phase>Tau)phase-=Tau;
        double sweepL=.5+.5*Sin(phase),sweepR=.5+.5*Sin(phase+.5);
        double dL=Rate*.00025*Pow(32,sweepL),dR=Rate*.00025*Pow(32,sweepR);
        lineL.Write(l+Tanh(lastL*fb));lineR.Write(r+Tanh(lastR*fb));
        lastL=lineL.ReadCubic(dL);lastR=lineR.ReadCubic(dR);
        x=(l+lastL)*.6;y=(r+lastR)*.6;
    }
    public override void Clear(){lineL.Clear();lineR.Clear();lastL=lastR=0;phase=0;}
}

// Air: a broad lift above 10 kHz plus a little generated top end for dull recordings.
sealed class AirFx:FxDsp
{
    Biquad shelfL,shelfR,splitL,splitR;double harm;
    public override void Configure(double a,double b)
    {
        var shelf=Biquad.Shelf(11000,a,true);shelfL=shelf.Keep(shelfL);shelfR=shelf.Keep(shelfR);
        var split=Biquad.High(7000,.6);splitL=split.Keep(splitL);splitR=split.Keep(splitR);
        harm=b*.004;
    }
    public override void Run(double l,double r,out double x,out double y)
    {
        double hl=splitL.Run(l),hr=splitR.Run(r);
        x=shelfL.Run(l)+harm*Tanh(hl*8)*.5;y=shelfR.Run(r)+harm*Tanh(hr*8)*.5;
    }
    public override void Clear(){shelfL.Reset();shelfR.Reset();splitL.Reset();splitR.Reset();}
}

// Bass enhancer: harmonics of the lowest band are generated and added an octave above,
// so the bass line stays audible on small speakers.
sealed class BassEnhanceFx:FxDsp
{
    Biquad lowL,lowR,bandL,bandR,lowL2,lowR2;double amount;
    public override void Configure(double a,double b)
    {
        var low=Biquad.Low(a,.7);lowL=low.Keep(lowL);lowR=low.Keep(lowR);lowL2=low.Keep(lowL2);lowR2=low.Keep(lowR2);
        var band=Biquad.Band(a*2.6,.8);bandL=band.Keep(bandL);bandR=band.Keep(bandR);
        amount=b*.012;
    }
    public override void Run(double l,double r,out double x,out double y)
    {
        double ll=lowL2.Run(lowL.Run(l)),lr=lowR2.Run(lowR.Run(r));
        double gl=bandL.Run(Tanh(Abs(ll)*4)-Tanh(ll*3)*.3),gr=bandR.Run(Tanh(Abs(lr)*4)-Tanh(lr*3)*.3);
        x=l+gl*amount;y=r+gr*amount;
    }
    public override void Clear(){lowL.Reset();lowR.Reset();lowL2.Reset();lowR2.Reset();bandL.Reset();bandR.Reset();}
}

// Frequency shifter: a Hilbert transform (two all-pass chains 90 degrees apart) and a
// quadrature oscillator move every partial by the same number of hertz.
sealed class FreqShiftFx:FxDsp
{
    static readonly double[] A=[.6923878,.9360654322959,.9882295226860,.9987488452737];
    static readonly double[] B=[.4021921162426,.8561710882420,.9722909545651,.9952884791278];
    sealed class Hilbert
    {
        readonly double[] xa=new double[8],ya=new double[8],xb=new double[8],yb=new double[8];
        double delayed;
        static double Chain(double x,double[] c,double[] xs,double[] ys)
        {
            for(int i=0;i<4;i++)
            {
                double a2=c[i]*c[i];
                double y=a2*(x+ys[2*i+1])-xs[2*i+1];
                xs[2*i+1]=xs[2*i];xs[2*i]=x;ys[2*i+1]=ys[2*i];ys[2*i]=y;
                x=y;
            }
            return x;
        }
        public (double I,double Q) Run(double x)
        {
            double i=Chain(x,A,xa,ya),q=Chain(x,B,xb,yb);
            double outI=delayed;delayed=i;
            return (outI,q);
        }
        public void Clear(){Array.Clear(xa);Array.Clear(ya);Array.Clear(xb);Array.Clear(yb);delayed=0;}
    }
    readonly Hilbert hl=new(),hr=new();
    double phase,shift,fb,lastL,lastR;
    public override void Configure(double a,double b){shift=a;fb=b*.009;}
    public override void Run(double l,double r,out double x,out double y)
    {
        phase+=Tau*shift/Rate;if(phase>Tau)phase-=Tau;if(phase<0)phase+=Tau;
        double c=Cos(phase),s=Sin(phase);
        var (il,ql)=hl.Run(l+lastL*fb);var (ir,qr)=hr.Run(r+lastR*fb);
        // The right side shifts the opposite way for a wide image.
        lastL=Tanh(il*c-ql*s);lastR=Tanh(ir*c+qr*s);
        x=lastL;y=lastR;
    }
    public override void Clear(){hl.Clear();hr.Clear();lastL=lastR=0;}
}

// Bucket-brigade chorus: darker, slightly noisy repeats with opposite modulation on each side.
sealed class BbdChorusFx:FxDsp
{
    readonly DelayLine lineL=new(2048),lineR=new(2048);
    Svf toneL,toneR;double phase,rate,depth;Rng rng=new(7);
    public override void Configure(double a,double b){rate=a*.1;depth=b*.01;toneL.Set(5200,.6);toneR.Set(5200,.6);}
    public override void Run(double l,double r,out double x,out double y)
    {
        phase+=Tau*rate/Rate;if(phase>Tau)phase-=Tau;
        double tri=2*Abs(phase/Tau-.5)*2-1;
        lineL.Write(l);lineR.Write(r);
        double dl=lineL.ReadCubic(Rate*(.0075+.0035*depth*tri)),dr=lineR.ReadCubic(Rate*(.0075-.0035*depth*tri));
        double hiss=rng.Next()*.00025;
        dl=toneL.Low(Tanh(dl*1.2)/1.2+hiss);dr=toneR.Low(Tanh(dr*1.2)/1.2+hiss);
        x=(l*.75+dl*.65)*1.3;y=(r*.75+dr*.65)*1.3;
    }
    public override void Clear(){lineL.Clear();lineR.Clear();toneL.Reset();toneR.Reset();}
}

// Volume swell: every new note fades in, removing the attack like a volume pedal.
sealed class SwellFx:FxDsp
{
    double fast,slow,gain=1,rise,sense;
    public override void Configure(double a,double b){rise=1/(a*.001*Rate);sense=1.4+(100-b)*.03;}
    public override void Run(double l,double r,out double x,out double y)
    {
        double level=Max(Abs(l),Abs(r));
        fast+=(level-fast)*(level>fast?.05:.002);
        slow+=(level-slow)*.0004;
        // An onset is a jump well above the recent average.
        if(fast>slow*sense+.002&&gain>.6)gain=0;
        gain=Min(1,gain+rise);
        double g=gain*gain*(3-2*gain);
        x=l*g;y=r*g;
    }
    public override void Clear(){fast=slow=0;gain=1;}
}

// Leveler: slow automatic gain toward a target loudness, like a patient engineer on a fader.
sealed class LevelerFx:FxDsp
{
    double target,range,power=1e-4,gain=1;
    public override void Configure(double a,double b){target=a;range=b*.12;}
    public override void Run(double l,double r,out double x,out double y)
    {
        double p=(l*l+r*r)*.5;
        power+=(p-power)*.00005;
        double db=10*Log10(power+1e-12);
        double want=db<-60?0:Clamp(target-db,-range,range);
        double g=Pow(10,want/20);
        gain+=(g-gain)*.00008;
        x=l*gain;y=r*gain;
    }
    public override void Clear(){power=1e-4;gain=1;}
}

// Telephone: a narrow voice band, a little clipping and line noise.
sealed class PhoneFx:FxDsp
{
    Biquad h1L,h1R,h2L,h2R,l1L,l1R,l2L,l2R;double drive;Rng rng=new(11);
    public override void Configure(double a,double b)
    {
        drive=1+a*.06;
        double lo=320+b*4,hi=3400-b*14;
        var h=Biquad.High(lo,.7);h1L=h.Keep(h1L);h1R=h.Keep(h1R);h2L=h.Keep(h2L);h2R=h.Keep(h2R);
        var lp=Biquad.Low(hi,.7);l1L=lp.Keep(l1L);l1R=lp.Keep(l1R);l2L=lp.Keep(l2L);l2R=lp.Keep(l2R);
    }
    public override void Run(double l,double r,out double x,out double y)
    {
        double m=(l+r)*.5+rng.Next()*.0015;
        double v=l2L.Run(l1L.Run(h2L.Run(h1L.Run(m))));
        v=Tanh(v*drive)/Sqrt(drive)*1.6;
        x=v;y=v;
    }
    public override void Clear(){h1L.Reset();h1R.Reset();h2L.Reset();h2R.Reset();l1L.Reset();l1R.Reset();l2L.Reset();l2R.Reset();}
}

// Ducking reverb: the tail steps back while the source plays and blooms in the gaps.
sealed class DuckVerbFx:FxDsp
{
    readonly ReverbFx verb=new(1.1,.02,4,.66);
    double env,depth;
    public override void Configure(double a,double b){verb.Configure(a,55);depth=b*.01;}
    public override void Run(double l,double r,out double x,out double y)
    {
        verb.Run(l,r,out double wl,out double wr);
        wl-=l;wr-=r;
        double level=Max(Abs(l),Abs(r));
        env+=(level-env)*(level>env?.01:.00025);
        double duck=1-depth*Min(1,env*6);
        x=l+wl*duck*1.25;y=r+wr*duck*1.25;
    }
    public override void Clear(){verb.Clear();env=0;}
}

// Distortion pedal: tightened lows, hard asymmetric clipping and a speaker-like roll-off.
sealed class DistortionFx:FxDsp
{
    Biquad preL,preR,midL,midR,postL,postR,dcL,dcR;double gain,prevL,prevR;
    public override void Configure(double a,double b)
    {
        gain=2+a*.9;
        var pre=Biquad.High(160,.6);preL=pre.Keep(preL);preR=pre.Keep(preR);
        var mid=Biquad.Peak(900,4,.8);midL=mid.Keep(midL);midR=mid.Keep(midR);
        var post=Biquad.Low(2200+b*80,.7);postL=post.Keep(postL);postR=post.Keep(postR);
        var dc=Biquad.High(35,.7);dcL=dc.Keep(dcL);dcR=dc.Keep(dcR);
    }
    public override void Run(double l,double r,out double x,out double y)
    {
        double il=midL.Run(preL.Run(l))*gain,ir=midR.Run(preR.Run(r))*gain;
        il=Saturate.Hard(il+.15,ref prevL)-.15;ir=Saturate.Hard(ir+.15,ref prevR)-.15;
        x=dcL.Run(postL.Run(il))*.21;y=dcR.Run(postR.Run(ir))*.21;
    }
    public override void Clear(){preL.Reset();preR.Reset();midL.Reset();midR.Reset();postL.Reset();postR.Reset();dcL.Reset();dcR.Reset();prevL=prevR=0;}
}
