using System.Numerics;
using static System.Math;
namespace OtoRoom;

internal sealed partial class EffectUnit
{
    // Evaluate the same coefficients used by Process on the unit circle.
    // For Radio the final saturation is linearized at zero input.
    public double FilterDb(double hz)
    {
        var z=Complex.FromPolarCoordinates(1,-Tau*hz/Rate);
        Complex Pole(double g)=>g/(1-(1-g)*z);
        Complex response=kind switch{
            "low" or "high" or "band" or "peak" or "notch"=>(b0+b1*z+b2*z*z)/(1+a1*z+a2*z*z),
            "bass"=>1+threshold*Pole(coefficient),
            "treble"=>1+threshold*(1-Pole(coefficient)),
            "tilt"=>Pole(coefficient)/threshold+(1-Pole(coefficient))*threshold,
            "radio"=>1.56*(1-Pole(coefficient))*Pole(threshold),
            _ when dsp is FilterBankFx bank=>bank.Response(z),
            _ when dsp is PrecisionFx newer=>newer.Response(z),
            _ when dsp is ShelfFx shelf=>shelf.First.Response(z)*shelf.Second.Response(z),
            _=>Complex.One
        };
        return 20*Log10(Max(1e-6,(1+(response-1)*wet).Magnitude));
    }
}

