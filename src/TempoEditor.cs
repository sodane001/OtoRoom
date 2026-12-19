using static System.Math;
using static OtoRoom.ToolsUI;
namespace OtoRoom;

public partial class Studio
{
    internal TempoEditor MapEditor {get;private set;}=null!;
    void BuildTempoMap()
    {
        MapEditor=new(this);
        Workspace.AddTool("tempo","テンポマップ","\uE9D9",MapEditor,"roll");
        bpmBtn.MouseRightButtonUp+=(_,e)=>{Workspace.Activate("tempo");e.Handled=true;};
        meterButton.MouseRightButtonUp+=(_,e)=>{Workspace.Activate("tempo");e.Handled=true;};
        ModelChanged+=MapEditor.Refresh;
        PositionChanged+=MapEditor.Position;
    }
    // All edits run on a private clock first. A faster tempo can make a
    // fixed-duration recording occupy many more ticks than the previous map.
    internal bool ChangeTime(int tick,int? bpm,int? numerator,int? denominator,bool removeTempo=false,bool removeMeter=false)
    {
        if(Recorder?.Active==true){Status("録音終了後にテンポや拍子を変更できます。");return false;}
        if(loading!=null||rendering!=null||tick<0||tick>=Limit||bpm is <30 or >300||
            numerator.HasValue!=denominator.HasValue||numerator is {} n&&!ValidMeter(n,denominator!.Value))return false;
        var next=Song.TimingCopy();
        if(tick==0){
            if(removeMeter||removeTempo)return false;
            next.Bpm=bpm??next.Bpm;next.Numerator=numerator??next.Numerator;next.Denominator=denominator??next.Denominator;
        }else{
            var points=next.Changes.ToList();
            var p=points.FirstOrDefault(q=>q.Tick==tick)??new(tick);
            points.Remove(p);
            p=p with{Bpm=removeTempo?null:bpm??p.Bpm,Numerator=removeMeter?null:numerator??p.Numerator,
                Denominator=removeMeter?null:denominator??p.Denominator};
            if(p.Numerator!=null||p.Bpm!=null)points.Add(p);
            if(points.Count>TempoClock.MaxChanges){Status("テンポマップの登録上限です。");return false;}
            next.TempoMap=points.OrderBy(q=>q.Tick).ToArray();
        }
        return CommitTiming(next,tick);
    }
    bool CommitTiming(Song next,int tick)
    {
        int pos=PositionTick;
        if(next.Bpm==Song.Bpm&&next.Numerator==Song.Numerator&&next.Denominator==Song.Denominator&&
            next.Changes.SequenceEqual(Song.Changes)){Status("この位置は同じ設定です。");return false;}
        next.Tracks=Song.Tracks;next.Markers=Song.Markers;
        if(next.RequiredBars>MaxBars){
            Status("この変更では曲が 512 小節を超えます。音声素材や末尾の位置を確認してください。");return false;
        }
        Edit(()=>{
            Song.Bpm=next.Bpm;Song.Numerator=next.Numerator;Song.Denominator=next.Denominator;Song.TempoMap=next.TempoMap;
        });
        if(!Audio.Playing)Seek(Min(pos,Song.Duration));
        else{Timeline.Follow(PositionTick);Roll.Follow(PositionTick);}
        Status($"テンポマップ　｜　{Song.Position(tick)}　　{Song.TempoAt(tick)} BPM　　{Song.MeasureAt(tick).Signature} 拍子");
        return true;
    }
}

