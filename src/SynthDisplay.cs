using static System.Math;
namespace OtoRoom;

internal sealed class SynthKeyboard:FrameworkElement
{
    readonly Studio studio;
    int first,down=-1;
    static readonly int[] white=[0,2,4,5,7,9,11];
    static readonly int[] black=[0,1,3,4,5];
    public SynthKeyboard(Studio owner){studio=owner;Cursor=Cursors.Hand;ToolTip="クリックして試聴　｜　左右にドラッグして音程を変更";ClipToBounds=true;}
    public void SetBase(int pitch){first=pitch/12*12;InvalidateVisual();}
    IEnumerable<(Rect Box,int Key,bool Black)> Keys(){
        double w=ActualWidth/14;
        for(int i=0;i<14;i++)yield return(new(i*w,0,Max(0,w-1),ActualHeight),first+i/7*12+white[i%7],false);
        for(int oct=0;oct<2;oct++)foreach(int k in black)
            yield return(new((oct*7+k+.69)*w,0,w*.62,ActualHeight*.61),first+oct*12+white[k]+1,true);
    }
    protected override void OnRender(DrawingContext d){
        d.Rect(Base,0,0,ActualWidth,ActualHeight);
        foreach(var (r,key,black) in Keys()){
            d.DrawRectangle(B(key==down?Accent:black?Field:"#DDE4EB"),null,r);
            if(key%12==0&&r.Width>13)d.Txt(KeyName(key),r.Left+1,r.Bottom-8,9,Dark,true,max:r.Width);
        }
    }
    void Touch(Point p){
        int next=Keys().Where(k=>k.Box.Contains(p)).Select(k=>k.Key).LastOrDefault(-1);
        if(next==down)return;
        down=next;if(down>=0)studio.HearDesign(down);InvalidateVisual();
    }
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e){CaptureMouse();Touch(e.GetPosition(this));e.Handled=true;}
    protected override void OnMouseMove(MouseEventArgs e){if(IsMouseCaptured)Touch(e.GetPosition(this));}
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e){ReleaseMouseCapture();}
    protected override void OnLostMouseCapture(MouseEventArgs e){down=-1;InvalidateVisual();}
}

internal sealed class SynthDisplay(Studio studio):FrameworkElement
{
    internal int Page;
    protected override void OnRender(DrawingContext d)
    {
        double w=ActualWidth,h=ActualHeight;
        d.Rect("#171D21",0,0,w,h);
        if(w<40||h<35||!studio.CanDesign)return;
        for(int j=1;j<8;j++)d.Rect("#2D363B",j*w/8,0,1,h);
        for(int i=1;i<4;i++)d.Rect("#2D363B",0,i*h/4,w,1);
        var item=studio.Item;
        if(item.ToneMoves)item=new MusicItem{Sound=item.Sound,Tone=item.ToneAt(studio.PositionTick)};
        var t=item.Tone??SynthTone.Original;
        var origin=Patches.All[item.Sound];
        var (a,decay,sustain,release)=t.Envelope(origin);
        int resolution=Clamp((int)w,128,600);
        void Draw(Func<double,double> function,string color,bool center=false){
            var path=new StreamGeometry();
            using(var c=path.Open()){
                for(int j=0;j<=resolution;j++){
                    double u=(double)j/resolution;
                    double v=Clamp(function(u),center?-1:0,1);
                    Point p=new(u*(w-1),center?h/2-v*(h*.43):h-6-v*(h-20));
                    if(j==0)c.BeginFigure(p,false,false);else c.LineTo(p,true,false);
                }
            }
            d.DrawGeometry(null,new Pen(B(color),1.55),path);
        }
        if(Page==0){
            // Render a short section of the actual patch, with edits and at the
            // same note velocity as the onscreen keyboard.
            var patch=DesignedPatch.For(item);
            var voice=patch.Begin(261.625565,60,.78,Synth.Rate*2,7589,.265*patch.Gain,Beat*4);
            float[] samples=new float[4096];voice.Render(samples,0,0,samples.Length/2);
            double peak=Max(.00001,samples.Max(Math.Abs));
            Draw(u=>samples[2*(int)(1200+u*824)]/peak,Accent,true);
            d.Txt("C4   ·   L",6,9,10,Muted,false,Mono);
        }else if(Page==1){
            double hold=a+decay*2+.22,duration=hold+release;
            Draw(u=>Dsp.Adsr(u*duration,hold,a,decay,sustain,release*Dsp.T60),"#FFD17F");
            d.Rect("#9C8051",w*hold/duration,0,1,h);
            d.Txt("A  D  S  R",5,8,10,Muted,false,Mono);
        }else{
            // Run the same state-variable filter with an impulse. Its response
            // is shown at the base cutoff (the centre of the modulation range).
            var state=new Svf();state.Set(t.Cutoff,.56+5.7*Pow(t.Resonance*.01,2));
            var data=new double[1024];
            for(int i=0;i<data.Length;i++){
                double x=i==0?1:0;
                data[i]=t.Filter switch{1=>state.Low(x),2=>state.High(x),3=>state.Band(x),4=>state.Notch(x),_=>x};
            }
            Draw(u=>{
                double w=Tau*20*Pow(1000,u)/Dsp.Rate,c=2*Cos(w),p=0,q=0;
                foreach(double x in data){double v=x+c*p-q;q=p;p=v;}
                return (10*Log10(Max(1e-6,p*p+q*q-c*p*q))+36)/54;
            },Accent);
            d.Txt(t.Filter==0?"フィルター オフ":t.Cutoff+" Hz",6,9,10,Muted);
            if(t.Filter!=0)d.Rect("#A596FB",w*Log10(t.Cutoff/20d)/3,0,1,h);
        }
    }
}
