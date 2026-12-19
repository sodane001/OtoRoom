using static System.Math;
namespace OtoRoom;

// The graph edits a local draft. A drag never triggers a voice re-render.
// With the graph focused, arrows nudge the chosen point, Delete removes it.
internal sealed class EmotionGraph:FrameworkElement
{
    const double Left=95,Top=13;
    double Right=>Max(Left+1,ActualWidth-15);
    double Bottom=>Max(Top+1,ActualHeight-22);
    double WidthPx=>Right-Left;
    double HeightPx=>Bottom-Top;
    internal EmotionCurve Shape {get;private set;}=EmotionCurve.Rise();
    internal int Index {get;private set;}
    internal MotionPoint Current=>Shape.Handles[Index];
    internal Action<bool>? Edited;
    internal double CursorTime=-1;
    internal string Cue="";
    internal bool Dragging=>origin!=null;
    EmotionCurve? origin;
    int original;
    readonly Stack<(EmotionCurve Curve,int Key)> undo=[];
    internal bool CanUndo=>undo.Count!=0;
    internal bool Snap=true;
    internal EmotionGraph()
    {
        ClipToBounds=true;Focusable=true;Cursor=Cursors.Cross;
        LostMouseCapture+=(_,_)=>Cancel();
        ToolTip="クリックで点を追加　・　ドラッグで移動　・　右クリックで削除\nAlt で細かく移動　・　矢印キーで微調整　・　Esc でドラッグを取消";
    }
    internal Point Cell(int time,int value)=>new(Left+WidthPx*time/1000,Bottom-HeightPx*value/100);
    Point Cell(MotionPoint p)=>Cell(p.Tick,p.Value);
    int Hit(Point point)
    {
        int best=-1;double radius=11;
        for(int i=0;i<Shape.Handles.Count;i++){
            double d=(Cell(Shape.Handles[i])-point).Length;
            if(d<radius){radius=d;best=i;}
        }
        return best;
    }
    internal void Load(EmotionCurve curve,int key=0,bool reset=false)
    {
        if(reset)undo.Clear();
        else if(!Shape.Equals(curve))Remember(Shape,Index);
        Display(curve,key,!reset);
    }
    void Remember(EmotionCurve curve,int index)
    {
        if(undo.Count>=128){
            var recent=undo.Take(96).Reverse().ToArray();undo.Clear();
            foreach(var item in recent)undo.Push(item);
        }
        undo.Push((curve,index));
    }
    void Display(EmotionCurve curve,int key,bool changed)
    {
        Shape=curve;Index=Clamp(key,0,curve.Handles.Count-1);InvalidateVisual();Edited?.Invoke(changed);
    }
    internal void UndoDraft()
    {
        if(undo.TryPop(out var previous))Display(previous.Curve,previous.Key,true);
    }
    internal void Modify(MotionPoint edited,bool save=true)
    {
        int lo=Index==0?0:Shape.Handles[Index-1].Tick+1,hi=Index==Shape.Handles.Count-1?1000:Shape.Handles[Index+1].Tick-1;
        edited=edited with{Tick=Clamp(edited.Tick,lo,hi),Value=Clamp(edited.Value,0,100)};
        if(edited==Current){Edited?.Invoke(false);return;}
        var all=Shape.Handles.ToArray();all[Index]=edited;
        var shape=new EmotionCurve(Shape.Low,Shape.High,all);
        if(save)Remember(Shape,Index);
        Display(shape,Index,true);
    }
    internal void Delete(int index)
    {
        if(index<0||Shape.Handles.Count<=1)return;
        var all=Shape.Handles.ToList();all.RemoveAt(index);
        Load(new(Shape.Low,Shape.High,all),index);
    }
    (int Time,int Value) Read(Point mouse)
    {
        bool snap=Snap&&!Keyboard.Modifiers.HasFlag(ModifierKeys.Alt);
        int unit=snap?10:1;
        int at=(int)Round((mouse.X-Left)/WidthPx*(1000/unit))*unit;
        int value=(int)Round((Bottom-mouse.Y)/HeightPx*100);
        return (Clamp(at,0,1000),Clamp(value,0,100));
    }
    internal bool Begin(Point p,bool erase=false)
    {
        int hit=Hit(p);
        if(erase){Delete(hit);return false;}
        if(hit<0&&(p.X<Left-6||p.X>Right+6||p.Y<Top-6||p.Y>Bottom+6))return false;
        var (t,v)=Read(p);
        if(hit<0){
            int i=0;foreach(var key in Shape.Handles){if(key.Tick==t)hit=i;i++;}
        }
        if(hit<0&&Shape.Handles.Count>=EmotionCurve.MaxPoints)return false;
        origin=Shape;original=Index;
        if(hit<0){
            var list=Shape.Handles.ToList();int i=list.FindIndex(n=>n.Tick>t);
            if(i<0)i=list.Count;
            list.Insert(i,new(t,v,MotionKind.Ease));
            Display(new(Shape.Low,Shape.High,list),i,true);
        }else Display(Shape,hit,false);
        return true;
    }
    internal void Drag(Point p)
    {
        if(!Dragging)return;
        var (t,v)=Read(p);
        Modify(Current with{Tick=t,Value=v},false);
    }
    internal void Finish()
    {
        if(origin==null)return;
        if(!origin.Equals(Shape))Remember(origin,original);
        origin=null;if(IsMouseCaptured)ReleaseMouseCapture();
        Edited?.Invoke(false);InvalidateVisual();
    }
    internal bool Cancel()
    {
        if(origin==null)return false;
        var curve=origin;origin=null;
        if(IsMouseCaptured)ReleaseMouseCapture();
        Display(curve,original,true);return true;
    }
    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        if(e.ChangedButton is not (MouseButton.Left or MouseButton.Right))return;
        Focus();e.Handled=true;
        if(Begin(e.GetPosition(this),e.ChangedButton==MouseButton.Right))CaptureMouse();
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        if(Dragging)Drag(e.GetPosition(this));else Cursor=Hit(e.GetPosition(this))>=0?Cursors.SizeAll:Cursors.Cross;
    }
    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        if(!Dragging)return;Finish();e.Handled=true;
    }
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        int step=Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)?10:1;
        switch(e.Key){
            case Key.Escape:Cancel();break;
            case Key.Delete:Delete(Index);break;
            case Key.Z when Keyboard.Modifiers.HasFlag(ModifierKeys.Control):UndoDraft();break;
            case Key.Left:Modify(Current with{Tick=Current.Tick-step});break;
            case Key.Right:Modify(Current with{Tick=Current.Tick+step});break;
            case Key.Up:Modify(Current with{Value=Current.Value+step});break;
            case Key.Down:Modify(Current with{Value=Current.Value-step});break;
            default:return;
        }
        e.Handled=true;
    }
    protected override void OnRender(DrawingContext d)
    {
        d.Rect(Field,0,0,ActualWidth,ActualHeight);
        if(ActualWidth<150||ActualHeight<78)return;
        var low=VocalDelivery.Of(Shape.Low);var high=VocalDelivery.Of(Shape.High);
        d.Rect(low.Color,6,Bottom-8,3,16);d.Rect(high.Color,6,Top-8,3,16);
        d.Txt(low.Label,14,Bottom,11.5,"#8ADAE5",true,max:Left-17);
        d.Txt(high.Label,14,Top,11.5,"#FFC489",true,max:Left-17);
        d.Txt("50 %",14,Top+.5*HeightPx,11,Muted,false,Mono);
        for(int j=0;j<=4;j++){
            double y=Cell(0,j*25).Y;
            d.Rect(j==2?"#596069":Edge,Left,y,WidthPx,1);
        }
        for(int i=0;i<=20;i++){
            double x=Left+WidthPx*i/20;
            d.Rect(i%5==0?"#4F555C":"#323537",x,Top,1,HeightPx);
            if(i%5==0&&(WidthPx>238||i%10==0))d.Txt(i*5+"%",x-(i==20?16:i==0?2:9),Bottom+12,10,Muted,false,Mono);
        }
        var graph=new StreamGeometry();var area=new StreamGeometry();
        using(var ctx=graph.Open())using(var fill=area.Open()){
            fill.BeginFigure(new(Left,Bottom),true,true);
            var n=Max(1,Ceiling(WidthPx));
            for(int i=0;i<=n;i++){
                double f=i/n;
                var p=new Point(Left+f*WidthPx,Bottom-HeightPx*Shape.Weight(f));
                if(i==0)ctx.BeginFigure(p,false,false);else ctx.LineTo(p,true,false);
                fill.LineTo(p,false,false);
            }
            fill.LineTo(new(Right,Bottom),false,false);
        }
        var brush=new LinearGradientBrush(B("#FFBE7C").Color,B("#6AE8E8").Color,new Point(.5,Top),new Point(.5,Bottom)){MappingMode=BrushMappingMode.Absolute};
        var shadow=brush.Clone();shadow.Opacity=.125;
        d.DrawGeometry(shadow,null,area);d.DrawGeometry(null,new Pen(brush,2),graph);
        for(int i=0;i<Shape.Handles.Count;i++){
            var pt=Cell(Shape.Handles[i]);bool active=i==Index;
            d.Rect(active?"#727782":"#40474D",pt.X,Top,1,HeightPx);
            d.PushTransform(new RotateTransform(45,pt.X,pt.Y));
            double r=active?5.2:3.6;
            d.DrawRectangle(B(active?Ink:Accent),new Pen(B(active?"#F29E6C":Field),1),new Rect(pt.X-r,pt.Y-r,2*r,2*r));
            d.Pop();
        }
        if(CursorTime is >=0 and <=1)d.Rect(Hot,Left+WidthPx*CursorTime,0,1.6,Bottom+5);
        if(Dragging){
            var p=Cell(Current);double x=Clamp(p.X+12,Left,Max(Left,Right-102)),y=p.Y<40?p.Y+10:p.Y-32;
            d.Rect("#F0394045",x,y,100,22);
            d.Txt($"{Current.Tick*.1:0.#}%  ·  {Current.Value}%",x+6,y+11,11,Ink,false,Mono);
        }else if(Cue.Length>0&&WidthPx>380)d.Txt(Cue,Left+8,Top+14,11,Muted,false,max:WidthPx-16);
    }
}
