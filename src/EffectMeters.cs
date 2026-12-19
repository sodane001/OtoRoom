using static System.Math;
namespace OtoRoom;

sealed partial class EffectGraph
{
    bool Spectrum=>fx.Info.Category=="ピッチ"&&fx.Kind!="microshift"&&fx.Kind!="doubler";
    bool Transfer=>fx.Kind is "clip" or "fuzz" or "dist" or "drive" or "oct" or "tube" or "fold" or "sinefold" or "diode" or "crush" or "transistor" or "rectifier" or "thirdorder" or "magnetic" or "mulaw";
    void Handle(DrawingContext d,double w,double h)
    {
        if(Frequency==null)return;
        double x=6+Ratio(Frequency)*(w-12),y=Second==null?h*.5:7+(1-Ratio(Second))*(h-14);
        var ink=B(tint);
        if(drag!=null||IsMouseOver){
            d.Rect("#63717C",x,0,1,h);
            if(Second!=null)d.Rect("#63717C",0,y,w,1);
        }
        d.DrawEllipse(B("#141A20"),new Pen(ink,1.4),new Point(x,y),4.4,4.4);
        d.DrawEllipse(ink,null,new Point(x,y),1.7,1.7);
    }
    protected override void OnMouseEnter(MouseEventArgs e){base.OnMouseEnter(e);InvalidateVisual();}
    protected override void OnMouseLeave(MouseEventArgs e){base.OnMouseLeave(e);InvalidateVisual();}

    // Probe the real wet/dry processor. Each bar measures energy near one
    // semitone relative to 440 Hz after the pitch shifter's startup window.
    void PitchBars(DrawingContext d,EffectUnit unit,double w,double h)
    {
        const int count=8192,start=4608;
        float[] wave=new float[2*count];
        for(int k=0;k<count;k++)wave[k*2]=wave[k*2+1]=(float)(.67*Sin(Tau*440*k/Synth.Rate));
        if(fx.Enabled)unit.Process(wave,wave.Length,0);
        double pitchWidth=w/25;
        for(int i=-12;i<=12;i++){
            double coefficient=2*Cos(Tau*440*Pow(2,i/12d)/Synth.Rate);
            double value=0;
            for(int ch=0;ch<=1;ch++){
                double a=0,b=0;
                for(int j=start;j<count;j++){double v=wave[2*j+ch]+coefficient*a-b;b=a;a=v;}
                value=Max(value,Sqrt(Max(0,a*a+b*b-a*b*coefficient))*3/(count-start));
            }
            double height=Clamp(value,0,1)*(h-23);
            double cx=(i+12.5)*pitchWidth;
            string c=i==0?"#F0D283":i<0?"#82C6FC":tint;
            if(i==0||i==CurrentA&&fx.Info.A.Unit==" 半音"||i==CurrentB&&fx.Info.B?.Unit==" 半音")d.Rect("#343B43",cx-pitchWidth*.5,0,pitchWidth,h-15);
            d.Rect(c,cx-pitchWidth*.38,h-15-height,pitchWidth*.76,Max(1,height));
            if(i is -12 or -7 or 0 or 7 or 12)d.Txt(i==0?"A4":i>0?"+"+i:i.ToString(),Clamp(cx-7,1,w-20),h-7,9.5,c);
        }
        d.Txt("音程  /  半音",6,9,10,Muted);
    }
    // A short rising ramp also shows memory in bit reduction and filtered drives.
    void ShapeCurve(DrawingContext d,EffectUnit unit,double w,double h)
    {
        const int n=512;
        float[] wave=new float[n*2];
        for(int j=0;j<n;j++)wave[j*2]=wave[j*2+1]=j*2f/(n-1)-1;
        if(fx.Enabled)unit.Process(wave,n*2,0);
        d.DrawLine(new Pen(B("#596673"),1),new(0,h-4),new(w,4));
        Curve(d,new Pen(B(tint),1.7),n,j=>new(j*w/(n-1),h*.5-Clamp(wave[j*2],-1,1)*(h*.5-4)));
        d.Txt("出力",5,9,10,Muted);d.Txt("入力 →",w-36,h-10,10,Muted);
    }
}