sealed partial class EffectGraph:FrameworkElement
{
    readonly Effect fx;
    readonly string tint;
    public Dial? Frequency,Second,Mix;
    long lastAutomation;
    internal void FollowAutomation(bool playing)
    {
        long now=Environment.TickCount64;
        if(playing&&!filter&&now-lastAutomation<115)return;
        lastAutomation=now;InvalidateVisual();
    }
    int CurrentA=>Frequency?.Value??fx.A;
    int CurrentB=>Second?.Value??fx.B;
    int CurrentMix=>Mix?.Value??fx.Mix;
    readonly bool filter;
    Dial? drag;
    bool dual;
    public EffectGraph(Effect effect,string color)
    {
        fx=effect;tint=color;filter=fx.Info.Category=="フィルター"&&(fx.Info.A.Unit==" Hz"||fx.Kind=="smile");
        ClipToBounds=true;
        Height=filter?91:76;
        string instruction=DualCut?"近い側のカット周波数を左右にドラッグ":fx.Kind=="smile"?"左半分で低域、右半分で高域のレベルを上下にドラッグ":
            "横にドラッグで「"+fx.Info.A.Name+"」"+(fx.Info.B is {} b?"、縦で「"+b.Name+"」":"");
        string display=filter?"周波数特性":fx.Info.Category=="定位"?"ステレオの試験音　上が左、下が右":
            fx.Info.Category=="空間"?"短音を鳴らしたときの左右の余韻":Spectrum?"A4 の試験音で測った音程分布。青は低音、桃色は高音":
            Transfer?"入力と出力の関係。灰色は原音":"試験音の処理結果。灰色は入力、色線は出力";
        ToolTip=display+"\n"+instruction+"　｜　ダブルクリックで初期値";
        Cursor=DualCut||fx.Info.B==null?Cursors.SizeWE:fx.Kind=="smile"?Cursors.SizeNS:Cursors.SizeAll;
    }
    const double MarginLeft=25,MarginRight=6;
    double Hz(double x)=>20*Pow(1000,Clamp((x-MarginLeft)/Max(1,ActualWidth-MarginLeft-MarginRight),0,1));
    double X(double hz)=>MarginLeft+Log10(hz/20)/3*(ActualWidth-MarginLeft-MarginRight);
    bool DualCut=>fx.Kind is "radio" or "windoweq";
    static int At(Dial knob,double part)=>(int)Round(knob.Spec.Low+Clamp(part,0,1)*(knob.Spec.High-knob.Spec.Low));
    static double Ratio(Dial knob)=>(double)(knob.Value-knob.Spec.Low)/(knob.Spec.High-knob.Spec.Low);
    internal void StartGesture(Point p,bool reset=false)
    {
        if(Frequency==null)return;
        drag=(DualCut&&Abs(p.X-X(CurrentB))<Abs(p.X-X(CurrentA))||fx.Kind=="smile"&&p.X>ActualWidth/2)?Second:Frequency;
        dual=!DualCut&&fx.Kind!="smile"&&Second!=null;
        if(reset){
            drag?.Apply(drag.Spec.Initial);if(dual)Second!.Apply(Second.Spec.Initial);EndGesture();
        }else Adjust(p);
    }
    internal void Adjust(Point p)
    {
        if(drag==null)return;
        double y=1-Clamp((p.Y-7)/Max(1,ActualHeight-14),0,1);
        drag.Apply(fx.Kind=="smile"?At(drag,y):filter?(int)Round(Hz(p.X)):At(drag,(p.X-6)/Max(1,ActualWidth-12)));
        if(dual)Second!.Apply(At(Second,y));
    }
    internal void EndGesture()
    {
        var knob=drag;drag=null;knob?.Finish();if(dual)Second?.Finish();dual=false;InvalidateVisual();
    }
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        e.Handled=true;if(e.ClickCount==1)CaptureMouse();StartGesture(e.GetPosition(this),e.ClickCount>1);
    }
    protected override void OnMouseMove(MouseEventArgs e){if(IsMouseCaptured)Adjust(e.GetPosition(this));}
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e){if(IsMouseCaptured)ReleaseMouseCapture();}
    protected override void OnLostMouseCapture(MouseEventArgs e)=>EndGesture();
    static void Curve(DrawingContext d,Pen pen,int count,Func<int,Point> point)
    {
        if(count<2)return;
        var path=new StreamGeometry();
        using(var c=path.Open()){
            c.BeginFigure(point(0),false,false);
            for(int i=1;i<count;i++)c.LineTo(point(i),true,true);
        }
        d.DrawGeometry(null,pen,path);
    }
    void Response(DrawingContext d,EffectUnit unit,double w,double h)
    {
        double right=w-MarginRight,bottom=h-16;
        double Y(double db)=>4+(18-Clamp(db,-36,18))*(bottom-4)/54;
        foreach(var db in new[]{12,0,-12,-24,-36}){
            d.Rect(db==0?"#5D6870":"#2C353C",MarginLeft,Y(db),right-MarginLeft,1);
            d.Txt(db>0?"+"+db:db.ToString(),3,Y(db),9,Muted);
        }
        foreach(int hz in new[]{20,50,100,200,500,1000,2000,5000,10000,20000}){
            double x=X(hz);d.Rect("#2D363C",x,4,1,bottom-4);
            if(hz is 20 or 100 or 1000 or 10000||w>315&&hz is 50 or 200 or 500 or 2000 or 5000)
                d.Txt(hz>=1000?(hz/1000)+"k":hz.ToString(),x-6,h-8,9.5,Muted);
        }
        d.Txt("Hz",w-16,h-8,9,Muted);
        double ResponseY(double frequency)=>Y(fx.Enabled?unit.FilterDb(frequency):0);
        int count=(int)Clamp(right-MarginLeft,10,1024);
        Curve(d,new Pen(B(tint),1.75),count+1,i=>{
            double x=MarginLeft+(right-MarginLeft)*i/count;
            return new Point(x,ResponseY(Hz(x)));
        });
        void Mark(int hz,string color){
            double x=X(hz);d.Rect(color,x,4,1,bottom-4);
            d.DrawEllipse(B(color),new Pen(B("#14161A"),1.2),new Point(x,ResponseY(hz)),4.1,4.1);
        }
        if(fx.Kind=="smile"){Mark(75,tint);Mark(12500,"#FFD699");}
        else{Mark(CurrentA,tint);if(DualCut)Mark(CurrentB,"#FFD699");}
        if(fx.Kind=="humfilter")for(int h0=2;h0<=6;h0++)Mark(CurrentA*h0,"#FFD699");
    }
    protected override void OnRender(DrawingContext d)
    {
        double w=ActualWidth,h=ActualHeight;if(w<60||h<24)return;
        d.Rect("#171B1E",0,0,w,h);
        var current=CurrentA==fx.A&&CurrentB==fx.B&&CurrentMix==fx.Mix?fx:
            new Effect{Kind=fx.Kind,Program=fx.Program,Enabled=fx.Enabled,A=CurrentA,B=CurrentB,Mix=CurrentMix};
        var unit=new EffectUnit(current);
        if(filter){Response(d,unit,w,h);return;}
        for(int i=1;i<16;i++)d.Rect("#293137",w*i/16,0,1,h);
        for(int i=1;i<4;i++)d.Rect("#293137",0,h*i/4,w,1);
        if(Spectrum){PitchBars(d,unit,w,h);Handle(d,w,h);return;}
        if(Transfer){ShapeCurve(d,unit,w,h);Handle(d,w,h);return;}
        bool space=fx.Info.Category=="空間",stereo=fx.Info.Category=="定位",volume=fx.Info.Category=="音量",mod=fx.Info.Category is "揺らぎ" or "ピッチ" or "特殊";
        bool envelope=space||volume||mod||fx.Kind is "pan" or "driftpan" or "haas";
        int count=space?Synth.Rate*2:fx.Kind=="haas"?Synth.Rate/10:envelope?Synth.Rate:512;
        int width=Min((int)w,1024);
        float[] sample=new float[1024],left=new float[width],right=new float[width],dryL=new float[width],dryR=new float[width];
        void Put(float[] array,int index,float value)=>array[index]=envelope?Max(array[index],Abs(value)):value;
        for(int frame=0;frame<count;frame+=512){
            int end=Min(count-frame,512);
            for(int j=0;j<end;j++){
                double a=frame+j,t=a/count;
                float v=(float)(space||fx.Kind=="haas"?Sin(a*.13)*Exp(-a/(space?760:210.0)):
                    volume?Sin(a*.087)*(.01+.98*t)*(.14+.86*Exp(-4*((t*6)%1))):
                    mod?Sin(a*.038)*(.18+.58*Exp(-3*((t*4)%1))):
                    (fx.Kind is "pan" or "driftpan")?.58*Sin(a*.096):.69*Sin(.045*a)+.13*Sin(.44*a));
                int x=(frame+j)*width/count;
                sample[2*j]=v;sample[2*j+1]=stereo&&!envelope?(float)(.36*Cos(.071*a)):v;
                Put(dryL,x,v);Put(dryR,x,sample[2*j+1]);
            }
            if(fx.Enabled&&CurrentMix>0)unit.Process(sample,2*end,frame);
            for(int j=0;j<end;j++){
                int x=(frame+j)*width/count;
                Put(left,x,sample[2*j]);Put(right,x,sample[2*j+1]);
            }
        }
        var original=new Pen(B("#68737C"),1);var pen=new Pen(B(tint),1.5);
        double Shape(float v)=>space?Sqrt(Min(1,v)):Clamp(v,-1,1);
        void Trace(float[] dry,float[] wet,double cy,double span,Pen line){
            Point At(int i,float value)=>new(i*w/(width-1),cy-Shape(value)*span);
            Curve(d,original,width,i=>At(i,dry[i]));Curve(d,line,width,i=>At(i,wet[i]));
        }
        if(space||stereo){
            var gold=new Pen(B("#EFBD78"),1.4);
            double cy=envelope?.5:.25,span=h*(envelope?.43:.22);
            Trace(dryL,left,h*cy,span,pen);Trace(dryR,right,h*(1-cy),envelope?-span:span,gold);
            d.Txt("L",5,9,10,tint,true);d.Txt("R",5,h-9,10,"#EFBD78",true);
        }
        else Trace(dryL,left,envelope?h*.94:h*.53,envelope?h*.8:h*.43,pen);
        string label=space?"残響  2 s":fx.Kind=="haas"?"左右差  100 ms":volume?"音量  1 s":mod?"変調  1 s":(fx.Kind is "pan" or "driftpan")?"定位  1 s":stereo?"ステレオ":"入力・出力";
        d.Txt(label,w-68,9,10,Muted);Handle(d,w,h);
    }
}
