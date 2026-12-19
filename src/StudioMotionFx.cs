using static System.Math;
namespace OtoRoom;

internal sealed class MovementFx(string id):FxDsp
{
    readonly Biquad[] lPhase=new Biquad[6],rPhase=new Biquad[6];
    readonly DelayLine left=new(2400),right=new(2400);
    Svf lowL,lowR;
    double phase,second,increment,amount,pan;
    int update;
    public override void Configure(double a,double b)
    {
        increment=a*.1*Tau/Rate;
        amount=b*.01;
        if(id=="harmtrem"){lowL.Set(785,.7);lowR.Set(785,.7);}
    }
    public override void Clear()
    {
        left.Clear();right.Clear();lowL.Reset();lowR.Reset();phase=second=pan=0;update=0;
        for(int i=0;i<6;i++){lPhase[i].Reset();rPhase[i].Reset();}
    }
    void Filters()
    {
        if(id=="pulsar"){
            double wave=.62*Sin(phase)+.38*Sin(phase*3+.44);
            double center=1320*Pow(2,wave*amount*2.74);
            lowL.Set(center,.98);lowR.Set(center*1.055,.98);
            return;
        }
        for(int i=0;i<6;i++){
            double start=id=="twinphase"?(i<3?456:1880):(i switch{0=>104,1=>311,2=>740,3=>1370,4=>2350,_=>4730});
            double f=phase+(i<3?0:second);
            double modulation=id=="twinphase"?Sin(f):Sin(phase+i*.12)+.27*Sin(2*phase);
            double shift=id=="twinphase"?Sin(f+.77):Sin(phase+i*.12+.09)+.28*Sin(2*phase);
            lPhase[i]=Biquad.AllPass(start*Pow(2,amount*modulation*1.84),.58).Keep(lPhase[i]);
            rPhase[i]=Biquad.AllPass(start*Pow(2,amount*shift*1.84),.58).Keep(rPhase[i]);
        }
    }
    public override void Run(double l,double r,out double x,out double y)
    {
        phase+=increment;if(phase>=Tau)phase-=Tau;
        second+=increment*.6174;if(second>=Tau)second-=Tau;
        switch(id){
            case "harmtrem":{
                double g=Sin(phase)*amount;
                double a=lowL.Low(l),b=lowR.Low(r);
                x=l*(1-g)+2*a*g;y=r*(1-g)+2*b*g;return;
            }
            case "pulsechop":{
                double t=phase/Tau;
                double fade=Clamp(Min(t,amount-t)/.021,0,1);
                double amp=fade*fade*(3-2*fade);
                x=l*amp;y=r*amp;return;
            }
            case "twinphase":case "vintagevibe":{
                if((update++&15)==0)Filters();
                double a=l,b=r;
                for(int i=0;i<6;i++){a=lPhase[i].Run(a);b=rPhase[i].Run(b);}
                double v=id=="vintagevibe"?1+amount*.27*Sin(phase-.82):1;
                x=(l+a)*.6*v;y=(r+b)*.6*v;return;
            }
            case "trichorus":{
                left.Write(l);right.Write(r);
                double a=675+274*amount*Sin(phase),b=729+261*amount*Sin(phase+Tau/3),c=816+302*amount*Sin(phase+Tau*2/3);
                x=.55*left.ReadCubic(a)+.29*left.ReadCubic(b)+.23*right.ReadCubic(c);
                y=.55*right.ReadCubic(c)+.29*right.ReadCubic(b)+.23*left.ReadCubic(a);return;
            }
            case "jetzero":{
                left.Write(l);right.Write(r);
                double a=292+260*amount*Sin(phase),b=292+260*amount*Sin(phase+.16);
                x=.72*(left.Read(292)-left.ReadCubic(a));y=.72*(right.Read(292)-right.ReadCubic(b));return;
            }
            case "clockpan":{
                // Four discrete positions; the speed knob is the step rate.
                double aim=(int)(phase*4/Tau) switch{0=>-.9,1=>.38,2=>-.34,_=>.93};
                pan+=(aim-pan)*Min(.16,.00051/(.003+amount*amount));
                x=l*Sqrt(1-pan);y=r*Sqrt(1+pan);
                // The LFO used here advances by a quarter-cycle per step.
                phase-=increment*.75;if(phase<0)phase+=Tau;return;
            }
            case "pulsar":
                if((update++&15)==0)Filters();
                x=lowL.Low(l);y=lowR.Low(r);return;
            default:
                left.Write(l);right.Write(r);
                double swing=150*Sin(phase)+84*Cos(second)+16*Sin(second*3+Sin(phase));
                double drift=133*Cos(phase)+107*Sin(second)-29*Cos(phase*4+second);
                x=left.ReadCubic(806+amount*swing);y=right.ReadCubic(737+amount*drift);return;
        }
    }
}

