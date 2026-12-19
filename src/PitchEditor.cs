using static System.Math;
namespace OtoRoom;

// Work on a draft while the pointer is held. Rendering WORLD on every move
// would stall the UI and fill history with intermediate mouse positions.
internal sealed class PitchEditor(TuningPanel panel):FrameworkElement
{
    const double Left=42,Top=11,Right=12,Bottom=21;
    double WidthPx=>Max(1,ActualWidth-Left-Right);
    double HeightPx=>Max(1,ActualHeight-Top-Bottom);
    double X(double permille)=>Left+permille*WidthPx/1000;
    double Y(double cents)=>Top+HeightPx*.5*(1-cents/Scale);
    internal Point Cell(double at,double cents)=>new(X(at),Y(cents));
    internal int Scale {get;private set;}=100;
    internal int CursorTime=-1;
    internal bool Dragging=>active>=0;
    int active=-1;
    PitchPoint[] original=[];
    List<PitchPoint> working=[];
    Point? cursor;
    bool moved;
    int minX,maxX;
    VoiceCurve Target=>panel.DisplayCurve;
    // A hand-drawn pitch disables several automatic ornaments. Measure
    // corrections against the same curve the renderer uses after commit.
    static readonly PitchEnvelope Flat=new([new(0,0)]);
    VoiceCurve Baseline=>Target with{Tune=Target.Tune with{Pitch=Flat}};
    double BaseAt(int x)=>Baseline.TotalCents(x*.001*Target.Length);
    static string Signed(double c)=>c.ToString("+0;-0;0");
    internal void SetScale(int value)
    {
        Scale=Clamp(value,25,2400);InvalidateVisual();
    }
    internal void Fit()
    {
        if(panel.CurrentNote==null)return;
        var c=Target;
        double max=Enumerable.Range(0,81).Max(i=>Abs(c.TotalCents(c.Length*i/80)));
        if(c.Tune.Pitch!=null)
            max=Max(max,c.Tune.Pitch.Points.Max(p=>Abs(c.TotalCents(c.Length*p.At/1000))));
        SetScale(new[]{100,200,400,800,1200,2400}.FirstOrDefault(x=>x>=max,2400));
    }
    void Path(DrawingContext d,VoiceCurve c,string color,double width)
    {
        var curve=new StreamGeometry();int steps=Clamp((int)WidthPx,90,1200);
        using(var ctx=curve.Open()){
            for(int i=0;i<=steps;i++){
                double u=i/(double)steps;
                Point pt=Cell(u*1000,c.TotalCents(u*c.Length));
                if(i==0)ctx.BeginFigure(pt,false,false);else ctx.LineTo(pt,true,false);
            }
        }
        var pen=new Pen(B(color),width){LineJoin=PenLineJoin.Round};
        d.DrawGeometry(null,pen,curve);
    }
    internal void SeekMarker(int permille)
    {
        if(CursorTime==permille)return;
        CursorTime=permille;InvalidateVisual();
    }
    protected override void OnRender(DrawingContext d)
    {
        d.Rect("#191B1E",0,0,ActualWidth,ActualHeight);
        if(ActualWidth<100||ActualHeight<45||panel.CurrentNote==null)return;
        var c=Target;
        d.Rect("#21262B",Left,Top,WidthPx,HeightPx);
        for(int i=0;i<=8;i++){
            double x=Round(X(i*125));
            d.Rect(i%2==0?"#41484F":"#31373D",x,Top,1,HeightPx);
        }
        for(int i=-2;i<=2;i++){
            double val=i*Scale*.5,y=Round(Y(val));
            d.Rect(i==0?"#71838D":i%2==0?"#474F55":"#353C43",Left,y,WidthPx,1);
            if(i%2==0)d.Txt(Signed(val),6,y,10.8,i==0?Ink:Muted,false,Mono);
        }
        double time=c.Length*1000;
        d.Txt("cent",7,ActualHeight-10,10,Muted);
        d.Txt("0",Left+1,ActualHeight-10,10.5,Muted,false,Mono);
        d.Txt(Round(time)+" ms",Max(Left+18,X(1000)-52),ActualHeight-10,10.5,Muted,false,Mono);
        if(WidthPx>166)d.Txt("50 %",X(500)-12,ActualHeight-10,10.5,Muted,false,Mono);
        d.PushClip(new RectangleGeometry(new Rect(Left-5,Top-6,WidthPx+10,HeightPx+12)));
        if(c.Tune.Pitch!=null)Path(d,Baseline,"#9DA2BCC8",1.15);
        Path(d,c,"#FFA5CD",1.9);
        if(CursorTime is >=0 and <=1000)d.Rect(Accent,X(CursorTime),Top,1.6,HeightPx);
        if(cursor is {} mouse&&IsMouseOver&&!Dragging){
            d.Rect("#85729AAB",Clamp(mouse.X,Left,X(1000)),Top,1,HeightPx);
            d.Rect("#85729AAB",Left,Clamp(mouse.Y,Top,Y(-Scale)),WidthPx,1);
        }
        if(c.Tune.Pitch is {} envelope){
            for(int i=0;i<envelope.Points.Count;i++){
                var v=envelope.Points[i];
                var p=Cell(v.At,Clamp(v.Cents+BaseAt(v.At),-Scale,Scale));
                double r=active==i?5:4;
                d.DrawEllipse(B(active==i?Ink:Accent),new Pen(B("#163436"),1.3),p,r,r);
            }
        }
        d.Pop();
    }
    int At(double x)=>Clamp((int)Round((x-Left)*1000/WidthPx),0,1000);
    int Cents(double y)=>Clamp((int)Round(Scale*(1-2*(y-Top)/HeightPx)),-Scale,Scale);
    int Closest(Point p)
    {
        var points=Target.Tune.Pitch?.Points;
        if(points==null)return -1;
        int best=-1;double distance=8;
        for(int i=0;i<points.Count;i++){
            var a=points[i];
            double dx=(p-Cell(a.At,Clamp(a.Cents+BaseAt(a.At),-Scale,Scale))).Length;
            if(dx<distance){distance=dx;best=i;}
        }
        return best;
    }
    void Describe(int at,int cents)=>panel.Describe($"{at/10d:0.#}%　{Target.Length*at:0} ms　｜　{Signed(cents)} cent");
    internal bool Begin(Point p,bool right=false)
    {
        if(Dragging||panel.CurrentNote==null||p.X<Left-5||p.X>X(1000)+5||p.Y<Top-5||p.Y>Y(-Scale)+5)return false;
        int closest=Closest(p);
        working=Target.Tune.Pitch?.Points.ToList()??[];
        original=working.ToArray();moved=false;
        if(right){
            if(closest<0){panel.Describe("消したい点の上で右クリック");return false;}
            working.RemoveAt(closest);
            panel.ApplyPitch(working.Count>0?new(working):null);return false;
        }
        int at=At(p.X);
        if(closest<0)closest=working.FindIndex(a=>a.At==at);
        if(closest<0){
            if(working.Count==PitchEnvelope.MaxPoints){panel.Describe("制御点は 1 音あたり 128 個までです。");return false;}
            closest=working.Count(a=>a.At<at);
            working.Insert(closest,new(at,0));moved=true;
        }
        active=closest;
        minX=active==0?0:working[active-1].At+1;
        maxX=active==working.Count-1?1000:working[active+1].At-1;
        if(moved)Drag(p);else Describe(working[active].At,(int)Round(working[active].Cents+BaseAt(working[active].At)));
        InvalidateVisual();return true;
    }
    internal void Drag(Point p,bool snap=false)
    {
        if(active<0)return;
        int at=At(p.X),value=Cents(p.Y);
        if(snap){at=(int)Round(at/25d)*25;value=(int)Round(value/10d)*10;}
        at=Clamp(at,minX,maxX);
        int correction=Clamp((int)Round(value-BaseAt(at)),-1200,1200);
        working[active]=new(at,correction);moved=true;
        panel.PreviewPitch(new(working));Describe(at,(int)Round(correction+BaseAt(at)));
    }
    internal void End(bool cancel=false)
    {
        if(active<0)return;
        active=-1;
        if(!cancel&&moved&&!original.SequenceEqual(working))panel.ApplyPitch(new(working));
        else panel.DropDraft();
        panel.Describe(null);InvalidateVisual();
    }
    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        if(e.ChangedButton is not (MouseButton.Left or MouseButton.Right))return;
        Focusable=true;Focus();
        if(Begin(e.GetPosition(this),e.ChangedButton==MouseButton.Right))CaptureMouse();
        e.Handled=true;
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        if(panel.CurrentNote==null)return;
        var p=e.GetPosition(this);cursor=p;
        if(Dragging){Drag(p,Keyboard.Modifiers.HasFlag(ModifierKeys.Control));return;}
        Cursor=Closest(p)>=0?Cursors.SizeAll:Cursors.Cross;
        Describe(At(p.X),Cents(p.Y));InvalidateVisual();
    }
    protected override void OnMouseLeave(MouseEventArgs e)
    {
        cursor=null;if(!Dragging)panel.Describe(null);InvalidateVisual();
    }
    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        if(e.ChangedButton!=MouseButton.Left||!Dragging)return;
        End();ReleaseMouseCapture();e.Handled=true;
    }
    protected override void OnLostMouseCapture(MouseEventArgs e){if(Dragging)End(true);}
    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        if(!Keyboard.Modifiers.HasFlag(ModifierKeys.Control)||Dragging)return;
        panel.ChangeScale(e.Delta>0?Scale/2:Scale*2);e.Handled=true;
    }
}
