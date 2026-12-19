using static System.Math;
using System.Numerics;
namespace OtoRoom;

internal sealed class PrecisionFx(string id):FxDsp
{
    readonly Biquad[] left=new Biquad[4],right=new Biquad[4];
    int count;
    void Set(Biquad section)
    {
        left[count]=section.Keep(left[count]);
        right[count]=section.Keep(right[count]);count++;
    }
    public override void Configure(double a,double b)
    {
        count=0;
        switch(id){
            case "lp48":case "hp48":
                // Four second-order sections of an eighth-order Butterworth.
                // Boost the edge by varying the highest-Q section only.
                for(int i=0;i<4;i++){
                    double q=.5/Cos(PI*(2*i+1)/16);
                    if(i==3)q*=1+b*.017;
                    Set(id=="hp48"?Biquad.High(a,q):Biquad.Low(a,q));
                }
                break;
            case "bp4":Set(Biquad.Band(a,b*.1));Set(Biquad.Band(a,b*.1));break;
            case "twincut":Set(Biquad.Notch(a,b*.1));Set(Biquad.Notch(a*2,b*.1));break;
            case "bellnarrow":Set(Biquad.Peak(a,b,5.3));break;
            case "bellequal":Set(Biquad.Peak(a,b,.51));break;
            case "presenceair":Set(Biquad.Peak(a,b,.96));Set(Biquad.Shelf(Min(15000,a*2.4),b*.49,true));break;
            case "lowfocus":Set(Biquad.Peak(a,b,1.16));Set(Biquad.Peak(a*2.65,b*-.56,.88));break;
            case "ribbonmic":Set(Biquad.Shelf(a,-6.4,true));Set(Biquad.Shelf(220,b*.089,false));Set(Biquad.Low(Min(19200,a*2.3),.65));break;
        }
    }
    public override void Run(double l,double r,out double x,out double y)
    {
        for(int i=0;i<count;i++){l=left[i].Run(l);r=right[i].Run(r);}
        x=l;y=r;
    }
    internal Complex Response(Complex z)
    {
        Complex value=Complex.One;
        for(int i=0;i<count;i++)value*=left[i].Response(z);
        return value;
    }
    public override void Clear(){for(int i=0;i<count;i++){left[i].Reset();right[i].Reset();}}
}

internal sealed class ControlFx(string id):FxDsp
{
    Svf fL,fR;
    double attack,release,threshold,amount,slow,fast,lowEnvelope,gain=1,exponent,makeup;
    static double Coefficient(double ms)=>1-Exp(-1000d/(Rate*ms));
    static double Follow(double value,ref double envelope,double up,double down)
    {
        envelope+=(value-envelope)*(value>envelope?up:down);
        if(envelope<1e-22)envelope=0;
        return envelope;
    }
    static double Magnitude(double l,double r)=>Max(Abs(l),Abs(r));
    public override void Configure(double a,double b)
    {
        amount=b*.01;
        threshold=id is "snapdrum" or "depop" or "tame"?0:Pow(10,a/20);
        double hz=id switch{"snapdrum"=>187,"depop" or "tame"=>a,"hissgate"=>4340,_=>203};
        fL.Set(hz,id=="tame"?1.34:.7071);fR.Set(hz,id=="tame"?1.34:.7071);
        attack=Coefficient(id switch{"optical"=>19,"fetlimit"=>.19,"nycomp"=>4,"hissgate"=>.95,"snapdrum"=>.31,"tame"=>1.13,_=>2.5});
        release=Coefficient(id switch{"nycomp"=>94,"snapdrum"=>26,"depop"=>124,"tame"=>95,"hissgate"=>77,_=>b});
        exponent=id switch{"optical"=>.61,"fetlimit"=>.925,"nycomp"=>.91,"lowguard"=>.85,_=>.72};
        makeup=Pow(10,Clamp((-a-12)*.21,0,8)/20);
        if(id=="snapdrum")threshold=a*.01;
    }
    public override void Clear(){fL.Reset();fR.Reset();slow=fast=lowEnvelope=0;gain=1;}
    double Linked(double peak)
    {
        double envelope=Follow(peak,ref fast,attack,release);
        double ratio=threshold/Max(1e-8,envelope);
        double aim=ratio<1?Pow(ratio,exponent):1;
        double recovery=release;
        if(id=="optical"){
            double memory=Follow(1-aim,ref slow,.00014,.000023);
            recovery*=1/(1+memory*3.2);
        }
        gain+=(aim-gain)*(aim<gain?Min(1,attack*2.7):recovery);
        return gain;
    }
    public override void Run(double l,double r,out double x,out double y)
    {
        double input=Magnitude(l,r);
        switch(id){
            case "snapdrum":{
                double lowL=fL.Low(l),lowR=fR.Low(r);
                double front=Follow(input,ref fast,attack,release);
                double body=Follow(input,ref slow,.00071,.00017);
                double ratio=Clamp((front-body)/(front+.009),0,1);
                double low=ratio*threshold*1.94,hi=ratio*amount*1.67;
                x=l*(1+hi)+lowL*(low-hi);y=r*(1+hi)+lowR*(low-hi);return;
            }
            case "depop":{
                double a=fL.Low(l),b=fR.Low(r);
                double low=Follow(Magnitude(a,b),ref lowEnvelope,attack,release);
                double envelope=Follow(input,ref slow,.00086,.00013);
                double cut=amount*Clamp((low-envelope*.35)/(.01+envelope*.54),0,.98);
                gain+=(1-cut-gain)*.014;
                x=l-a*(1-gain);y=r-b*(1-gain);return;
            }
            case "tame":{
                double a=fL.Band(l),b=fR.Band(r);
                double edge=Follow(Magnitude(a,b),ref fast,attack,release);
                double total=Follow(input,ref slow,.003,.00021);
                double excess=Clamp((edge-total*.046)/(.002+total*.35),0,1);
                gain+=(1-excess*amount*.96-gain)*.009;
                x=l+(gain-1)*a;y=r+(gain-1)*b;return;
            }
            case "hissgate":{
                double a=fL.High(l),b=fR.High(r);
                double floor=Follow(Magnitude(a,b),ref fast,attack,release);
                double wet=amount*(1-Clamp(floor/(threshold+.000001),0,1));
                gain+=(1-wet-gain)*(1-wet>gain?.05:.001);
                x=l+(gain-1)*a;y=r+(gain-1)*b;return;
            }
            case "lowguard":{
                double a=fL.Low(l),b=fR.Low(r);
                double scale=Linked(Magnitude(a,b));
                x=l+a*(scale-1);y=r+b*(scale-1);return;
            }
            case "sideguard":{
                double m=(l+r)*.5,s=(l-r)*.5;
                s*=Linked(Abs(s));x=m+s;y=m-s;return;
            }
            default:{
                double correction=Linked(input)*makeup;
                if(id=="nycomp"){
                    x=l+amount*1.17*Tanh(l*correction*1.86);
                    y=r+amount*1.17*Tanh(r*correction*1.86);
                }else if(id=="fetlimit"){
                    x=Tanh(l*correction*1.31)*.87;y=Tanh(r*correction*1.31)*.87;
                }else{x=l*correction;y=r*correction;}
                return;
            }
        }
    }
}