internal sealed class HarmoniesFx(string id):FxDsp
{
    readonly Shifter aL=new(),aR=new(),bL=new(),bR=new();
    Svf eqL,eqR;
    double mix,detune,range,increment,env,slow,fall;
    int update;
    public override void Configure(double a,double b)
    {
        mix=b*.01;
        void Set(double first,double next,double width=0,double ms=65){
            aL.Set(first-width,ms);aR.Set(first+width,ms*1.08);
            bL.Set(next+width*.86,ms*.87);bR.Set(next-width*.86,ms*1.18);
        }
        switch(id){
            case "majortriad":Set(a+4,a+7,.023);break;
            case "minortriad":Set(a+3,a+7,.028);break;
            case "fifthoct":Set(a+7,a+12,.019,53);break;
            case "upperglass":Set(a+12,a+19,.067,49);eqL.Set(710,.68);eqR.Set(710,.68);break;
            case "baritone":Set(-a,-a-.05,.02,78);eqL.Set(286,.87);eqR.Set(286,.87);break;
            case "sideharmony":Set(a,b);break;
            case "twinchoir":
                detune=a*.01;
                aL.Set(-detune,61);aR.Set(detune,74);
                bL.Set(detune*1.58,98);bR.Set(-detune*1.42,115);
                break;
            case "pitchfall":range=a;increment=1000d/(Rate*b);break;
            case "chimepair":Set(a,a+6.9+mix,.041,58);break;
        }
    }
    public override void Clear()
    {
        aL.Clear();aR.Clear();bL.Clear();bR.Clear();eqL.Reset();eqR.Reset();env=slow=fall=0;update=0;
    }
    public override void Run(double l,double r,out double x,out double y)
    {
        if(id=="pitchfall"){
            double input=Max(Abs(l),Abs(r));
            env+=(input-env)*(input>env?.08:.002);
            slow+=(env-slow)*(env>slow?.00093:.00031);
            if(env>slow*2.4+.009)fall=0;
            else fall=Min(1,fall+increment);
            if((update++&15)==0){double shift=-range*fall*fall;aL.Set(shift,37);aR.Set(shift,37);}
            x=aL.Run(l);y=aR.Run(r);return;
        }
        double a=aL.Run(l),b=aR.Run(r);
        if(id=="baritone"){
            x=a+eqL.Low(a)*mix*.91;y=b+eqR.Low(b)*mix*.91;return;
        }
        double c=bL.Run(l),d=bR.Run(r);
        switch(id){
            case "sideharmony":x=(a+b)*.55;y=(c+d)*.55;break;
            case "upperglass":x=eqL.High(.73*a+mix*.55*c);y=eqR.High(.73*b+mix*.55*d);break;
            case "twinchoir":{
                double left=.55*(a+c),right=.55*(b+d),m=(left+right)*.5,s=(left-right)*mix;
                x=m+s;y=m-s;break;
            }
            case "chimepair":x=.75*a+.45*d;y=.5*b+.71*c;break;
            default:{
                double u=mix*.56;
                x=(1.11-u)*a+u*c;y=(.91-u)*b+u*1.48*d;break;
            }
        }
    }
}

