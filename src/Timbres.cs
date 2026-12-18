using static System.Math;
namespace OtoLoom;

public sealed partial class Synth
{
    readonly record struct Voice(int Start,int Hold,int Sound,int Pitch,double Omega,float Level,int Attack,int Tail)
    {
        public int End => Start+Hold+Tail;
    }
    static Voice Make(int sound,Note n,int at,int length)
    {
        var inst=Instruments.All[sound];
        double hz=440*Pow(2,(n.Pitch-69)/12.0);
        return new(at,length,sound,n.Pitch,hz*Tau/Rate,0.34f*n.Velocity/127,inst.Attack,inst.Tail);
    }

    static double Noise(int age)
    {
        uint r=unchecked((uint)(age*747796405+2891336453L));
        r=((r>>((int)(r>>28)+4))^r)*277803737u;
        return ((r>>22)^r)/2147483648.0-1;
    }
    static double Harmonics(double x,double second,double third,double fourth=0,double fifth=0)
        =>Sin(x)+second*Sin(2*x)+third*Sin(3*x)+fourth*Sin(4*x)+fifth*Sin(5*x);
    static double Brass(double x,double t,double bite)
    {
        double f=x+.14*Sin(t*32);
        return .84*Tanh((1.2+bite*.68)*Sin(f+bite*(1-Exp(-18*t))*.67*Sin(f)))+.15*Sin(f*3);
    }
    static double Saw(double x,double step,bool square=false)
    {
        // Limit partials to below Nyquist even at the upper end of the keyboard.
        double value=0;
        for(int i=1;i<=14 && i*step<PI;i+=square?2:1)value+=Sin(x*i)/i;
        return value*(square?1:.64);
    }
    static float Tone(in Voice v,int age)
    {
        double t=age/(double)Rate,x=age*v.Omega;
        double envelope=Min(1,age/(double)v.Attack);
        if(age>v.Hold){double release=1.0-(age-v.Hold)/(double)v.Tail;envelope*=release*release;}
        double a=Sin(x);
        double wave=v.Sound switch
        {
            0=>(a+0.43*Sin(2.002*x)*Exp(-2.7*t)+0.21*Sin(3.008*x)+0.12*Sin(4.012*x)*Exp(-6*t))*Exp(-1.86*t),
            1=>Sin(x+1.4*Sin(2*x)*Exp(-5*t))*Exp(-1.45*t),
            2=>(a+0.55*Sin(2*x)*Exp(-3*t)+0.26*Sin(3*x))*Exp(-4.2*t),
            3=>(Tanh(1.7*a)+0.16*Sin(2*x))*Exp(-0.58*t),
            4=>(a+0.52*Sin(2*x)+0.32*Sin(3*x)+0.34*Sin(1.006*x)+0.28*Sin(4*x))*.69,
            5=>(a+Sin(1.004*x)+0.4*Sin(1.997*x))*.44,
            6=>Tanh(2.6*Sin(x+0.16*Sin(33*t)))*0.8,
            7=>(a+0.58*Sin(2.754*x)+0.22*Sin(5.405*x))*Exp(-3*t),
            8=>(a+0.5*Sin(x*4.02))*Exp(-9*t),
            9=>0.70*a+0.42*Sin(2*x)+0.23*Sin(4*x)+0.15*Sin(6*x),
            10=>Sin(x+0.09*Sin(31*t))+0.11*Sin(2*x),
            12=>(.95*a+.17*Sin(1.997*x)+.05*Sin(3*x))*Exp(-2.4*t),
            13=>(Harmonics(x,.52,.36,.17)+.19*Sin(x*6.01)*Exp(-7*t))*.86*Exp(-1.7*t),
            14=>(Sin(x+2.4*Sin(x*3.005)*Exp(-3*t))+.15*Sin(x*4.99))*Exp(-1.8*t),
            15=>Harmonics(x,.58,.56,.29,.4)*Exp(-3*t)*.75,
            16=>.58*a+.36*Sin(x*.5)+.32*Sin(2*x)+.18*Sin(3*x)+.12*Sin(x*5.998),
            17=>.47*Harmonics(x,.62,.45)+.42*Harmonics(x*1.009,.6,.38),
            18=>(a+.4*Sin(2.002*x)+.21*Sin(3*x)+.44*Sin(5.013*x)*Exp(-3*t)+.17*Noise(age)*Exp(-120*t))*Exp(-2.65*t),
            19=>Tanh(Harmonics(x,.41,-.23,.15)*1.48)*Exp(-1.62*t),
            20=>Harmonics(x,.52,-.3,.35)*Exp(-14*t),
            21=>Tanh(4.9*(a+.24*Sin(x*1.5)+.31*Sin(x*2.005)))*.76*Exp(-.7*t),
            22=>(a+.48*Sin(x*2.01)+.3*Sin(3*x)+.13*Sin(x*7.1))*Exp(-6*t),
            23=>Harmonics(x+.35*Exp(-30*t),.52,.14)*Exp(-2.9*t)+.18*Noise(age)*Exp(-63*t),
            24=>(1.08*a+.77*Sin(3*x)*Exp(-12*t)+.48*Noise(age)*Exp(-78*t))*Exp(-3.3*t),
            25=>1.22*Sin(x-.68*Exp(-40*t))*Exp(-.27*t),
            26=>.77*Tanh(2.4*Sin(x+2.65*Sin(x)*Exp(-5*t))),
            27=>.75*Harmonics(x+.37*Sin(37*t)*Min(1,t*5),.53,.31,.34,.15),
            28=>.8*Harmonics(x+.14*Sin(29*t),.65,.32,.14,.11)+.018*Noise(age),
            29=>(a+.32*Sin(3*x)+.09*Sin(5*x))*Exp(-8*t),
            30=>(a+.2*Sin(2.005*x)+.12*Sin(2.996*x))*Exp(-2.83*t),
            31=>(a+.52*Sin(2.016*x)+.38*Sin(3.027*x)+.21*Sin(4.07*x)*Exp(-3*t))*Exp(-3.4*t),
            32=>(Harmonics(x,.4,.72,.42,.36)*.72+.22*Noise(age)*Exp(-50*t))*Exp(-5.35*t),
            33=>Sin(x+.21*Sin(t*27)+1.1*Exp(-17*t))+.13*Sin(2*x)+.085*Noise(age),
            34=>Harmonics(x,.04,.36,.01,.16)*.98,
            35=>.72*Harmonics(x+.13*Sin(32*t),.8,.54,.3,.25),
            36=>Tanh(1.5*Harmonics(x+.2*Sin(30*t),.72,.29,.18))*.94,
            37=>Brass(x,t,1.7),
            38=>.73*Brass(x,t,.42)+.23*Sin(x*1.003),
            39=>.92*Sin(x+.06*Sin(t*36))+.017*Noise(age),
            40=>(a+.46*Sin(x*3.019)*Exp(-2*t)+.16*Sin(x*5.49))*Exp(-3.6*t),
            41=>(a+.24*Sin(x*3.999))*Exp(-1.5*t)*(.78+.22*Cos(34*t)),
            42=>(a+.4*Sin(2.84*x)*Exp(-11*t)+.22*Sin(5.3*x))*Exp(-6*t),
            43=>(a+.28*Sin(2.01*x)+.38*Sin(3.03*x))*Exp(-4*t),
            44=>Saw(x,v.Omega,true),
            45=>Saw(x,v.Omega),
            46=>a-Sin(3*x)/9+Sin(5*x)/25-Sin(7*x)/49,
            47=>Sin(x+2*Sin(x*1.997)*Exp(-9*t))*Exp(-6*t),
            48=>(Saw(x*.993,v.Omega)+Saw(x,v.Omega)+Saw(x*1.007,v.Omega))*.54,
            49=>.34*(Harmonics(x+.21*Sin(27*t),.45,.51)+Harmonics(x*1.005,.36,.52)+Harmonics(x*.995,.39,.45)),
            50=>(a+Sin(x*1.002)+.37*Sin(x*3.007)+.22*Sin(4.03*x))*.43,
            51=>.49*Sin(x+.9*Sin(3*t))+.32*Sin(.502*x)+.4*Sin(1.497*x+.64*Sin(4*t)),
            _=>Drum(v.Sound,v.Pitch,t,age)
        };
        return (float)(wave*envelope*v.Level);
    }
    static double Drum(int sound,int key,double t,int age)
    {
        double noise=Noise(age);
        bool kick=key is 35 or 36,snare=key is 38 or 39 or 40,hat=key is 42 or 44 or 46 or 49 or 51;
        double phase=Tau*(48*t+2.6*(1-Exp(-43*t)));
        if(sound==52)return (kick?Sign(Sin(phase)):hat?Sign(noise)*.54:snare?Sign(Noise(age/3)):Sign(Sin((400+key*19)*t)))*Exp(-(hat?52:23)*t);
        if(sound==53)
        {
            if(kick)return 1.67*Tanh(2*Sin(phase+.37*Exp(-200*t)))*Exp(-9*t);
            if(snare)return noise*1.59*Exp(-14*t)*(.76+.24*Cos(545*t));
            if(hat)return (noise+.3*Sign(Sin(t*39500)))*.74*Exp(-32*t);
        }
        if(sound==54)return (kick?1.48*Sin(phase*.88):snare?Noise(age/5)*1.2+.53*Sin(980*t):Noise(age/2)*.64)*Exp(-(hat?42:18)*t);
        if(sound==55)
        {
            double x=Tau*((kick?69:snare?172:hat?434:105+key%10*11)*t+.64*(1-Exp(-26*t)));
            return (Sin(x)+.41*Sin(x*1.59)+.22*Sin(x*2.18)+.4*noise*Exp(-55*t))*Exp(-(hat?23:7)*t)*(kick?1.38:.88);
        }
        if(kick)return 1.7*Sin(phase)*Exp(-11*t);
        if(snare)return (noise*1.38+Sin(1180*t)*.62)*Exp(-17*t);
        if(hat)return (noise+.3*Sin(51200*t))*Exp(-(key is 42 or 44?54:9)*t)*.76;
        return Sin(Tau*(95+(key%24)*9)*t)*Exp(-13*t);
    }
}
