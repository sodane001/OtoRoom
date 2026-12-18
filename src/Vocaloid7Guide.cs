namespace OtoRoom;

public partial class Studio
{
    static string DemoMidiPath=>Path.Combine(AppContext.BaseDirectory,"VOCALOID7 サンプル","ひかりのつぶ.mid");
    void VocaloidDemo()
    {
        if(loading!=null||rendering!=null||!Confirm())return;
        Reset(Song.VocaloidBacking(),"ひかりのつぶ  (VOCALOID7 伴奏)",null);
        Status("見本の歌声は消音中です。「ボーカロイド」から VOCALOID7 に接続してサンプル MIDI を読み込んでください。");
    }
    void CopyVocaloidExample()
    {
        try{Clipboard.SetText(DemoMidiPath);Status("サンプル MIDI のパスをコピーしました。VOCALOID7 の MIDI 読み込み画面のファイル名に貼り付けてください。");}
        catch(Exception e){Status(e.Message);}
    }
    public FrameworkElement Vocaloid7GuideContent(Action<Action> act,string? error=null)
    {
        string? path=Vocaloid7.Find(Catalog);
        var live=VocaloidReady;
        bool enabled=path!=null||live;
        var root=new StackPanel{Margin=new(18,16,18,14)};
        var top=root.Put(new DockPanel{Height=32});
        top.Put(Label("VST3   /   Windows x64",12,Muted,true),Dock.Right);
        top.Put(Label(Vocaloid7.Title,21,Ink,true));
        var card=new StackPanel{Margin=new(11,8,11,10)};
        root.Put(Box(card,Field)).Margin=new(0,9,0,13);
        var line=card.Put(new DockPanel{Height=24});
        if(path!=null)line.Put(Label(Vocaloid7.VersionOf(path),12,Muted,true),Dock.Right);
        string place=VocaloidSlot is {} p?$"　トラック {p.Track+1:00}　{Song.Tracks[p.Track].Name}":"";
        line.Put(Label(live?"●  接続中"+place:enabled?"●  VOCALOID7 VSTi を検出"+place:"○  VST3 音源が見つかりません",13,enabled?Accent:"#FFBE70",true));
        void Text(Panel panel,string value,string color=Muted,double size=12.5){
            var body=panel.Put(Label(value,size,color));body.TextWrapping=TextWrapping.Wrap;body.LineHeight=20;body.TextTrimming=TextTrimming.None;
        }
        Text(card,path??Path.Combine(Vocaloid7.SystemFolder,Vocaloid7.FileName),Muted,11.8);
        if(error!=null)Text(card,error,Hot);
        else if(VocaloidEffect is {} fx&&Audio.Plugins.Problem(fx) is {} issue)Text(card,issue,"#FFBE70");
        var actions=card.Put(new DockPanel{Margin=new(0,8,0,0)});
        if(!live)actions.Put(Btn("場所を指定…",()=>act(SelectVocaloidFile),"別の場所の VOCALOID7VSTi.vst3 を選択",112,30,Edge),Dock.Right).Margin=new(5,0,0,0);
        actions.Put(Btn(enabled?VocaloidAction:"プラグインを再検索",()=>act(StartVocaloid7),null,double.NaN,30,"#2A645C"));
        void Step(string number,string heading,string text){
            var row=root.Put(new DockPanel{Margin=new(0,0,0,12)});
            var marker=row.Put(Box(Label(number,12,Accent,true,Mono),"#203F3C",0,5));
            marker.VerticalAlignment=VerticalAlignment.Top;marker.Margin=new(0,0,10,0);
            var content=row.Put(new StackPanel());
            content.Put(Label(heading,13.8,Ink,true)).Margin=new(0,1,0,4);
            Text(content,text);
        }
        Step("01","音源を準備する",
            "通常版のエディターとボイスバンクが必要です。確認画面が出たらヤマハの案内に沿って操作してください。Editor Lite は単体専用です。接続に使うファイルは VOCALOID7VSTi.vst3 です。");
        Step("02","OtoRoom 内で歌声を編集する",
            "初回は歌声トラックと「VOCALOID7 Editor」タブが開きます。タブをドラッグして移動し、「広く表示」で拡大できます。歌詞や音符の編集、.vprx の読み込みはタブ内の VOCALOID7 で行います。再表示は「ツール」から。表示が崩れた場合は「外部表示」で同じ画面を開き、「ここに戻す」で戻れます。");
        Step("03","ピアノロールで歌詞と音符を確認する",
            "歌声アイテムを選択してピアノロールを開きます。自動で反映されないときは再生を止めて更新ボタンを押します。「表示」から VPRX や MIDI の音符を参照することもできます。参照は表示専用です。");
        Step("04","OtoRoom で再生・停止する",
            $"現在の曲は {Song.Bpm} BPM、{Song.Numerator}/{Song.Denominator} 拍子です。アイテムの先頭が歌声の開始位置です。テンポがずれる場合は両方の BPM をそろえます。OtoRoom 側に追従させるには、VOCALOID7 の環境設定 → 詳細で Bridge 接続の許可を外し、保存してプラグインを読み直し、ローカルテンポをオフにします。");
        Step("05","OtoRoom のメロディを渡す",
            "ノートまたはアイテムを選び、歌詞付き MIDI を保存します。VOCALOID7 の「ファイル → インポート → MIDI ファイル」で読み込み、歌詞の文字コードは UTF-8 を選びます。ARA と Cubase 専用のノート・歌詞の双方向同期には対応していません。");
        if(File.Exists(DemoMidiPath)){
            var demo=root.Put(new DockPanel{Height=33,Background=B(Header),Margin=new(0,0,0,9)});
            demo.Put(Btn("MIDI パスをコピー",CopyVocaloidExample,DemoMidiPath,130,25,Edge),Dock.Right,4);
            demo.Put(Btn("伴奏を開く",()=>act(VocaloidDemo),"作業中の曲を閉じ、歌声見本を消音したデモを開きます。",90,25,Edge),Dock.Right,2);
            demo.Put(Label("サンプル「ひかりのつぶ」  108 BPM",12,Accent,true),margin:9);
        }
        var bar=root.Put(new DockPanel());
        const string url="https://rsc-net.vocaloid.com/assets/pdf_files/cc/VOCALOID_Reference_Manual_JPN.pdf#page=81";
        bar.Put(Btn("公式マニュアルの URL をコピー",()=>{
            try{Clipboard.SetText(url);Status("マニュアルの URL をコピーしました。");}
            catch(Exception ex){Status(ex.Message);}
        },url,217,28,Edge),Dock.Right).Margin=new(6,0,0,0);
        bar.Put(Btn("歌詞付き MIDI を書き出す…",()=>act(VocaloidMelody),null,double.NaN,28,Edge));
        return root;
    }
    void Vocaloid7Guide(string? error=null)
    {
        var dlg=new Window{Owner=this,Icon=Logo(),Title="VOCALOID7 Editor　｜　接続ガイド",Width=622,Height=Math.Min(710,SystemParameters.WorkArea.Height*.92),
            MinWidth=470,MinHeight=320,WindowStartupLocation=WindowStartupLocation.CenterOwner,ShowInTaskbar=false,
            Background=B(Bg),Foreground=B(Ink),FontFamily=Face,UseLayoutRounding=true};
        Action? action=null;
        var body=new DockPanel();
        var footer=body.Put(new DockPanel{Background=B(Header),Height=42},Dock.Bottom);
        var close=footer.Put(Btn("閉じる",dlg.Close,null,88,26,Edge),Dock.Right,12);close.IsCancel=true;
        footer.Put(Label("ボーカロイド　／　接続ガイド",12,Muted),margin:16);
        body.Put(new ScrollViewer{Content=Vocaloid7GuideContent(a=>{action=a;dlg.Close();},error),VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        dlg.Content=body;dlg.ShowDialog();action?.Invoke();
    }
}
