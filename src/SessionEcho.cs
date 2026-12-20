using static System.Math;
namespace OtoRoom;

// All delay reads are causal. Time automation slews through the memory
// instead of jumping to unrelated samples every 16 frames.
sealed class SessionEcho(string kind):FxDsp
{
    readonly DelayLine left=new(Rate),right=new(Rate);
    readonly Diffuser stageL=new(229,.53),stageR=new(307,.58);
    double wanted,delay,blend,tone,cut,phase,dampL,dampR,feedL,feedR,bassL,bassR;
    public override void Configure(double a,double b)
    {
        wanted=kind=="dualroom"?.114*Rate:a*.001*Rate;
        blend=b*.01;tone=a*.01;
        double hz=kind switch{
            "abyss"=>1520,"dualroom"=>850+89*b,"vslap"=>5170,"swellroom"=>6330,_=>4210
        };
        cut=1-Exp(-Tau*hz/Rate);
    }
    public override void Clear()
    {
        left.Clear();right.Clear();stageL.Clear();stageR.Clear();
        delay=phase=dampL=dampR=feedL=feedR=bassL=bassR=0;
    }
    public override void Run(double l,double r,out double x,out double y)
    {
        if(delay==0)delay=wanted;
        else delay+=.0017*(wanted-delay);
        dampL+=cut*(l+feedL-dampL);dampR+=cut*(r+feedR-dampR);
        feedL=feedR=0;
        if(kind=="vslap"){
            bassL+=.024*(dampL-bassL);bassR+=.024*(dampR-bassR);
            double a=stageL.Run(dampL-bassL),b=stageR.Run(dampR-bassR);
            left.Write(a);right.Write(b);
        }else{
            left.Write(dampL);right.Write(dampR);
        }
        switch(kind){
            case "vslap":
                x=left.ReadFrac(delay*(1-blend*.079));y=right.ReadFrac(delay*(1+blend*.124));return;
            case "triotap":
                double mid=.31*(left.ReadFrac(delay*2/3)+right.ReadFrac(delay*2/3));
                x=.76*left.ReadFrac(delay/3)+mid;y=.76*right.ReadFrac(delay)+mid;
                feedL=right.ReadFrac(delay)*blend;feedR=left.ReadFrac(delay)*blend;
                return;
            case "radialecho":
                double mono=.37*(left.ReadFrac(delay*.34)+right.ReadFrac(delay*.34));
                double a=left.ReadFrac(delay*(.62-.082*blend));
                double b=right.ReadFrac(delay*(.62+.126*blend));
                x=mono+.53*a+.34*right.ReadFrac(delay);
                y=mono+.53*b+.34*left.ReadFrac(delay*(1+.18*blend));
                feedL=.38*b;feedR=.38*a;return;
            case "swellroom":
                x=y=0;
                for(int i=1;i<=8;i++){
                    double t=i*.125;
                    double level=(.27+.13*blend)*t*(1-blend+blend*t*t);
                    x+=level*left.ReadFrac(delay*(t+.013*(i%3)));
                    y+=level*right.ReadFrac(delay*(t-.019*(i%4)));
                }
                x=stageL.Run(x);y=stageR.Run(y);return;
            case "dualroom":
                double nearL=.73*left.ReadFrac(delay*.113)+.43*right.ReadFrac(delay*.197);
                double nearR=.73*right.ReadFrac(delay*.137)+.43*left.ReadFrac(delay*.222);
                double farL=stageL.Run(.71*left.ReadFrac(delay*.653)+.42*right.ReadFrac(delay*.936));
                double farR=stageR.Run(.71*right.ReadFrac(delay*.748)+.42*left.ReadFrac(delay));
                x=nearL+(farL-nearL)*tone;y=nearR+(farR-nearR)*tone;
                feedL=.28*nearR+.36*farL;feedR=.28*nearL+.36*farR;return;
            case "abyss":
                phase+=Tau*.418/Rate;if(phase>=Tau)phase-=Tau;
                x=stageL.Run(left.ReadFrac(delay+150*Sin(phase)));
                y=stageR.Run(right.ReadFrac(delay+193*Cos(phase)));
                feedL=blend*Tanh(.34*x+.66*y);feedR=blend*Tanh(.34*y+.66*x);return;
            default:throw new InvalidOperationException(kind);
        }
    }
}
