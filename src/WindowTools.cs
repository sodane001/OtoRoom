using System.Windows.Interop;
using System.Windows.Media.Media3D;
namespace OtoRoom;

public partial class Studio
{
    Button toolsTab=null!;
    Popup? panelList;

    // The native key route also receives Space after a title drag or when no
    // control has WPF focus. Text editing and modal dialogs keep normal input.
    public void AttachCommands(Window window)
    {
        window.AddHandler(PreviewKeyDownEvent,new KeyEventHandler(Keys),true);
        window.SourceInitialized+=(_,_)=>{
            var source=HwndSource.FromHwnd(new WindowInteropHelper(window).Handle);
            source?.AddHook((IntPtr hwnd,int msg,IntPtr key,IntPtr data,ref bool handled)=>{
                if(msg==0x100 && window.IsActive && window.IsEnabled && !window.IsKeyboardFocusWithin &&
                    RunGesture(KeyInterop.KeyFromVirtualKey((int)key),Keyboard.Modifiers,((long)data&0x40000000)!=0))handled=true;
                return IntPtr.Zero;
            });
        };
        window.PreviewMouseDown+=(_,e)=>{
            if(!WritingText())return;
            var current=e.OriginalSource as DependencyObject;
            while(current!=null)
            {
                if(current is TextBoxBase)return;
                current=current is Visual or Visual3D?VisualTreeHelper.GetParent(current):LogicalTreeHelper.GetParent(current);
            }
            window.Focus();
        };
        window.AllowDrop=true;
        window.DragOver+=(_,e)=>{if(e.Data.GetDataPresent(DataFormats.FileDrop))e.Effects=DragDropEffects.Copy;};
        window.Drop+=OnFilesDropped;
    }
    static bool WritingText()=>Keyboard.FocusedElement is TextBoxBase or PasswordBox;
    static readonly string[] menuOrder=[
        "arrange","roll","track","mix","motion","tempo","sounds","synth","fx","fxpanel",
        "media","presets","chord","arp","scale","progression","backing","beat","utau","vocaloid",
        "tune","expression","lyrics","stamps","record","master","view","visual","score","mcp","actions","history","monitor","settings","plugins","vst"];
    static string ToolKeywords(string id)=>id switch{
        "arrange"=>"編集 アイテム レイヤー トラック",
        "roll"=>"編集 音符 ノート ドラム ボーカル ピッチ補正 音程を解析 自動補正 MP3 WAV",
        "track"=>"編集 属性 アイテム 音量 タグ 逆再生 反転 声の音圧",
        "mix"=>"音作り パン 音量 左右",
        "motion"=>"音作り 新機能 アニメーション オートメーション キーフレーム 音量 パン 音程 フェード",
        "tempo"=>"作曲 新機能 BPM 拍子 リズム 変拍子 速度",
        "sounds"=>"音作り 楽器 音色 シンセ",
        "synth"=>"音作り シンセ 音色 波形",
        "fx"=>"音作り チェーン 効果",
        "fxpanel"=>"音作り 効果 設定 ノブ",
        "media"=>"編集 読み込み WAV MP3 MIDI 素材",
        "presets"=>"音作り 新機能 音色 保存 チェーン シンセ 呼び出し",
        "chord"=>"作曲 和音",
        "arp"=>"作曲 分散和音",
        "scale"=>"作曲 新機能 スケール調 キー 補正 推定",
        "progression"=>"作曲 新機能 和音 ひな形",
        "backing"=>"作曲 新機能 自動 生成 メロディ 旋律",
        "beat"=>"作曲 ドラム リズム パターン",
        "utau"=>"歌声 歌詞 調声 テト",
        "vocaloid"=>"歌声 ボーカロイド ボカロ ミク",
        "tune"=>"歌声 手動 ピッチ ビブラート",
        "expression"=>"歌声 新機能 歌い方 感情 ハモリ コーラス ブレス 息継ぎ 人間らしさ 揺らぎ UTAU 自動調声",
        "lyrics"=>"歌声 メモ 歌詞ファイル 書き出し LRC 字幕 SRT VTT TXT",
        "stamps"=>"編集 マーカー 区間 Aメロ サビ",
        "record"=>"音作り 新機能 マイク 入力 録音 テイク",
        "master"=>"音作り 新機能 音圧 音量 LUFS リミッター",
        "view"=>"映像 ピアノ 鍵盤 MP4 動画",
        "visual"=>"映像 新機能 ビジュアライザ 波形 スペクトラム 動画 MP4 星",
        "score"=>"作曲 表示 楽譜 スコア",
        "mcp"=>"設定 AI 連携 接続 MCP API チャット 外部AI 作業領域 添付 YouTube Gemini 暗号化",
        "settings"=>"設定 キー ショートカット テーマ 外観 配色",
        "history"=>"新機能 操作 履歴 取り消し やり直し undo",
        "monitor"=>"新機能 CPU メモリ 負荷 パフォーマンス 音声",
        "actions"=>"編集 操作 設定 ショートカット",
        "vst"=>"音作り プラグイン 拡張",
        "plugins"=>"音作り 新機能 専用 プラグイン 拡張 外部 otoroomp 読み込み 管理",
        _=>""
    };
    IEnumerable<DockWorkspace.Tool> OrderedTools()=>Workspace.All.OrderBy(t=>{
        int index=Array.IndexOf(menuOrder,t.Id);return index>=0?index:int.MaxValue;
    });
    ContextMenu ToolbarMenu()
    {
        var menu=new ContextMenu();
        if(SystemParameters.WorkArea.Width>=720&&TryFindResource("WindowColumns") is ItemsPanelTemplate grid)
            menu.ItemsPanel=grid;
        // A name opens a hidden or background tab. Clicking the active tab hides it.
        MenuItem? extensionGroup=null;
        if(Workspace.All.Count(t=>DockWorkspace.PluginTab(t.Id))>4)extensionGroup=new MenuItem{Header="追加ウィンドウ"};
        foreach(var tool in OrderedTools()){
            if(tool.Id=="vst"){menu.Items.Add(VstMenu());continue;}
            string key=ShortcutForWindow(tool.Id);
            var row=new MenuItem{Header=ToolMark.Caption(tool,Workspace.IsCurrent(tool.Id)?Accent:Ink,12.5),
                InputGestureText=(Workspace.Visible(tool.Id)?"✓   ":"")+(key==""?"\u2007\u2007":key),
                ToolTip=Workspace.IsCurrent(tool.Id)?"非表示にする":"このウィンドウを表示"};
            row.Click+=(_,_)=>{if(Workspace.IsCurrent(tool.Id))Workspace.Toggle(tool.Id);else Workspace.Activate(tool.Id);};
            if(extensionGroup!=null&&DockWorkspace.PluginTab(tool.Id))extensionGroup.Items.Add(row);
            else menu.Items.Add(row);
        }
        if(extensionGroup!=null)menu.Items.Add(extensionGroup);
        if(menu.Items.Count%2==1)menu.Items.Add(new Separator{Visibility=Visibility.Hidden});
        var all=new MenuItem{Header="すべて表示"};all.Click+=(_,_)=>Workspace.ShowAll();menu.Items.Add(all);
        var layout=new MenuItem{Header="初期配置に戻す"};layout.Click+=(_,_)=>Workspace.Restore();menu.Items.Add(layout);
        return menu;
    }
    string ShortcutForWindow(string id)=>DockWorkspace.PluginTab(id)?"":ShortcutText(id switch{"arrange"=>"timeline","track"=>"props",_=>id});
    public void ShowTools()
    {
        if(panelList?.IsOpen==true){panelList.IsOpen=false;return;}
        var picker=new WindowPicker(this);
        panelList=new Popup{PlacementTarget=toolsTab,Placement=PlacementMode.Bottom,StaysOpen=false,
            Child=picker,AllowsTransparency=true,HorizontalOffset=toolsTab.ActualWidth-300,VerticalOffset=1};
        panelList.Closed+=(_,_)=>{toolsTab.Background=B(Header);panelList=null;};
        toolsTab.Background=B("#435058");
        panelList.IsOpen=true;
    }
    public void WindowsChanged()
    {
        if(panelList?.Child is WindowPicker p)p.Update();
        PluginPanel?.UpdateWindows();
    }
    public FrameworkElement ToolManager()=>new WindowPicker(this);
    sealed class WindowPicker:Border
    {
        readonly Studio owner;
        readonly TextBox query;
        readonly StackPanel list=new();
        readonly ScrollViewer scroll;
        readonly TextBlock result;
        readonly List<Button> buckets=[];
        string group="すべて";
        string? match;
        internal WindowPicker(Studio studio)
        {
            owner=studio;Width=300;Height=Math.Clamp(SystemParameters.WorkArea.Height-85,260,590);
            BorderThickness=new(1);BorderBrush=B("#606468");Background=B(Bg);
            var body=new DockPanel();Child=body;
            var head=body.Put(new DockPanel{Height=32,Background=B(Header)},Dock.Top);
            head.Put(UI.Icon("\uE8BB",Close,"一覧を閉じる",27,11),Dock.Right);
            head.Put(Label("ウィンドウ",13,Ink,true),margin:10);
            result=head.Put(Label("",11,Muted));
            var find=body.Put(new DockPanel{Height=27,Background=B(Field),Margin=new(7,6,7,2)},Dock.Top);
            find.Put(Glyph("\uE721",13,Muted),margin:6);
            find.Put(UI.Icon("\uE894",Clear,"検索をクリア",23,12,Muted),Dock.Right);
            var field=find.Put(new Grid());
            query=field.Put(new TextBox{Height=26,FontSize=12,BorderThickness=new(0),VerticalContentAlignment=VerticalAlignment.Center,
                Padding=new(3,0,3,0),MaxLength=100,ToolTip="ウィンドウ名や機能で検索　例   テンポ、ハモリ、マイク"});
            var hint=field.Put(Label("機能や名前を検索",11.5,Muted),margin:5);hint.IsHitTestVisible=false;
            query.TextChanged+=(_,_)=>hint.Visibility=query.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
            System.Windows.Automation.AutomationProperties.SetName(query,"ウィンドウを検索");
            var groups=body.Put(new UniformGrid{Rows=1,Columns=5,Margin=new(6,2,6,3),Height=26},Dock.Top);
            foreach(string name in new[]{"すべて","新機能","作曲","歌声","音作り"}){
                var b=groups.Put(Btn(name,()=>{group=name;Filter();},null,double.NaN,23),margin:1);
                b.FontSize=11.5;b.Padding=new(1);b.Tag=name;buckets.Add(b);
            }
            var legend=body.Put(new DockPanel{Height=23},Dock.Top);
            legend.Put(Label("表示",11,Muted),margin:7);
            legend.Put(Label("分離",11,Muted),Dock.Right,10);
            legend.Put(Label("名前を押すと前面に表示",11,Muted),margin:3);
            var foot=body.Put(new UniformGrid{Rows=1,Columns=2,Margin=new(5)},Dock.Bottom);
            foot.Put(Btn("すべて表示",owner.Workspace.ShowAll,null,double.NaN,27,Edge),margin:2);
            foot.Put(Btn("初期配置に戻す",()=>owner.Workspace.Restore(),null,double.NaN,27,Edge),margin:2);
            scroll=body.Put(ToolsUI.Scroll(list));
            query.TextChanged+=(_,_)=>Filter();
            query.PreviewKeyDown+=(_,e)=>{
                if(e.Key==Key.Escape){
                    if(query.Text.Length==0&&group=="すべて")Close();else Clear();
                    e.Handled=true;
                }else if(e.Key==Key.Enter&&match is {} id){e.Handled=true;Jump(id);}
            };
            Update();
        }
        void Close(){if(owner.panelList!=null)owner.panelList.IsOpen=false;}
        void Jump(string id){Close();owner.Workspace.Activate(id);}
        void Clear(){group="すべて";query.Text="";Filter();}
        void Filter(){Update();scroll.ScrollToHome();}
        internal void Update()
        {
            foreach(var tab in buckets)Mark(tab,group==(string)tab.Tag);
            string[] words=query.Text.Normalize(System.Text.NormalizationForm.FormKC).Split([' ','　'],StringSplitOptions.RemoveEmptyEntries);
            list.Children.Clear();match=null;
            int n=0;
            foreach(var t in owner.OrderedTools()){
                var id=t.Id;
                var tags=t.Body is ToolViewport{Content:PluginPane pane}?pane.Keywords:ToolKeywords(id);
                string haystack=$"{id} {t.Title} {tags}".Normalize(System.Text.NormalizationForm.FormKC);
                if(group!="すべて"&&!tags.Contains(group)||!words.All(q=>haystack.Contains(q,StringComparison.OrdinalIgnoreCase)))continue;
                n++;match??=id;
                bool shown=owner.Workspace.Visible(id),floating=owner.Workspace.Floating(id);
                var row=list.Put(new DockPanel{Height=32,Background=B(owner.Workspace.IsCurrent(id)?"#303B3D":Bg)});
                row.Put(UI.Icon(shown?"\uE73A":"\uE739",()=>owner.Workspace.Toggle(id),shown?"非表示にする":"表示する",37,15,shown?Accent:Muted));
                row.Put(UI.Icon(floating?"\uE8A6":"\uE8A7",()=>owner.Workspace.Float(id),floating?"本体に戻す":"別ウィンドウに分離",37,14,floating?Accent:Muted),Dock.Right);
                string key=owner.ShortcutForWindow(id);
                if(key!="")row.Put(Label(key,10.5,Muted),Dock.Right,3);
                var jump=row.Put(Btn(ToolMark.Caption(t,shown?Ink:Muted,12),()=>Jump(id),"表示してこのタブへ移動"));
                jump.HorizontalContentAlignment=HorizontalAlignment.Left;jump.Padding=new(4,0,0,0);jump.Tag="show."+id;
            }
            result.Text=$"{n} 件";
            if(n==0)list.Put(ToolsUI.Note("一致するウィンドウがありません。検索をクリアするか、別の言葉でお試しください。"));
        }
    }
    ContextMenu MeterMenu()
    {
        var mm=MenuOf(Meters.Select<(int N,int D),(string,string,Action?)>(m=>
            ($"{m.N} / {m.D}",m.N==Song.MeasureAt(PositionTick).Numerator&&m.D==Song.MeasureAt(PositionTick).Denominator?"✓":"",()=>SetMeter(m.N,m.D))).ToArray());
        var more=new MenuItem{Header="その他の拍子…"};
        more.Click+=(_,_)=>{
            var text=Prompt("拍子（分子 1〜16 ／ 分母 2・4・8・16）",Song.MeasureAt(PositionTick).Signature,8);
            if(text==null)return;
            var parts=text.Replace('／','/').Split('/');
            if(parts.Length==2&&int.TryParse(parts[0],out int n)&&int.TryParse(parts[1],out int d)&&ValidMeter(n,d))SetMeter(n,d);
            else Status("拍子は 3/4 や 6/8 の形式で入力してください。");
        };
        mm.Items.Add(more);return mm;
    }
}
