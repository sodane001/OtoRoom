using static System.Math;
namespace OtoRoom;

internal sealed class SpaceFx(string id):FxDsp
{
    readonly DelayLine left=new(Rate*2),right=new(Rate*2);
    readonly Diffuser[] scatter=id switch{
        "gallery"=>[new(339,.68),new(493,.71),new(967,.6),new(443,.64),new(521,.65),new(929,.63)],
        "tile"=>[new(101,.74),new(193,.6),new(127,.72),new(223,.64)],
        "shadow"=>[new(667,.7),new(1427,.64),new(2281,.6),new(761,.67),new(1277,.67),new(2459,.63)],
        "bloomverb"=>[new(379,.67),new(521,.68),new(849,.7),new(1193,.64),new(293,.66),new(489,.66),new(773,.72),new(1331,.65)],
        _=>[]
    };
    readonly bool diffuse=id is "gallery" or "tile" or "shadow" or "bloomverb";
    double original,current,desired,fade,feedback,phase,damp,lpfL,lpfR,bassL,bassR,env;
    public override void Configure(double a,double b)
    {
        desired=a*.001*Rate;feedback=b*.01;
        if(current==0)original=current=desired;
        damp=id switch{"tile"=>.93,"shadow"=>.108,"tapfilter"=>.25,"tapeheads"=>.47,"bloomverb"=>.38,"gallery"=>.77,_=>.64};
    }
    public override void Clear()
    {
        left.Clear();right.Clear();foreach(var f in scatter)f.Clear();
        original=current=desired;fade=phase=lpfL=lpfR=bassL=bassR=env=0;
    }
    double Tap(DelayLine line,double ratio,double drift=0)
    {
        double tap=line.ReadFrac(current*ratio-1+drift);
        return original==current?tap:tap*fade+(1-fade)*line.ReadFrac(original*ratio-1+drift);
    }
    public override void Run(double l,double r,out double x,out double y)
    {
        if(original==current&&desired!=current){current=desired;fade=0;}
        if(original!=current&&(fade+=1d/640)>=1)original=current;
        double a,b;
        switch(id){
            case "canyon":
                a=.6*Tap(left,.56)+.26*Tap(right,.887)+.32*Tap(left,1.42);
                b=.34*Tap(right,.74)+.56*Tap(left,1.02)+.27*Tap(right,1.53);
                break;
            case "tapeheads":{
                phase+=Tau*.71/Rate;if(phase>=Tau)phase-=Tau;
                double v=9*Sin(phase)+1.3*Sin(17*phase);
                a=.38*Tap(left,1d/3,v)+.32*Tap(right,2d/3,v*.86)+.46*Tap(left,1,v);
                b=.26*Tap(right,1d/3,-v)+.45*Tap(left,2d/3,-v*.77)+.45*Tap(right,1,-v);
                break;
            }
            case "golden":
                a=.74*Tap(left,.618034)+.26*Tap(right,1.618034);
                b=.62*Tap(right,1)+.38*Tap(left,.381966);break;
            case "echoorbit":{
                double l0=Tap(left,1),r0=Tap(right,1);
                a=.5*l0-.8660254*r0;b=.8660254*l0+.5*r0;
                break;
            }
            case "tile":a=Tap(left,.65);b=Tap(right,.84);break;
            case "gallery":a=.6*Tap(left,1)+.4*Tap(right,.583);b=.6*Tap(right,.87)+.4*Tap(left,.428);break;
            case "shadow":a=Tap(left,.91);b=Tap(right,1.037);break;
            case "bloomverb":a=.61*Tap(left,1)+.39*Tap(right,1.417);b=.61*Tap(right,1.17)+.39*Tap(left,1.27);break;
            default:a=Tap(left,1);b=Tap(right,1.04);break;
        }
        if(diffuse){
            int n=scatter.Length/2;
            for(int i=0;i<n;i++){a=scatter[i].Run(a);b=scatter[i+n].Run(b);}
            double c=.70710678*(a+b);b=.70710678*(b-a);a=c;
        }
        lpfL+=damp*(a-lpfL);lpfR+=damp*(b-lpfR);
        double hpf=id=="tapfilter"?.104:.0034;
        bassL+=hpf*(lpfL-bassL);bassR+=hpf*(lpfR-bassR);
        x=lpfL-bassL;y=lpfR-bassR;
        if(id=="tapfilter"){x=Tanh(3.2*x)*.63;y=Tanh(3.2*y)*.63;}
        double trim=id is "canyon" or "tapeheads"?.79:id=="tapfilter"?.435:1;
        left.Write(Clamp(l+feedback*x*trim,-3,3));right.Write(Clamp(r+feedback*y*trim,-3,3));
        if(id=="bloomverb"){
            double attack=Max(Abs(l),Abs(r));
            env+=(attack-env)*(attack>env?.013:2.3/current);
            double g=1.36/(1+9*env);x*=g;y*=g;
        }
    }
}

