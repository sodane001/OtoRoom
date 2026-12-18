using static System.Math;
namespace OtoRoom;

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
            56=>.77*Tanh(1.8*Harmonics(x,.66,-.51,.15,.42*Exp(-13*t)))*Exp(-4.62*t),
            57=>(a+.34*Sin(3.003*x)*Exp(-5*t)+.21*Sin(5.04*x)*Exp(-9*t)+.12*Sin(1.997*x))*Exp(-2.25*t),
            58=>.57*(Harmonics(x+.09*Sin(36*t),.32,.44,.09,.17)+.64*Harmonics(1.007*x,.28,.4,.06,.15))+.027*Noise(age),
            59=>.52*(Harmonics(x,.45,.44,.28)+Harmonics(x*1.006,.37,.51,.31)+.16*Noise(age)*Exp(-85*t))*Exp(-4.6*t),
            60=>(.79*Harmonics(x+.42*Exp(-70*t),.22,.71,-.17,.41)+.53*Sin(7.014*x)*Exp(-20*t)+.21*Noise(age)*Exp(-72*t))*Exp(-6.75*t),
            61=>(Tanh(1.32*a)+.21*Sin(2.002*x)*Exp(-7*t)-.13*Sin(3*x))*Exp(-1.36*t),
            62=>.91*Harmonics(x+.71*Exp(-13*t)+.17*Sin(30*t),.39*(1-Exp(-6*t)),.21,.11)*Exp(-.78*t),
            63=>(1.04*Tanh(1.67*a)+.39*Sin(2.002*x)+.36*Sin(5.01*x)*Exp(-10*t)+.27*Noise(age)*Exp(-92*t))*Exp(-1.7*t),
            64=>.76*Harmonics(x+.24*Sin(32*t)*Min(1,t*6),.59,.16,.29,.2)+.11*Sin(6.006*x)+.013*Noise(age),
            65=>.83*Harmonics(x+.09*Sin(21*t),.72,.46,.12,.08)+.16*Sin(3.016*x)+.037*Noise(age),
            66=>.48*(Harmonics(x*1.003,.53,.38,.28)+Harmonics(x*.997,.61,.29,.29))*(.79+.21*Cos(69*t)),
            67=>.89*Sin(x+.094*Sin(35*t))+.21*Sin(2.001*x)+.048*Sin(3*x)+.046*Noise(age)*Exp(-18*t),
            68=>.68*Harmonics(x-.11*Sin(28*t),.71,.53,.45,.32)+.18*Sin(x*5.995),
            69=>.72*Brass(x+.58*Exp(-29*t),t,1.02)+.25*Sin(2.003*x)+.12*Sin(4*x),
            70=>1.08*Tanh(1.25*Harmonics(x+.31*Exp(-19*t),.48,.21))+.15*Sin(3*x),
            71=>.92*Tanh(Harmonics(x+.27*Sin(33*t),.5,.36,.21,.19)*1.27)+.05*Noise(age)*Exp(-11*t),
            72=>(a+.35*Sin(x*3.007)+.56*Sin(x*6.01)*Exp(-12*t)+.21*Noise(age)*Exp(-55*t))*Exp(-12.5*t),
            73=>(.74*a+.44*Sin(2.011*x)+.31*Sin(2.419*x)*Exp(-.64*t)+.19*Sin(3.86*x)*Exp(-3*t)+.11*Sin(5.42*x))*Exp(-1.13*t),
            74=>.84*Sin(x-.16*Sin(t*38)-.97*Exp(-21*t))+.34*Sin(2*x)+.19*Sin(3*x)+.05*Noise(age),
            75=>(.68*Harmonics(x+.6*Exp(-28*t),.42,.72,.48,.33)+.31*Sin(x*1.007)+.27*Sin(5.05*x)*Exp(-6*t))*Exp(-2.55*t),
            76=>.77*(Saw(x,v.Omega)-Saw(x+2+.72*Sin(t*11),v.Omega)),
            77=>.41*(a+Sin(1.006*x)+.69*Sin(.998*x+.32*Sin(t*4))+(1-Exp(-2*t))*Harmonics(2.001*x,.32,.38)),
            80=>(.95*a+.29*Sin(x*2.003)+.12*Sin(x*3.012)+.23*Sin(x*4.02)*Exp(-6*t)+.11*Noise(age)*Exp(-66*t))*Exp(-2.17*t),
            81=>(Harmonics(x,.41,.28)+Harmonics(x*1.013,.44,.22)+.79*Sin(x*.988))*Exp(-2.91*t)*.48,
            82=>.77*Harmonics(x,.26,.63,.24,.08)+.25*Sin(2.001*x)+.02*Noise(age),
            83=>.64*Tanh(Harmonics(x,.86,-.44,.25)*1.85)+.45*Harmonics(x*.994,.31,.36,.14),
            84=>(.69*Harmonics(x,.38,.16)+.54*Harmonics(2.006*x,.37,.22)+.25*Sin(x*.993)+.11*Noise(age)*Exp(-42*t))*Exp(-2.74*t),
            85=>.86*Harmonics(x+3.8*Exp(-13*t)+.36*Sin(32*t),.14,.29,.06)*Exp(-1.07*t),
            86=>.81*Tanh(3.6*(a+.63*Sin(2*x)+.39*Sin(3.002*x)))+.24*Sin(x*.5),
            87=>.57*(Brass(x,t,2.4)+Saw(x*1.007,v.Omega)+Saw(x*.992,v.Omega))*(.75+.25*Exp(-6*t)),
            88=>Saw(x*(((int)(t*19)%3) switch{0=>1,1=>1.259921,_=>1.498307}),v.Omega*1.5,true)*.94,
            89=>Sin(x-.62*Exp(-108*t)+2.79*Sin(2.618*x)*Exp(-8*t))*Exp(-4.91*t),
            90=>.72*Harmonics(x+.43*Sin(36*t)+1.52*Exp(-18*t),.67,.43,.35,.24)+.034*Noise(age),
            91=>.67*(Harmonics(x,.83,.35,.39)+.51*Sin(1.004*x)+.33*Sin(6.04*x)*Exp(-5.35*t))*Exp(-2.4*t),
            92=>.91*Sin(x+.16*Sin(t*32)+.9*Exp(-32*t))+.09*Sin(x*2.01)+(.06+.26*Exp(-25*t))*Noise(age),
            93=>.86*Tanh(1.71*Harmonics(x+.14*Sin(31*t),.76,.49,.21,.12))+.24*Sin(x*2.996)+.043*Noise(age),
            94=>.44*(Harmonics(x,.74,.41,.23,.2)+Harmonics(x*1.002,.4,.58,.32)+.54*Sin(3*x+.1*Sin(t*22))),
            95=>(.74*a+.33*Sin(x*2.539)+.32*Sin(x*2.571)+.23*Sin(x*4.421)*Exp(-4*t))*Exp(-2.2*t),
            96=>(.43*Sin(x+.54*Sin(t*2))+.39*Sin(x*1.005)+.37*Sin(x*1.499)+.26*Sin(4.002*x+.82*Sin(t*11))),
            97=>.72*Harmonics(x+.09*Sin(t*32),.29+.29*Sin(t*5),.42,.12,.1)+.29*Sin(x*.995)+.24*Sin(3.006*x),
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
        if(sound==78)
        {
            if(kick)return 1.35*Sin(phase*1.13)*Exp(-14*t);
            if(snare)return ((Noise(age/3)+noise*.69)*(.85+.15*Cos(t*82))+.17*Sin(t*1250))*Exp(-8*t);
            if(hat)return (noise+.26*Sin(32500*t)+.15*Sin(41100*t))*.52*Exp(-(key==42?27:6)*t);
            return (Sin(Tau*(95+(key%24)*9)*t)+.19*noise)*Exp(-9*t);
        }
        if(sound==79)
        {
            if(key==56||key==51)return (Sin(Tau*546*t)+.78*Sin(Tau*829*t))*.61*Exp(-12*t);
            if(hat)return .89*noise*(1-Exp(-460*t))*Exp(-(key==42?57:22)*t);
            double x=Tau*((kick?129:snare?285:key==60?406:key==61?309:190+key%10*13)*t+.48*(1-Exp(-67*t)));
            return (Sin(x)+.29*Sin(x*1.54)+.31*Sin(x*2.17)*Exp(-12*t)+.55*noise*Exp(-67*t))*Exp(-(kick?13:17)*t);
        }
        if(sound==98)
        {
            if(kick)return (1.37*Tanh(1.56*Sin(phase*1.17))+.47*noise*Exp(-83*t))*Exp(-9*t);
            if(snare)return (1.02*noise+.54*Sin(t*1347)+.66*Noise(age/4))*Exp(-7.4*t)*Min(1,Max(0,(.225-t)*48));
            if(hat)return (noise+.45*Sign(Sin(t*38010)))*.64*Exp(-(key==42?38:5.3)*t);
        }
        if(sound==99)
        {
            if(kick)return 1.6*Sin(.91*phase+1.64*Exp(-110*t))*Exp(-6.2*t);
            if(snare)return (Sin(t*1218+3.4*Exp(-47*t))+.72*noise+.36*Sign(Noise(age/2)))*Exp(-13*t);
            if(hat)return .46*(Sign(Sin(t*21666)*Sin(t*25484))+noise)*Exp(-(key is 42 or 44?64:11)*t);
            return Sin(Tau*(85+key%18*18)*t-4*Exp(-22*t))*Exp(-12*t);
        }
        if(key is 41 or 43 or 45 or 47 or 48 or 50){
            double hz=key switch{41=>82,43=>107,45=>126,47=>150,48=>177,_=>213};
            double u=Tau*(hz*t+.58*(1-Exp(-32*t)));
            return (Sin(u)+.33*Sin(1.59*u)+.22*Sin(2.36*u)+.31*noise*Exp(-53*t))*Exp(-8*t);
        }
        if(key==37)return (Sin(t*2866)+.44*Sin(t*6986)+.5*noise)*Exp(-71*t);
        if(key==39)return (noise+.55*Noise(age/4))*Exp(-16*t)*(.79+.21*Cos(t*424));
        if(key==56)return .62*(Sin(t*3398)+Sin(t*5167))*Exp(-11*t);
        if(key is 49 or 51 or 52 or 53 or 55 or 57 or 59 or 80 or 81)
            return (.6*noise+.29*Sin(t*735*key)+.28*Sin(t*549*key))*(key==53?1.16:.88)*Exp(-(key is 49 or 52 or 57 or 81?4.65:key==80?34:9.7)*t);
        if(key is 54 or 58 or 69 or 70 or 73 or 74)return (noise-Noise(age-1))*.64*Exp(-(key%2==0?27:48)*t);
        if(key>=60)return (Sin(Tau*(184+(key*7)%15*43)*t)+.49*noise*Exp(-77*t))*Exp(-(key%3==1?35:15)*t);
        if(kick)return 1.7*Sin(phase)*Exp(-11*t);
        if(snare)return (noise*1.38+Sin(1180*t)*.62)*Exp(-17*t);
        if(hat)return (noise+.3*Sin(51200*t))*Exp(-(key==42?54:key==44?82:9)*t)*.76;
        return Sin(Tau*(95+(key%24)*9)*t)*Exp(-13*t);
    }
}
