namespace OtoRoom;

internal sealed class BeatEditor:DockPanel
{
    readonly Studio s;
    readonly bool testing;
    readonly Button kit,preset,division,swing,preview,repeats,mode,place,read,undo,redo,velocity;
    readonly TextBlock foot=Label("",11.5,Muted),meter=Label("",12,Accent,true);
    readonly List<(BeatSequence Grid,string Name)> past=[],future=[];
    readonly ScrollViewer viewport;
    readonly StackPanel toolbar;
    internal readonly BeatSurface Surface;
    internal BeatSequence Pattern {get;private set;}
    internal int Kit {get;private set;}=11;
    internal int Bars {get;private set;}=1;
    internal int Strength {get;private set;}=96;
    internal BeatDestination Destination {get;private set;}
    internal string PresetName {get;private set;}=BeatSequence.Presets[0];
    bool advance=true,snap=true;
    int lastTime=-1,tempo;
    bool playing=>s.Audio.PreviewSound==Synth.BeatPreview;
    bool canRead=>s.ClipSelection==null&&s.Item.Drums&&s.Item.Notes.Count>0;
    Measure Meter=>s.Song.MeasureAt(At);
    int At=>Destination==BeatDestination.Replace?s.Item.From:snap?s.Song.GridAt(s.PositionTick,s.GridTicks):s.PositionTick;
    internal BeatEditor(Studio studio,bool silent)
    {
        s=studio;testing=silent;
        Pattern=BeatSequence.Preset(0,Meter.Numerator,Meter.Denominator);
        Background=B(Bg);
        toolbar=Row();
        Button Drop(int width,Func<ContextMenu> choices,string tip){
            var b=toolbar.Put(UI.Drop("",choices,tip),margin:2);
            b.Width=width;b.Height=25;b.Background=B(Field);b.Padding=new(6,0,6,0);
            b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            return b;
        }
        toolbar.Put(meter,margin:7);
        kit=Drop(178,KitChoices,"ドラム音源を選択　｜　行の名前を押すと楽器を試聴できます。");
        preset=Drop(130,Presets,"ビートのパターンを選択");
        toolbar.Put(Divider());
        division=Drop(95,()=>Menu(BeatSequence.Steps,ArpSettings.Label,Pattern.Step,v=>Regrid(v,Pattern.Swing)),"ステップの細かさ。変更後も近い位置に音を残します。");
        swing=Drop(107,()=>Menu(new[]{50,54,56,59,62,65,67,70,75},v=>v==50?"50%　ストレート":v==67?"67%　三連の跳ね":v+"%",Pattern.Swing,
            v=>Regrid(Pattern.Step,v)),"スイング　｜　偶数ステップの位置を後ろにずらします。");
        velocity=Drop(79,()=>Menu(new[]{40,56,72,84,96,108,120,127},v=>v.ToString(),Strength,v=>{Strength=v;Sync();}),"入力する音のベロシティ");
        toolbar.Put(Divider());
        undo=toolbar.Put(UI.Icon("\uE7A7",()=>History(false),"ビートの編集を元に戻す",28,13));
        redo=toolbar.Put(UI.Icon("\uE7A6",()=>History(true),"ビートの編集をやり直す",28,13));
        read=toolbar.Put(Btn("選択から読込",ReadSelection,"選択したドラムアイテムの最初の 1 小節を読み込む",94,25,Edge),margin:3);
        var more=toolbar.Put(UI.Drop("編集 ▾",EditMenu,"移動・全消去"));more.Height=25;
        var tools=new ScrollViewer{Content=toolbar,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalContentAlignment=VerticalAlignment.Center,Background=B(Header)};
        this.Put(tools,Dock.Top);toolbar.Margin=new(0,2,4,2);
        var bottom=this.Put(new DockPanel{Height=36,Background=B("#232629")},Dock.Bottom);
        place=bottom.Put(Btn(Label("＋ 配置",12.5,Dark,true),Insert,"再生位置に新しいビートアイテムを追加",90,26,Accent),Dock.Right,5);
        mode=bottom.Put(UI.Drop("",DestinationMenu,"配置先と配置後の動作"),Dock.Right,2);
        mode.Width=137;mode.Background=B(Edge);mode.Height=26;
        repeats=bottom.Put(UI.Drop("",()=>Menu(new[]{1,2,3,4,6,8,12,16,24,32},v=>v+" 小節",Bars,v=>{Bars=v;Sync();}),"繰り返して配置する小節数"),Dock.Right,2);
        repeats.Width=85;repeats.Background=B(Field);repeats.Height=26;
        preview=bottom.Put(Btn("試聴",Listen,"曲のテンポで 1 小節をループ試聴します。試聴中も編集できます。",88,26,Edge),Dock.Left,5);
        bottom.Put(foot,margin:6);
        viewport=new ScrollViewer{HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Top,Focusable=false};
        Surface=new(this,viewport);
        viewport.Content=Surface;this.Put(viewport);
        viewport.ScrollChanged+=(_,_)=>Surface.InvalidateVisual();
        IsVisibleChanged+=(_,_)=>{
            if(IsVisible)Sync();
            else if(playing)s.Audio.StopPreview();
        };
        SizeChanged+=(_,_)=>{
            bool small=ActualWidth<455;
            bool compact=ActualWidth<914;
            kit.Width=compact?155:178;preset.Width=compact?112:130;
            division.Width=compact?67:95;swing.Width=compact?86:107;
            velocity.Width=compact?75:79;read.Width=compact?76:94;
            read.Content=compact?"選択読込":"選択から読込";
            mode.Width=small?68:137;preview.Width=small?55:88;repeats.Width=small?74:85;place.Width=small?61:90;
            Sync();
        };
        Sync();
    }
    static ContextMenu Menu<T>(IEnumerable<T> values,Func<T,string> label,T current,Action<T> set)
    {
        var list=new ContextMenu();
        foreach(T v in values){
            var mi=new MenuItem{Header=label(v),IsChecked=EqualityComparer<T>.Default.Equals(v,current)};
            mi.Click+=(_,_)=>set(v);list.Items.Add(mi);
        }
        return list;
    }
    internal ContextMenu KitChoices()=>Menu(Enumerable.Range(0,Instruments.All.Length).Where(i=>Instruments.All[i].Kit),
        i=>Sounds[i],Kit,SetKit);
    internal void SetKit(int sound)
    {
        if(sound<0||sound>=Sounds.Length||!Instruments.All[sound].Kit)return;
        Kit=sound;Changed();
    }
    internal ContextMenu Presets()=>Menu(Enumerable.Range(0,BeatSequence.Presets.Length),i=>BeatSequence.Presets[i],
        Array.IndexOf(BeatSequence.Presets,PresetName),ChoosePreset);
    internal void ChoosePreset(int id)
    {
        Remember();Pattern=BeatSequence.Preset(id,Meter.Numerator,Meter.Denominator);PresetName=BeatSequence.Presets[id];Changed();
    }
    ContextMenu DestinationMenu()=>MenuOf(
        ("現在のトラックに追加",Destination==BeatDestination.Current?"✓":"",()=>DestinationTo(BeatDestination.Current)),
        ("新しいトラックに配置",Destination==BeatDestination.NewTrack?"✓":"",()=>DestinationTo(BeatDestination.NewTrack)),
        ("選択したドラムの音符を置換",Destination==BeatDestination.Replace?"✓":"",canRead?()=>DestinationTo(BeatDestination.Replace):null),
        ("-","",null),("グリッドに合わせる",snap?"✓":"",()=>{snap=!snap;Sync();}),
        ("配置した長さだけ再生位置を進める",advance?"✓":"",()=>{advance=!advance;Sync();}));
    internal void DestinationTo(BeatDestination destination){Destination=destination;Sync();}
    ContextMenu EditMenu()=>MenuOf(
        ("1 ステップ左へ","",()=>Edit(()=>Pattern.Shift(-1))),("1 ステップ右へ","",()=>Edit(()=>Pattern.Shift(1))),
        ("-","",null),("グリッドを空にする","",()=>Edit(()=>Pattern.Clear())));
    internal void ReadSelection()
    {
        if(!canRead)return;
        var song=s.Song;
        var copy=BeatSequence.Read(song,s.Item);
        if(copy.Count==0){s.Status("最初の 1 小節に読み込める打楽器がありません。");return;}
        Remember();Pattern=copy;PresetName="読込　"+s.Item.Title;Kit=s.Item.Sound;
        Bars=Math.Clamp((int)Math.Ceiling(song.BarCount(s.Item.From,s.Item.End)),1,32);
        Destination=BeatDestination.Current;Changed();
        s.Status("最初の 1 小節を読み込みました。元のアイテムはそのまま残ります。");
    }
    internal void Regrid(int step,int swingAmount)
    {
        if(Pattern.Step==step&&Pattern.Swing==swingAmount)return;
        Remember();Pattern=Pattern.Regrid(step,swingAmount);Changed();
    }
    internal void ResetGrid()
    {
        Kit=11;Bars=1;Destination=BeatDestination.Current;
        past.Clear();future.Clear();PresetName=BeatSequence.Presets[0];Pattern=BeatSequence.Preset(0,Meter.Numerator,Meter.Denominator);
        viewport.ScrollToHome();Sync();
    }
    internal void Remember()
    {
        past.Add((Pattern.Copy(),PresetName));future.Clear();
        if(past.Count>80)past.RemoveAt(0);
    }
    internal void History(bool forward)
    {
        var stack=forward?future:past;if(stack.Count==0)return;
        (forward?past:future).Add((Pattern,PresetName));
        (Pattern,PresetName)=stack[^1];stack.RemoveAt(stack.Count-1);Changed();
    }
    internal void Edit(Action edit){Remember();edit();Changed(true);}
    internal void Changed(bool custom=false)
    {
        if(custom)PresetName="カスタム";
        if(playing)Start(true);
        Sync();
    }
    internal void Hear(int key,int strength)
    {
        if(playing)return;
        try{s.Audio.Preview(new Track{Sound=Kit,Volume=85},key,strength,!testing);}
        catch(Exception ex){s.Status("試聴できません　"+ex.Message);}
    }
    void Start(bool update)
    {
        try{s.Audio.ListenBeat(Pattern,Kit,s.Song.TempoAt(At),!testing,update);}
        catch(Exception ex){s.Status("試聴できません　"+ex.Message);}
    }
    internal void Listen()
    {
        if(playing)s.Audio.StopPreview();
        else if(Pattern.Count>0)Start(false);
        UpdatePosition();
    }
    internal void Insert()
    {
        if(Destination==BeatDestination.Replace&&!testing&&MessageBox.Show(s,
            $"{s.Item.Title} の音符を、このビート {Bars} 小節で置き換えますか？\nアイテムのエフェクト・音量・パンは残ります。",
            "ドラムアイテムを更新",MessageBoxButton.OKCancel,MessageBoxImage.Question,MessageBoxResult.Cancel)!=MessageBoxResult.OK)return;
        string label=PresetName.StartsWith("読込")?"ビート":PresetName;
        s.PlaceBeat(Pattern,Kit,At,Bars,label,Destination,advance);
    }
    internal void UpdatePosition()
    {
        int t=s.Audio.BeatPosition(Pattern.Bar);
        if((t>=0)!=(lastTime>=0)||lastTime==-2){
            preview.Content=t>=0?"■ 停止":"▷ 試聴";
            preview.Background=B(t>=0?"#754245":"#355251");
        }
        if(t!=lastTime){lastTime=t;Surface.PlayingTick=t;Surface.InvalidateVisual();}
        if(IsVisible&&At!=lastAt){
            if(!s.Audio.Playing&&(Pattern.Numerator!=Meter.Numerator||Pattern.Denominator!=Meter.Denominator||tempo!=s.Song.TempoAt(At)))Sync();
            else ShowInfo();
        }
    }
    int lastAt=-1;
    void ShowInfo()
    {
        lastAt=At;
        foot.Text=$"{s.Song.Position(lastAt)}　｜　{Pattern.Count} 音 × {Bars} 小節　　ドラッグで入力　・　右で消去　・　Shift で強く　・　Ctrl＋ホイールで強弱";
        foot.ToolTip=foot.Text;
    }
    static void Caption(Button b,string title){
        var row=new DockPanel();row.Put(Glyph("\uE70D",9,Muted),Dock.Right);row.Put(Label(title,12));b.Content=row;
    }
    internal void Sync()
    {
        var song=Meter;
        if(Pattern.Numerator!=song.Numerator||Pattern.Denominator!=song.Denominator){
            int id=Array.IndexOf(BeatSequence.Presets,PresetName);
            Pattern=id>=0?BeatSequence.Preset(id,song.Numerator,song.Denominator):Pattern.Regrid(Pattern.Step,Pattern.Swing,song.Numerator,song.Denominator);
            past.Clear();future.Clear();
            if(playing)Start(false);
        }
        if(tempo!=s.Song.TempoAt(At)){tempo=s.Song.TempoAt(At);if(playing)Start(false);}
        if(!canRead&&Destination==BeatDestination.Replace)Destination=BeatDestination.Current;
        meter.Text=$"{song.Numerator}/{song.Denominator}";
        Caption(kit,Sounds[Kit]);Caption(preset,PresetName);Caption(division,ArpSettings.Label(Pattern.Step));
        Caption(swing,$"跳ね {Pattern.Swing}%");Caption(velocity,$"強さ {Strength}");
        repeats.Content=$"{Bars} 小節 ▾";
        bool small=ActualWidth<455;
        mode.Content=Destination switch{BeatDestination.NewTrack=>small?"新規 ▾":"新規トラック ▾",BeatDestination.Replace=>small?"置換 ▾":"選択を置換 ▾",_=>small?"現在 ▾":"現在のトラック ▾"};
        place.Content=Label(Destination==BeatDestination.Replace?"置換":"＋ 配置",12.5,Dark,true);
        place.ToolTip=Destination==BeatDestination.Replace?"選択したドラムアイテムを更新":"指定した位置に新しいドラムアイテムを追加";
        preview.IsEnabled=place.IsEnabled=Pattern.Count>0;
        read.IsEnabled=canRead;undo.IsEnabled=past.Count>0;redo.IsEnabled=future.Count>0;
        Surface.Fit();lastTime=-2;ShowInfo();UpdatePosition();
    }
}
