namespace OtoRoom;

public partial class Studio
{
    static string DemoKeysPath=>Path.Combine(ExampleVstDirectory,"RoomKeys.vst3");
    public async Task<Effect?> TryKeys(string? path=null)
    {
        var file=path??DemoKeysPath;
        if(await RegisterVst([file])==0)return null;
        var absolute=VstCatalog.Resolve(file);
        if(Catalog.Items.FirstOrDefault(r=>r.Instrument&&r.Name=="Room Keys"&&
           string.Equals(r.Path,absolute,StringComparison.OrdinalIgnoreCase)) is not {} instrument)return null;
        return await UseVst(instrument,ClipSelection!=null||Item.Vocal||Item.Generator is {} other&&other.External?.Id!=instrument.Id);
    }
    ContextMenu VocaloidMenu()
    {
        var m=MenuOf((VocaloidAction,ShortcutText("vocaloid7"),StartVocaloid7),
            ("VOCALOID7 の接続ガイド…",ShortcutText("vocaloid7Guide"),()=>Vocaloid7Guide()),
            ("歌詞付き MIDI を書き出す…",ShortcutText("vocaloid7Midi"),VocaloidMelody),
            ("歌詞を流し込む…",ShortcutText("vocaloid7Lyrics"),ClipSelection==null&&!Item.Drums&&Item.Notes.Count>0&&SequencerNotes==null?VocaloidLyrics:null),
            ("-","",null),("AI 調声…","",CanAutoTune?OpenAutoTuning:null),
            ("歌声の変換　UTAU ⇄ VOCALOID7…","",CanConvertVoice?ConvertVoice:null),
            ("鼻歌を録音して採譜…","",RecordHumming),
            ("選択した音声を採譜…","",ClipSelection!=null?()=>_=Transcribe(ClipSelection):null),
            ("音声ファイルから採譜…","",OpenHumming),
            ("-","",null),("初音ミクなどの接続ガイド…",ShortcutText("vocalGuide"),VocaloidGuide),
            ("VST3 音源ファイルを登録…","",()=>ChooseVst(false,true)),("VST3 音源フォルダーを登録…","",()=>ChooseVst(true,true)));
        ((MenuItem)m.Items[0]).Header=Pair("\uE968",VocaloidAction,Accent);
        ((MenuItem)m.Items[0]).ToolTip=VocaloidReady?"接続中のトラックと編集タブを開きます。":"VOCALOID7VSTi.vst3 を検出して曲頭から接続します。";
        ((MenuItem)m.Items[2]).ToolTip="選択ノート、アイテムまたはトラックの歌詞・音程・タイミングを VOCALOID7 用に保存";
        var piano=new MenuItem{Header=Pair("\uE8F1","ピアノロールで編集",Accent),ToolTip="VOCALOID7 のパートを選び、歌詞や調声を同期します"};
        piano.Click+=(_,_)=>OpenVocaloidPiano();m.Items.Insert(1,piano);
        if(Directory.Exists(DemoKeysPath)){
            var test=new MenuItem{Header="付属音源 Room Keys で接続を試す",ToolTip="選択した楽器アイテムの音を付属のキーボードに変更します。歌声・外部音源・音声の場合は新規追加します。"};
            test.Click+=async(_,_)=>await TryKeys();m.Items.Add(test);
        }
        m.Items.Add(new Separator());
        if(ClipSelection==null&&Item.Generator is {} instrument&&!Vocaloid7.IsEditor(instrument)){
            var current=new MenuItem{Header="専用画面を開く　"+instrument.Info.Name};
            current.Click+=async(_,_)=>await ShowVst(instrument);m.Items.Add(current);
            var controls=new MenuItem{Header="公開パラメーターを表示"};
            controls.Click+=async(_,_)=>await ShowVst(instrument,true);m.Items.Add(controls);
            m.Items.Add(new Separator());
        }
        var entries=Catalog.Items.Where(r=>r.Instrument).ToArray();
        if(entries.Length>0){
            var extra=new MenuItem{Header="新しいアイテムとして追加"};
            var remove=new MenuItem{Header="登録を解除"};
            foreach(var r in entries){
                var forget=new MenuItem{Header=r.Name};forget.Click+=(_,_)=>Unregister(r);remove.Items.Add(forget);
                if(Vocaloid7.IsEditor(r))continue;
                var k=new MenuItem{Header=r.Name,InputGestureText=ClipSelection==null&&Item.Generator?.External?.Id==r.Id?"✓":"適用",ToolTip=r.Vendor+"　"+r.Path};
                k.Click+=async(_,_)=>await UseVst(r);m.Items.Add(k);
                var create=new MenuItem{Header=r.Name};create.Click+=async(_,_)=>await UseVst(r,true);extra.Items.Add(create);
            }
            if(extra.Items.Count>0)m.Items.Add(extra);
            m.Items.Add(remove);
        }
        m.Items.Add(new Separator());
        var singer=new MenuItem{Header="UTAU エディター",InputGestureText=ShortcutText("utau")};
        singer.Click+=(_,_)=>Workspace.Activate("utau");m.Items.Add(singer);
        return m;
    }
    public FrameworkElement VocalGuideContent(Action<Action> act)
    {
        var panel=new StackPanel{Margin=new(20,15,20,17)};
        panel.Put(Label("初音ミクなどの歌声音源を使う",18,Ink,true)).Margin=new(0,0,0,4);
        panel.Put(Label("Windows x64　・　VST3 インストゥルメント",12,Accent));
        panel.Put(Btn("VOCALOID7 Editor の接続ガイドを開く　›",()=>act(()=>Vocaloid7Guide()),null,double.NaN,30,"#2A645C")).Margin=new(0,8,0,0);
        void Step(string title,string body){
            panel.Put(Label(title,13.5,Ink,true)).Margin=new(0,14,0,4);
            var text=panel.Put(Label(body,12.5,Muted));text.TextWrapping=TextWrapping.Wrap;text.LineHeight=20;
        }
        Step("1　対応するエディターと歌声ライブラリを準備",
            "初音ミク V6 を使うには、対応する VOCALOID エディターとボイスバンクをインストールして認証します。VOCALOID6 Editor Lite は単体起動専用です。エディターの VST3 対応を確認してください。");
        Step("2　エディターのプラグインを登録",
            "通常は C:\\Program Files\\Common Files\\VST3 にあります。拡張子が .vst3 のファイルまたは同名のフォルダーを選択します。信頼できる提供元のプラグインを使ってください。");
        var add=panel.Put(Row());add.Margin=new(0,6,0,0);
        add.Put(Btn("ファイルを選択…",()=>act(()=>ChooseVst(false,true)),null,150,27,"#2A645C"));
        add.Put(Btn("フォルダーを選択…",()=>act(()=>ChooseVst(true,true)),null,155,27,Edge),margin:5);
        if(Directory.Exists(DemoKeysPath)){
            var demo=panel.Put(Btn("付属の鍵盤音源 Room Keys を試す",()=>act(()=>_=TryKeys()),"選択中の内蔵楽器を変更し、専用画面を開きます。元に戻すには Ctrl+Z。",277,27,Field));
            demo.Margin=new(0,4,0,0);demo.HorizontalAlignment=HorizontalAlignment.Left;
        }
        Step("3　アイテムに接続して歌詞を編集",
            "対象を選び「ボーカロイド」から登録した音源名を押します。専用画面で歌手を選び、歌詞とメロディを入力します。ノートを受信する音源ではピアノロールでも演奏できます。エディター内で譜面を持つ音源は、必要に応じて MIDI を受け渡してください。");
        Step("4　位置と長さを合わせて再生",
            "アイテムの先頭が音源内の 1 小節目です。長さはプロパティで指定できます。OtoRoom は再生位置・テンポ・拍子を VST3 で送ります。ARA2 には未対応です。接続できない場合はエディターから WAV を書き出し、音声素材に読み込めます。");
        panel.Put(Label("公式ページのアドレスをコピー",11.5,Muted)).Margin=new(0,12,0,3);
        var links=panel.Put(Row());
        foreach(var (text,url) in new[]{("VOCALOID6 仕様","https://www.vocaloid.com/vocaloid6/specs/"),("初音ミク V6","https://sonicwire.com/product/virtualsinger/special/miku-v6"),("重音テト UTAU 音源","https://kasaneteto.jp/utau/")})
            links.Put(Btn(Label(text,12,Accent),()=>{try{Clipboard.SetText(url);Status("コピーしました　"+url);}catch(Exception e){Error(e);}},url,double.NaN,25,Field),margin:2);
        return panel;
    }
    void VocaloidGuide()
    {
        var dlg=new Window{Owner=this,Icon=Logo(),Title="ボーカロイド　｜　接続ガイド",Width=575,Height=Math.Min(712,SystemParameters.WorkArea.Height*.91),
            MinWidth=380,MinHeight=325,WindowStartupLocation=WindowStartupLocation.CenterOwner,ShowInTaskbar=false,
            Background=B(Bg),Foreground=B(Ink),FontFamily=Face};
        Action? action=null;
        var body=new DockPanel();
        body.Put(Btn("閉じる",dlg.Close,null,86,26,Edge),Dock.Bottom).Margin=new(0,0,0,10);
        body.Put(new ScrollViewer{Content=VocalGuideContent(a=>{action=a;dlg.Close();}),VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        dlg.Content=body;dlg.ShowDialog();action?.Invoke();
    }
    void ConnectInstrument(Effect fx,bool create)
    {
        int at=Math.Min(Limit-1,Song.GridAt(PositionTick,GridTicks));
        if(create)AddPart(new MusicItem{Generator=fx,Span=Math.Min(Song.BarSpan(at,Prefs.ItemBars),Limit-at)},at);
        else Edit(()=>{
            Item.Singer=Item.SingerName="";Item.Generator=fx;
            if(Item.Span==0&&Item.Notes.Count==0){Item.Tick=at;Item.Span=Math.Min(Song.BarSpan(at,Prefs.ItemBars),Limit-at);}
        });
        Workspace.Activate("track");
    }
}