internal sealed class TempoEditor:DockPanel
{
    readonly Studio s;
    readonly TextBlock now=Label("",11.5,Muted,false,Mono);
    readonly StackPanel entries=new();
    readonly ScrollViewer list;
    readonly Button meter,addMeter;
    readonly CheckBox precise;
    readonly TempoGraph graph;
    internal readonly ValueBox MeasureNumber,Bpm;
    int lastTick=-1,first;
    int num,den;
    bool refresh;
    TempoClock? shown;
    int At=>precise.IsChecked==true?Min(s.PositionTick,s.Song.Limit-1):s.Song.Clock.BarStart(MeasureNumber.Value-1);
    internal TempoEditor(Studio owner)
    {
        s=owner;Background=B(Bg);
        var title=this.Put(new DockPanel{Height=28,Background=B(Header)},Dock.Top);
        title.Put(Label("変更位置",12,Accent,true),margin:9);
        title.Put(Btn("徐々に変更…",()=>s.RampDialog(At),"区間を指定して、だんだん速くする・ゆっくりにする",103,23,"#32504D"),Dock.Right,3);
        title.Put(now,margin:8);
        var row=Toolbar(this);
        row.Put(Label("小節",12,Muted),margin:4);
        MeasureNumber=row.Put(new ValueBox(1,MaxBars,1,61,"変更する小節の番号"),margin:2);
        MeasureNumber.Edited+=value=>{
            if(refresh)return;
            precise!.IsChecked=false;
            int start=s.Song.Clock.BarStart(value-1);
            if(start<=s.Song.Duration)s.Seek(start);
            Select(start);
        };
        precise=row.Put(Check("赤線の位置",false,_=>Follow(true),"オンにすると拍の途中にも BPM を置けます。拍子は小節の先頭で変わります。"),margin:5);
        row.Put(Divider());
        row.Put(Label("BPM",11,Muted,true),margin:4);
        Bpm=row.Put(new ValueBox(30,300,112,64,"30 ～ 300　Shift と上下キーで 10 ずつ変更"),margin:1);
        row.Put(Primary("BPM を設定",()=>Apply(false),88),margin:3);
        row.Put(Divider());
        meter=row.Put(Picker(72,MeterList,"分子 1〜16、分母 2・4・8・16"),margin:1);
        addMeter=row.Put(Btn("拍子を設定",()=>Apply(true),"選んだ小節の先頭に拍子を設定",86,26,Edge),margin:3);
        row.Put(Btn("両方を設定",()=>ApplyBoth(),"小節の先頭に BPM と拍子をまとめて設定",88,26,Edge),margin:2);
        var help=this.Put(Note("上下ドラッグで BPM を調整　・　ダブルクリックで追加　・　Shift ＋ ドラッグで徐々に変更"),Dock.Bottom);
        graph=this.Put(new TempoGraph(s){Height=119,Margin=new(6,0,6,4)},Dock.Top);
        var labels=this.Put(new DockPanel{Height=23,Background=B(Field)},Dock.Top);
        labels.Put(Label("位置",11,Muted),margin:10).Width=98;
        labels.Put(Label("時間",11,Muted)).Width=95;
        labels.Put(Label("テンポ",11,Muted)).Width=87;
        labels.Put(Label("拍子",11,Muted));
        list=this.Put(Scroll(entries));
        SizeChanged+=(_,_)=>{
            graph.Height=Clamp(ActualHeight*.37,54,178);
            graph.Visibility=ActualHeight<205?Visibility.Collapsed:Visibility.Visible;
            help.Visibility=ActualHeight<265?Visibility.Collapsed:Visibility.Visible;
            labels.Visibility=ActualHeight<151?Visibility.Collapsed:Visibility.Visible;
        };
        IsVisibleChanged+=(_,_)=>{if(IsVisible){shown=null;Refresh();}};
    }
    void Apply(bool signature)
    {
        if(!MeasureNumber.Accept()||!Bpm.Accept())return;
        int tick=At;
        if(signature)s.ChangeTime(s.Song.MeasureAt(tick).Start,null,num,den);
        else s.ChangeTime(tick,Bpm.Value,null,null);
    }
    void ApplyBoth()
    {
        if(!MeasureNumber.Accept()||!Bpm.Accept())return;
        s.ChangeTime(s.Song.MeasureAt(At).Start,Bpm.Value,num,den);
    }
    ContextMenu MeterList()
    {
        void Set((int N,int D) value){num=value.N;den=value.D;Name(meter,$"{num}/{den}");}
        var menu=ToolsUI.List<(int N,int D)>(Meters,v=>$"{v.N} / {v.D}",(num,den),Set);
        var any=new MenuItem{Header="その他の拍子"};
        foreach(int d in new[]{2,4,8,16}){
            var group=new MenuItem{Header=$"分母 {d}"};
            for(int i=1;i<=16;i++){
                int n=i;
                var option=new MenuItem{Header=$"{n}/{d}",IsChecked=num==n&&den==d};
                option.Click+=(_,_)=>Set((n,d));group.Items.Add(option);
            }
            any.Items.Add(group);
        }
        menu.Items.Add(new Separator());menu.Items.Add(any);return menu;
    }
    void Select(int tick)
    {
        refresh=true;
        var m=s.Song.MeasureAt(tick);
        MeasureNumber.Value=Min(MaxBars,m.Index+1);MeasureNumber.IsEnabled=precise.IsChecked!=true;
        Bpm.Value=s.Song.TempoAt(precise.IsChecked==true?tick:m.Start);num=m.Numerator;den=m.Denominator;Name(meter,m.Signature);
        addMeter.ToolTip=$"{m.Index+1} 小節目の先頭に拍子を設定";
        refresh=false;
    }
    void Follow(bool force)
    {
        int target=Min(s.PositionTick,s.Song.Limit-1);
        if(force||!s.Audio.Playing&&!IsKeyboardFocusWithin)Select(target);
    }
    void Jump(int at)
    {
        precise.IsChecked=s.Song.MeasureAt(at).Start!=at;s.Seek(at);Select(at);
    }
    internal void Refresh()
    {
        if(!IsVisible||ReferenceEquals(s.Song.Clock,shown))return;
        shown=s.Song.Clock;first=0;
        int index=0;foreach(var e in s.Song.Changes)if(e.Tick<=s.PositionTick)index++;
        first=index/80*80;
        Rebuild();Follow(true);Position(s.PositionTick);
    }
    void Rebuild()
    {
        entries.Children.Clear();
        var song=s.Song;
        if(first>0)entries.Put(Btn("↑  前の変更点",()=>{first-=80;Rebuild();},null,double.NaN,23,Field));
        foreach(var change in song.Changes.Prepend(new(0,song.Bpm,song.Numerator,song.Denominator)).Skip(first).Take(80)){
            int at=change.Tick;
            var line=entries.Put(new DockPanel{Height=30});
            if(at>0){
                line.Put(UI.Icon("\uE74D",()=>s.ChangeTime(at,null,null,null,true,true),"この変更点を削除",31,12,Muted),Dock.Right,2);
                if(change.Bpm!=null&&change.Numerator!=null){
                    var more=line.Put(UI.Drop("⋯",()=>MenuOf(("BPM だけ削除","",()=>s.ChangeTime(at,null,null,null,true)),
                        ("拍子だけ削除","",()=>s.ChangeTime(at,null,null,null,false,true))),"一部だけ削除"),Dock.Right);
                    more.Width=26;more.Padding=new(0);
                }
            }
            var body=new DockPanel();
            body.Put(Label(song.Position(at),12,Ink,true,Mono),margin:8).Width=102;
            body.Put(Label(song.TimeAt(at),11.5,Muted,false,Mono)).Width=95;
            body.Put(Label(change.Bpm is {} bpm?$"{bpm} BPM":"—",12,change.Bpm==null?Muted:Accent,true)).Width=87;
            body.Put(Label(change.Numerator!=null?song.MeasureAt(at).Signature:"—",12,"#FFCC83",true));
            var jump=line.Put(Btn(body,()=>Jump(at),"この位置に再生カーソルを移動",double.NaN,29,at==0?"#303639":Bg));
            jump.HorizontalContentAlignment=HorizontalAlignment.Stretch;jump.Padding=new(1);
        }
        if(song.Changes.Count+1>first+80)entries.Put(Btn("↓  次の変更点",()=>{first+=80;Rebuild();},null,double.NaN,23,Field));
        if(song.Changes.Count==0)entries.Put(Note("変更する小節を入力し、BPM または拍子を設定してください。例　9 小節目から 128 BPM、3/4 拍子に変更。"));
        list.ScrollToTop();
    }
    internal void Position(int tick)
    {
        if(!IsVisible)return;
        var song=s.Song;var measure=song.MeasureAt(tick);
        now.Text=$"{song.Position(tick)}　 {song.TempoAt(tick)} BPM　 {measure.Signature}";
        if(!s.Audio.Playing&&tick!=lastTick&&!Bpm.IsKeyboardFocusWithin&&!MeasureNumber.IsKeyboardFocusWithin)Select(Min(tick,song.Limit-1));
        lastTick=tick;graph.InvalidateVisual();
    }
}

