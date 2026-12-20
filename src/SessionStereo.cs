using static System.Math;
namespace OtoRoom;

sealed class SessionImage(string kind):FxDsp
{
    readonly DelayLine left=new(1024),right=new(1024);
    double amount,coef,top,offset,lowM,lowS,highM,highS,attack,body;
    public override void Configure(double first,double second)
    {
        amount=second*.01;
        coef=kind switch{
            "transientwidth"=>1-Exp(-1000/(Rate*second)),
            "depthpan"=>1-Exp(-Tau*(13400-11900*amount)/Rate),
            _=>1-Exp(-Tau*first/Rate)
        };
        offset=first*.01;
        top=kind=="depthpan"?1-Exp(-Tau*(6100-4800*amount)/Rate):1-Exp(-Tau*4650/Rate);
    }
    public override void Clear()
    {
        left.Clear();right.Clear();
        lowM=lowS=highM=highS=attack=body=0;
    }
    public override void Run(double l,double r,out double x,out double y)
    {
        double m=.5*(l+r),s=.5*(l-r);
        switch(kind){
            case "leadfocus":
                lowM+=coef*(m-lowM);lowS+=coef*(s-lowS);
                highM+=top*(m-lowM-highM);highS+=top*(s-lowS-highS);
                m+=highM*1.07*amount;s-=highS*.71*amount;break;
            case "transientwidth":
                double sample=m*m+s*s;
                attack+=.048*(sample-attack);
                body+=coef*(sample-body);
                double transient=Max(0,(attack-body)/(attack+body+.00008));
                left.Write(m);
                s=(.84+1.7*offset*transient)*s+.47*offset*transient*left.Read(67);break;
            case "airpan":
                lowM+=coef*(m-lowM);
                left.Write(m-lowM);
                s+=amount*(.87*left.Read(211)-.64*left.Read(349));break;
            case "depthpan":
                lowM+=coef*(l-lowM);lowS+=coef*(r-lowS);
                highM+=top*(l-highM);highS+=top*(r-highS);
                left.Write(highM);right.Write(highS);
                double far=Abs(offset),level=1/(1+1.8*amount);
                double a=Max(0,offset),b=Max(0,-offset);
                x=level*((1-a)*lowM+.49*a*left.ReadCubic(2+26*far));
                y=level*((1-b)*lowS+.49*b*right.ReadCubic(2+26*far));return;
            default:throw new InvalidOperationException(kind);
        }
        x=m+s;y=m-s;
    }
}

sealed class SessionModulation(string kind):FxDsp
{
    readonly DelayLine left=new(2000),right=new(2000);
    double step,depth,phase,wow,lowL,lowR;
    public override void Configure(double a,double b){step=.1*a/Rate;depth=b*.01;}
    public override void Clear(){left.Clear();right.Clear();phase=wow=lowL=lowR=0;}
    public override void Run(double l,double r,out double x,out double y)
    {
        phase+=step;if(phase>=1)phase-=1;
        double angle=Tau*phase;
        switch(kind){
            case "flutterensemble":
                wow+=Tau*5.63/Rate;if(wow>=Tau)wow-=Tau;
                left.Write(l);right.Write(r);
                double d=depth*(112*Sin(angle)+8*Sin(wow));
                x=left.ReadCubic(724+d);
                y=right.ReadCubic(831-.78*d+depth*49*Cos(angle));return;
            case "orbitamp":
                double pan=Sin(angle)*depth;
                double distance=.5*depth*(1-Cos(angle));
                double g=.79-.68*distance;
                lowL+=g*(l-lowL);lowR+=g*(r-lowR);
                x=lowL*Sqrt(1-pan)*(1-.57*distance);y=lowR*Sqrt(1+pan)*(1-.57*distance);return;
            case "swingtrem":
                double turn=.5+depth*.264;
                double u=phase<turn?phase/turn:(phase-turn)/(1-turn);
                double envelope=.58+.42*Cos(Tau*u);
                x=l*envelope;y=r*envelope;return;
            case "crosschoir":
                left.Write(l);right.Write(r);
                double dl=left.ReadCubic(688+124*Sin(angle)),dr=right.ReadCubic(827+171*Cos(angle));
                x=dl+.5*depth*(dr-dl);y=dr+.5*depth*(dl-dr);return;
            default:throw new InvalidOperationException(kind);
        }
    }
}

sealed class SessionVoices(string kind):FxDsp
{
    readonly Shifter lower=new(),upper=new();
    double amount,phase,lowL,lowR;
    public override void Configure(double a,double b)
    {
        amount=b*.01;
        switch(kind){
            case "openfifth":lower.Set(a-5,64);upper.Set(a+7,52);break;
            case "susvoices":lower.Set(a+5,54);upper.Set(a+14,43);break;
            case "breathdouble":lower.Set(-a*.01,72);upper.Set(a*.01,64);break;
            case "sparkvoice":lower.Set(12+a,51);upper.Set(19+a,38);break;
        }
    }
    public override void Clear(){lower.Clear();upper.Clear();phase=lowL=lowR=0;}
    public override void Run(double l,double r,out double x,out double y)
    {
        if(kind=="breathdouble"){
            lowL+=.335*(l-lowL);lowR+=.335*(r-lowR);
            x=lower.Run(l+amount*(lowL-l))+amount*(l-lowL);
            y=upper.Run(r+amount*(lowR-r))+amount*(r-lowR);
            return;
        }
        double m=.5*(l+r);
        double a=lower.Run(.8*m+.2*l),b=upper.Run(.8*m+.2*r);
        if(kind=="sparkvoice"){
            lowL+=.151*(a-lowL);lowR+=.151*(b-lowR);
            phase+=Tau*10*amount/Rate;if(phase>=Tau)phase-=Tau;
            double w=.5+.44*Sin(phase);
            x=(a-lowL)*w+.25*(b-lowR);y=(b-lowR)*(1-w)+.25*(a-lowL);return;
        }
        double mix=kind=="susvoices"?.68*amount:amount;
        x=1.29*(1-mix)*a+.64*mix*b;y=.64*(1-mix)*a+1.29*mix*b;
    }
}
