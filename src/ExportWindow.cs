using System.Windows.Shell;
using Microsoft.Win32;
namespace OtoRoom;

internal sealed class ExportWindow:Window
{
    readonly Song song;
    readonly int current,itemStart,itemEnd;
    readonly bool[] chosen;
    readonly bool hasSolo;
    readonly List<Button> entries=[];
    readonly Button wave,mp3,quality,rate,channels,tail,range,normalize,routing,confirm;
    readonly Button movie,scene,size,aspect,speed,theme,mastering,lyrics;
    readonly StackPanel videoFlags;
    readonly CheckBox videoTitle,videoTime,videoSections,videoGlow,videoSolo;
    readonly TextBox videoName,videoCredit;
    internal FilmPreview Preview{get;}
    readonly Studio studio;
    FilmSettings film;
    internal FilmSettings? Movie=>video?film:null;
    bool video;
    readonly List<Button> modes=[];
    readonly StackPanel span;
    readonly TextBox from=new(){Height=25,Width=55,MaxLength=3,HorizontalContentAlignment=HorizontalAlignment.Center};
    readonly TextBox until=new(){Height=25,Width=55,MaxLength=3,HorizontalContentAlignment=HorizontalAlignment.Center};
    readonly TextBlock counter=Label("",11.5,Muted),summary=Label("",13,Ink,true),details=Label("",11.5,Muted);
    AudioExportOptions setup;
    AudioEncoding waveType;
    int stereoBitRate=192,monoBitRate=128;
    int start,stop;
    string scope="曲全体";
    bool bars;
    internal AudioExportOptions? Result {get;private set;}
    internal string Other {get;private set;}="";
    internal string Summary=>summary.Text;
    internal bool Ready=>confirm.IsEnabled;
    internal ExportWindow(Studio owner,string name,AudioExportOptions previous,bool testing)
    {
        studio=owner;song=owner.Song;current=owner.Index;stop=song.Duration;
        film=new((song.Visuals??new()).Mode+1,Size:owner.Prefs.VideoWidth,Rate:owner.Prefs.VideoRate,Visuals:song.Visuals??new());
        itemStart=owner.ClipSelection?.Tick??owner.Item.From;
        itemEnd=owner.ClipSelection is {} c?song.ClipEnd(c):owner.Item.End;
        hasSolo=song.Tracks.Any(t=>t.Solo);
        chosen=song.Tracks.Select(t=>AudioExportOptions.Audible(t,hasSolo)).ToArray();
        setup=previous with{Tracks=null,Output=TrackOutput.Mix,RespectMix=false,Start=0,End=null};
        waveType=setup.Mp3?AudioEncoding.Wave16:setup.Format;
        if(setup.Mp3){if(setup.Channels==1)monoBitRate=setup.BitRate;else stereoBitRate=setup.BitRate;}
        Title="書き出し   —   OtoRoom";Owner=owner;Icon=Logo();FontFamily=Face;FontSize=13;
        Foreground=B(Ink);Background=B(Bg);ShowInTaskbar=false;
        Width=857;Height=562;MinWidth=712;MinHeight=398;
        Width=Math.Min(Width,SystemParameters.WorkArea.Width);Height=Math.Min(Height,SystemParameters.WorkArea.Height);
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        UseLayoutRounding=SnapsToDevicePixels=true;
        if(testing){Opacity=0;ShowActivated=false;}
        WindowChrome.SetWindowChrome(this,new(){CaptionHeight=34,ResizeBorderThickness=new(5),GlassFrameThickness=new(0),CornerRadius=new(0),UseAeroCaptionButtons=false});
        var root=new DockPanel{Background=B(Bg)};
        Content=new Border{Child=root,BorderBrush=B("#505459"),BorderThickness=new(1)};
        var title=root.Put(new DockPanel{Height=36,Background=B("#1D1F21")},Dock.Top);
        title.Put(new Image{Source=Logo(),Width=20,Height=20,Margin=new(12,0,9,0)});
        title.Put(Label("書き出し",14,Ink,true));title.Put(Divider());
        var close=title.Put(UI.Icon("\uE8BB",Close,"閉じる",39,12),Dock.Right);
        WindowChrome.SetIsHitTestVisibleInChrome(close,true);
        title.Put(Label(name,12,Muted));
        var foot=root.Put(new DockPanel{Height=64,Background=B("#202224")},Dock.Bottom);
        confirm=foot.Put(Btn(Label("保存先を選択…",13,Dark,true),()=>DialogResult=true,null,135,32,Accent),Dock.Right,13);
        confirm.IsDefault=true;
        foot.Put(Btn("キャンセル",()=>DialogResult=false,null,90,32,Edge),Dock.Right).IsCancel=true;
        var stats=foot.Put(new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new(16,0,8,0)});
        stats.Put(summary);stats.Put(details).Margin=new(0,3,0,0);
        var area=root.Put(new Grid{Margin=new(14,11,14,11)});
        area.ColumnDefinitions.Add(new(){Width=new(303)});
        area.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});
        var form=new StackPanel{Margin=new(0,0,10,0)};
        area.Put(new ScrollViewer{Content=form,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        var top=form.Put(Row());
        top.Put(Label("ファイル形式",12.5,Muted,true)).Width=90;
        wave=top.Put(Btn("WAV",()=>Choose(waveType),"非圧縮の音声ファイル",54,28),margin:1);
        mp3=top.Put(Btn("MP3",()=>Choose(AudioEncoding.Mp3),"圧縮して容量を小さくした音声ファイル",54,28),margin:1);
        movie=top.Put(Btn("MP4",()=>SetFilm(film.Scene),"ピアノロールビュー・楽曲ビジュアライザー",54,28),margin:1);
        Button FieldRow(string label,Func<ContextMenu> menu){
            var row=form.Put(Row());row.Height=31;
            row.Put(Label(label,12,Muted)).Width=91;
            var b=row.Put(UI.Drop("",menu));b.Width=168;b.Height=25;b.Background=B(Field);b.Padding=new(8,0,8,0);
            b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            return b;
        }
        quality=FieldRow("音質",QualityMenu);
        rate=FieldRow("周波数",()=>OptionsMenu(new[]{44100,48000},RateText,n=>{setup=setup with{Rate=n};Update();}));
        channels=FieldRow("チャンネル",()=>OptionsMenu(new[]{2,1},n=>n==1?"モノラル":"ステレオ",n=>{
            setup=setup with{Channels=n,BitRate=n==1?monoBitRate:stereoBitRate};Update();
        }));
        normalize=form.Put(Btn("",()=>{setup=setup with{Normalize=!setup.Normalize};Update();},
            "ファイルごとに最大ピークを −1 dB にそろえます。トラック間の相対音量を残すにはオフにします。",259,27));
        normalize.HorizontalAlignment=HorizontalAlignment.Left;normalize.HorizontalContentAlignment=HorizontalAlignment.Left;
        scene=FieldRow("映像",SceneMenu);
        aspect=FieldRow("画面の比率",()=>OptionsMenu(new[]{0,1,2},v=>FilmSettings.Shapes[v],v=>{film=film with{Aspect=v};Update();}));
        size=FieldRow("サイズ",()=>OptionsMenu(FilmSettings.Sizes,v=>(film with{Size=v}).Dimensions,v=>{film=film with{Size=v};Update();}));
        speed=FieldRow("フレーム数",()=>OptionsMenu(FilmSettings.Rates,v=>v+" fps",v=>{film=film with{Rate=v};Update();}));
        theme=FieldRow("配色",()=>VisualPanel.DesignMenu(studio,film.Design,Design));
        var subtitle=form.Put(Row());subtitle.Height=31;
        subtitle.Put(Label("歌詞字幕",12,Muted)).Width=91;
        lyrics=subtitle.Put(Btn("なし　・　設定…",EditCaptions,"動画用の字幕だけを設定します。プロジェクトの歌詞には影響しません。",168,25,Field));
        videoSolo=form.Put(ToolsUI.Check("鍵盤に現在のトラックだけを表示",false,on=>{
            film=film with{OnlyCurrent=on};Update();
        },"音声は右側で選んだ全体ミックスで書き出します。"));
        videoSolo.Height=27;videoSolo.Margin=new(6,0,0,0);
        videoFlags=form.Put(new StackPanel{HorizontalAlignment=HorizontalAlignment.Left});
        var captions=videoFlags.Put(Row());captions.Height=28;
        videoTitle=captions.Put(ToolsUI.Check("曲名",true,v=>Design(film.Design with{ShowTitle=v})),margin:3);
        videoTime=captions.Put(ToolsUI.Check("再生バー",true,v=>Design(film.Design with{Progress=v})),margin:3);
        videoSections=captions.Put(ToolsUI.Check("区間名",false,v=>Design(film.Design with{Sections=v})),margin:3);
        videoGlow=captions.Put(ToolsUI.Check("光",true,v=>Design(film.Design with{Glow=v})),margin:3);
        var show=videoFlags.Put(Btn("＋ 曲名・映像の詳細",()=>{},"今回の動画にのみ反映します。",259,25,Field));
        show.HorizontalContentAlignment=HorizontalAlignment.Left;
        var refine=videoFlags.Put(new StackPanel{Visibility=Visibility.Collapsed});
        show.Click+=(_,_)=>{
            bool open=refine.Visibility!=Visibility.Visible;
            refine.Visibility=open?Visibility.Visible:Visibility.Collapsed;
            show.Content=(open?"－":"＋")+" 曲名・映像の詳細";
        };
        TextBox Credit(string caption,string value,Action<string> change)
        {
            var row=refine.Put(Row());row.Height=30;
            row.Put(Label(caption,12,Muted)).Width=91;
            var b=row.Put(new TextBox{Width=168,Height=24,FontSize=12,Text=value,Padding=new(4,0,4,0),
                VerticalContentAlignment=VerticalAlignment.Center,ToolTip=caption+"を映像に表示",MaxLength=100});
            b.TextChanged+=(_,_)=>change(b.Text.Trim());
            b.PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Enter){show.Focus();e.Handled=true;}};
            return b;
        }
        videoName=Credit("曲名",film.Design.Title,n=>Design(film.Design with{Title=n}));
        videoCredit=Credit("アーティスト",film.Design.Artist,n=>Design(film.Design with{Artist=n}));
        var knobs=refine.Put(Row());knobs.Height=30;
        knobs.Put(Label("感度",11.5,Muted)).Width=35;
        var gain=knobs.Put(new ValueBox(10,300,film.Design.Sensitivity,58,"音の大きさに対する反応"));
        gain.Edited+=n=>Design(film.Design with{Sensitivity=n});
        knobs.Put(Label("滑らかさ",11.5,Muted),margin:6);
        var smooth=knobs.Put(new ValueBox(0,100,film.Design.Smoothing,54,"音の余韻に合わせて動きを整えます。"));
        smooth.Edited+=n=>Design(film.Design with{Smoothing=n});
        var dots=refine.Put(Row());dots.Height=30;
        dots.Put(Label("密度",11.5,Muted)).Width=35;
        var count=dots.Put(new ValueBox(12,160,film.Design.Density,58,"バーや粒子の数"));
        count.Edited+=n=>Design(film.Design with{Density=n});
        dots.Put(ToolsUI.Check("星を表示",film.Design.Particles,v=>Design(film.Design with{Particles=v})),margin:8);
        refine.Put(Label("今回の動画にのみ反映します",11,Muted)).Height=22;
        mastering=form.Put(Btn("",()=>{setup=setup with{UseMastering=!setup.UseMastering};Update();},
            "マスタリングウィンドウで設定した EQ・コンプレッサー・リミッターなどを使うか選びます。",259,26));
        mastering.HorizontalAlignment=HorizontalAlignment.Left;mastering.HorizontalContentAlignment=HorizontalAlignment.Left;
        form.Put(new Border{Background=B(Edge),Height=1,Margin=new(0,8,12,7)});
        range=FieldRow("書き出す範囲",RangeMenu);
        span=form.Put(Row());span.Height=31;
        span.Put(Label("小節を指定",12,Muted)).Width=91;
        span.Put(from);span.Put(Label("～",12,Muted),margin:5);span.Put(until);span.Put(Label("小節",11,Muted),margin:5);
        from.Text="1";until.Text=song.Bars.ToString();
        from.ToolTip="開始小節";until.ToolTip="終了小節（この小節を含む）";
        tail=FieldRow("余韻",()=>OptionsMenu(new[]{0,250,500,1000,2000,3000,5000,10000},TailText,n=>{setup=setup with{TailMs=n};Update();}));
        form.Put(new Border{Background=B(Edge),Height=1,Margin=new(0,9,12,9)});
        var links=form.Put(Row());
        links.Put(Label("他の形式",12,Muted)).Width=91;
        void Switch(string type){Other=type;DialogResult=true;}
        links.Put(Btn("MIDI…",()=>Switch("midi"),"ノートとテンポ情報",73,26,Edge),margin:1);
        links.Put(Btn("歌詞…",ExportWords,"LRC・SRT・WebVTT・TXT",77,26,Edge),margin:3);
        var right=area.Put(new DockPanel{Margin=new(2,0,0,0)});Grid.SetColumn(right,1);
        var modeRow=right.Put(new UniformGrid{Columns=3,Height=30},Dock.Top);
        foreach(var (caption,mode) in new[]{("全体ミックス",TrackOutput.Mix),("選択ミックス",TrackOutput.Selected),("トラック別",TrackOutput.Separate)}){
            var b=modeRow.Put(Btn(caption,()=>{setup=setup with{Output=mode};Update();},
                mode switch{TrackOutput.Mix=>"現在の再生設定で 1 ファイル",TrackOutput.Selected=>"選んだトラックをまとめて 1 ファイル",_=>"選んだトラックごとに同じ長さで出力"}),margin:1);
            modes.Add(b);
        }
        var tools=right.Put(new DockPanel{Height=37},Dock.Top);
        tools.Put(Btn("解除",()=>Pick(i=>false),"すべてのチェックを外す",46,23,Edge),Dock.Right,1);
        tools.Put(Btn("現在のみ",()=>Pick(i=>i==current),"選択中のトラックだけを出力",69,23,Edge),Dock.Right,2);
        tools.Put(Btn("すべて",()=>Pick(i=>true),"全トラックを選択",57,23,Edge),Dock.Right,1);
        tools.Put(counter,margin:4);
        routing=right.Put(Btn("",()=>{setup=setup with{RespectMix=!setup.RespectMix};Update();},
            "オンのとき、選択した中からミュート・ソロで聴こえないトラックを除外します。"),Dock.Bottom);
        routing.HorizontalContentAlignment=HorizontalAlignment.Left;routing.Margin=new(0,6,0,0);
        Preview=right.Put(new FilmPreview(owner,testing){Height=196,Margin=new(0,7,0,0)},Dock.Bottom);
        Preview.StateChanged+=()=>confirm.IsEnabled=Result!=null&&!Preview.Preparing;
        Closing+=(_,e)=>{Preview.Stop();if(Preview.Preparing){e.Cancel=true;details.Text="試写を中止しています。もう一度閉じてください。";}};
        var list=new StackPanel();var scroller=new ScrollViewer{Content=list,Background=B(Field),HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        var listing=right.Put(new Border{BorderThickness=new(1),BorderBrush=B(Edge),Child=scroller});
        void SetHeight(){
            bool wide=Preview.Expanded;
            tools.Visibility=modeRow.Visibility=routing.Visibility=listing.Visibility=wide?Visibility.Collapsed:Visibility.Visible;
            right.LastChildFill=!wide;
            Preview.Height=wide?Math.Max(104,right.ActualHeight-8):Math.Clamp((ActualHeight-397)*.49+111,106,291);
        }
        Preview.SizeRequested+=SetHeight;
        right.SizeChanged+=(_,_)=>SetHeight();
        foreach(var (track,id) in song.Tracks.Select((t,i)=>(t,i))){
            var row=list.Put(Btn("",()=>{
                if(setup.Output==TrackOutput.Mix)setup=setup with{Output=TrackOutput.Selected,RespectMix=false};
                chosen[id]=!chosen[id];Update();
            },track.Name,double.NaN,33));
            row.HorizontalContentAlignment=HorizontalAlignment.Stretch;row.Padding=new(7,0,8,0);
            row.Focusable=true;entries.Add(row);
        }
        from.TextChanged+=(_,_)=>Update();until.TextChanged+=(_,_)=>Update();
        Update();
    }
    static string RateText(int rate)=>rate==44100?"44.1 kHz":"48 kHz";
    static string TailText(int ms)=>ms==0?"なし":$"{ms/1000.0:0.##} 秒";
    static string QualityText(AudioEncoding type)=>type switch{
        AudioEncoding.WaveFloat=>"32 bit float",AudioEncoding.Wave24=>"24 bit PCM",_=>"16 bit PCM"};
    static ContextMenu OptionsMenu<T>(T[] options,Func<T,string> text,Action<T> change)=>
        MenuOf(options.Select<T,(string,string,Action?)>(v=>(text(v),"",()=>change(v))).ToArray());
    void Choose(AudioEncoding encoding)
    {
        video=false;if(encoding!=AudioEncoding.Mp3)waveType=encoding;
        setup=setup with{Format=encoding,BitRate=setup.Channels==1?monoBitRate:stereoBitRate};Update();
    }
    internal ContextMenu SceneMenu()=>OptionsMenu(Enumerable.Range(0,FilmSettings.Scenes.Length).ToArray(),i=>FilmSettings.Scenes[i],i=>SetFilm(i));
    internal void SetFilm(int id,bool onlyCurrent=false)
    {
        video=true;film=film with{Scene=id,OnlyCurrent=onlyCurrent&&id==0};Update();
    }
    void ExportWords(){Preview.Stop();studio.OpenLyricFile(this,film.Design.Lyrics);}
    void EditCaptions()
    {
        Preview.Stop();
        var dialog=new LyricsWindow(this,song,film.Design.Lyrics);
        if(dialog.ShowDialog()==true)Design(film.Design with{Lyrics=dialog.Result});
    }
    void Design(VisualStyle value){film=film with{Visuals=value};Update();}
    void ShowFormat()
    {
        MarkButton(wave,!video&&!setup.Mp3);MarkButton(mp3,!video&&setup.Mp3);MarkButton(movie,video);
        bool piano=film.Scene==0;
        foreach(var b in new[]{quality,rate,channels})((FrameworkElement)b.Parent).Visibility=video?Visibility.Collapsed:Visibility.Visible;
        normalize.Visibility=video?Visibility.Collapsed:Visibility.Visible;
        foreach(var b in new[]{scene,aspect,size,speed,theme,lyrics})
            ((FrameworkElement)b.Parent).Visibility=video&&(b!=theme||!piano)?Visibility.Visible:Visibility.Collapsed;
        videoFlags.Visibility=video&&!piano?Visibility.Visible:Visibility.Collapsed;
        videoSolo.Visibility=video&&piano&&setup.Output==TrackOutput.Mix?Visibility.Visible:Visibility.Collapsed;
        videoSolo.IsEnabled=AudioExportOptions.Audible(song.Tracks[current],hasSolo);
        videoSolo.IsChecked=film.OnlyCurrent&&videoSolo.IsEnabled;
        Preview.Visibility=video?Visibility.Visible:Visibility.Collapsed;
        bool enabled=song.Mastering is {Enabled:true};
        mastering.Content=CheckLabel(enabled?"マスタリングを反映":"マスタリングはオフです",enabled&&setup.UseMastering);
        mastering.IsEnabled=enabled;
        if(!video){Preview.Clear();return;}
        Display(scene,FilmSettings.Scenes[film.Scene]);Display(aspect,FilmSettings.Shapes[film.Aspect]);Display(size,film.Dimensions);Display(speed,film.Rate+" fps");
        var design=film.Design;Display(theme,design.Color==null?VisualStyle.Palettes[design.Palette].Name:"トラック色");
        lyrics.Content=(design.Lyrics?.Label??"なし")+"　・　設定…";
        lyrics.Foreground=B(design.Lyrics==null?Ink:Accent);
        videoName.IsEnabled=videoCredit.IsEnabled=design.ShowTitle;
        videoTitle.IsChecked=design.ShowTitle;videoTime.IsChecked=design.Progress;videoSections.IsChecked=design.Sections;videoGlow.IsChecked=design.Glow;
    }
    internal ContextMenu QualityMenu()
    {
        if(!setup.Mp3)return OptionsMenu(new[]{AudioEncoding.Wave16,AudioEncoding.Wave24,AudioEncoding.WaveFloat},QualityText,Choose);
        return OptionsMenu(AudioExportOptions.BitRates(setup.Channels),n=>n+" kbps",n=>{
            if(setup.Channels==1)monoBitRate=n;else stereoBitRate=n;
            setup=setup with{BitRate=n};Update();
        });
    }
    void Pick(Func<int,bool> rule)
    {
        for(int i=0;i<chosen.Length;i++)chosen[i]=rule(i);
        if(setup.Output==TrackOutput.Mix)setup=setup with{Output=TrackOutput.Selected,RespectMix=false};
        Update();
    }
    internal ContextMenu RangeMenu()
    {
        void Set(string name,int a,int b,bool byBar=false){
            scope=name;start=a;stop=b;bars=byBar;Update();
        }
        int end=song.Duration;
        var m=MenuOf(("曲全体",$"{song.Bars} 小節",()=>Set("曲全体",0,end)),
            ("最後の音まで","末尾の空白を省く",()=>Set("最後の音まで",0,end)),
            ("選択アイテムの区間","同じ時間の全パート",itemEnd>itemStart?()=>Set("アイテムの区間",itemStart,Math.Min(itemEnd,end)):null),
            ("小節を指定…","",()=>{Set("小節を指定",0,end,true);from.Focus();from.SelectAll();}));
        var markers=song.Markers.Where(m=>m.Tick<end).OrderBy(m=>m.Tick).ToArray();
        var group=new MenuItem{Header="タイムスタンプの区間",IsEnabled=markers.Length>0};
        var ticks=markers.Select(m=>m.Tick).Distinct().Append(end).ToArray();
        foreach(var marker in markers){
            int next=ticks[Array.BinarySearch(ticks,marker.Tick)+1];
            var option=new MenuItem{Header=marker.Name,InputGestureText=song.Position(marker.Tick)+" ～ "+song.Position(next)};
            option.Click+=(_,_)=>Set("区間　"+marker.Name,marker.Tick,next);
            group.Items.Add(option);
        }
        m.Items.Add(group);
        return m;
    }
    static void MarkButton(Button button,bool on)
    {
        button.Background=B(on?"#315350":Header);
        button.Foreground=B(on?Accent:Ink);
        button.BorderThickness=new(0,0,0,2);button.BorderBrush=B(on?Accent:Header);
    }
    static void Display(Button button,string text)
    {
        var row=new DockPanel();
        row.Put(Glyph("\uE70D",10,Muted),Dock.Right);
        row.Put(Label(text,12.2,Ink));
        button.Content=row;
    }
    static StackPanel CheckLabel(string text,bool on)
    {
        var p=Row();p.Put(Glyph(on?"\uE73A":"\uE739",14,on?Accent:Muted),margin:7);
        p.Put(Label(text,12,on?Ink:Muted));return p;
    }
    void TrackRow(int i,bool included,bool master)
    {
        var t=song.Tracks[i];var button=entries[i];
        bool check=master?included:chosen[i];
        var row=new DockPanel();
        button.Background=B(included?"#2C383B":i%2==0?"#222426":"#26282A");
        row.Put(Glyph(check?"\uE73A":"\uE739",14,check?Accent:Muted)).Width=24;
        row.Put(new Border{Width=3,Height=18,Background=B(t.Tint)});
        row.Put(Label((i+1).ToString("00"),12,t.Tint,true,Mono),margin:8);
        string status=t.Volume==0?"音量 0":t.Mute?"ミュート":t.Solo?"ソロ":hasSolo?"ソロ対象外":"";
        if(status!="")row.Put(Label(status,11,t.Solo?"#FFD072":Muted),Dock.Right,5);
        int count=t.Items.Count(m=>m.Listed)+t.Clips.Count;
        row.Put(Label($"{count} 件",11,Muted),Dock.Right,2);
        row.Put(Label(t.Name,12.5,included?Ink:Muted,i==current));
        button.Content=row;
    }
    internal void Update()
    {
        ShowFormat();
        for(int i=0;i<modes.Count;i++)MarkButton(modes[i],(int)setup.Output==i);
        Display(quality,setup.Mp3?setup.BitRate+" kbps":QualityText(setup.Format));
        Display(rate,RateText(setup.Rate));Display(channels,setup.Channels==1?"モノラル":"ステレオ");
        Display(range,scope);Display(tail,TailText(setup.TailMs));
        span.Visibility=bars?Visibility.Visible:Visibility.Collapsed;
        double target=setup.UseMastering&&song.Mastering is {Enabled:true} chosenTone?Math.Min(-1,chosenTone.Ceiling*.1):-1;
        normalize.Content=CheckLabel($"ピークを {target:0.#} dB にそろえる",setup.Normalize);
        normalize.ToolTip="ファイルごとに最大ピークをそろえます。マスタリングの上限が −1 dB より低ければ、その上限を使います。";
        bool master=setup.Output==TrackOutput.Mix;
        routing.Content=CheckLabel(master?"現在のミュート・ソロを反映":"ミュート・ソロを反映",master||setup.RespectMix);
        routing.IsEnabled=!master;
        setup=setup with{Tracks=master?null:Enumerable.Range(0,chosen.Length).Where(i=>chosen[i]).ToArray()};
        var indices=setup.Selected(song);
        counter.Text=$"出力　{indices.Length} / {chosen.Length} トラック";
        for(int i=0;i<entries.Count;i++)TrackRow(i,indices.Contains(i),master);
        try{
            int a=start,b=stop;
            if(bars){
                if(!int.TryParse(from.Text,out int lower)||!int.TryParse(until.Text,out int upper)||lower<1||upper<lower||upper>song.Bars)
                    throw new InvalidDataException($"1 ～ {song.Bars} 小節の範囲を指定してください。");
                a=song.Clock.BarStart(lower-1);b=song.Clock.BarStart(upper);
            }else if(scope=="最後の音まで"){
                var active=indices.Select(i=>song.Tracks[i]).ToArray();
                b=active.SelectMany(t=>t.Items.Where(m=>!m.Mute&&m.Audible).Select(m=>m.Generator!=null?m.End:m.Notes.Select(n=>n.End).DefaultIfEmpty().Max())
                    .Concat(t.Clips.Where(c=>!c.Mute&&c.Audible).Select(c=>song.ClipEnd(c)))).DefaultIfEmpty().Max();
                if(b<=0&&indices.Length!=0)throw new InvalidDataException("出力対象に音符や音声素材がありません。");
            }
            var request=setup with{Start=a,End=b};
            if(video){
                request=request with{Format=AudioEncoding.Wave16,Channels=2,Rate=Synth.Rate,Normalize=false};
                film.Validate();
                if(film.OnlyCurrent&&(request.Output!=TrackOutput.Mix||!indices.Contains(current)))film=film with{OnlyCurrent=false};
            }
            request.Validate(song);
            Result=request;confirm.IsEnabled=!Preview.Preparing;
            if(video)Preview.Set(film,request);
            int count=request.Output==TrackOutput.Separate?indices.Length:1;
            var time=TimeSpan.FromSeconds(request.Seconds(song));
            double total=(video?film.ApproximateBytes(time.TotalSeconds):request.Bytes(song))*count/(1024.0*1024);
            string size=total<1?$"{Math.Ceiling(total*1024)} KB":$"{total:0.0} MB";
            summary.Foreground=B(Ink);
            summary.Text=$"{(video?"MP4":request.Name)}　{(int)time.TotalMinutes:00}:{time.Seconds:00}.{time.Milliseconds/100}　｜　{count} ファイル　約 {size}";
            details.Text=video?$"{FilmSettings.Scenes[film.Scene]}{(film.OnlyCurrent?"（現在のトラック）":"")}　・　{film.Dimensions}　{film.Rate} fps　・　AAC":request.Output==TrackOutput.Separate?"新しいフォルダーにトラック番号と名前を付けて保存します。":
                request.Output==TrackOutput.Selected?"チェックしたトラックを 1 ファイルにまとめます。":"再生時の音量・パン・エフェクトを反映します。";
        }catch(InvalidDataException ex){
            Preview.Clear();Result=null;confirm.IsEnabled=false;summary.Foreground=B(Hot);summary.Text=ex.Message;
            details.Text="範囲と出力対象を確認してください。";
        }
    }
}

