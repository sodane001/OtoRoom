using System.Text;
using static System.Math;
using System.Windows.Shell;
namespace OtoRoom;

internal sealed class OperationGuide:Window
{
    sealed record Topic(string Title,string Icon,string[] Keys,params (string Heading,string Body)[] Steps);
    static readonly Topic[] chapters=[
        new("まず一曲を作る","\uE768",["play","stop","save","settings"],
            ("音を出す","ピアノロールの鉛筆を選び、マスをクリックして音符を置きます。右端をドラッグすると長さが変わります。プロパティの音源名から、楽器を試聴して選べます。"),
            ("再生位置と表示範囲","タイムラインの目盛りや空白をクリック、またはドラッグして赤い線を移動します。ホイールで横移動、Alt で縦移動、Ctrl で拡大・縮小できます。"),
            ("保存と再開","作業フォルダーに曲と素材を保存します。次回は最初の画面で曲を選ぶか、.otoroom ファイルをダブルクリックして開きます。"),
            ("キーを変える","「設定」のショートカットで割り当てを変更できます。このガイドには現在の割り当てが表示されます。")),
        new("UTAU の選択調声","\uE9D9",["delivery","voiceSolo","tune","voiceCompare"],
            ("一部だけ強く、弱く","歌声アイテムの音符を範囲選択して「選択調声」を開きます。「力強く」「弱く」「自然に」のほか、同じトラックの複数のアイテムにまたがって、だんだん強く、弱くすることもできます。"),
            ("ささやく・感情を込めて","「選択調声」の「ささやく」は音程を残して母音に息を混ぜます。「感情を込めて」は声を膨らませ、伸ばす音にビブラートを添えます。「調整して聴き比べ…」で強さを変更できます。"),
            ("声量を描いて聴き比べる","「調整して聴き比べ…」を開き、グラフを左ドラッグして 20 ～ 150% の声量を描きます。白線が元の声量です。右ドラッグで手描きを解除します。離れた音は「無音を短縮」で続けて聴けます。"),
            ("表記を保って長音をつなぐ","「そう」の「う」などを選び、「長音の発音」で母音をつなぎます。同じ母音の連続や「おう」「えい」に対応。「調整して聴き比べ…」で「つなぐ」「1 音ずつ発音」を比較できます。"),
            ("ブレスを抑える","「息1」「ブレス」などを含む曲では「ブレスだけを選択」で息継ぎを抽出できます。「声量を指定…」で一度に調整してください。"),
            ("元の歌い方へ","「選択の指定を解除」でアイテムの歌い方に戻ります。手描きのピッチ、ビブラート、歌詞、ベロシティは残ります。")),
        new("歌声と歌詞","\uE720",["utau","newVoice","lyricBatch","lyrics"],
            ("UTAU 音源を登録","「UTAU エディター」→「音源を読み込む…」から ZIP、UAR、oto.ini などを開きます。次回は「保存済み音源」から選べます。"),
            ("歌詞を入れる","音符を選んで「歌詞一括」から入力します。「ー」は前の母音を伸ばし、「っ」は短く閉じ、「R」は休符になります。「歌詞」ウィンドウは自由に書けるメモです。"),
            ("自動調声と手動調声","歌声アイテム全体の歌い方は「自動調声」から選択します。手動調声では音程やしゃくり、ビブラートを調整できます。"),
            ("VOCALOID7 Editor","Windows x64 版の VST3 音源に接続し、「ボーカロイド」→「ピアノロールで編集」を押します。音符をダブルクリックすると歌詞を入力できます。Enter で次へ進み、「調声」で発音記号や AI パートの声量を変えられます。"),
            ("VOCALOID7 の自動同期","「歌声」でパートを選びます。再生中も双方向に反映されます。音が途切れる場合は「再生中も同期」をオフにします。競合したら「歌声」からどちらの譜面を残すか選んでください。"),
            ("ピッチと AI 調声","「ピッチ」を押し、音符の上でドラッグしてカーブを描きます。右クリックで消去します。「AI 調声」では定番の歌い方を試したり、接続中の AI に提案を依頼したりできます。"),
            ("鼻歌を採譜","録音後の「鼻歌を採譜」で音符を作成します。WAV・MP3 や選択した音声から採譜するには「ボーカロイド」を開きます。"),
            ("歌声の変換","UTAU または VOCALOID7 のアイテムを選び「ボーカロイド → 歌声の変換」から歌詞・調声をコピーします。複数の音符を選ぶと変換範囲を絞れます。")),
        new("ビートとドラム","\uE80A",["beat","pattern","actions"],
            ("1 小節を試す","「ツール」→「ビート」を開き、26 種類のドラムキットと 16 種類のパターンから選びます。「試聴」でループを聴きながら編集できます。"),
            ("リズムを描く","楽器名で試聴、左ドラッグで入力、右ドラッグで消去します。Shift で強め、Ctrl で弱めに入力できます。Ctrl とホイールでマスの強さを変えます。"),
            ("跳ねと繰り返し","グリッドの細かさ、跳ね、繰り返す小節数を選びます。50% は均等な間隔、67% は三連に近いリズムです。配置先を選んで「＋ 配置」を押します。"),
            ("配置した後に直す","ピアノロールで 1 音ずつ編集できます。「選択から読込」で先頭の 1 小節を読み直し、置換するときは繰り返し回数を確認してください。")),
        new("アイテムの長さ","\uE7C2",["itemLength","split","duplicate","undo"],
            ("タイムラインの両端を動かす","楽器・歌声アイテムや音声クリップの左端または右端をドラッグします。Alt を押すとグリッドを外して調整できます。Esc で操作を中止します。"),
            ("正確な長さを入力","プロパティの長さをクリックして小節・拍・秒、または tick で指定します。音声はフレーム数も指定できます。「赤線まで」は開始位置から再生位置までの長さにします。"),
            ("隠れた音符を戻す","短くして隠れた音符は、端を広げるか「トリミングを解除」で戻せます。音声クリップは素材の範囲内で伸縮できます。"),
            ("重ねて配置","中央をドラッグして位置を移し、Ctrl とドラッグで複製します。重なったアイテムはプロパティの一覧から選べます。")),
        new("WAV・MP3 出力","\uE74E",["export","midiOut","video"],
            ("出力するトラックを選ぶ","「書き出し」で WAV または MP3 を選びます。「全体ミックス」は現在のミュート・ソロを反映します。「選択ミックス」はチェックしたトラックを 1 ファイルに、「トラック別」はそれぞれ別のファイルにします。"),
            ("ボーカルや伴奏だけを保存","「選択ミックス」→「現在のみ」で現在のトラックだけを選べます。指定したトラックでもミュートやソロに従う場合は「ミュート・ソロを反映」にチェックを入れます。"),
            ("範囲と余韻","曲全体のほか、小節やタイムスタンプの区間も選べます。ループ素材には余韻なし、残響を残すには曲に合った長さを指定してください。"),
            ("音量を合わせる","ピークの調整はファイルごとに効きます。別々に出力した音を元の音量比で使うときはオフにしてください。")),
        new("ピアノロールと作曲","\uE8D3",["sounds","synth","chord","arp","stamps"],
            ("編集モード","ピアノロールと UTAU エディターの上部で入力・選択・範囲選択・区間選択・消去を切り替えます。範囲選択中は Ctrl で追加、Alt で除外できます。"),
            ("同じトラックの別のアイテム","「全体」「単独」で表示範囲を切り替えます。入力・選択モードでは Alt とクリックで重なった音を選べます。"),
            ("コードとアルペジオ","コードを選んで重ねて配置するか、アルペジオで順番や速さを決めて配置します。音源やエフェクトはアイテムごとに変えられます。"),
            ("タイムスタンプ","Aメロやサビの頭に名前を付けます。曲中の移動や書き出す範囲の指定に使えます。")),
        new("ツールと素材","\uE8A9",["tools","import","fx","fxpanel","score","view"],
            ("ドッキング","「ツール」にウィンドウが並んでいます。タブを他のパネルの中央へ重ねてタブ化、端へ置いて分割します。ダブルクリックで分離できます。"),
            ("音声素材","「ファイル」で読み込んだ WAV・MP3・MIDI を音声素材からタイムラインへドラッグして配置できます。"),
            ("エフェクトと VST","「エフェクト」で追加・選択し、専用のノブは「エフェクトパネル」で操作します。VST は「ファイル」で読み込み、「ツール」→「VSTエフェクト」から名前を選びます。"),
            ("表示","五線譜は全パートの閲覧用です。ピアノロールビューでは落ちてくる音を表示し、動画として保存できます。")),
        .. Lesson.For(15).Select(l=>new Topic(l.Label,"\uE8A7",l.Diagram switch{
            "pitch"=>["clipPitch","import","scale"],"reverse"=>["clipReverse","import"],"textfile"=>["lyricOut","lyrics"],
            "drums"=>["beat"],"history"=>["history","undo","redo"],"scenes"=>["visual","export"],
            "plugins"=>["plugins","pluginImport","sounds","fx"],"projects"=>["new","open"],_=>[l.Tool]},
            (l.Title,l.Start),("試してみる",l.Try),("仕上げ",l.Finish)))
    ];
    readonly Studio studio;
    readonly StackPanel list=new(),body=new();
    readonly TextBox search=new(){Height=28,MaxLength=80,Margin=new(9,0,9,10),VerticalContentAlignment=VerticalAlignment.Center};
    readonly ScrollViewer page;
    readonly TextBlock caption=Label("",13,Accent,true);
    readonly List<(Topic Chapter,Button Tab)> tabs=[];
    Topic current=chapters[0];
    internal TextBox Search=>search;
    internal string Section=>caption.Text;
    internal OperationGuide(Studio studio,bool silent=false)
    {
        this.studio=studio;
        Owner=studio;Title="操作ガイド   —   OtoRoom";Icon=Logo();FontFamily=Face;FontSize=13;
        Foreground=B(Ink);Background=B(Bg);ShowInTaskbar=false;
        Width=Min(786,SystemParameters.WorkArea.Width);Height=Min(570,SystemParameters.WorkArea.Height);
        MinWidth=Min(586,Width);MinHeight=Min(330,Height);
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        UseLayoutRounding=SnapsToDevicePixels=true;
        if(silent){Opacity=0;ShowActivated=false;}
        WindowChrome.SetWindowChrome(this,new(){CaptionHeight=34,ResizeBorderThickness=new(5),GlassFrameThickness=new(0),CornerRadius=new(0),UseAeroCaptionButtons=false});
        var root=new DockPanel{Background=B(Bg)};
        Content=new Border{Child=root,BorderBrush=B("#505459"),BorderThickness=new(1)};
        var title=root.Put(new DockPanel{Height=36,Background=B("#1D1F21")},Dock.Top);
        title.Put(new Image{Source=Logo(),Width=20,Height=20,Margin=new(12,0,9,0)});
        title.Put(Label("操作ガイド",14,Ink,true));title.Put(Divider());
        var close=title.Put(UI.Icon("\uE8BB",Close,"閉じる",39,12),Dock.Right);
        WindowChrome.SetIsHitTestVisibleInChrome(close,true);
        title.Put(Label("OtoRoom  "+UI.Version,12,Muted));
        var left=root.Put(new DockPanel{Width=206,Background=B(Header)});
        var label=left.Put(Label("検索　 Ctrl + F",12,Muted),Dock.Top);label.Margin=new(11,12,6,5);
        left.Put(search,Dock.Top);
        left.Put(new ScrollViewer{Content=list,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        var panel=root.Put(new DockPanel{Margin=new(20,12,13,10)});
        panel.Put(caption,Dock.Top).Height=27;
        page=panel.Put(new ScrollViewer{Content=body,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        foreach(var topic in chapters){
            var tab=list.Put(Btn(Pair(topic.Icon,topic.Title,Ink,13),()=>Display(topic),topic.Title,double.NaN,37));
            tab.HorizontalContentAlignment=HorizontalAlignment.Left;
            tab.Padding=new(12,0,1,0);tabs.Add((topic,tab));
        }
        search.TextChanged+=(_,_)=>Filter();
        PreviewKeyDown+=(_,e)=>{
            if(e.Key==Key.Escape){if(search.Text.Length>0)search.Clear();else Close();e.Handled=true;}
            else if(e.Key==Key.F&&Keyboard.Modifiers==ModifierKeys.Control){search.Focus();search.SelectAll();e.Handled=true;}
        };
        Display(chapters[0]);
    }
    string Keys(string id)=>studio.ShortcutText(id);
    void Filter()
    {
        var words=search.Text.Normalize(NormalizationForm.FormKC).Split(' ',StringSplitOptions.RemoveEmptyEntries);
        Topic? first=null;
        foreach(var (c,b) in tabs){
            string text=c.Title+" "+string.Join(' ',c.Steps.Select(a=>a.Heading+" "+a.Body))+" "+string.Join(' ',c.Keys.Select(Keys));
            bool show=words.All(w=>text.Contains(w,StringComparison.OrdinalIgnoreCase));
            b.Visibility=show?Visibility.Visible:Visibility.Collapsed;
            if(show)first??=c;
        }
        if(first!=null){Display(first);return;}
        body.Children.Clear();caption.Text="該当する項目はありません";
        body.Put(Label("短い言葉や現在のショートカットで検索してください。",13,Muted));
    }
    void Display(Topic topic)
    {
        current=topic;
        foreach(var (chapter,button) in tabs){
            bool on=chapter==current;button.Background=B(on?"#304A51":Header);
            button.BorderBrush=B(on?Accent:Header);button.BorderThickness=new(3,0,0,0);
        }
        caption.Text=topic.Title;page.ScrollToHome();body.Children.Clear();
        foreach(var step in topic.Steps){
            var heading=body.Put(Label(step.Heading,14,Ink,true));heading.Margin=new(0,10,0,4);
            var line=body.Put(Label(step.Body,12.6,"#D4DADE"));
            line.TextWrapping=TextWrapping.Wrap;line.LineHeight=20;line.Margin=new(0,0,8,2);
        }
        body.Put(new Border{Background=B(Edge),Height=1,Margin=new(0,11,6,8)});
        foreach(var key in topic.Keys){
            string gesture=Keys(key);
            var row=body.Put(new DockPanel{Height=25,Margin=new(0,0,8,0)});
            row.Put(Label(gesture==""?"未設定":gesture,12,Accent,true),Dock.Right);
            row.Put(Label(studio.Shortcuts.First(t=>t.Id==key).Title,12,Muted));
        }
    }
}