internal sealed class StereoImageFx(string id):FxDsp
{
    Biquad filter;
    readonly DelayLine lineL=new(1536),lineR=new(1536);
    double left,right,cos,sin,depth,spread,lpL,lpR,delay;
    public override void Configure(double a,double b)
    {
        spread=b*.01;depth=a*.01;
        switch(id){
            case "midfocus":case "sidefocus":filter=Biquad.Peak(a,b,.95).Keep(filter);break;
            case "basswidth":filter=Biquad.Low(a,.7).Keep(filter);break;
            case "balance":left=Sqrt(1-depth);right=Sqrt(1+depth);break;
            case "azimuth":delay=a*Rate*.00001;right=Pow(10,b/20);break;
            case "matrixrot":cos=Cos(a*PI/180);sin=Sin(a*PI/180);break;
            case "phasewide":filter=Biquad.AllPass(a,.73).Keep(filter);break;
        }
    }
    public override void Clear(){filter.Reset();lineL.Clear();lineR.Clear();lpL=lpR=0;}
    public override void Run(double l,double r,out double x,out double y)
    {
        double m=(l+r)*.5,s=(l-r)*.5;
        switch(id){
            case "midfocus":m=filter.Run(m);break;
            case "sidefocus":s=filter.Run(s);break;
            case "basswidth":s+=filter.Run(s)*(spread-1);break;
            case "balance":x=(m+s*spread)*left;y=(m-s*spread)*right;return;
            case "azimuth":
                lineL.Write(l);lineR.Write(r);
                x=lineL.ReadFrac(Max(0,-delay));y=lineR.ReadFrac(Max(0,delay))*right;return;
            case "matrixrot":
                double a=m+s*spread,b=m-s*spread;
                x=cos*a-sin*b;y=sin*a+cos*b;return;
            case "dualdiff":
                lineL.Write(m+.37*s);lineR.Write(m-.37*s);
                s+=depth*.6*(lineL.ReadFrac(107+spread*523)-lineR.ReadFrac(281+spread*893));
                break;
            case "earroom":
                lpL+=.186*(l-lpL);lpR+=.186*(r-lpR);
                lineL.Write(lpL);lineR.Write(lpR);
                x=l*(1-depth*.27)+depth*.35*lineR.Read(17)+spread*.18*lineL.Read(447);
                y=r*(1-depth*.27)+depth*.35*lineL.Read(17)+spread*.18*lineR.Read(569);return;
            case "phasewide":s+=(filter.Run(m)-m)*.58*spread;break;
        }
        x=m+s;y=m-s;
    }
}
