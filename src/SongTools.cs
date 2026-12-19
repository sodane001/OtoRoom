using System.Globalization;
namespace OtoRoom;

public sealed record SongMarker(int Tick,string Name,string Color)
{
    internal bool Valid(int duration)=>Tick>=0&&Tick<=duration&&Name is {Length:>0 and <=64}&&
        !string.IsNullOrWhiteSpace(Name)&&!Name.Any(char.IsControl)&&Color!=null&&Song.ValidColor(Color);
}
public sealed partial class Song
{
    public const int MemoLimit=256000,MarkerLimit=2048;
    public string LyricMemo {get;set;}="";
    public List<SongMarker> Markers {get;set;}=[];
}

public partial class Studio
{
    static readonly (string Label,string Tint)[] Sections=[
        ("イントロ","#99BFFF"),("Aメロ",Accent),("Bメロ","#FFA974"),("サビ","#FF88A8"),
        ("間奏","#B8BFCA"),("Cメロ","#C9A1FF"),("落ちサビ","#FFE074"),("アウトロ","#9ACAF0")];
    internal readonly TextBox LyricPad=new(){AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,FontFamily=Face,FontSize=15,
        MaxLength=Song.MemoLimit,IsUndoEnabled=false,VerticalContentAlignment=VerticalAlignment.Top,
        VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Padding=new(9,7,8,8),Background=B(Field),BorderThickness=new(0)};
    readonly TextBlock memoCounter=Label("0 文字",11,Muted);
    readonly TextBox stampName=new(){FontFamily=Face,FontSize=12,MaxLength=64,Height=25,Padding=new(6,0,5,0)};
    readonly TextBlock stampPosition=Label("",12,Accent,true,Mono);
    readonly StackPanel stampList=new();
    readonly List<(SongMarker Marker,Border Frame)> stampCards=[];
    int activeStamp=-1;
    bool writingMemo;
    long memoVersion=-1,memoTime;
    Song? memoProject;
    HarmonyView? chords,arpeggios;

