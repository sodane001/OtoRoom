using static System.Math;
namespace OtoRoom;

internal sealed partial class EffectUnit
{
    readonly double[] stages=new double[12];
    double feedL,feedR;
    void Remember(double l,double r)
    {
        ring[2*cursor]=(float)l;ring[2*cursor+1]=(float)r;
        cursor=(cursor+1)%(ring.Length/2);
    }
    void Extra(double l,double r,out double x,out double y)
    {
        x=l;y=r;
        switch(kind)
        {
            case "tilt":
                zL+=(l-zL)*coefficient;zR+=(r-zR)*coefficient;
                x=zL/threshold+(l-zL)*threshold;
                y=zR/threshold+(r-zR)*threshold;
                break;
            case "radio":
                zL+=(l-zL)*coefficient;zR+=(r-zR)*coefficient;
                z2L+=(l-zL-z2L)*threshold;z2R+=(r-zR-z2R)*threshold;
                x=Tanh(z2L*2.6)*.6;y=Tanh(z2R*2.6)*.6;break;
            case "phaser":
            {
                // Six first-order all-pass sections per side with feedback, swept exponentially.
                double sweep=.5+.5*Sin(phase);
                double hz=180*Pow(2,sweep*(1+b*.055));
                double g=Tan(PI*Min(hz,Rate*.45)/Rate),c=(1-g)/(1+g);
                phase+=Tau*.1*a/Rate;
                x+=feedL*.3;y+=feedR*.3;
                for(int k=0;k<12;k+=2)
                {
                    double xl=stages[k]-c*x,yr=stages[k+1]-c*y;
                    stages[k]=x+c*xl;stages[k+1]=y+c*yr;
                    x=xl;y=yr;
                }
                feedL=x;feedR=y;
                break;
            }
            case "wah":
                // Envelope follower and a topology-preserving state-variable bandpass.
                double sample=Max(Abs(l),Abs(r));
                level+=(sample-level)*(sample>level?.008:coefficient);
                double freq=220+3000*Min(1,level*(.6+.09*a));
                double f=Tan(PI*freq/Rate),inv=1/(1+f*(f+.58));
                x=(zL+f*(l-z2L))*inv;y=(zR+f*(r-z2R))*inv;
                zL=2*x-zL;zR=2*y-zR;z2L+=2*f*x;z2R+=2*f*y;
                break;
            case "tape":
                double dt=185+b*(1.1*Sin(phase)+.1*Sin(13*phase)+.027*Sin(35*phase));
                phase+=Tau*a*.1/Rate;
                x=Tap(dt,0);y=Tap(dt,1);
                Remember(l,r);break;
            case "multi":
                double wait=a*Rate/1000,fade=1-b*.01;
                x=l*.76+.68*Tap(wait,0)+fade*.38*Tap(wait*2,1)+fade*fade*.49*Tap(wait*3,0);
                y=r*.76+.38*Tap(wait,1)+fade*.68*Tap(wait*2,0)+fade*fade*.49*Tap(wait*3,1);
                Remember(l,r);break;
            case "haas":
                if(a<0)x=Tap(-a*Rate*.0001,0)*b*.01;
                if(a>0)y=Tap(a*Rate*.0001,1)*b*.01;
                Remember(l,r);break;
            case "center":
                double change=(l+r)*.5*(a*.01-1);
                x+=change;y+=change;break;
            case "clip":
                x=Saturate.Hard(x*coefficient,ref prevL)*b*.01;y=Saturate.Hard(y*coefficient,ref prevR)*b*.01;break;
            case "fuzz":case "oct":
                double gain=1+a*(kind=="oct"?.068:.33);
                x=Saturate.Tanh(l*gain,ref prevL);y=Saturate.Tanh(r*gain,ref prevR);
                if(kind=="oct"){x=Abs(x);y=Abs(y);}
                else{if(x<0)x*=.63;if(y<0)y*=.63;}
                // Block the DC component introduced by asymmetric clipping and rectification.
                zL+=(x-zL)*.003;zR+=(y-zR)*.003;
                x=(x-zL)*b*.01;y=(y-zR)*b*.01;break;
            case "excite":
                zL+=(l-zL)*coefficient;zR+=(r-zR)*coefficient;
                x+=b*.003*Tanh(6*(l-zL));y+=b*.003*Tanh(6*(r-zR));break;
            case "rhythm":
                double open=phase<Tau*b*.01?1:0;
                envelope+=(open-envelope)*.017;
                x*=envelope;y*=envelope;
                phase+=Tau*.1*a/Rate;
                break;
            case "attack":
                double peak=Max(Abs(l),Abs(r));
                level+=(peak-level)*(peak>level?.023:.0016);
                holdL+=(peak-holdL)*coefficient;
                double boost=1+Max(0,(level-holdL)/(level+.0003))*a*.01;
                x*=boost;y*=boost;break;
        }
    }
}

// First-order antiderivative anti-aliasing for the static distortion curves.
static class Saturate
{
    static double LogCosh(double x){double a=Abs(x);return a>20?a-Log(2):Log(Cosh(x));}
    public static double Tanh(double x,ref double prev)
    {
        double d=x-prev,y=Abs(d)<1e-5?Math.Tanh((x+prev)*.5):(LogCosh(x)-LogCosh(prev))/d;
        prev=x;return y;
    }
    static double HardF(double x)=>Abs(x)<=1?x*x*.5:Abs(x)-.5;
    public static double Hard(double x,ref double prev)
    {
        double d=x-prev,y=Abs(d)<1e-5?Clamp((x+prev)*.5,-1,1):(HardF(x)-HardF(prev))/d;
        prev=x;return y;
    }
}