public partial class Studio
{
    AudioExportOptions recentOutput=new();
    internal ExportWindow ExportSettings()=>new(this,title,recentOutput,testing);
    internal void ExportAudio()=>OpenOutput();
    internal async void OpenOutput(int? scene=null)
    {
        if(loading!=null||rendering!=null)return;
        if(Recorder.Active){Status("録音を終了してから書き出してください。");return;}
        var box=ExportSettings();
        if(scene is {} selected)box.SetFilm(selected,View.Single);
        if(box.ShowDialog()!=true)return;
        if(box.Other=="midi"){ExportMidi();return;}
        if(box.Result is not {} options)return;
        try{
            if(box.Movie is {} movie){await SelectMovieDestination(movie,options);return;}
            string path;
            if(options.Output==TrackOutput.Separate){
                var folder=new OpenFolderDialog{Title="トラック別の出力先を選択　｜　この中に新しいフォルダーを作成します"};
                if(Work!=null)folder.InitialDirectory=Work.ExportDirectory;
                if(folder.ShowDialog(this)!=true)return;
                path=AudioExportPlan.AvailableFolder(folder.FolderName,title);
            }else{
                string name=AudioExportPlan.SafeName(title);
                if(options is {Output:TrackOutput.Selected,Tracks.Length:1})name+=" - "+AudioExportPlan.SafeName(Song.Tracks[options.Tracks[0]].Name);
                var file=new SaveFileDialog{Title=options.Name+" を書き出す",FileName=name+options.Extension,DefaultExt=options.Extension,
                    Filter=$"{options.Name} オーディオ|*{options.Extension}",AddExtension=true,OverwritePrompt=true};
                if(!SetExportDirectory(file)||file.ShowDialog(this)!=true)return;
                path=file.FileName;
                if(!StringComparer.OrdinalIgnoreCase.Equals(Path.GetExtension(path),options.Extension))
                    throw new InvalidDataException($"ファイル名の末尾は {options.Extension} にしてください。");
            }
            await WriteAudio(path,options);
            recentOutput=options;
        }catch(OperationCanceledException){Status("書き出しを中止しました。");}
        catch(Exception ex){Error(ex);}
    }
    internal async Task WriteAudio(string path,AudioExportOptions options,CancellationToken token=default)
    {
        if(rendering!=null||loading!=null)throw new InvalidOperationException("別の処理が実行中です。");
        if(!FlushVst())throw new IOException(CaptureIssue);
        var plan=new AudioExportPlan(Song,options);
        var catalog=Audio.Plugins.Catalog.Copy();
        using var cts=rendering=CancellationTokenSource.CreateLinkedTokenSource(token);
        cancelBtn.Visibility=Visibility.Visible;
        try{
            Status(options.Name+" の書き出しを準備中…");
            var progress=new Progress<AudioProgress>(p=>{
                if(rendering==cts)Status($"{options.Name} 書き出し中　{p.Overall}%　｜　{p.File}/{p.Count}　{p.Name}");
            });
            await RenderWithEditors(plan.Snapshot,editors=>Task.Run(()=>plan.Write(path,catalog,editors,progress,cts.Token),cts.Token));
            Status($"{options.Name} を {plan.Count} ファイル保存しました　｜　{path}");
        }finally{rendering=null;cancelBtn.Visibility=Visibility.Collapsed;}
    }
}
