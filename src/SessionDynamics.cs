using static System.Math;
namespace OtoRoom;

// Process linked channels with one gain detector. The attack and sustain
// branches share the detector but keep left and right filter memory separate.
sealed class SessionDynamics(string kind):FxDsp
{
    double a,b,split,fall,threshold,fast,slow,held,loL,loR,topL,topR,gain=1;
    public override void Configure(double first,double second)
    {
        a=first*.01;b=second*.01;
        split=1-Exp(-Tau*(kind=="proxmic"?first:155)/Rate);
        fall=1-Exp(-1000/(second*Rate));
        threshold=Pow(10,first/20);
    }
    public override void Clear(){fast=slow=held=loL=loR=topL=topR=0;gain=1;}
    public override void Run(double l,double r,out double x,out double y)
    {
        double power=(l*l+r*r)*.5;
        fast+=(power-fast)*(power>fast?.037:.0021);
        double speed=kind=="vocalsteady"?fall:.00044;
        slow+=speed*(power-slow);
        double punch=Max(0,(fast-slow)/(fast+slow+1e-6));
        double target;
        switch(kind){
            case "tailkeeper":
                held=Max(fast,held*(1-fall));
                double tail=Max(0,(held-fast)/(held+fast+.00016));
                target=1+tail*2.23*a*fast/(fast+.00009);
                break;
            case "punchcomp":
                double over=Max(0,Sqrt(fast)/threshold-1);
                target=1/(1+.57*over*(1-punch*b));
                break;
            case "vocalsteady":
                double scale=Clamp(.134/Sqrt(.0008+slow),.35,2.38);
                target=1+(scale-1)*a*slow/(slow+.00047);
                break;
            case "kicktone":
                loL+=split*(l-loL);loR+=split*(r-loR);
                topL+=.324*(l-topL);topR+=.324*(r-topR);
                held=Max(punch,held*.99963);
                x=l+1.52*a*held*loL+1.85*b*punch*(l-topL);
                y=r+1.52*a*held*loR+1.85*b*punch*(r-topR);
                return;
            case "proxmic":
                loL+=split*(l-loL);loR+=split*(r-loR);
                held+=.00125*(.5*(loL*loL+loR*loR)-held);
                double excess=Max(0,held-.29*slow);
                target=1-.96*b*excess/(excess+.00165+slow*.08);
                gain+=(target-gain)*(target<gain?.0035:.00034);
                x=l+(gain-1)*loL;y=r+(gain-1)*loR;return;
            default:throw new InvalidOperationException(kind);
        }
        gain+=(target-gain)*(target<gain?.0053:.0011);
        x=l*gain;y=r*gain;
    }
}

sealed class SessionDrive(string kind):FxDsp
{
    struct Channel
    {
        double low,dc,band,cone,last;
        public double Process(string id,double v,double amount,double bias,double trim,double pole,double open)
        {
            double y;
            switch(id){
                case "biasdrive":
                    // Average two midpoints of each transition before DC blocking.
                    double mid=(v+last)*.5;last=v;
                    y=.5*(Tanh(mid*amount+bias)+Tanh(v*amount+bias))-trim;
                    dc+=.0023*(y-dc);
                    return .74*(y-dc);
                case "gritgate":
                    low+=.68*(Tanh(v*amount)-low);
                    return .71*low*open;
                case "basscolour":
                    low+=pole*(v-low);
                    double shape=Abs(low);
                    dc+=.004*(shape-dc);
                    double z=amount*low;
                    // Even and odd harmonics, with the fundamental retained.
                    return v+bias*(.69*(shape-dc)+.29*(Tanh(z)-Tanh(.47*z)));
                case "conespeaker":
                    double input=Tanh(v*amount);
                    // Topology preserving band-pass followed by treble rolloff.
                    double b=(band+pole*(input-cone))/(1+pole*(pole+.67));
                    band=2*b-band;cone+=2*pole*b;
                    low+=.36*(.51*b+.37*(input-cone)-low);
                    return Tanh(low*1.72)*.76;
                default:throw new InvalidOperationException(id);
            }
        }
    }
    Channel left,right;
    double amount,bias,trim,pole,threshold,energy,gate;
    public override void Configure(double first,double second)
    {
        bias=second*.01;
        switch(kind){
            case "biasdrive":amount=1.3+first*.093;bias*=1.34;trim=Tanh(bias);break;
            case "gritgate":amount=6+.49*first;threshold=Pow(10,second*.1);break;
            case "basscolour":amount=3+second*.14;pole=1-Exp(-Tau*first/Rate);break;
            case "conespeaker":amount=1.5+second*.086;pole=Tan(PI*first/Rate);break;
        }
    }
    public override void Clear(){left=right=default;energy=gate=0;}
    public override void Run(double l,double r,out double x,out double y)
    {
        if(kind=="gritgate"){
            energy=Max(.5*(l*l+r*r),energy*.9987);
            double open=Clamp((energy/threshold-.55)*1.7,0,1);
            gate+=(open-gate)*(open>gate?.039:.0062);
        }
        x=left.Process(kind,l,amount,bias,trim,pole,gate);
        y=right.Process(kind,r,amount,bias,trim,pole,gate);
    }
}
