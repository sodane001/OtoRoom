using System.Diagnostics;
using static OtoRoom.PerformanceTools;
namespace OtoRoom;

public sealed class FallingView:FrameworkElement
{
    readonly Studio s;
    readonly Song? snapshot;
    readonly Preferences? options;
    readonly Track? focus;
    readonly MusicItem? target;
    Song Project=>snapshot??s.Song;
    Track Current=>focus??s.Current;
    MusicItem Active=>target??s.Item;
    Preferences P=>options??s.Prefs;
    public bool Single {get=>single;set{single=value;Refresh();}}
    sealed record Part(Track Layer,MusicItem Item){
        public string Name=>Layer.Name==Item.Instrument?Layer.Name:Layer.Name+" / "+Item.Instrument;
        public string StageTint=>Item.Tint(Layer);
        public bool ViewLight=>Item.ViewLight??Layer.ViewLight;
        public bool Drums=>Item.Drums;
        public List<Note> Notes=>Item.Notes;
        public bool Plays(Note note)=>!Item.Vocal||VocalHarmony.Melody(note);
    }
    public readonly StackPanel Toolbar=Row();
    readonly Button track,lights,range,span,scope;
    bool single,sameSound;
    int first,last,clockTick;
    long stamp;
    double playTick;
    FilmLyrics? lyricStyle;
    FilmScript? subtitles;
    internal void SetCaptions(FilmLyrics? style,FilmScript? script){
        lyricStyle=style;subtitles=script;InvalidateVisual();
    }
    readonly List<Part> visible=[];
    readonly List<(int pitch,Part t,double since,int velocity)> hits=[];
    readonly List<(Rect rect,Part track)> legend=[];
    readonly List<(Rect rect,Note n,Part track)> bars=[];
    readonly (double Left,double Width)[] keys=new (double,double)[128];
    readonly Part?[] held=new Part?[128];
    readonly Dictionary<(string,string),Brush> gradients=[];
    readonly Dictionary<string,Brush> halos=[];
    readonly Dictionary<(Brush,byte),Brush> lightsAt=[];
    static readonly int[] lengths=[2,4,6,8,12,16,24];
    static readonly string[] ranges=["自動","88 鍵","全音域"];
    static readonly string[] names=["ミント","藤","空","オレンジ","ローズ","若葉","コーラル","紫","水色","ライム","赤","ピンク","シアン","黄緑","黄","白"];
    public FallingView(Studio studio,Song? copy=null,Preferences? prefs=null,int? filmTrack=null,int? exportSelection=null)
    {
        s=studio;snapshot=copy;options=prefs;
        ClipToBounds=true;SnapsToDevicePixels=false;
        if(copy!=null){
            // Film workers draw an immutable snapshot. They must not read
            // the main window or create the interactive toolbar on their STA.
            int selected=exportSelection??s.Index;
            focus=copy.Tracks[filmTrack??Math.Min(selected,copy.Tracks.Count-1)];
            target=focus.Item;single=filmTrack!=null;
            track=lights=range=span=scope=null!;
            IsHitTestVisible=false;
            Refresh();return;
        }
        Toolbar.Put(Btn(Pair("\uE714","MP4",Accent,12),s.ExportMovie,"ピアノロールビューを音声付きで書き出す"));
        track=Toolbar.Put(UI.Drop("",s.PerformanceTrackMenu,"色や光を変更する楽器"));
        Toolbar.Put(UI.Drop("色  ▾",Palette,"楽器ごとの色と発光を設定"));
        lights=Toolbar.Put(Btn(Label("発光"),()=>Change(()=>P.Glow=!P.Glow),"鍵盤の光と粒子を切り替え"));
        Toolbar.Put(UI.Drop("演出  ▾",StyleMenu,"明るさ・鍵盤の点灯・音名表示"));
        Toolbar.Put(Divider());
        scope=Toolbar.Put(Btn("",()=>{single=!single;Refresh();},"表示を全トラックまたは選択中のトラックに切り替え"));
        range=Toolbar.Put(UI.Drop("",()=>Choices(ranges,P.ViewRange,i=>Change(()=>P.ViewRange=i)),"鍵盤の表示範囲"));
        span=Toolbar.Put(UI.Drop("",()=>Choices(lengths.Select(n=>$"{n} 拍先まで").ToArray(),Array.IndexOf(lengths,P.ViewBeats),i=>Change(()=>P.ViewBeats=lengths[i])),"表示する長さ（短いほど速く降ります）"));
        IsVisibleChanged+=(_,_)=>{
            CompositionTarget.Rendering-=Frame;
            if(IsVisible){Sync(s.PositionTick,true);CompositionTarget.Rendering+=Frame;}
        };
        Unloaded+=(_,_)=>CompositionTarget.Rendering-=Frame;
        Loaded+=(_,_)=>{CompositionTarget.Rendering-=Frame;if(IsVisible)CompositionTarget.Rendering+=Frame;};
    }
    void Change(Action set){set();s.SavePreferences();Refresh();}
    public void StageStyle(int? color,bool? light,bool same)
    {
        var current=s.Item;
        s.Edit(()=>{
            foreach(var layer in s.Song.Tracks)
            foreach(var t in layer.Items)
            {
                if(t.Instrument!=current.Instrument||!same&&layer!=s.Current)continue;
                if(color is int c&&c>=-1&&c<StageColors.Length)t.ViewColor=c;
                if(light is bool on)t.ViewLight=on;
            }
        });
    }
    ContextMenu Palette()
    {
        var t=s.Item;bool lit=t.ViewLight??s.Current.ViewLight;
        var m=MenuOf(("トラック本来の色",t.ViewColor<0?"✓":"",()=>StageStyle(-1,null,sameSound)),
            ("この楽器を光らせる",lit?"✓":"",()=>StageStyle(null,!lit,sameSound)),
            ("同じ音源にも適用",sameSound?"✓":"",()=>sameSound=!sameSound),("-","",null));
        var colors=new UniformGrid{Columns=4,Rows=4,Margin=new(0,5,0,5)};
        for(int i=0;i<StageColors.Length;i++)
        {
            int id=i;
            var b=colors.Put(Btn(Label(id==t.ViewColor?"✓":"",17,Dark,true),()=>{m.IsOpen=false;StageStyle(id,null,sameSound);},names[i],44,29,StageColors[i]));
            b.Margin=new(2);
        }
        m.Items.Add(new MenuItem{Header=colors,StaysOpenOnClick=true});
        return m;
    }
    ContextMenu StyleMenu()
    {
        var m=MenuOf(("鍵盤を点灯",P.LightKeys?"✓":"",()=>Change(()=>P.LightKeys=!P.LightKeys)),
            ("ノートに音名を表示",P.ShowNames?"✓":"",()=>Change(()=>P.ShowNames=!P.ShowNames)),("-","",null));
        foreach(int level in new[]{25,50,75,100})
        {
            var item=new MenuItem{Header="光の強さ　"+level+"%",InputGestureText=P.Glow&&P.ViewBrightness==level?"✓":""};
            item.Click+=(_,_)=>Change(()=>{P.ViewBrightness=level;P.Glow=true;});m.Items.Add(item);
        }
        return m;
    }
    public void Refresh()
    {
        if(snapshot==null){
            lyricStyle=Project.Visuals?.Lyrics;
            subtitles=lyricStyle==null?null:new FilmScript(Project,lyricStyle,single?s.Index:null);
            TrackLabel(track,s,true);Mark(lights,P.Glow);
            range.Content=ranges[P.ViewRange]+"  ▾";span.Content=P.ViewBeats+" 拍  ▾";
            scope.Content=single?"選択のみ":"全トラック";Mark(scope,single);
        }
        visible.Clear();
        bool solo=Project.Tracks.Any(t=>t.Solo);
        foreach(var t in Project.Tracks)
            if(!t.Mute&&t.Volume!=0&&(!solo||t.Solo)&&(!single||t==Current))
                foreach(var m in t.Items.Where(m=>m.Notes.Count>0&&!m.Mute&&m.Audible&&(!m.Vocal||m.Notes.Any(VocalHarmony.Melody))))visible.Add(new(t,m));
        if(P.ViewRange==1){first=21;last=108;}
        else if(P.ViewRange==2){first=0;last=127;}
        else
        {
            int lo=54,hi=77;
            foreach(var t in visible)foreach(var n in t.Notes)if(t.Plays(n)){lo=Math.Min(lo,n.Pitch);hi=Math.Max(hi,n.Pitch);}
            first=Math.Max(0,(lo-3)/12*12);last=Math.Min(127,(hi+3)/12*12+11);
        }
        Sync(snapshot==null?s.PositionTick:0,true);
    }
    public void DrawFrame(double time){playTick=time;InvalidateVisual();}
    public void Sync(int tick,bool force=false)
    {
        if(force||!s.Audio.Playing||tick>=Project.Duration){clockTick=tick;playTick=tick;stamp=Stopwatch.GetTimestamp();}
        else if(IsVisible)Advance(tick);
        InvalidateVisual();
    }
    void Frame(object? sender,EventArgs e)
    {
        if(!s.Audio.Playing)return;
        Advance(s.PositionTick);InvalidateVisual();
    }
    void Advance(int tick)
    {
        if(tick>=s.Song.Duration){playTick=s.Song.Duration;return;}
        if(clockTick!=tick){clockTick=tick;stamp=Stopwatch.GetTimestamp();}
        // Interpolate between audio buffers. The output queue is about two buffers ahead.
        double speed=Beat*s.Song.TempoAt(tick)/60.0;
        double next=s.Song.Clock.Tick(s.Song.Clock.Sample(tick)+Synth.Rate*(Math.Min(.035,Stopwatch.GetElapsedTime(stamp).TotalSeconds)-.052));
        if(next<playTick-speed*.13||next>playTick)playTick=Math.Clamp(next,0,s.Song.Duration);
    }
    static bool Black(int n)=>n%12 is 1 or 3 or 6 or 8 or 10;
    Brush Gradient(string top,string bottom)
    {
        if(!gradients.TryGetValue((top,bottom),out var brush))
        {
            brush=new LinearGradientBrush(B(top).Color,B(bottom).Color,90);brush.Freeze();gradients[(top,bottom)]=brush;
        }
        return brush;
    }
    Brush Halo(string color)
    {
        if(!halos.TryGetValue(color,out var brush))
        {
            var b=new RadialGradientBrush();
            b.GradientStops.Add(new(B("#FFFFFF").Color,0));
            b.GradientStops.Add(new(B(color).Color,.16));
            b.GradientStops.Add(new(B(Alpha(color,"52")).Color,.51));
            b.GradientStops.Add(new(B(Alpha(color,"00")).Color,1));
            b.Freeze();halos[color]=brush=b;
        }
        return brush;
    }
    Brush Light(Brush ink,byte strength)
    {
        if(strength==255)return ink;
        if(lightsAt.TryGetValue((ink,strength),out var found))return found;
        if(lightsAt.Count>1024)lightsAt.Clear();
        var brush=ink.Clone();brush.Opacity*=strength/255d;brush.Freeze();
        return lightsAt[(ink,strength)]=brush;
    }
    public Rect? NoteBounds(Note note)
    {
        foreach(var item in bars)if(item.n==note)return item.rect;
        return null;
    }
    public int VisibleNotes=>bars.Count;
    public int ActiveNotes=>hits.Count;
    protected override void OnRender(DrawingContext d)
    {
        double w=ActualWidth,h=ActualHeight;
        using var colors=AppTheme.Artwork();
        bars.Clear();legend.Clear();hits.Clear();Array.Clear(held);
        d.Rect("#10141C",0,0,w,h);
        if(w<50||h<42)return;
        double head=h>135?25:0;
        int white=Enumerable.Range(first,last-first+1).Count(n=>!Black(n));
        double size=w/white,kh=Math.Min((h-head)*.29,Math.Clamp(size*3.7,44,122)),line=h-kh;
        // The view spans musical beats, including when the next bar changes
        // the unit of a beat. Approaching notes must never jump at the boundary.
        var clock=Project.Clock;
        double horizon=clock.ShiftPulses(playTick,P.ViewBeats),scale=(line-head)/P.ViewBeats;
        double Y(int at)=>line-scale*(at>=playTick?clock.BeatsBetween(playTick,at):-clock.BeatsBetween(at,playTick));
        int ordinal=0;
        d.DrawRectangle(Gradient("#0D1119","#1C2430"),null,new(0,0,w,line));
        for(int p=first;p<=last;p++)
        {
            bool b=Black(p);double width=size*(b?.61:1);
            double x=ordinal*size-(b?width/2:0);keys[p]=(x,width);
            if(b){d.Rect("#20000000",x,head,width,line-head);continue;}
            ordinal++;d.Rect(p%12==0?"#394452":"#202835",x,head,1,line-head);
        }
        d.PushClip(new RectangleGeometry(new Rect(0,head,w,line-head)));
        var song=Project;
        foreach(int at in song.Beats((int)playTick,(int)Math.Min(song.Duration,horizon)))
        {
            double y=Y(at);bool main=at==song.MeasureAt(at).Start;
            d.Rect(main?"#445569":"#293443",0,y,w,main?1:.7);
            if(main&&at<song.Duration)d.Txt((song.Clock.BarIndex(at)+1).ToString("00"),5,y-10,11,"#8495A8",true,Mono);
        }
        foreach(var t in visible)
        {
            string c=t.StageTint;
            foreach(var n in t.Notes)
            {
                int pitch=n.Pitch;
                if(pitch<first||pitch>last||n.Tick>horizon||n.End<=playTick||!t.Plays(n))continue;
                bool active=n.Tick<=playTick;
                var (x,width)=keys[pitch];
                double pad=Math.Min(1.8,width*.09);
                double a=Y(n.End),b=Y(n.Tick);
                double length=Math.Max(3,b-a-1.6);
                var r=new Rect(x+pad,b-length,width-pad*2,length);
                bars.Add((r,n,t));
                if(active)
                {
                    held[pitch]=t;
                    hits.Add((pitch,t,(song.Clock.Sample(playTick)-song.Clock.Sample(n.Tick))/Synth.Rate,n.Velocity));
                }
                d.DrawRoundedRectangle(Gradient(Alpha(c,active?"EE":"AA"),c),null,r,2,2);
                d.Rect("#63FFFFFF",r.X+1,r.Top+1,r.Width-2,1);
                d.Rect("#37FFFFFF",r.X+1,r.Top+2,1,r.Height-3);
                if(active)d.Rect("#55FFFFFF",r.X,line-3,r.Width,3);
                if(P.ShowNames&&r.Width>12&&r.Height>14)
                {
                    string label=r.Width>22?KeyName(pitch,t.Drums):Names[pitch%12];
                    d.Txt(label,r.X+2,Math.Min(b-8,line-9),10,Dark,true,Mono,r.Width-3);
                }
            }
        }
        if(visible.Count==0)d.Txt("再生できるノートがありません",14,head+(line-head)/2,13,Muted,false,null,w-22);
        d.Pop();
        // Two passes keep the shorter black keys above the longer white keys.
        for(int pass=0;pass<2;pass++)for(int p=first;p<=last;p++)
        {
            bool black=Black(p);if(black!=(pass==1))continue;
            var (x,width)=keys[p];
            double height=kh*(black?.61:1);
            bool on=P.LightKeys&&held[p]?.ViewLight==true;
            string c=held[p]?.StageTint??Accent;
            var fill=on?Gradient(c,black?Alpha(c,"C0"):"#F3FFFF"):black?Gradient("#0C1016","#262D37"):Gradient("#BFC8D5","#F5F7FB");
            d.Rect("#0C0E13",x,line,width,height);
            if(black)d.Rect("#56000000",x+2,line,width,height+3);
            d.DrawRectangle(fill,null,new Rect(x+.7,line,Math.Max(.3,width-1.35),Math.Max(1,height-3)));
            d.Rect(on?c:black?"#404651":"#AAB3C0",x+1,line+height-3,width-2,2);
            if(!black&&p%12==0&&size>15&&kh>31)d.Txt(KeyName(p),x+size/2-6,h-12,10,"#455260",true,Mono);
        }
        d.Rect("#A7B9D3",0,line-1,w,1);
        if(P.Glow)foreach(var hit in hits)
        {
            var (p,t,age,vel)=hit;
            if(!t.ViewLight)continue;
            var (x,width)=keys[p];string c=t.StageTint;
            double center=x+width/2,doubleSize=Math.Clamp(size*1.9,22,66);
            byte strength=(byte)Math.Clamp(Math.Round(2.55*P.ViewBrightness*(.63+.37*vel/127.0)),0,255);
            d.DrawEllipse(Light(Halo(c),strength),null,new(center,line-1),doubleSize,doubleSize*.7);
            d.DrawEllipse(Light(Halo(c),strength),null,new(center,line-1),doubleSize*1.36,4);
            for(int j=0;j<10;j++)
            {
                double time=(age*(1+j%4*.07)+j*.112)%1;
                double offset=Math.Sin((p*31+j)*15)*time*doubleSize*.76;
                double r=(1-time)*(j%2==0?1.75:1.15);
                d.DrawEllipse(Light(B(j%3==0?"#FFFAFE":c),strength),null,new(center+offset,line-2-time*doubleSize*1.32),r,r);
            }
        }
        if(subtitles!=null)
            LyricInk.Draw(d,lyricStyle,subtitles.Cue((int)Math.Round(Project.Clock.Sample(playTick))),w,h,
                line-Math.Min(w,h)*.081,B(Accent));
        if(head>0)
        {
            d.Rect("#191C21",0,0,w,head);
            double x=11;
            foreach(var t in visible.DistinctBy(p=>(p.Layer,p.Item.Instrument,p.StageTint)))
            {
                double wid=Math.Min(142,30+t.Name.Sum(c=>c>255?12:7));
                if(x+wid>w-15){d.Txt("…",x,12);break;}
                d.Rect(t.StageTint,x,8,8,8);
                d.Txt(t.Name,x+14,12,11.7,t.Layer==Current?Ink:Muted,t.Layer==Current,null,wid-16);
                legend.Add((new Rect(x,0,wid,head),t));x+=wid;
            }
        }
    }
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        var p=e.GetPosition(this);
        foreach(var (rect,t) in legend)if(rect.Contains(p)){s.SelectPart(s.Song.Tracks.IndexOf(t.Layer),t.Layer.Items.IndexOf(t.Item),false,false);e.Handled=true;return;}
        for(int i=bars.Count-1;i>=0;i--)
        {
            var (rect,n,t)=bars[i];
            if(!rect.Contains(p))continue;
            s.SelectPart(s.Song.Tracks.IndexOf(t.Layer),t.Layer.Items.IndexOf(t.Item),false,false);s.Selected.Add(n);s.Seek(n.Tick);s.UpdateSelection();e.Handled=true;return;
        }
    }
}