internal sealed class ColourFx(string id):FxDsp
{
    readonly DelayLine? tapeL=id=="pocketdeck"?new(900):null,tapeR=id=="pocketdeck"?new(900):null;
    Svf aL,aR,bL,bR;
    Biquad peakL,peakR;
    double drive,bias,depth,memory,mL,mR,dcL,dcR,quant,comp,scale,phase,phase2;
    public override void Configure(double a,double b)
    {
        depth=b*.01;
        drive=1+.027*a+.00142*a*a;bias=depth*.86;
        memory=.83-.759*depth;
        double lo=id switch{"cab412"=>88,"basstube"=>b,"hornspeaker"=>506,"pocketdeck"=>50,_=>17};
        double hi=id switch{"cab412"=>5700-3100*depth,"hornspeaker"=>3750,"pocketdeck"=>10700-7560*depth,"magnetic"=>15900-8200*depth,_=>17000};
        aL.Set(lo,.7);aR.Set(lo,.7);bL.Set(hi,.73);bR.Set(hi,.73);
        if(id is "cab412" or "hornspeaker"){
            var peak=id=="cab412"?Biquad.Peak(163,4+.02*b,1.24):Biquad.Peak(b,8,1.42);
            peakL=peak.Keep(peakL);peakR=peak.Keep(peakR);
        }
        if(id=="mulaw"){quant=Pow(2,Round(a)-1)-1;comp=1+depth*254;scale=Log(1+comp);}
    }
    public override void Clear()
    {
        tapeL?.Clear();tapeR?.Clear();aL.Reset();aR.Reset();bL.Reset();bR.Reset();peakL.Reset();peakR.Reset();
        phase=phase2=mL=mR=dcL=dcR=0;
    }
    double Shape(double v,ref double state)
    {
        double u=v*drive;
        switch(id){
            case "transistor":return .83*(Tanh(u+bias)-Tanh(bias));
            case "rectifier":return Tanh(u)*(v<0?1-depth*2:1);
            case "thirdorder":{
                double a=Tanh(u);return a*(1+depth*(.93-1.59*a*a));
            }
            case "magnetic":
                state+=memory*(Tanh(u+state*.55*depth)-state);
                return state*.74;
            case "mulaw":{
                double c=Round(quant*Log(1+comp*Min(Abs(v),1))/scale)/quant;
                return CopySign((Exp(c*scale)-1)/comp,v);
            }
            default:return Tanh(u);
        }
    }
    double Channel(double v,ref Svf a,ref Svf b,ref Biquad peak,ref double memory,ref double dc)
    {
        if(id=="mulaw")return Shape(v,ref memory);
        if(id=="basstube"){
            double low=a.Low(v);
            return low+Tanh((v-low)*drive)*.72;
        }
        if(id is "cab412" or "hornspeaker"){
            double sound=Tanh(a.High(v)*drive);
            return b.Low(peak.Run(sound))*(id=="cab412"?.65:.49);
        }
        double y=Shape(v,ref memory);
        if(id=="pocketdeck")return b.Low(a.High(y))*.72;
        if(id=="magnetic")return b.Low(y);
        dc+=(y-dc)*.0013;
        return (y-dc)*.8;
    }
    public override void Run(double l,double r,out double x,out double y)
    {
        x=Channel(l,ref aL,ref bL,ref peakL,ref mL,ref dcL);
        y=Channel(r,ref aR,ref bR,ref peakR,ref mR,ref dcR);
        if(tapeL==null)return;
        tapeL.Write(x);tapeR!.Write(y);
        phase+=Tau*.82/Rate;phase2+=Tau*7.61/Rate;
        if(phase>Tau)phase-=Tau;if(phase2>Tau)phase2-=Tau;
        double wow=depth*(27*Sin(phase)+5.7*Sin(phase2+Sin(phase)));
        x=tapeL.ReadCubic(62+wow);
        y=tapeR.ReadCubic(62+wow+depth*4*Sin(phase2));
    }
}