internal sealed class TempoGraph:FrameworkElement
{
    readonly Studio s;
    const double Left=34,Top=17;
    int dragging=-1,draft,begin=-1,finish;
    int low,high;
    double Right=>Max(Left+1,ActualWidth-9);
    double HeightPx=>Max(1,ActualHeight-Top-9);
    double X(int tick)=>Left+tick*(Right-Left)/s.Song.Duration;
    double Y(int bpm)=>Top+(high-bpm)*HeightPx/(high-low);
    int Tick(double x)=>Clamp((int)Round((x-Left)*s.Song.Duration/(Right-Left)),0,s.Song.Duration);
    int Tempo(double y)=>Clamp((int)Round(high-(y-Top)*(high-low)/HeightPx),30,300);
    internal TempoGraph(Studio studio)
    {
        s=studio;ClipToBounds=true;Cursor=Cursors.Cross;Focusable=true;
        ToolTip="Shift ＋ ドラッグでテンポを変える区間を選択します。Alt を押すとグリッドに合わせずに指定できます。";
    }
    int PointAt(double x)
    {
        int tick=Tick(x);
        if(!Keyboard.Modifiers.HasFlag(ModifierKeys.Alt))tick=s.Song.GridAt(tick,s.GridTicks);
        return Clamp(tick,0,Min(s.Song.Duration,s.Song.Limit-1));
    }
    protected override void OnRender(DrawingContext d)
    {
        var song=s.Song;
        if(dragging<0){
            low=Max(30,Min(90,song.Bpm-15));high=Min(300,Max(150,song.Bpm+20));
            foreach(var p in song.Changes)if(p.Bpm is {} bpm){low=Max(30,Min(low,bpm-15));high=Min(300,Max(high,bpm+20));}
        }
        d.Rect(Field,0,0,ActualWidth,ActualHeight);
        int interval=Max(1,(int)Ceiling(song.Bars*34.0/(Right-Left)));
        for(int bar=0;bar<song.Bars;bar+=interval){
            double x=X(song.Clock.BarStart(bar));
            d.Txt((bar+1).ToString(),x+3,8,10,Muted,false,Mono);
            d.Rect("#333638",x,Top,1,HeightPx);
        }
        foreach(int bpm in new[]{low,(high+low)/2,high}){
            d.Txt(bpm.ToString(),4,Y(bpm),10.5,Muted,false,Mono);
            d.Rect(Edge,Left,Y(bpm),Right-Left,.7);
        }
        double at=Left,y=Y(dragging==0?draft:song.Bpm),lastDot=-10;
        var pen=new Pen(B(Accent),1.8);
        void Segment(double next){
            d.Rect("#273E41",at,y,Max(0,next-at),Top+HeightPx-y);
            ToolsUI.Line(d,pen,at,y,next,y);
            if(at-lastDot>=7||next-at>=6){d.DrawEllipse(B(Accent),null,new(at,y),3.5,3.5);lastDot=at;}
        }
        double after=-1;
        foreach(var change in song.Changes){
            double x=X(change.Tick);
            if(change.Bpm is {} tempo){
                Segment(x);
                double next=Y(change.Tick==dragging?draft:tempo);
                ToolsUI.Line(d,pen,x,y,x,next);at=x;y=next;
            }
            if(change.Numerator!=null){
                d.Rect("#FFCA79",x,Top,1,HeightPx);
                if(x>after){
                    d.Rect("#423727",x,0,34,16);d.Txt($"{change.Numerator}/{change.Denominator}",x+3,8,10,"#FFCA79",true);after=x+36;
                }
            }
        }
        Segment(Right);
        d.Rect(Hot,X(s.PositionTick),0,1.4,ActualHeight);
        if(begin>=0){
            int a=Min(begin,finish),b=Max(begin,finish);
            d.Rect("#3350D6C0",X(a),Top,X(b)-X(a),HeightPx);
            d.Rect(Accent,X(a),Top,1,HeightPx);d.Rect(Accent,X(b),Top,1,HeightPx);
            var message=$"{song.Position(a)} → {song.Position(b)}";
            double x=Clamp((X(a)+X(b))*.5-119,Left,Max(Left,Right-238));
            d.Rect("#EC243835",x,Top+3,238,21);
            d.Txt(message,x+7,Top+13,11,Ink,true,Mono);
        }
        if(dragging>=0){
            double x=Clamp(X(dragging)+6,0,Max(0,Right-70));
            double cy=Clamp(Y(draft),11,Max(11,ActualHeight-11));
            d.Rect("#163931",x,cy-10,66,20);d.Txt(draft+" BPM",x+5,cy,12,Accent,true);
        }
    }
    int Hit(Point p)
    {
        var song=s.Song;
        int tick=Abs(p.X-Left)<8&&Abs(p.Y-Y(song.Bpm))<10?0:-1;
        double Dist(int t,int b)=>Pow((X(t)-p.X)/7,2)+Pow((Y(b)-p.Y)/10,2);
        double nearest=tick==0?Dist(0,song.Bpm):1.3;
        foreach(var e in song.Changes)if(e.Bpm is {} bpm&&Abs(X(e.Tick)-p.X)<7&&Abs(Y(bpm)-p.Y)<10){
            double distance=Dist(e.Tick,bpm);
            if(distance<nearest){nearest=distance;tick=e.Tick;}
        }
        return tick;
    }
    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        var p=e.GetPosition(this);int at=Hit(p);
        if(e.ChangedButton==MouseButton.Right){
            if(at>0)s.ChangeTime(at,null,null,null,true);e.Handled=true;return;
        }
        if(e.ChangedButton!=MouseButton.Left)return;
        Focus();
        if(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)){
            begin=finish=PointAt(p.X);CaptureMouse();InvalidateVisual();
        }else if(at>=0){dragging=at;draft=s.Song.TempoAt(at);CaptureMouse();}
        else{
            int tick=Tick(p.X);
            if(!Keyboard.Modifiers.HasFlag(ModifierKeys.Alt))tick=s.Song.GridAt(tick,s.GridTicks);
            if(e.ClickCount>=2&&tick<s.Song.Duration)s.ChangeTime(tick,Tempo(p.Y),null,null);
            s.Seek(tick);
        }
        e.Handled=true;
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        var p=e.GetPosition(this);
        if(begin>=0){finish=PointAt(p.X);InvalidateVisual();}
        else if(dragging>=0){draft=Tempo(p.Y);InvalidateVisual();}
        else Cursor=Hit(p)>=0?Cursors.SizeNS:Cursors.Cross;
    }
    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        if(e.ChangedButton!=MouseButton.Left)return;
        if(begin>=0){
            int a=Min(begin,finish),b=Max(begin,finish);begin=-1;
            ReleaseMouseCapture();InvalidateVisual();e.Handled=true;
            if(b>a)s.RampDialog(a,b);
            return;
        }
        if(dragging<0)return;
        int at=dragging;dragging=-1;ReleaseMouseCapture();
        s.ChangeTime(at,draft,null,null);s.Seek(at);InvalidateVisual();e.Handled=true;
    }
    protected override void OnKeyDown(KeyEventArgs e){
        if(e.Key==Key.Escape&&IsMouseCaptured){ReleaseMouseCapture();e.Handled=true;}
    }
    protected override void OnLostMouseCapture(MouseEventArgs e){begin=dragging=-1;InvalidateVisual();}
}
