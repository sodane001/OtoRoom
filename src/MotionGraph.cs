using static System.Math;
namespace OtoRoom;

internal sealed class MotionGraph:FrameworkElement
{
    readonly MotionEditor editor;
    Studio s=>editor.Studio;
    Knob Spec=>editor.Current.Spec;
    int Length=>editor.Length;
    const double Left=62,Top=23;
    double End=>Max(Left+1,ActualWidth-13);
    double Bottom=>Max(Top+1,ActualHeight-14);
    double WidthPx=>End-Left;
    double HeightPx=>Bottom-Top;
    double first,span;
    int? replace;
    MotionPoint? draft,original;
    MotionLane? live;
    MotionPen? pen;
    double floor,range=1;
    MotionAxis Axis=>new(Spec,editor.Logarithmic,floor,range);
    int low,high;
    Point start,mouse;
    bool holding,pan;
    MotionSpan? marking,moving;
    int anchor;
    double savedFirst;
    public MotionGraph(MotionEditor owner)
    {
        editor=owner;ClipToBounds=true;Focusable=true;
        Cursor=Cursors.Cross;LostMouseCapture+=(_,_)=>Cancel();
    }
    internal void ResetAxis(){floor=0;range=1;InvalidateVisual();}
    internal void ResetView(){first=span=0;Cancel();ResetAxis();}
    internal void Reveal(int tick)
    {
        if(range<1&&editor.Selected is {} pt&&Axis.Fraction(pt.Value) is <0 or >1)ResetAxis();
        if(span<=0||tick>=first&&tick<=first+span)return;
        first=Clamp(tick-span*.45,0,Max(0,Length-span));InvalidateVisual();
    }
    double X(double tick)=>Left+(tick-first)*WidthPx/Max(1,span);
    double Y(double value)=>Bottom-Axis.Fraction(value)*HeightPx;
    int Tick(double x,bool snap=true)
    {
        int tick=(int)Round(first+(x-Left)*span/WidthPx);
        if(snap&&!Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)&&editor.Step>1){
            int snapped=s.Song.GridAt(editor.First+tick,editor.Step)-editor.First;
            if(Abs(tick)<Abs(snapped-tick))snapped=0;
            if(Abs(Length-tick)<Abs(snapped-tick))snapped=Length;
            tick=snapped;
        }
        return Clamp(tick,0,Length);
    }
    int Value(double y)=>Axis.Value(Clamp((Bottom-y)/HeightPx,0,1));
    MotionPoint? Hit(Point p)
    {
        double distance=10;
        MotionPoint? hit=null;
        if(editor.Lane is {} lane)foreach(var pt in lane.Points){
            if(pt.Tick<first||pt.Tick>first+span)continue;
            if(Axis.Fraction(pt.Value) is <0 or >1)continue;
            double d=(new Point(X(pt.Tick),Y(pt.Value))-p).Length;
            if(d<=distance){distance=d;hit=pt;}
        }
        return hit;
    }
    protected override void OnRender(DrawingContext d)
    {
        d.Rect(Field,0,0,ActualWidth,ActualHeight);
        if(!editor.Available||editor.Current==null||ActualWidth<90||ActualHeight<58){
            if(!editor.Available)d.Txt("アイテムを選択して、中間点を追加します。",14,ActualHeight*.5,12,Muted);
            return;
        }
        span=span<=0?Length:Min(Length,span);first=Clamp(first,0,Max(0,Length-span));
        var lane=live??editor.Lane;var tick=s.PositionTick-editor.First;
        string tint=lane?.Enabled==false?Muted:editor.Tint;
        double lastLabel=-30;
        int from=editor.First+(int)first,to=editor.First+(int)Ceiling(first+span);
        foreach(var beat in s.Song.Beats(from,to)){
            if(beat<from)continue;
            var m=s.Song.MeasureAt(beat);double x=X(beat-editor.First);
            bool main=beat==m.Start;
            if(main||WidthPx*m.Pulse/span>11)d.Rect(main?"#535961":"#33373C",x,Top,main?1.1:.55,HeightPx);
            if(x>=lastLabel+29&&x<End-5&&(main||WidthPx*m.Pulse/span>46)){
                string label=main?(m.Index+1).ToString():$"{m.Index+1}.{1+(beat-m.Start)/m.Pulse}";
                d.Txt(label,x+3,10,10.5,main?Ink:Muted,main,Mono);lastLabel=x;
            }
        }
        int grid=editor.Step;
        if(grid>1&&grid*WidthPx/span>=9){
            int bar=s.Song.Clock.BarIndex(from);
            while(true){
                var m=s.Song.Clock.Bar(bar++);
                if(m.Start>to)break;
                for(int t=m.Start;t<m.End;t+=grid)if(t>from&&t<to&&(t-m.Start)%m.Pulse!=0)
                    d.Rect("#2A2E31",X(t-editor.First),Top,1,HeightPx);
            }
        }
        int steps=HeightPx>=117?4:HeightPx>=47?2:1;
        d.Txt(range<1?"全体 ↙":Axis.Log?"対数":"縦軸",5,10,10.5,range<1?tint:Muted);
        foreach(int value in Axis.Marks(steps)){
            double y=Y(value);
            d.Rect(Edge,Left,y,WidthPx,.65);
            d.Txt(Spec.Display(value),4,y,10.5,Muted,false,Mono,max:56);
        }
        d.PushClip(new RectangleGeometry(new Rect(Left-9,Top-8,WidthPx+18,HeightPx+16)));
        var band=marking??editor.Region;
        if(band is {} highlight){
            double left=X(highlight.Start),right=X(highlight.End);
            d.Rect("#214BD5C3",left,Top,Max(1,right-left),HeightPx);
            d.Rect(Accent,left,Top,1.2,HeightPx);
            d.Rect(Accent,right,Top,1.2,HeightPx);
        }
        if(Axis.Fraction(editor.Current.Base) is >=0 and <=1)d.Rect("#766443",Left,Y(editor.Current.Base),WidthPx,1);
        var path=new StreamGeometry();
        using(var g=path.Open()){
            double Get(double u)=>Y(lane?.Value(u)??editor.Current.Base);
            g.BeginFigure(new(Left,Get(first)),false,false);
            for(double px=1;px<WidthPx;px++){
                double at=first+span*px/WidthPx;
                g.LineTo(new(Left+px,Get(at)),true,true);
            }
            g.LineTo(new(End,Get(first+span)),true,true);
        }
        path.Freeze();
        d.DrawGeometry(null,new Pen(B(lane==null?Muted:tint),lane==null?1.1:1.8),path);
        if(lane!=null){
            double last=-10;
            var chosen=draft??editor.Selected;
            var stroke=new Pen(B(Field),1.2);
            MotionPoint? focus=null;
            void Diamond(MotionPoint pt,bool selected,bool close,bool hot){
                double x=X(pt.Tick),y=Y(pt.Value);
                if(hot||!close)d.Rect(hot?"#81909A":"#424B53",x,Top,1,HeightPx);
                double r=hot?5:close?2.65:3.7;
                d.PushTransform(new RotateTransform(45,x,y));
                d.DrawRectangle(B(hot||selected?Ink:tint),hot?new Pen(B(tint),1.5):stroke,new(x-r,y-r,2*r,2*r));
                d.Pop();
            }
            for(int i=0;i<lane.Points.Length;i++){
                var pt=lane.Points[i];
                if(pt.Tick<first||pt.Tick>first+span)continue;
                if(chosen?.Tick==pt.Tick&&(!marking.HasValue||moving!=null)){focus=pt;continue;}
                double x=X(pt.Tick);
                if(x<last+4)continue;
                bool close=i>0&&x-X(lane.Points[i-1].Tick)<23||i+1<lane.Points.Length&&X(lane.Points[i+1].Tick)-x<23;
                last=x;
                Diamond(pt,band?.Has(pt)==true,close,false);
            }
            if(focus!=null)Diamond(focus,false,false,true);
        }else{
            string hint="グラフをクリックして変化を作成";
            d.Txt(hint,Left+13,HeightPx*.28+Top,12,Muted,max:WidthPx-24);
        }
        d.Pop();
        if(range<1){
            d.Rect("#394149",ActualWidth-5,Top,3,HeightPx);
            d.Rect(tint,ActualWidth-5,Top+(1-range-floor)*HeightPx,3,Max(2,range*HeightPx));
        }
        if(tick>=first&&tick<=first+span){
            d.Rect(Hot,X(tick),0,1.2,Bottom+6);
            int v=(int)Round(lane is {Enabled:true}?lane.Value(tick):editor.Current.Base);
            if(Axis.Fraction(v) is >=0 and <=1)
                d.DrawEllipse(B(Hot),new Pen(B(Field),1.3),new(X(tick),Y(v)),3.4,3.4);
        }
        if(marking is {} active&&moving==null){
            string hint=$"{lane?.Points.Count(active.Has)??0} 点　 {active.Width} tick";
            double w=Min(148,WidthPx),x=Clamp(X(active.Start)+7,Left,Max(Left,End-w));
            d.Rect("#EA284942",x,Top+4,w,22);d.Txt(hint,x+6,Top+15,12,Ink,true,max:w-11);
        }else if(draft!=null||IsMouseOver&&mouse.Y>=Top&&mouse.X>=Left&&!pan){
            int n=draft?.Tick??Tick(mouse.X);int value=draft?.Value??Value(mouse.Y);
            string hint=s.Song.Position(editor.First+n)+"   "+Spec.Display(value);
            double w=Min(180,WidthPx),x=Clamp(X(n)+9,Left,Max(Left,End-w));
            double y=Y(value)>Top+37?Y(value)-29:Y(value)+11;
            d.Rect("#EA38424B",x,y,w,21);
            d.Txt(hint,x+5,y+11,11.5,Ink,false,Mono,max:w-8);
        }
        if(span<Length){
            d.Rect("#333A40",Left,ActualHeight-5,WidthPx,4);
            d.Rect(tint,Left+WidthPx*first/Length,ActualHeight-5,WidthPx*span/Length,3);
        }
    }
    void Cancel()
    {
        marking=moving=null;pen=null;draft=original=null;holding=pan=false;live=null;replace=null;
        if(IsMouseCaptured)ReleaseMouseCapture();InvalidateVisual();
    }
    internal void StartStroke(int at,int value)
    {
        editor.ClearRegion();
        var point=new MotionPoint(at,value);
        pen=new(editor.Lane??editor.With(point));
        holding=true;StrokeTo(at,value);
    }
    internal void StrokeTo(int at,int value)
    {
        if(pen==null)return;
        at=Clamp(at,0,Length);value=Clamp(value,Spec.Low,Spec.High);
        pen.Trace(at,value);
        draft=new MotionPoint(at,value);live=pen.Result();InvalidateVisual();
    }
    internal void EndStroke(bool apply)
    {
        var path=pen;Cancel();
        if(apply&&path!=null)editor.Paint(path);
    }
    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        if(editor.Current==null||!editor.Available)return;
        mouse=start=e.GetPosition(this);Focus();e.Handled=true;
        if(e.ChangedButton==MouseButton.Middle){pan=true;savedFirst=first;CaptureMouse();return;}
        var hit=Hit(mouse);
        if(e.ChangedButton==MouseButton.Right){
            if(editor.Region!=null||editor.RangeMode){editor.ShowOptions();return;}
            if(hit==null){ResetView();return;}
            editor.Show(hit);editor.Delete();return;
        }
        if(e.ChangedButton!=MouseButton.Left)return;
        if(mouse.X<Left-9||mouse.X>=End+8){
            if(e.ClickCount>1)ResetView();else if(mouse.Y<Top)ResetAxis();
            return;
        }
        if(mouse.Y<Top-8){s.Seek(editor.First+Tick(mouse.X));return;}
        if(editor.Region is {} selected&&editor.Lane!=null&&
            (hit!=null&&selected.Has(hit)||hit==null&&selected.Contains(Tick(mouse.X,false))&&!Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))){
            moving=marking=selected;holding=true;CaptureMouse();return;
        }
        if(editor.RangeMode||hit==null&&Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)&&!editor.Pencil){
            anchor=hit?.Tick??Tick(mouse.X);marking=new(anchor,anchor);holding=true;CaptureMouse();InvalidateVisual();return;
        }
        editor.ClearRegion();
        if(editor.Pencil){StartStroke(Tick(mouse.X),Value(mouse.Y));CaptureMouse();return;}
        if(hit!=null){
            editor.Show(hit);
            if(e.ClickCount>1){s.Seek(editor.First+hit.Tick);return;}
        }
        original=draft=hit??editor.NewPoint(Tick(mouse.X),Value(mouse.Y));
        replace=hit?.Tick;
        low=0;high=Length;
        if(hit!=null&&editor.Lane is {} lane){
            int i=lane.Index(hit.Tick);
            if(i>0)low=Max(0,lane.Points[i-1].Tick+1);
            if(i+1<lane.Points.Length)high=Min(Length,lane.Points[i+1].Tick-1);
        }
        holding=true;CaptureMouse();live=editor.With(draft,replace);InvalidateVisual();
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        mouse=e.GetPosition(this);
        if(pan)first=Clamp(savedFirst-(mouse.X-start.X)*span/WidthPx,0,Max(0,Length-span));
        else if(moving is {} selected&&editor.Lane is {} source){
            int grid=Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)?1:Max(1,editor.Step);
            int dt=Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)?0:(int)Round((mouse.X-start.X)*span/WidthPx/grid)*grid;
            int dv=Keyboard.Modifiers.HasFlag(ModifierKeys.Control)?0:Value(mouse.Y)-Value(start.Y);
            var moved=selected.Moved(source,Spec,Length,dt,dv);
            live=moved.Lane;marking=moved.Band;
            draft=live.Points.FirstOrDefault(moved.Band.Has);
        }
        else if(marking!=null){
            int end=Hit(mouse)?.Tick??Tick(mouse.X);
            marking=new(Min(anchor,end),Max(anchor,end));
        }
        else if(pen!=null)StrokeTo(Tick(mouse.X),Value(mouse.Y));
        else if(holding&&original!=null&&(mouse-start).Length>=2){
            int tick=Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)||Abs(mouse.X-start.X)<2?original.Tick:Clamp(Tick(mouse.X),low,high);
            int val=Keyboard.Modifiers.HasFlag(ModifierKeys.Control)?original.Value:Value(mouse.Y);
            draft=original with{Tick=tick,Value=val};live=editor.With(draft,replace);
        }
        Cursor=pan?Cursors.ScrollWE:moving!=null?Cursors.SizeAll:marking!=null?Cursors.Cross:mouse.X<Left-9?Cursors.Hand:editor.Pencil?Cursors.Pen:holding?Cursors.SizeAll:Hit(mouse)!=null?Cursors.Hand:Cursors.Cross;
        InvalidateVisual();
    }
    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        if(!holding&&!pan)return;
        if(marking is {} block){
            var result=live;bool moved=moving!=null;
            Cancel();e.Handled=true;
            if(!moved)editor.ChooseRange(block.Start,block.End);
            else if(result!=null)editor.StoreRange(result,block);
            return;
        }
        if(pen!=null){EndStroke(true);e.Handled=true;return;}
        var p=draft;int? tick=replace;
        Cancel();e.Handled=true;
        if(p!=null)editor.PutPoint(p,tick);
    }
    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        if(holding||editor.Current==null||!editor.Available)return;
        var p=e.GetPosition(this);
        if(p.X<Left||Keyboard.Modifiers.HasFlag(ModifierKeys.Control)){
            var axis=Axis.Zoom((Bottom-p.Y)/HeightPx,e.Delta>0?.72:1/.72);
            range=axis.Span;floor=axis.Floor;InvalidateVisual();e.Handled=true;return;
        }
        double ratio=Clamp((p.X-Left)/WidthPx,0,1);
        double at=first+span*ratio;
        span=Clamp(span*(e.Delta>0?.72:1.0/.72),Min(12,Length),Length);
        first=Clamp(at-span*ratio,0,Max(0,Length-span));InvalidateVisual();e.Handled=true;
    }
    protected override void OnMouseLeave(MouseEventArgs e)=>InvalidateVisual();
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if(e.Key==Key.Escape){if(!holding&&!pan)editor.ClearRegion();Cancel();e.Handled=true;}
        if(e.Key==Key.Enter&&!holding&&!pan){editor.Insert();e.Handled=true;}
    }
}