    void BuildSongTools()
    {
        var note=new DockPanel{Background=B(Bg)};
        var bar=note.Put(new DockPanel{Height=30,Background=B(Header)},Dock.Top);
        bar.Put(UI.Drop("見出し ▾",()=>MenuOf(Sections.Select<(string Label,string Tint),(string,string,Action?)>(s=>
            (s.Label,"",()=>InsertHeading(s.Label))).ToArray()),"カーソル位置に曲の見出しを挿入"),margin:2);
        foreach(int d in new[]{2,-2}){
            bar.Put(Btn(d>0?"大":"小",()=>LyricPad.FontSize=Math.Clamp(LyricPad.FontSize+d,11,29),
                d>0?"文字を大きく":"文字を小さく",28,23,Edge),Dock.Right,2);
        }
        bar.Put(memoCounter,margin:6);
        var footer=note.Put(Label("曲に保存されるメモです。歌声の歌詞は変更しません。",11,Muted),Dock.Bottom);
        footer.TextWrapping=TextWrapping.Wrap;footer.Margin=new(7,4,5,4);
        note.Put(LyricPad);
        LyricPad.TextChanged+=(_,_)=>{
            var text=LyricPad.Text;
            memoCounter.Text=MemoStats(text);
            if(!writingMemo)SetLyricMemo(text,true);
        };
        LyricPad.LostKeyboardFocus+=(_,_)=>memoVersion=-1;
        LyricPad.PreviewKeyDown+=(_,e)=>{
            if(e.Key==Key.Escape){Focus();e.Handled=true;return;}
            if(!Keyboard.Modifiers.HasFlag(ModifierKeys.Control))return;
            if(byGesture.TryGetValue(Gesture(e.Key,Keyboard.Modifiers),out var cmd)&&cmd.Id is "undo" or "redo" or "save" or "saveAs"){
                e.Handled=true;memoVersion=-1;if(!e.IsRepeat)cmd.Execute();
            }
        };
        Workspace.AddPanel("lyrics","歌詞","\uE8A5",note,Row());

        var stamps=new DockPanel{Background=B(Bg)};
        var transport=stamps.Put(new DockPanel{Background=B(Header),Height=29},Dock.Top);
        transport.Put(UI.Icon("\uE892",()=>NearbyMarker(-1),"前のタイムスタンプ",29,12));
        transport.Put(UI.Icon("\uE893",()=>NearbyMarker(1),"次のタイムスタンプ",29,12));
        transport.Put(stampPosition,margin:4);
        var quick=stamps.Put(new UniformGrid{Columns=4,Rows=1,Margin=new(3,4,3,0)},Dock.Top);
        foreach(var sec in Sections.Skip(1).Take(3)){
            quick.Put(Btn(Label(sec.Label,12,sec.Tint,true),()=>PlaceMarker(sec.Label,PositionTick,sec.Tint,true),
                "再生位置に「"+sec.Label+"」を追加",double.NaN,25,Edge),margin:2);
        }
        var others=quick.Put(UI.Drop("ほか ▾",()=>MenuOf(Sections.Select<(string Label,string Tint),(string,string,Action?)>(s=>
            (s.Label,"",()=>PlaceMarker(s.Label,PositionTick,s.Tint,true))).ToArray()),"セクションを選んで追加"),margin:2);
        others.Height=25;others.Padding=new(0);
        var entry=stamps.Put(new DockPanel{Margin=new(5,4,5,4)},Dock.Top);
        entry.Put(HintFor(Btn("＋ 追加",QuickMarker,"再生位置を登録",68,25,"#305954"),"addStamp"),Dock.Right,1);
        var input=entry.Put(new Grid{Margin=new(0,0,3,0)});
        input.Put(stampName);
        var hint=input.Put(Label("名前を入力して Enter",11.5,Muted));hint.Margin=new(7,0,2,0);hint.IsHitTestVisible=false;
        stampName.TextChanged+=(_,_)=>hint.Visibility=stampName.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
        stampName.PreviewKeyDown+=(_,e)=>{
            if(e.Key==Key.Enter){QuickMarker();e.Handled=true;}
            if(e.Key==Key.Escape){stampName.Clear();Focus();e.Handled=true;}
        };
        stamps.Put(new ScrollViewer{Content=stampList,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Focusable=false});
        Workspace.AddPanel("stamps","タイムスタンプ","\uE823",stamps,Row());
    }

