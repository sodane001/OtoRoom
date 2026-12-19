using static System.Math;
namespace OtoRoom;

// Pinned drum labels and pulse ruler share the coordinate space of the grid.
// A gesture is one edit even when several cells are crossed between events.
internal sealed class BeatSurface(BeatEditor editor,ScrollViewer viewport):FrameworkElement
{
    const int Left=145,Head=25,RowHeight=25,MinCell=23;
    static readonly int[] rows=BeatSequence.Rows;
    BeatSequence Grid=>editor.Pattern;
    double CellWidth=>Max(MinCell,(ActualWidth-Left)/Grid.Columns);
    internal int PlayingTick=-1;
    int hot=-1,hover=-1,lastColumn=-1,lastRow=-1,paint;
    bool changed;
    internal void Fit()
    {
        MinWidth=Left+MinCell*Grid.Columns;
        Height=Head+RowHeight*rows.Length;
        InvalidateVisual();
    }
    internal Point Cell(int key,int column)=>new(Left+(column+.5)*CellWidth,Head+(Array.IndexOf(rows,key)+.5)*RowHeight);
    (int Row,int Column) Hit(Point p)
    {
        var x=viewport.HorizontalOffset;var y=viewport.VerticalOffset;
        if(p.X<x||p.Y<y+Head||p.Y>=Height||p.X>=Left+Grid.Columns*CellWidth)return(-1,-1);
        return ((int)((p.Y-Head)/RowHeight),p.X<x+Left?-1:(int)((p.X-Left)/CellWidth));
    }
    internal static string ColorFor(int key)=>key switch{
        35 or 36=>"#FF937F",37 or 38 or 39 or 40=>"#FFCA76",42 or 44 or 46=>Accent,
        41 or 43 or 45 or 47 or 48 or 50=>"#88C8FF",49 or 51 or 52 or 53 or 55 or 57 or 59=>"#D2ADF6",
        _=>"#ADC887"
    };
    protected override void OnRender(DrawingContext d)
    {
        double x=viewport.HorizontalOffset,y=viewport.VerticalOffset,cw=CellWidth;
        double width=viewport.ViewportWidth,height=viewport.ViewportHeight;
        int left=Max(0,(int)(x/cw)),right=Min(Grid.Columns,(int)Ceiling((x+width-Left)/cw));
        int first=Max(0,(int)(y/RowHeight)),last=Min(rows.Length,(int)Ceiling((y+height-Head)/RowHeight));
        d.Rect("#17191B",0,0,ActualWidth,Height);
        int playing=-1;
        if(PlayingTick>=0){
            playing=Min(Grid.Columns-1,PlayingTick/Grid.Step);
            if(Grid.At(playing)>PlayingTick)playing--;
        }
        for(int r=first;r<last;r++){
            var color=ColorFor(rows[r]);
            double top=Head+r*RowHeight;
            if(r==hot)d.Rect("#2E353B",x,top,width,RowHeight-1);
            for(int c=left;c<right;c++){
                double pos=Left+c*cw;
                int velocity=Grid.Velocity(rows[r],c);
                bool over=r==hot&&hover==c;
                int group=c*Grid.Step/Grid.Pulse;
                string fill=over?"#555E62":((group&1)==1?"#2B2E33":"#35383D");
                if(c==playing)fill="#49575B";
                d.Rect(fill,pos+1,top+1,cw-2,RowHeight-2);
                if(velocity==0)continue;
                string opacity=velocity>=111?"FF":velocity>=87?"D9":velocity>=62?"AF":"8C";
                d.Rect(Alpha(color,opacity),pos+1,top+1,cw-2,RowHeight-2);
                double extent=(cw-10)*velocity/127.0;
                d.Rect("#710E1F25",pos+5,top+RowHeight-6,cw-10,2);
                d.Rect("#EDFFFFFF",pos+5,top+RowHeight-6,extent,2);
                if(velocity>=111)d.Rect(Dark,pos+5,top+5,Min(9,cw-10),3);
                if(over&&cw>=33)d.Txt(velocity.ToString(),pos+cw-28,top+10,11,Dark,true);
            }
        }
        d.Rect("#202226",x,y,width,Head);
        for(int c=left;c<right;c++){
            double pos=Left+c*cw;int t=c*Grid.Step;
            bool pulse=t%Grid.Pulse==0;
            if(pulse)d.Rect("#595E63",pos-.5,y,1,height);
            bool current=c==playing;
            if(current){
                d.Rect("#28FFF4C8",pos+1,y+Head,cw-2,height-Head);
                d.Rect(Accent,pos+1,y+2,cw-2,Head-4);
            }
            if(pulse||cw>=30||current){
                string text=pulse?(t/Grid.Pulse+1).ToString():
                    cw>=35&&Grid.Pulse%Grid.Step==0?$"{t/Grid.Pulse+1}.{(t%Grid.Pulse)/Grid.Step+1}":"∙";
                d.Txt(text,pos+5,y+Head*.5,pulse?12:10,
                    current?Dark:pulse?Ink:"#9FA5AE",pulse,max:cw-6);
            }
        }
        for(int r=first;r<last;r++){
            double top=Head+r*RowHeight;
            d.Rect(r==hot?"#444A50":"#282A2D",x,top,Left,RowHeight-1);
            d.Rect(ColorFor(rows[r]),x+1,top+1,3,RowHeight-3);
            d.Txt("\uE767",x+10,top+12,11,r==hot?Ink:Muted,false,Icons);
            d.Txt(KeyName(rows[r],true),x+28,top+12,12,r==hot?Ink:"#DADEE2",max:Left-32);
        }
        d.Rect("#26292E",x,y,Left,Head);
        d.Txt("楽器",x+10,y+12.5,12,Ink,true);
        d.Txt("クリックで試聴",x+57,y+12.5,10.5,Muted);
        d.Rect(Edge,x+Left-1,y,1,height);
    }
    bool Apply(int row,int col)
    {
        int key=rows[row];
        if(Grid.Velocity(key,col)==paint)return false;
        if(!changed){editor.Remember();changed=true;}
        Grid.Set(key,col,paint);
        return true;
    }
    internal bool Begin(Point p,MouseButton button,ModifierKeys keys)
    {
        Finish();
        if(button is not (MouseButton.Left or MouseButton.Right))return false;
        var (row,col)=Hit(p);if(row<0)return false;
        int key=rows[row];
        if(col<0){if(button==MouseButton.Left)editor.Hear(key,editor.Strength);return false;}
        int velocity=Grid.Velocity(key,col);
        paint=button==MouseButton.Right?0:keys.HasFlag(ModifierKeys.Shift)?122:
            keys.HasFlag(ModifierKeys.Control)?46:velocity==0?editor.Strength:0;
        lastColumn=col;lastRow=row;
        if(Apply(row,col)){
            if(paint!=0)editor.Hear(key,paint);
            editor.Changed(true);
        }
        return true;
    }
    internal void Drag(Point p)
    {
        var (row,col)=Hit(p);
        if(lastColumn<0||col<0||row<0||row==lastRow&&col==lastColumn)return;
        int n=Max(Abs(col-lastColumn),Abs(row-lastRow));bool any=false;
        for(int i=1;i<=n;i++){
            double offset=i/(double)n;
            any|=Apply(lastRow+(int)Round(offset*(row-lastRow)),lastColumn+(int)Round(offset*(col-lastColumn)));
        }
        if(any){
            if(paint>0&&row!=lastRow)editor.Hear(rows[row],paint);
            editor.Changed(true);
        }
        lastRow=row;lastColumn=col;
    }
    internal void Finish(){lastColumn=lastRow=-1;changed=false;}
    internal bool Adjust(Point p,int delta)
    {
        var (row,col)=Hit(p);
        if(col<0||row<0)return false;
        int key=rows[row],velocity=Grid.Velocity(key,col);
        if(velocity<=0)return false;
        int next=Clamp(velocity+delta,1,127);
        if(next!=velocity){
            editor.Edit(()=>Grid.Set(key,col,next));editor.Hear(key,next);
        }
        Hover(p);return true;
    }
    void Hover(Point p)
    {
        (hot,hover)=Hit(p);InvalidateVisual();
        Cursor=hot<0?Cursors.Arrow:hover<0?Cursors.Hand:Cursors.Cross;
        if(hot<0){ToolTip=null;return;}
        int key=rows[hot],v=Grid.Velocity(key,hover);
        ToolTip=KeyName(key,true)+(hover<0?" を試聴":$"　ステップ {hover+1}　｜　"+(v>0?$"強さ {v}　Ctrl＋ホイールで変更":"Shift で強く、Ctrl で弱く入力"));
    }
    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        base.OnMouseDown(e);var p=e.GetPosition(this);
        if(Begin(p,e.ChangedButton,Keyboard.Modifiers))CaptureMouse();
        Hover(p);e.Handled=true;
    }
    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        base.OnMouseUp(e);if(!IsMouseCaptured)return;
        Finish();ReleaseMouseCapture();e.Handled=true;
    }
    protected override void OnLostMouseCapture(MouseEventArgs e){Finish();base.OnLostMouseCapture(e);}
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);var p=e.GetPosition(this);
        if(IsMouseCaptured)Drag(p);
        if(Hit(p)!=(hot,hover))Hover(p);
    }
    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);hot=hover=-1;InvalidateVisual();
    }
    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        if(Keyboard.Modifiers.HasFlag(ModifierKeys.Control)){
            Adjust(e.GetPosition(this),Sign(e.Delta)*5);e.Handled=true;
        }else if(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)){
            viewport.ScrollToHorizontalOffset(viewport.HorizontalOffset-Sign(e.Delta)*CellWidth*3);
            e.Handled=true;
        }else base.OnMouseWheel(e);
    }
}
