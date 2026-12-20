namespace OtoRoom;
public partial class Studio
{
    public PianoRoll VocalRoll {get;private set;}=null!;
    readonly TextBlock vocalHint=Label("",11.5,Muted);
    readonly Grid vocalArea=new();
    readonly StackPanel welcomeVoice=new(){VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
    readonly TextBlock currentSinger=Label("",13,"#F4BAD9",true);
    readonly TextBlock voiceCount=Label("",12,Muted);
    internal VoiceRef[] Singers {
        get{
            var saved=VoiceLibrary.All;
            var local=Work?.LocalVoices??[];
            if(local.Length==0)return saved;
            var originals=saved.ToDictionary(v=>v.Id);
            return local.Select(v=>v with{Preferred=originals.GetValueOrDefault(v.Id)?.Preferred??false})
                .Concat(saved).DistinctBy(v=>v.Id).ToArray();
        }
    }
    VoiceRef DefaultVoice {
        get{
            var voices=Singers;
            return voices.FirstOrDefault(v=>v.Preferred)??voices.FirstOrDefault()??VoiceLibrary.Unassigned;
        }
    }
    VoiceRef SingerById(string id)=>Singers.FirstOrDefault(v=>v.Id==id)??VoiceLibrary.Unassigned;
    VoiceRef ImportSinger=>Item.Vocal&&Item.Singer!=VoiceLibrary.Demo?SingerById(Item.Singer):DefaultVoice;
    string defaultSinger=>DefaultVoice.Id;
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
        WatchVoiceTab(Roll);WatchVoiceTab(VocalRoll);
        var editor=new DockPanel{Background=B(Bg)};
        var files=Row();
        files.Put(Btn("全選択",()=>SelectAllVocals(false),"この歌声アイテムの全ノートを選択",64,25,Edge),margin:2);
        files.Put(HintFor(Btn("歌詞一括",OpenBatchLyrics,"選択範囲・アイテム・同じトラックの歌声を一括変更",74,25,"#593E54"),"lyricBatch"),margin:2);
        deliveryButton=HintFor(Btn("選択調声 ▾",OpenDeliveryMenu,"選択した音符だけを「ささやく」「感情を込めて」などの歌い方に変更します",96,25,"#28514D"),"delivery");
        files.Put(deliveryButton,margin:2);
        files.Put(Btn("歌声の変換…",ConvertVoice,"UTAU から VOCALOID7 に音符と歌詞・調声をコピー",98,25,"#315957"),margin:2);
        files.Put(HintFor(Btn("歌唱表現",()=>OpenExpression(),"感情カーブ・自動ブレス・ハモリ・人間らしさ",77,25,"#563A50"),"expression"),margin:2);
        files.Put(Divider());
        files.Put(HintFor(Btn(Pair("\uE8E5","音源を読み込む…",Accent,12),RegisterVoice,
            "UTAU 音源をこの PC にコピーして保存　｜　ZIP・UAR・character.txt・oto.ini・WAV"),"voiceRegister"));
        files.Put(UI.Icon("\uE8B7",RegisterVoiceFolder,"フォルダーから音源を読み込んで保存",29,15));
        var saved=Pair("\uE8F1","保存済み音源",Ink,12);saved.Put(voiceCount,margin:4);
        files.Put(HintFor(Btn(saved,()=>OpenVoices(),"登録した歌声の試聴・切り替え・既定の音源の設定"),"voiceList"));
        files.Put(Divider());
        files.Put(HintFor(Btn(Pair("\uE710","歌声アイテム",Ink,12),()=>AddSinger(),"再生位置に新しい歌声を追加"),"newVoice"));
        files.Put(UI.Drop("パート ▾",VoiceItems,"歌声アイテムを選択"));
        files.Put(UI.Drop("UST ▾",()=>MenuOf(("UST を読み込む…",ShortcutText("ustIn"),ImportUst),
            ("UST をテンポ変化と一緒に読み込む…","",()=>ImportUst(true)),
            ("UST を書き出す…",ShortcutText("ustOut"),Item.Vocal&&ClipSelection==null?ExportUst:null)),"歌詞とメロディの読み込み・保存"));
        var tools=Row();RollButtons(tools);GhostToggle(tools);NoteUnits(tools);ZoomButtons(tools,VocalRoll);
        editor.Put(VoiceControls(false),Dock.Top);
        var foot=editor.Put(new DockPanel{Height=24,Background=B("#222528")},Dock.Bottom);
        missingLink.Foreground=B(Hot);missingLink.Click+=(_,_)=>NextMissing();
        remainingLink.Foreground=B(Accent);remainingLink.Click+=(_,_)=>ContinueLyrics(voiceTools.First(v=>!v.Compact).Lyrics);
        foot.Put(missingLink,Dock.Right,3);foot.Put(remainingLink,Dock.Right,3);
        foot.Put(vocalHint,margin:7);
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
        welcomeVoice.Put(UI.Drop("既存の歌声を開く ▾",VoiceItems)).HorizontalAlignment=HorizontalAlignment.Center;
        editor.Put(vocalArea);
        var panel=WithTools(WithTools(editor,tools),files);
        var captions=rollButtons.Where(b=>b.button.Parent==tools).Select(b=>b.text).ToArray();
        panel.SizeChanged+=(_,_)=>{
            foreach(var text in captions)text.Visibility=panel.ActualWidth<420?Visibility.Collapsed:Visibility.Visible;
            foot.Visibility=panel.ActualHeight<260?Visibility.Collapsed:Visibility.Visible;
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
        var voices=Singers;
        var current=DefaultVoice;
        voiceCount.Text="("+voices.Length+")";
        currentSinger.Text=voices.Length==0?"歌声音源を読み込む…":current.Name;currentSinger.ToolTip=currentSinger.Text;
    }
    DockPanel VoiceControls(bool compact)
    {
        var bar=new DockPanel{Height=34,Background=B("#222528"),LastChildFill=true};
        var singer=bar.Put(UI.Drop("",SingerMenu,"歌声音源を選択"),margin:4);
        var caption=new DockPanel();caption.Put(Glyph("\uE70D",10),Dock.Right,2);caption.Put(Label("",12,"#F4BAD9",true));
        singer.Content=caption;singer.Width=164;singer.HorizontalContentAlignment=HorizontalAlignment.Stretch;singer.Height=25;singer.Background=B(Edge);
        var auto=bar.Put(UI.Drop("自動調声 ▾",VoiceStyleMenu),Dock.Right,4);
        auto.Height=25;auto.Padding=new(2,0,2,0);auto.FontSize=12;
        var play=bar.Put(Btn("",PlayVoiceSelection,"歌声だけを試聴",93,25,Field),Dock.Right);
        var tune=bar.Put(HintFor(Btn("手動調声",OpenTuner,"ピッチを描く・しゃくり・ビブラート・強弱　｜　右クリックで数値メニュー",82,25,"#58384F"),"tune"),Dock.Right,3);
        tune.MouseRightButtonUp+=(_,e)=>{ShowMenu(tune,Tuning(),true);e.Handled=true;};
        tune.FontSize=12;tune.Height=25;tune.Width=82;tune.Padding=new(1);
        var alias=bar.Put(Btn("原音",PickAlias,"登録音源からエイリアスを選択",42,24,Edge),Dock.Right,1);
        var input=new TextBox{FontFamily=Face,FontSize=13,MaxLength=8000,Height=25,
            ToolTip="Enter で反映して次へ　・　Tab / Shift+Tab で移動　・　Esc で戻る\n例　あしたは はれる　｜　R は休符、[a か] は 1 音の原音名"};
        async void Apply(){
            if(await ApplyVocalText(input,false)>0&&(remainingItem!=Item||remaining.Length==0)){
                (compact?Roll:VocalRoll).Focus();RefreshVocal(true);
            }
        }
        var apply=bar.Put(Btn("反映",Apply,"選択した音符から順に歌詞を割り当てます。未選択なら先頭から。",46,24,"#315957"),Dock.Right,4);
        var next=bar.Put(UI.Icon("\uE76C",()=>NavigateLyric(1,input),"次の歌詞へ　Tab",22,11),Dock.Right);
        var title=bar.Put(Label("歌詞",12,Muted),margin:4);
        var back=bar.Put(UI.Icon("\uE76B",()=>NavigateLyric(-1,input),"前の歌詞へ　Shift+Tab",22,11));
        bar.Put(input);
        input.PreviewKeyDown+=(_,e)=>{
            if(e.Key==Key.Enter){_=ApplyVocalText(input,true);e.Handled=true;}
            else if(e.Key==Key.Tab&&(Keyboard.Modifiers&~ModifierKeys.Shift)==0){
                if(Keyboard.Modifiers==ModifierKeys.Shift)NavigateLyric(-1,input);
                else if(!string.IsNullOrWhiteSpace(input.Text)&&Selected.Count==1)_=ApplyVocalText(input,true);
                else NavigateLyric(1,input);
                e.Handled=true;
            }else if(e.Key==Key.Escape){(compact?Roll:VocalRoll).Focus();RefreshVocal(true);e.Handled=true;}
        };
        var controls=new VoiceBar(bar,input,tune,singer,auto,play,back,next,alias,compact);
        bar.SizeChanged+=(_,_)=>{
            double w=bar.ActualWidth;
            singer.Width=Math.Clamp(w*.195,67,205);
            singer.Visibility=w>=265?Visibility.Visible:Visibility.Collapsed;
            title.Visibility=w>=640?Visibility.Visible:Visibility.Collapsed;
            back.Visibility=next.Visibility=w>=455?Visibility.Visible:Visibility.Collapsed;
            tune.Visibility=w>=335?Visibility.Visible:Visibility.Collapsed;
            tune.Content=w>=550?"手動調声":Glyph("\uE9D9",14,"#FFC8DF");tune.Width=w>=550?76:29;
            apply.Visibility=w>=228?Visibility.Visible:Visibility.Collapsed;
            UpdateVoiceButtons(controls,Audio.PreviewSound==Synth.PhrasePreview);
        };
        voiceTools.Add(controls);return bar;
    }
    void RefreshVocal(bool force=false)
    {
        if(VocalRoll==null)return;
        RefreshVocaloidLyrics(force);
        bool on=Item.Vocal&&ClipSelection==null;
        var selected=Selected.Count==1&&Item.Notes.Contains(Selected.First())?Selected.First():null;
        bool change=lastVocal!=Item;
        deliveryButton.IsEnabled=on&&(Selected.Count>0&&DeliverySelection().Length>0||TrackHasBreaths());
        if(previewItem!=null&&(previewItem!=Item||!on))UpdatePhrasePreview();
        foreach(var controls in voiceTools){
            var text=controls.Lyrics;var singer=controls.Singer;
            controls.Bar.Visibility=on?Visibility.Visible:Visibility.Collapsed;
            if(!on)continue;
            var name=(TextBlock)((DockPanel)singer.Content).Children[1];
            if(name.Text!=Item.SingerName){name.Text=Item.SingerName;singer.ToolTip=Item.SingerName+"　｜　歌声音源を選択";}
            UpdateVoiceButtons(controls,Audio.PreviewSound==Synth.PhrasePreview);
            if(force||change||editLyric!=selected&&!text.IsKeyboardFocusWithin)
                text.Text=selected==null?"":selected.Lyric??"あ";
        }
        VocalRoll.Visibility=on?Visibility.Visible:Visibility.Collapsed;
        ((UIElement)vocalArea.Children[1]).Visibility=on?Visibility.Collapsed:Visibility.Visible;
        var voice=Audio.VoiceOf(Item);
        int missing=voice?.Missing.Count??0;
        missingLink.Visibility=on&&missing>0?Visibility.Visible:Visibility.Collapsed;
        missingLink.Content=$"原音なし {missing} 音　›";
        remainingLink.Visibility=on&&remainingItem==Item&&remaining.Length>0?Visibility.Visible:Visibility.Collapsed;
        remainingLink.Content=$"歌詞の続き {remaining.Length} 音";
        string info=selected==null?Selected.Count==0?$"全 {Item.Notes.Count} 音":$"{Selected.Count} 音を選択中":
            $"{Array.IndexOf(VocalOrder(),selected)+1} / {Item.Notes.Count} 音　{KeyName(selected.Pitch)}　{selected.Lyric??"あ"}";
        if(selected?.Delivery is {} direction)info+="　｜　"+direction.Hint;
        vocalHint.Text=on?voice?.Warning??$"{info}　｜　{PianoRoll.ToolTitle(VocalRoll.Tool)}　・　{PianoRoll.ToolInfo(VocalRoll.Tool)}　｜　歌詞欄で Enter を押すと次の音へ":
            "「音源を読み込む」から歌わせたい音源を登録してください。";
        vocalHint.Foreground=B(voice?.Warning!=null&&on?Hot:Muted);vocalHint.ToolTip=vocalHint.Text;
        if(on&&change){
            int tick=Item.Notes.MinBy(n=>n.Tick)?.Tick??Item.From;
            VocalRoll.Start=Roll.Start=Song.MeasureAt(tick).Start;VocalRoll.Center();Roll.Center();
            previousVoiceView=null;
        }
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
        foreach(var r in Singers){
            var entry=new MenuItem{Header=r.Name,InputGestureText=Item.Singer==r.Id?"✓":"",ToolTip=r.Folder};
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
        var r=id==null?DefaultVoice:SingerById(id);
        int pos=Math.Clamp(at??Song.GridAt(PositionTick,GridTicks),0,Limit-1);
        AddPart(new MusicItem{Singer=r.Id,SingerName=r.Name,Span=Math.Min(Song.BarSpan(pos,Prefs.ItemBars),Limit-pos)},pos);
        Workspace.Activate("utau");VocalRoll.Center();
    }
    public async void UseSinger(string id)
    {
        var r=SingerById(id);
        if(r==VoiceLibrary.Unassigned){OpenVoices();return;}
        if(ClipSelection!=null){AddSinger(id);return;}
        if(Item.Singer==id)return;
        void Change(MusicItem item){
            item.Generator=null;item.Singer=r.Id;item.SingerName=r.Name;item.ProjectVoice=Work?.Local(r.Id);
            if(item.Span==0&&item.Notes.Count==0){item.Tick=Math.Min(Limit-1,PositionTick);item.Span=Math.Min(Song.BarSpan(item.Tick,Prefs.ItemBars),Limit-item.Tick);}
            foreach(var n in item.Notes)n.Lyric??="あ";
        }
        void Apply(){
            Audio.StopPreview();Edit(()=>Change(Item));
            RefreshVocal(true);
            Status(Audio.VoiceOf(Item)?.Warning??$"{r.Name} に変更しました。");
        }
        if(!testing&&Item.Notes.Count>=8)await WarmVoiceEdit(Change,Apply);
        else Apply();
    }
    (Note[] Notes,string[] Words,HashSet<int> Breaks) LyricTargets(string value)
    {
        if(Item.Drums||ClipSelection!=null)return ([],[],[]);
        if(Vocaloid7.IsEditor(Item.Generator)&&!EditingVocaloid)return ([],[],[]);
        var notes=(Selected.Count==0?Item.Notes.AsEnumerable():EditingVocaloid?Item.Notes.Where(Selected.Contains):Item.Vocal?SelectedVoices():Selected).Where(n=>!n.GeneratedBreath).OrderBy(n=>n.Tick).ThenBy(n=>n.Pitch).ToArray();
        if(notes.Length==0){Status("先に歌わせたい音の高さにノートを入力してください。");return ([],[],[]);}
        var breaks=new HashSet<int>();
        string[] lyrics=Item.Vocal?Kana.SingingWords(value,Item.ResolveVoice(),notes[0].Pitch,breaks):EditingVocaloid?Kana.SingingWords(value,null,notes[0].Pitch):Kana.Split(value);
        if(lyrics.Any(t=>t.Length>128)){Status("1 音の歌詞は 128 文字までです。");return ([],[],[]);}
        if(Selected.Count==1&&lyrics.Length>1)notes=VocalOrder().Where(n=>!n.GeneratedBreath).SkipWhile(n=>n!=notes[0]).ToArray();
        return (notes,lyrics,breaks);
    }
    public int AssignLyrics(string value)=>AssignLyrics(LyricTargets(value));
    async Task<int> SubmitLyrics(string value)
    {
        var edit=LyricTargets(value);
        int count=Math.Min(edit.Notes.Length,edit.Words.Length);
        if(!testing&&Item.Vocal&&count>=8){
            // Keep a stable mapping when selection order differs from the
            // underlying note list. Cancel leaves both lyrics and undo intact.
            var words=new Dictionary<Note,string>();
            for(int i=0;i<count;i++)if(edit.Notes[i].Lyric!=edit.Words[i])words[edit.Notes[i]]=edit.Words[i];
            if(words.Count>=8){
                int assigned=0;
                await WarmNotes(words.Keys,(note,copy)=>copy.Lyric=words[note],()=>assigned=AssignLyrics(edit));
                return assigned;
            }
        }
        return AssignLyrics(edit);
    }
    int AssignLyrics((Note[] Notes,string[] Words,HashSet<int> Breaks) edit)
    {
        var (notes,lyrics,breaks)=edit;
        int count=Math.Min(notes.Length,lyrics.Length);
        if(count==0)return 0;
        if(Item.Vocal||EditingVocaloid){
            remainingBreaks=breaks.Where(k=>k>=count).Select(k=>k-count).ToHashSet();
            remaining=lyrics[count..];remainingItem=remaining.Length==0?null:Item;
        }
        Edit(()=>{for(int j=0;j<count;j++){SetSyllable(notes[j],lyrics[j]);notes[j].PhraseBreak=breaks.Contains(j);}});
        RefreshVocal(true);
        Status($"{count} 音に歌詞を反映しました。"+(count<lyrics.Length?$"　残り {lyrics.Length-count} 音分のノートが必要です。":""));
        return count;
    }
    public void EditLyric(Note n)
    {
        if(EditingVocaloid&&Item.Notes.Contains(n)){
            Workspace.Activate("roll");
            FocusLyric(n,vocaloidLyrics);return;
        }
        if(!Item.Notes.Contains(n)&&NoteOwner(n) is {Vocal:true} owner)FocusRollItem(owner);
        if(!Item.Vocal||!Item.Notes.Contains(n))return;
        Selected.Clear();Selected.Add(n);UpdateSelection();
        if(Prompt("歌詞・エイリアス（R は休符）",n.Lyric??"あ",128)?.Trim() is {Length:>0} text){
            Edit(()=>n.Lyric=text);RefreshVocal(true);Preview(n.Pitch,n.Velocity);
        }
    }
    ContextMenu Tuning()
    {
        if(SelectedVoices().FirstOrDefault() is not {} n)return MenuOf(("手動調声を開く",ShortcutText("tune"),OpenTuner));
        void Set(string name,int start,int min,int max,Action<Note,int> set){
            if(Number(name,start,min,max) is int value)TuneSelected(note=>set(note,value));
        }
        return MenuOf(("手動調声を開く",ShortcutText("tune"),OpenTuner),("歌詞を変更…",n.Lyric??"あ",()=>EditLyric(n)),
            ("歌詞を一括変更…",ShortcutText("lyricBatch"),OpenBatchLyrics),
            ("選択末尾でフレーズを区切る","",()=>MarkVoiceBreak(true)),("選択内の区切りを外す","",()=>MarkVoiceBreak(false)),
            ("音程を微調整…",n.Detune+" cent",()=>Set("音程（cent）",n.Detune,-1200,1200,(v,x)=>v.Detune=x)),
            ("ビブラート…",n.Vibrato+" cent",()=>Set("ビブラートの深さ（cent）",n.Vibrato,0,200,(v,x)=>{v.Vibrato=x;v.ApplyTuning(v.Tune with{Straight=x==0});})),
            ("しゃくり・フォール…",n.Slide+" cent",()=>Set("歌い出しの音程差（cent）",n.Slide,-1200,1200,(v,x)=>{v.Slide=x;v.ApplyTuning(v.Tune with{NoScoop=x==0});})),
            ("ベロシティ…",n.Velocity.ToString(),()=>Set("ベロシティ",n.Velocity,1,127,(v,x)=>v.Velocity=x)),("調声を初期化","",()=>TuneSelected(v=>v.ClearTuning())));
    }
    internal void PickAlias()
    {
        var names=Item.ResolveVoice()?.Aliases.Order().ToArray()??["あ","い","う","え","お","ん","か","さ","な","は","ま","ら","ー","R"];
        var panel=new StackPanel();panel.Put(Label("原音名を検索して選択",13,Muted));
        var filter=panel.Put(new TextBox{Height=27,Margin=new(0,5,0,6)});
        var list=panel.Put(new ListBox{ItemsSource=names,Height=276,Background=B(Field),Foreground=B(Ink),BorderThickness=new(0)});
        filter.TextChanged+=(_,_)=>list.ItemsSource=names.Where(n=>n.Contains(filter.Text,StringComparison.OrdinalIgnoreCase)).ToArray();
        var box=Dialog("原音を選択　｜　"+Item.SingerName,panel,380);
        list.MouseDoubleClick+=(_,_)=>{if(list.SelectedItem!=null)box.DialogResult=true;};
        if(box.ShowDialog()==true&&list.SelectedItem is string lyric){
            if(Selected.Count==0){foreach(var v in voiceTools)v.Lyrics.Text=lyric;}
            else if(SelectedVoices().FirstOrDefault() is {} note){
                TuneSelected(n=>n.Lyric=lyric);RefreshVocal(true);Preview(note.Pitch,note.Velocity,note);
            }
        }
    }
}