    // TextBox.LineCount can be -1 until an inactive dock tab has been laid
    // out. Count actual lyric lines so wrapping and font zoom never change it.
    internal static string MemoStats(string text)
    {
        if(text.Length==0)return "0 文字";
        int breaks=0;
        for(int i=0;i<text.Length;i++)
            if(text[i]=='\r'||text[i]=='\n'&&(i==0||text[i-1]!='\r'))breaks++;
        return $"{1+breaks} 行　{new StringInfo(text).LengthInTextElements-breaks} 文字";
    }
    void InsertHeading(string text)
    {
        var i=LyricPad.SelectionStart;
        string heading=(i>0&&LyricPad.Text[i-1]!='\n'?Environment.NewLine:"")+"【"+text+"】"+Environment.NewLine;
        if(LyricPad.Text.Length+heading.Length>Song.MemoLimit)return;
        memoVersion=-1;LyricPad.Text=LyricPad.Text.Insert(i,heading);
        LyricPad.Focus();LyricPad.CaretIndex=i+heading.Length;
        int line=LyricPad.GetLineIndexFromCharacterIndex(LyricPad.CaretIndex);
        if(line>=0)LyricPad.ScrollToLine(line);
        memoVersion=-1;
    }
    internal void SetLyricMemo(string text,bool typing=false)
    {
        if(text.Length>Song.MemoLimit||text==Song.LyricMemo)return;
        // Save the live text to the song immediately, but don't rebuild the audio graph
        // on keystrokes. One burst of typing is one project undo step.
        long now=Environment.TickCount64;
        if(!typing||memoProject!=Song||revision!=memoVersion||revision==saved||now-memoTime>1400)Checkpoint();
        memoTime=now;memoVersion=typing?revision:-1;memoProject=Song;
        Song.LyricMemo=text;UpdateTitle();
        if(!typing)SyncLyricMemo();
    }
    void SyncLyricMemo()
    {
        if(memoProject!=Song){memoVersion=-1;stampName.Clear();}
        memoProject=Song;
        if(LyricPad.Text==Song.LyricMemo){if(Song.LyricMemo=="")memoCounter.Text="0 文字";return;}
        int caret=LyricPad.CaretIndex;
        writingMemo=true;
        try{LyricPad.Text=Song.LyricMemo;LyricPad.CaretIndex=Math.Min(caret,LyricPad.Text.Length);}
        finally{writingMemo=false;}
    }
    static string StampClock(Song song,int tick)
    {
        var t=TimeSpan.FromSeconds(tick*60.0/(Beat*song.Bpm));
        return $"{(int)t.TotalMinutes:00}:{t.Seconds:00}.{t.Milliseconds/10:00}";
    }
    void QuickMarker()
    {
        int tick=PositionTick;
        var text=stampName.Text.Trim();
        if(PlaceMarker(text==""?"マーカー":text,tick,"#FFC36F",true)){
            Workspace.Activate("stamps");stampName.Clear();Focus();
        }
    }
    internal bool PlaceMarker(string name,int at,string color,bool number=false,int replace=-1)
    {
        name=name.Trim();
        if(number){
            var template=name;
            int i=1;
            if(Song.Markers.Any(m=>m.Name==name&&m.Tick==at)){Status("同じ位置に登録済みです。");return false;}
            while(Song.Markers.Any(m=>m.Name==name))name=template+" "+(++i);
        }
        var entry=new SongMarker(at,name,color);
        if(!entry.Valid(Song.Duration)||replace< -1||replace>=Song.Markers.Count||replace<0&&Song.Markers.Count>=Song.MarkerLimit){
            Status("登録位置、名前、件数を確認してください。");return false;
        }
        if(Song.Markers.Where((_,i)=>i!=replace).Any(m=>m.Tick==at&&m.Name==name)){Status("同じ位置に登録済みです。");return false;}
        if(replace>=0&&Song.Markers[replace]==entry)return false;
        Checkpoint();
        if(replace<0)Song.Markers.Add(entry);else Song.Markers[replace]=entry;
        Song.Markers=Song.Markers.OrderBy(m=>m.Tick).ToList();
        UpdateTitle();RefreshMarkers();Timeline.InvalidateVisual();
        Status($"{name}　｜　{Position(at)} に登録しました。");return true;
    }
    internal bool RemoveMarker(int i)
    {
        if(i<0||i>=Song.Markers.Count)return false;
        Checkpoint();Song.Markers.RemoveAt(i);UpdateTitle();RefreshMarkers();Timeline.InvalidateVisual();return true;
    }
    void NearbyMarker(int direction)
    {
        int pos=PositionTick;
        var marker=direction<0?Song.Markers.LastOrDefault(m=>m.Tick<pos):Song.Markers.FirstOrDefault(m=>m.Tick>pos);
        if(marker!=null)JumpToMarker(marker);else Status(direction<0?"前のタイムスタンプはありません。":"次のタイムスタンプはありません。");
    }
    internal void JumpToMarker(SongMarker marker)
    {
        if(!Song.Markers.Contains(marker))return;
        Seek(marker.Tick);Status(marker.Name+"　｜　"+Song.Position(marker.Tick));
    }
    ContextMenu MarkerMenu(SongMarker m)
    {
        int id=Song.Markers.IndexOf(m);
        var menu=MenuOf(("名前を変更…","",()=>{if(Prompt("タイムスタンプの名前",m.Name,64) is {} text)PlaceMarker(text,m.Tick,m.Color,false,id);}),
            ("再生位置に移動","",()=>PlaceMarker(m.Name,PositionTick,m.Color,false,id)),
            ("小節の先頭に移動…","",()=>{if(Number("小節番号",Math.Min(Song.Bars,m.Tick/Bar+1),1,Song.Bars) is int bar)PlaceMarker(m.Name,(bar-1)*Bar,m.Color,false,id);}));
        var color=new MenuItem{Header="色を変更",InputGestureText="▶"};
        foreach(string tint in Sections.Select(s=>s.Tint)){
            var choice=new MenuItem{Header=Label("●　"+tint,12,tint),InputGestureText=m.Color==tint?"✓":""};
            choice.Click+=(_,_)=>PlaceMarker(m.Name,m.Tick,tint,false,id);color.Items.Add(choice);
        }
        menu.Items.Add(color);
        var delete=new MenuItem{Header="削除"};delete.Click+=(_,_)=>RemoveMarker(id);menu.Items.Add(delete);return menu;
    }
    (int Bar,int Pulse,int Bpm) stampClock;
    void RefreshMarkers()
    {
        var clock=(Bar,Song.Pulse,Song.Bpm);
        // Most note edits leave the marker list and its time labels alone.
        if(stampClock==clock&&stampCards.Count==Song.Markers.Count&&
            stampCards.Select(c=>c.Marker).SequenceEqual(Song.Markers))return;
        stampClock=clock;
        stampList.Children.Clear();stampCards.Clear();activeStamp=-1;
        if(Song.Markers.Count==0){
            var hint=stampList.Put(Label("再生位置で Aメロやサビを登録します。\n登録した行を押すと、その位置に移動します。",12,Muted));
            hint.Margin=new(10,13,8,4);hint.TextWrapping=TextWrapping.Wrap;
        }
        foreach(var m in Song.Markers){
            var row=new DockPanel{Height=37};
            var frame=stampList.Put(Box(row,Bg));frame.Margin=new(5,0,5,2);
            frame.BorderThickness=new(3,0,0,1);frame.BorderBrush=B(m.Color);
            var menu=row.Put(UI.Drop("⋯",()=>MarkerMenu(m),"名前・位置・色・削除"),Dock.Right);menu.Width=28;menu.Padding=new(0);
            var body=new DockPanel();
            var times=body.Put(new StackPanel{VerticalAlignment=VerticalAlignment.Center},Dock.Right);
            times.Put(Label(Song.Position(m.Tick),11,Ink,false,Mono));
            times.Put(Label(StampClock(Song,m.Tick),10.5,Muted,false,Mono));
            body.Put(Label(m.Name,13,m.Color,true),margin:5);
            var jump=row.Put(Btn(body,()=>JumpToMarker(m),m.Name+" に移動",double.NaN,36));
            jump.Padding=new(2);jump.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            jump.MouseRightButtonUp+=(_,e)=>{ShowMenu(jump,MarkerMenu(m),true);e.Handled=true;};
            stampCards.Add((m,frame));
        }
        SyncSongPosition(PositionTick);
    }
    void RefreshSongTools(){SyncLyricMemo();RefreshMarkers();}
    void SyncSongPosition(int tick)
    {
        stampPosition.Text=Song.Position(tick)+"  "+StampClock(Song,tick);
        int active=stampCards.FindLastIndex(c=>c.Marker.Tick<=tick);
        if(active!=activeStamp){
            if(activeStamp>=0)stampCards[activeStamp].Frame.Background=B(Bg);
            activeStamp=active;
            if(active>=0)stampCards[active].Frame.Background=B(Alpha(stampCards[active].Marker.Color,"2B"));
        }
        if(chords?.IsVisible==true)chords.Position(tick);
        if(arpeggios?.IsVisible==true)arpeggios.Position(tick);
    }
}