// All read offsets refer to material already in the ring. Sample both sides
// of a wrap with short edge fades; no look-ahead or hidden seek is needed.
internal sealed class CutupFx(string id):FxDsp
{
    readonly DelayLine left=new(3*Rate+16),right=new(3*Rate+16);
    double len,phase,amount;
    int cuts;
    public override void Configure(double a,double b)
    {
        len=a*.001*Rate;amount=b*.01;
        cuts=Clamp((int)Round(b),2,16);
    }
    public override void Clear(){left.Clear();right.Clear();phase=0;}
    static double Window(double f,double fade)
    {
        double x=Clamp(Min(f,1-f)/Max(.00001,fade),0,1);
        return x*x*(3-2*x);
    }
    public override void Run(double l,double r,out double x,out double y)
    {
        left.Write(l);right.Write(r);
        double f=phase;
        phase+=1/len;if(phase>=1)phase-=Floor(phase);
        double offset=0,gain=1;
        switch(id){
            case "tapestop":
                offset=len*amount*f*f*.5;
                gain=Window(f,.025)*(1-amount*Pow(f,2.4));break;
            case "scratch":
                offset=len*(.39+amount*.317*Sin(f*Tau));
                gain=Window(f,.057);break;
            case "reversegrain":{
                double a=f,b=f+.5;if(b>=1)b-=1;
                double p=Sin(PI*a),q=Sin(PI*b);p*=p;q*=q;
                double c=len*(a*2)+2,d=len*b*2+2;
                x=left.ReadCubic(c)*p+left.ReadCubic(d)*q;
                y=right.ReadCubic(c)*p+right.ReadCubic(d)*q;
                x+=amount*(right.ReadCubic(d)*q-x*.5);
                y+=amount*(left.ReadCubic(c)*p-y*.5);return;
            }
            case "halfspeed":
                offset=len*.5*f;gain=Window(f,.014+.203*amount);break;
            case "repeatroll":{
                double slice=f*cuts;offset=Floor(slice)*len/cuts;
                gain=Window(slice-Floor(slice),Min(.092,90*cuts/len))*(1-.28*f);break;
            }
            case "shufflecut":{
                double quarter=f*4;
                offset=len*((int)quarter switch{1=>.75,2=>1.25,_=>1});
                gain=Window(quarter-Floor(quarter),.016+.38*amount);break;
            }
            case "pingcut":{
                double pan=Clamp(Sin(f*Tau)*13,-1,1)*.5+.5;
                x=l*pan+right.ReadFrac(.5*len)*(1-pan)*amount*.68;
                y=r*(1-pan)+left.ReadFrac(.5*len)*pan*amount*.68;return;
            }
            case "graincloud":{
                x=y=0;
                for(int i=0;i<4;i++){
                    double v=f+i*.25;v-=Floor(v);
                    double weight=(1-Cos(v*Tau))*.25;
                    double at=len*(.218+amount*(.41*i+.37*v*Cos(9*i+v*4)))+2;
                    x+=left.ReadCubic(Max(2,at))*weight;
                    y+=right.ReadCubic(Max(2,at+len*amount*.12*(i%2==0?1:-1)))*weight;
                }
                return;
            }
            default:{
                double section=f*4,t=section-Floor(section);
                gain=Window(t,.12-.106*amount);
                switch((int)section){
                    case 0:offset=0;break;
                    case 1:offset=Floor(t*4)*len/16;gain*=Window(t*4-Floor(t*4),.055);break;
                    case 2:offset=len*t*.5;break;
                    default:offset=len*t*.25;gain*=1-t;break;
                }
                break;
            }
        }
        x=left.ReadCubic(offset+2)*gain;y=right.ReadCubic(offset+2)*gain;
    }
}
