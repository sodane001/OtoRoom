using Microsoft.Win32;
namespace OtoRoom;
public partial class Studio
{
    public PianoRoll VocalRoll {get;private set;}=null!;
    readonly TextBlock vocalHint=Label("",11.5,Muted);
    readonly List<(DockPanel bar,TextBox lyrics,Button tune,Button singer,bool compact)> voiceTools=[];
    readonly Grid vocalArea=new();
    readonly StackPanel welcomeVoice=new(){VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
    string defaultSinger=VoiceLibrary.Demo;
    MusicItem? lastVocal;
    Note? editLyric;
    internal void NotifyVoiceDrag(PianoRoll sender)
    {
        if(sender!=Roll)Roll.InvalidateVisual();
        if(sender!=VocalRoll)VocalRoll.InvalidateVisual();
        Timeline.InvalidateVisual();View.InvalidateVisual();
    }
    void BuildUtau()
    {
        VocalRoll=new(this){Tool=Roll.Tool};
        var editor=new DockPanel();
        var tools=Row();
        tools.Put(Btn(Pair("\uE710","歌声アイテム",Accent,12),()=>AddSinger(),"再生位置に新しいアイテムを追加"));
        tools.Put(UI.Drop("パート ▾",VoiceItems,"歌声アイテムを選択"));
        tools.Put(Btn("音源を登録…",RegisterVoice,"oto.ini・WAV が入ったフォルダーを選択"));
        tools.Put(UI.Drop("UST ▾",()=>MenuOf(("UST を読み込む…","",ImportUst),("UST を書き出す…","",Item.Vocal?ExportUst:null))));
        tools.Put(Divider());
        tools.Put(UI.Drop("モード ▾",()=>MenuOf(Enum.GetValues<RollTool>().Select<RollTool,(string,string,Action?)>(t=>(PianoRoll.ToolTitle(t),Roll.Tool==t?"✓":ShortcutText("roll."+t),()=>SetRollTool(t))).ToArray())));
        tools.Put(UI.Drop("グリッド ▾",()=>MenuOf(Units.Select<int,(string,string,Action?)>(v=>(Unit(v),GridTicks==v?"✓":"",()=>{Prefs.Grid=GridTicks=v;gridBtn.Content=Unit(v)+"  ▾";SavePreferences();Roll.InvalidateVisual();VocalRoll.InvalidateVisual();})).ToArray())));
        tools.Put(UI.Drop("音長 ▾",()=>MenuOf(Units.Select<int,(string,string,Action?)>(v=>(Unit(v),LengthTicks==v?"✓":"",()=>SetNoteLength(v,true))).ToArray())));
        ZoomButtons(tools,VocalRoll);
        editor.Put(VoiceControls(false),Dock.Top);
        editor.Put(vocalHint,Dock.Bottom,8).Height=22;
        vocalArea.Put(VocalRoll);
        vocalArea.Put(welcomeVoice);
        welcomeVoice.Put(Label("UTAU で歌声を作成",17,Ink,true)).HorizontalAlignment=HorizontalAlignment.Center;
        welcomeVoice.Put(Label("歌声アイテムを追加して、ノートに歌詞を入力します。",12,Muted)).Margin=new(0,8,0,12);
        var row=welcomeVoice.Put(Row());row.HorizontalAlignment=HorizontalAlignment.Center;
        row.Put(Btn("＋ 歌声アイテム",()=>AddSinger(),null,123,27,"#33675F"),margin:2);
        row.Put(Btn("選択中の楽器を歌声に変更",()=>UseSinger(defaultSinger),"ノートを引き継いで歌声にします",175,27,Edge),margin:2);
        var demos=welcomeVoice.Put(Row());demos.HorizontalAlignment=HorizontalAlignment.Center;
        demos.Put(UI.Drop("既存の歌声を開く ▾",VoiceItems));
        demos.Put(Btn("歌声デモを開く",OpenVoiceDemo,"内蔵音源で作った「ひかりのつぶ」を開きます。",120,26,Field),margin:3);
        editor.Put(vocalArea);
        Workspace.AddPanel("utau","UTAU エディター","\uE720",WithTools(editor,tools),Row());
    }
    DockPanel VoiceControls(bool compact)
    {
        var bar=new DockPanel{Height=34,Background=B("#222528"),LastChildFill=true};
        var singer=bar.Put(UI.Drop("",SingerMenu,"歌声音源を選択"),margin:5);
        singer.Width=144;singer.HorizontalContentAlignment=HorizontalAlignment.Stretch;singer.Height=25;singer.Background=B(Edge);
        var tune=bar.Put(UI.Drop("調声 ▾",Tuning,"音程・ビブラート・しゃくり・強弱"),Dock.Right,4);
        bar.Put(Btn("原音",PickAlias,"登録音源からエイリアスを選択",42,24,Edge),Dock.Right,1);
        TextBox input=null!;
        void Apply(){
            if(AssignLyrics(input.Text)>0){input.Text="";(compact?Roll:VocalRoll).Focus();RefreshVocal(true);}
        }
        bar.Put(Btn("反映",Apply,"選択中の音符へ順に割り当てます。未選択の場合は先頭から。",46,24,"#315957"),Dock.Right,4);
        bar.Put(Label("歌詞",12,Muted),margin:5);
        input=bar.Put(new TextBox{FontFamily=Face,FontSize=13,MaxLength=8000,Height=25,ToolTip="例　あしたは はれる　｜　複数音は空白区切り、ひらがなは連続入力も可"});
        input.PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Enter){Apply();e.Handled=true;}else if(e.Key==Key.Escape){(compact?Roll:VocalRoll).Focus();RefreshVocal(true);e.Handled=true;}};
        voiceTools.Add((bar,input,tune,singer,compact));return bar;
    }
    void RefreshVocal(bool force=false)
    {
        if(VocalRoll==null)return;
        bool on=Item.Vocal&&ClipSelection==null;
        var selected=Selected.Count==1?Selected.First():null;
        bool change=lastVocal!=Item;
        foreach(var (bar,text,tune,singer,compact) in voiceTools){
            bar.Visibility=on?Visibility.Visible:Visibility.Collapsed;
            if(!on)continue;
            singer.Content=Label(Item.SingerName+"  ▾",12,"#F4BAD9",true);
            tune.IsEnabled=Selected.Count>0;
            if(force||change||editLyric!=selected&&!text.IsKeyboardFocusWithin)
                text.Text=selected?.Lyric??"";
        }
        VocalRoll.Visibility=on?Visibility.Visible:Visibility.Collapsed;
        welcomeVoice.Visibility=on?Visibility.Collapsed:Visibility.Visible;
        vocalHint.Text=on?Audio.VoiceWarning??$"{ItemLabel}　｜　{PianoRoll.ToolTitle(Roll.Tool)}　・　ダブルクリックで歌詞を編集　・　選択した音に「調声」からビブラートやしゃくりを指定":
            "外部音源は展開済みのフォルダーを登録してください。内蔵デモでも試せます。";
        vocalHint.Foreground=B(Audio.VoiceWarning!=null&&on?Hot:Muted);vocalHint.ToolTip=vocalHint.Text;
        if(on&&change){VocalRoll.Start=Item.From/Bar*Bar;VocalRoll.Center();}
        if(on)VocalRoll.InvalidateVisual();
        editLyric=selected;lastVocal=on?Item:null;
    }
    ContextMenu VoiceItems()
    {
        var m=new ContextMenu();
        foreach(var (t,i) in Song.Tracks.Select((t,i)=>(t,i)))
        foreach(var (item,j) in t.Items.Select((it,j)=>(it,j)).Where(p=>p.it.Vocal)){
            var entry=new MenuItem{Header=$"{i+1:00}　{t.Name}　/　{item.Title}",InputGestureText=Position(item.From)};
            entry.Click+=(_,_)=>SelectPart(i,j);m.Items.Add(entry);
        }
        if(m.Items.Count==0)m.Items.Add(new MenuItem{Header="歌声アイテムはありません",IsEnabled=false});
        return m;
    }
    ContextMenu SingerMenu()
    {
        var m=new ContextMenu();
        foreach(var r in VoiceLibrary.All){
            var entry=new MenuItem{Header=r.Name,InputGestureText=Item.Singer==r.Id?"✓":"",ToolTip=r.Folder==""?"内蔵デモ音声":r.Folder};
            entry.Click+=(_,_)=>UseSinger(r.Id);m.Items.Add(entry);
        }
        var add=new MenuItem{Header="音源フォルダーを登録…"};add.Click+=(_,_)=>RegisterVoice();m.Items.Add(new Separator());m.Items.Add(add);return m;
    }
    public void AddSinger(string? id=null,int? at=null)
    {
        var r=VoiceLibrary.All.Single(v=>v.Id==(id??defaultSinger));
        int pos=Math.Clamp(at??Song.GridAt(PositionTick,GridTicks),0,Limit-1);
        AddPart(new MusicItem{Singer=r.Id,SingerName=r.Name,Span=Math.Min(Prefs.ItemBars*Bar,Limit-pos)},pos);
        Workspace.Activate("utau");SetRollTool(RollTool.Draw);VocalRoll.Center();
    }
    public void UseSinger(string id)
    {
        var r=VoiceLibrary.All.Single(v=>v.Id==id);
        defaultSinger=id;
        if(ClipSelection!=null){AddSinger(id);return;}
        Edit(()=>{
            Item.Generator=null;Item.Singer=r.Id;Item.SingerName=r.Name;
            if(Item.Span==0&&Item.Notes.Count==0){Item.Tick=Math.Min(Limit-1,PositionTick);Item.Span=Math.Min(Bar*Prefs.ItemBars,Limit-Item.Tick);}
            foreach(var n in Item.Notes)n.Lyric??="あ";
        });
        RefreshVocal(true);
    }
    public async void RegisterVoice()
    {
        if(loading!=null||rendering!=null)return;
        var dlg=new OpenFolderDialog{Title="展開した歌声音源のフォルダーを選択（character.txt・oto.ini・WAV）"};
        if(dlg.ShowDialog(this)!=true)return;
        using var cts=loading=new();Busy(true);Status("歌声音源の原音設定を確認中…");
        try{
            var bank=await Task.Run(()=>VoiceBank.Open(dlg.FolderName,cts.Token),cts.Token);
            cts.Token.ThrowIfCancellationRequested();VoiceLibrary.Register(bank,!testing);
            defaultSinger=bank.Ref.Id;
            if(Item.Vocal&&ClipSelection==null)UseSinger(defaultSinger);else AddSinger();
            Status($"{bank.Ref.Name} を登録しました　｜　原音 {bank.Count} 種類");
        }catch(OperationCanceledException){Status("音源の登録を中止しました。");}
        catch(Exception e){Error(e);}finally{loading=null;Busy(false);}
    }
    public int AssignLyrics(string value)
    {
        if(Item.Drums||ClipSelection!=null)return 0;
        var notes=(Selected.Count==0?Item.Notes.AsEnumerable():Selected).OrderBy(n=>n.Tick).ThenBy(n=>n.Pitch).ToArray();
        if(notes.Length==0){Status("先に歌わせたい音の高さにノートを入力してください。");return 0;}
        string[] lyrics=Item.Vocal&&Selected.Count==1&&value.Trim().Length>0&&VoiceLibrary.Get(Item.Singer)?.Resolve(value.Trim(),notes[0].Pitch)!=null?[value.Trim()]:Kana.Split(value);
        if(lyrics.Length==0)return 0;
        if(Selected.Count==1&&lyrics.Length>1)notes=Item.Notes.OrderBy(n=>n.Tick).ThenBy(n=>n.Pitch).SkipWhile(n=>n!=notes[0]).ToArray();
        int count=Math.Min(notes.Length,lyrics.Length);
        if(lyrics.Any(t=>t.Length>128)){Status("1 音の歌詞は 128 文字までです。");return 0;}
        Edit(()=>{for(int j=0;j<count;j++)notes[j].Lyric=lyrics[j];});
        RefreshVocal(true);
        Status($"{count} 音に歌詞を反映しました。"+(count<lyrics.Length?$"　残り {lyrics.Length-count} 音分のノートが必要です。":""));
        return count;
    }
    public void EditLyric(Note n)
    {
        if(!Item.Vocal)return;
        Selected.Clear();Selected.Add(n);UpdateSelection();
        if(Prompt("歌詞・エイリアス（R は休符）",n.Lyric??"あ",128)?.Trim() is {Length:>0} text){
            Edit(()=>n.Lyric=text);RefreshVocal(true);Preview(n.Pitch,n.Velocity);
        }
    }
    ContextMenu Tuning()
    {
        if(Selected.Count==0)return MenuOf(("ノートを選択してください","",null));
        var n=Selected.First();
        void Set(string name,int start,int min,int max,Action<Note,int> set){
            if(Number(name,start,min,max) is int value)ChangeNotes(note=>set(note,value));
        }
        return MenuOf(("歌詞を変更…",n.Lyric??"あ",()=>EditLyric(n)),
            ("音程を微調整…",n.Detune+" cent",()=>Set("音程（cent）",n.Detune,-1200,1200,(v,x)=>v.Detune=x)),
            ("ビブラート…",n.Vibrato+" cent",()=>Set("ビブラートの深さ（cent）",n.Vibrato,0,200,(v,x)=>v.Vibrato=x)),
            ("しゃくり・フォール…",n.Slide+" cent",()=>Set("歌い出しの音程差（cent）",n.Slide,-1200,1200,(v,x)=>v.Slide=x)),
            ("ベロシティ…",n.Velocity.ToString(),Velocity),("調声を初期化","",()=>ChangeNotes(v=>v.Detune=v.Vibrato=v.Slide=0)));
    }
    void PickAlias()
    {
        var names=VoiceLibrary.Get(Item.Singer)?.Aliases.Order().ToArray()??["あ","い","う","え","お","ん","か","さ","な","は","ま","ら","ー","R"];
        var panel=new StackPanel();panel.Put(Label("原音名を検索して選択",13,Muted));
        var filter=panel.Put(new TextBox{Height=27,Margin=new(0,5,0,6)});
        var list=panel.Put(new ListBox{ItemsSource=names,Height=276,Background=B(Field),Foreground=B(Ink),BorderThickness=new(0)});
        filter.TextChanged+=(_,_)=>list.ItemsSource=names.Where(n=>n.Contains(filter.Text,StringComparison.OrdinalIgnoreCase)).ToArray();
        var box=Dialog("原音を選択　｜　"+Item.SingerName,panel,380);
        list.MouseDoubleClick+=(_,_)=>{if(list.SelectedItem!=null)box.DialogResult=true;};
        if(box.ShowDialog()==true&&list.SelectedItem is string lyric){
            if(Selected.Count==0){foreach(var v in voiceTools)v.lyrics.Text=lyric;}
            else{ChangeNotes(n=>n.Lyric=lyric);RefreshVocal(true);Preview(Selected.First().Pitch);}
        }
    }
}
