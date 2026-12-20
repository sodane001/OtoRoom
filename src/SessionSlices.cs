using static System.Math;
namespace OtoRoom;

sealed class SessionSlices(string kind):FxDsp
{
    readonly DelayLine? left=kind=="sonarpulse"?null:new(Rate*2);
    readonly DelayLine? right=kind=="sonarpulse"?null:new(Rate*2);
    double length,amount,offset,cycle,period,played,pitch,release,fast,slow,impulse,phase;
    int cooldown;
    public override void Configure(double first,double second)
    {
        if(kind=="sonarpulse"){
            pitch=Tau*first/Rate;release=Exp(-4605/(Rate*second));
        }else{
            length=first*Rate*.001;amount=second*.01;
        }
    }
    public override void Clear()
    {
        left?.Clear();right?.Clear();cooldown=0;
        offset=cycle=period=played=fast=slow=impulse=phase=0;
    }
    static double Edge(double at,double span)
    {
        double k=Clamp(Min(at,span-at)/Min(151,span*.21),0,1);
        return k*k*(3-2*k);
    }
    public override void Run(double l,double r,out double x,out double y)
    {
        if(kind=="sonarpulse"){
            double v=.5*(Abs(l)+Abs(r));
            fast+=.087*(v-fast);slow+=.00143*(v-slow);
            if(cooldown>0)cooldown--;
            else if(fast>2.35*slow+.012){
                impulse=Min(.83,impulse+1.12*fast+.09);cooldown=Rate/15;
            }
            impulse*=release;phase+=pitch;if(phase>Tau)phase-=Tau;
            x=y=impulse*(.82*Sin(phase)+.18*Sin(2*phase));return;
        }
        left!.Write(l);right!.Write(r);
        // Commit size changes at a slice boundary. Each read head fades to
        // zero at a discontinuity, including the first and last samples.
        if(offset>=cycle){
            offset=0;cycle=Round(length);period=Round(cycle*.44);played=0;
        }
        double u=offset/cycle,edge=Edge(offset,cycle);
        switch(kind){
            case "rushroll":
                if(played>=period){
                    played=0;
                    period=Max(125,Round(period*(.87-.55*amount)));
                }
                int head=(int)(offset-played);
                double fade=Edge(played,period)*edge;
                x=left.Read(head)*fade;y=right.Read(head)*fade;played++;break;
            case "dualscrub":
                double forward=left.Read((int)cycle);
                double backward=right.Read((int)(offset*2+1));
                double cross=.5*amount*(backward-forward);
                x=(forward+cross)*edge;y=(backward-cross)*edge;break;
            case "skiptape":
                double a=Edge(offset%(.5*cycle),.5*cycle);
                double skip=u<.5?0:.5*amount*cycle;
                x=left.ReadFrac(skip)*a;y=right.ReadFrac(skip)*a;break;
            default:throw new InvalidOperationException(kind);
        }
        offset++;
    }
}
