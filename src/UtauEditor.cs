namespace OtoRoom;
public partial class Studio
{
    public PianoRoll VocalRoll {get;private set;}=null!;
    readonly TextBlock vocalHint=Label("",11.5,Muted);
    readonly List<(DockPanel bar,TextBox lyrics,Button tune,Button singer,bool compact)> voiceTools=[];
    readonly Grid vocalArea=new();
    readonly StackPanel welcomeVoice=new(){VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
    readonly TextBlock currentSinger=Label("",13,"#F4BAD9",true);
    readonly TextBlock voiceCount=Label("",12,Muted);
    static string defaultSinger=>VoiceLibrary.Default.Id;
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
        VocalRoll=new(this){Tool=Roll.Tool,Ghost=Roll.Ghost};
        var editor=new DockPanel{Background=B(Bg)};
        var files=Row();
        files.Put(HintFor(Btn(Pair("\uE8E5","音源を読み込む…",Accent,12),RegisterVoice,
            "UTAU 音源をこの PC にコピーして保存　｜　ZIP・UAR・character.txt・oto.ini・WAV"),"voiceRegister"));
        files.Put(UI.Icon("\uE8B7",RegisterVoiceFolder,"フォルダーから音源を読み込んで保存",29,15));
        var saved=Pair("\uE8F1","保存済み音源",Ink,12);saved.Put(voiceCount,margin:4);
        files.Put(HintFor(Btn(saved,()=>OpenVoices(),"登録した歌声の試聴・切り替え・既定の音源の設定"),"voiceList"));
        files.Put(Divider());
        files.Put(HintFor(Btn(Pair("\uE710","歌声アイテム",Ink,12),()=>AddSinger(),"再生位置に新しい歌声を追加"),"newVoice"));
        files.Put(UI.Drop("パート ▾",VoiceItems,"歌声アイテムを選択"));
        files.Put(UI.Drop("UST ▾",()=>MenuOf(("UST を読み込む…",ShortcutText("ustIn"),ImportUst),
            ("UST を書き出す…",ShortcutText("ustOut"),Item.Vocal&&ClipSelection==null?ExportUst:null)),"歌詞とメロディの読み込み・保存"));
        var tools=Row();RollButtons(tools);GhostToggle(tools);NoteUnits(tools);ZoomButtons(tools,VocalRoll);
        editor.Put(VoiceControls(false),Dock.Top);
        editor.Put(vocalHint,Dock.Bottom,8).Height=22;
        vocalArea.Put(VocalRoll);
        vocalArea.Put(new ScrollViewer{Content=welcomeVoice,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Focusable=false});
        welcomeVoice.Margin=new(8);
        welcomeVoice.Put(Label("UTAU で歌声を作成",17,Ink,true)).HorizontalAlignment=HorizontalAlignment.Center;
        var guide=welcomeVoice.Put(Label("音源ファイルやフォルダーをここにドロップして保存できます。",12,Muted));
        guide.Margin=new(0,6,0,10);guide.TextWrapping=TextWrapping.Wrap;guide.TextAlignment=TextAlignment.Center;
        var picker=new DockPanel();picker.Put(Glyph("\uE720",14,"#F4BAD9"),margin:5);picker.Put(Glyph("\uE70D",10),Dock.Right,5);
        picker.Put(currentSinger);
        var choose=welcomeVoice.Put(Btn(picker,()=>OpenVoices(),"保存した音源を選ぶ",double.NaN,28,Field));
        choose.HorizontalContentAlignment=HorizontalAlignment.Stretch;choose.Margin=new(0,0,0,6);
        var row=welcomeVoice.Put(new WrapPanel{HorizontalAlignment=HorizontalAlignment.Center});
        row.Put(Btn("＋ 歌声アイテムを追加",()=>AddSinger(),null,149,27,"#33675F"),margin:2);
        row.Put(Btn("選択中の楽器を歌声に変更",()=>UseSinger(defaultSinger),"ノートを引き継いで歌声にします",175,27,Edge),margin:2);
        var demos=welcomeVoice.Put(new WrapPanel{HorizontalAlignment=HorizontalAlignment.Center,Margin=new(0,6,0,0)});
        demos.Put(UI.Drop("既存の歌声を開く ▾",VoiceItems));
        demos.Put(Btn("歌声デモを開く",OpenVoiceDemo,"内蔵音源で作った「ひかりのつぶ」を開きます。",120,26,Field),margin:3);
        editor.Put(vocalArea);
        var panel=WithTools(WithTools(editor,tools),files);
        var captions=rollButtons.Where(b=>b.button.Parent==tools).Select(b=>b.text).ToArray();
        panel.SizeChanged+=(_,_)=>{
            foreach(var text in captions)text.Visibility=panel.ActualWidth<420?Visibility.Collapsed:Visibility.Visible;
            vocalHint.Visibility=panel.ActualHeight<260?Visibility.Collapsed:Visibility.Visible;
        };
        panel.AllowDrop=true;
        panel.PreviewDragOver+=(_,e)=>{
            if(e.Data.GetData(DataFormats.FileDrop) is string[] {Length:1} paths&&VoiceStorage.Accepts(paths[0])){
                e.Effects=DragDropEffects.Copy;e.Handled=true;
            }
        };
        panel.PreviewDrop+=(_,e)=>{
            if(e.Data.GetData(DataFormats.FileDrop) is not string[] {Length:1} paths)return;
            if(Path.GetExtension(paths[0]).Equals(".ust",StringComparison.OrdinalIgnoreCase)){
                e.Handled=true;LoadUst(paths[0]);return;
            }
            if(VoiceStorage.Accepts(paths[0])){e.Handled=true;OpenVoices(paths[0]);}
        };
        Workspace.AddPanel("utau","UTAU エディター","\uE720",panel,Row());
        RefreshVoiceList();
    }
    void RefreshVoiceList()
    {
        var voices=VoiceLibrary.All;
        var current=voices.First(v=>v.Preferred);
        voiceCount.Text="("+(voices.Length-1)+")";
        currentSinger.Text=current.Name;currentSinger.ToolTip=current.Name;
    }
    DockPanel VoiceControls(bool compact)
    {
        var bar=new DockPanel{Height=34,Background=B("#222528"),LastChildFill=true};
        var singer=bar.Put(UI.Drop("",SingerMenu,"歌声音源を選択"),margin:5);
        var caption=new DockPanel();caption.Put(Glyph("\uE70D",10),Dock.Right,2);caption.Put(Label("",12,"#F4BAD9",true));
        singer.Content=caption;singer.Width=164;singer.HorizontalContentAlignment=HorizontalAlignment.Stretch;singer.Height=25;singer.Background=B(Edge);
        var tune=bar.Put(UI.Drop("調声 ▾",Tuning,"音程・ビブラート・しゃくり・強弱"),Dock.Right,4);
        var alias=bar.Put(Btn("原音",PickAlias,"登録音源からエイリアスを選択",42,24,Edge),Dock.Right,1);
        TextBox input=null!;
        void Apply(){
            if(AssignLyrics(input.Text)>0){input.Text="";(compact?Roll:VocalRoll).Focus();RefreshVocal(true);}
        }
        bar.Put(Btn("反映",Apply,"選択中の音符へ順に割り当てます。未選択の場合は先頭から。",46,24,"#315957"),Dock.Right,4);
        var title=bar.Put(Label("歌詞",12,Muted),margin:5);
        input=bar.Put(new TextBox{FontFamily=Face,FontSize=13,MaxLength=8000,Height=25,ToolTip="例　あしたは はれる　｜　複数音は空白区切り、ひらがなは連続入力も可"});
        input.PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Enter){Apply();e.Handled=true;}else if(e.Key==Key.Escape){(compact?Roll:VocalRoll).Focus();RefreshVocal(true);e.Handled=true;}};
        bar.SizeChanged+=(_,_)=>{
            double w=bar.ActualWidth;
            singer.Width=Math.Clamp(w*.3,78,247);
            title.Visibility=w>=430?Visibility.Visible:Visibility.Collapsed;
            alias.Visibility=w>=335?Visibility.Visible:Visibility.Collapsed;
            tune.Visibility=w>=285?Visibility.Visible:Visibility.Collapsed;
        };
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
            var name=(TextBlock)((DockPanel)singer.Content).Children[1];
            if(name.Text!=Item.SingerName){name.Text=Item.SingerName;singer.ToolTip=Item.SingerName+"　｜　歌声音源を選択";}
            tune.IsEnabled=Selected.Count>0;
            if(force||change||editLyric!=selected&&!text.IsKeyboardFocusWithin)
                text.Text=selected?.Lyric??"";
        }
        VocalRoll.Visibility=on?Visibility.Visible:Visibility.Collapsed;
        ((UIElement)vocalArea.Children[1]).Visibility=on?Visibility.Collapsed:Visibility.Visible;
        vocalHint.Text=on?Audio.VoiceWarning??$"{PianoRoll.ToolTitle(VocalRoll.Tool)}　｜　{(Selected.Count>0?$"{Selected.Count} 音を選択中　・　":"")}{PianoRoll.ToolInfo(VocalRoll.Tool)}　・　ダブルクリックで歌詞を編集":
            "音源を読み込むとこの PC に保存されます。内蔵デモでも試せます。";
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
        m.Items.Add(new Separator());
        void Command(string label,Action click){
            var option=new MenuItem{Header=label};option.Click+=(_,_)=>click();m.Items.Add(option);
        }
        Command("保存済み音源を開く…",()=>OpenVoices());
        Command("ファイルから読み込んで保存…",RegisterVoice);
        Command("フォルダーから読み込んで保存…",RegisterVoiceFolder);return m;
    }
    public void AddSinger(string? id=null,int? at=null)
    {
        var r=id==null?VoiceLibrary.Default:VoiceLibrary.All.Single(v=>v.Id==id);
        int pos=Math.Clamp(at??Song.GridAt(PositionTick,GridTicks),0,Limit-1);
        AddPart(new MusicItem{Singer=r.Id,SingerName=r.Name,Span=Math.Min(Prefs.ItemBars*Bar,Limit-pos)},pos);
        Workspace.Activate("utau");VocalRoll.Center();
    }
    public void UseSinger(string id)
    {
        var r=VoiceLibrary.All.Single(v=>v.Id==id);
        if(ClipSelection!=null){AddSinger(id);return;}
        Edit(()=>{
            Item.Generator=null;Item.Singer=r.Id;Item.SingerName=r.Name;
            if(Item.Span==0&&Item.Notes.Count==0){Item.Tick=Math.Min(Limit-1,PositionTick);Item.Span=Math.Min(Bar*Prefs.ItemBars,Limit-Item.Tick);}
            foreach(var n in Item.Notes)n.Lyric??="あ";
        });
        RefreshVocal(true);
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
