namespace OtoRoom;

public partial class Studio
{
    readonly StackPanel keyList=new();
    readonly StackPanel operations=new();
    readonly ScrollViewer operationScroll=new(){VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Focusable=false};
    readonly List<(Button command,string id)> operationRows=[];
    readonly TextBlock operationInfo=Label("",12,Accent,true);
    readonly TextBlock settingsNote=Label("",11.8,Muted);
    readonly ScrollViewer keyScroll=new(){VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Focusable=false};
    TextBox keyFilter=null!;
    string keyGroup="";
    readonly DockPanel preferenceHost=new();
    Button generalTab=null!,keysTab=null!;
    bool shortcutsOpen;
    void BuildSettings()
    {
        var panel=new DockPanel();
        var tabs=panel.Put(new DockPanel{Height=31,Background=B(Header)},Dock.Top);
        generalTab=tabs.Put(Btn("一般",()=>SetPreferencesTab(false),null,72,26));
        keysTab=tabs.Put(Btn("ショートカットキー",()=>SetPreferencesTab(true),null,139,26));
        tabs.Put(Label("自動保存",11,Muted),Dock.Right,8).HorizontalAlignment=HorizontalAlignment.Right;
        panel.Put(settingsNote,Dock.Bottom,10).Height=23;
        panel.Put(preferenceHost);
        keyFilter=new TextBox{Height=25,MaxLength=64,FontFamily=Face,FontSize=12,ToolTip="機能名・キーを検索"};
        keyFilter.TextChanged+=(_,_)=>RefreshKeyList(true);
        keyFilter.PreviewKeyDown+=(_,e)=>{if(e.Key is Key.Enter or Key.Escape){if(e.Key==Key.Escape)keyFilter.Clear();Window.GetWindow(keyFilter)?.Focus();e.Handled=true;}};
        keyScroll.Content=keyList;
        SetPreferencesTab(false);
        Workspace.AddPanel("settings","設定","\uE713",panel,Row());
        var actions=new DockPanel();
        var heading=actions.Put(new DockPanel{Height=29,Background=B("#242628")},Dock.Top);
        heading.Put(Glyph("\uE8D6",13,Muted),margin:8);
        heading.Put(operationInfo,margin:2);
        operationScroll.Content=operations;
        actions.Put(operationScroll);
        operationScroll.SizeChanged+=(_,_)=>FitOperations();
        Workspace.AddPanel("actions","制作","\uE90F",actions,Row());
        RefreshOperations();
    }
    public void OpenSettings(bool keys=false)
    {
        Workspace.Activate("settings");SetPreferencesTab(keys);
    }
    public void SetPreferencesTab(bool keys)
    {
        shortcutsOpen=keys;
        generalTab.Background=B(keys?Header:Field);keysTab.Background=B(keys?Field:Header);
        generalTab.Foreground=B(keys?Muted:Accent);keysTab.Foreground=B(keys?Accent:Muted);
        if(keyFilter.Parent is Panel old)old.Children.Remove(keyFilter);
        preferenceHost.Children.Clear();
        if(!keys)
        {
            settingsNote.Text="設定はこのパソコンに保存されます。";
            var stack=new StackPanel{Margin=new(12,6,12,8)};
            preferenceHost.Put(new ScrollViewer{Content=stack,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Focusable=false});
            ThemeRow(stack);
            Heading(stack,"タイムライン・ピアノロール");
            var wheel=stack.Put(new DockPanel{Height=36});
            wheel.Put(Label("横スクロール",12.5)).Width=98;
            var select=wheel.Put(UI.Drop(WheelNames[Prefs.Wheel]+"  ▾",()=>MenuOf(WheelNames.Select<string,(string,string,Action?)>((name,i)=>
                (name,i==Prefs.Wheel?"✓":"",()=>{Prefs.Wheel=i;SavePreferences();SetPreferencesTab(false);})).ToArray())));
            select.Background=B(Field);select.HorizontalContentAlignment=HorizontalAlignment.Left;
            stack.Put(Label("ホイールで横移動　・　Shift で半画面　・　Alt で縦移動　・　Ctrl でズーム",11.5,Muted)).TextWrapping=TextWrapping.Wrap;
            void Check(string name,Func<bool> read,Action<bool> set)
            {
                var row=Row();
                var box=row.Put(Glyph("",14),margin:4);
                row.Put(Label(name,12.5,Ink)).Margin=new(6,0,0,0);
                void Sync(){box.Text=read()?"\uE73A":"\uE739";box.Foreground=B(read()?Accent:Muted);}
                Sync();
                var cmd=stack.Put(Btn(row,()=>{set(!read());Sync();SavePreferences();},null,double.NaN,28));
                cmd.Padding=new(1);cmd.HorizontalContentAlignment=HorizontalAlignment.Left;
            }
            Check("再生中にタイムラインとピアノロールを追従",()=>Prefs.Follow,v=>Prefs.Follow=v);
            Check("再生中に五線譜を自動スクロール",()=>Prefs.ScoreAutoScroll,v=>Prefs.ScoreAutoScroll=v);
            void Choice(string title,int value,int[] choices,Func<int,string> display,Action<int> set){
                var row=stack.Put(new DockPanel{Height=29});
                row.Put(Label(title,12,Ink)).Width=136;
                var pick=row.Put(Btn("",()=>{}));
                pick.Content=display(value)+"  ▾";pick.Height=24;pick.Background=B(Field);pick.HorizontalContentAlignment=HorizontalAlignment.Left;
                pick.Click+=(_,_)=>{
                    var menu=MenuOf(choices.Select<int,(string,string,Action?)>(v=>(display(v),value==v?"✓":"",()=>{
                        value=v;pick.Content=display(v)+"  ▾";set(v);SavePreferences();
                    })).ToArray());
                    ShowMenu(pick,menu);
                };
            }
            Choice("トラックの高さ",Prefs.RowHeight,[0,36,48,60,80,104,144],v=>v==0?"自動":v+" px",SetHeight);
            Check("他のトラックを透かして表示",()=>Roll.Ghost,v=>ShowGhost(v));
            Check("歌声アイテムに歌詞を表示",()=>Prefs.ShowLyrics,v=>{Prefs.ShowLyrics=v;Roll.InvalidateVisual();VocalRoll.InvalidateVisual();});
            Heading(stack,"入力・編集");
            Choice("新規アイテムの長さ",Prefs.ItemBars,[1,2,3,4,6,8,12,16],v=>v+" 小節",v=>Prefs.ItemBars=v);
            Choice("グリッド",GridTicks,Units,Unit,v=>SetGrid(v,false));
            Choice("ノートの長さ",LengthTicks,Units,Unit,v=>SetNoteLength(v,false));
            Choice("既定のベロシティ",DefaultVel,[32,48,64,80,94,100,112,120,127],v=>v.ToString(),v=>DefaultVel=Prefs.Velocity=v);
            Check("エフェクト追加時にパネルを表示",()=>Prefs.AutoPanel,v=>Prefs.AutoPanel=v);
            Check("ノートの入力・移動時に試聴する",()=>Prefs.Preview,v=>Prefs.Preview=v);
            Heading(stack,"ピアノロールビュー・MP4");
            Choice("動画サイズ",Prefs.VideoWidth,[960,1280,1920],n=>n+" × "+n*9/16,v=>Prefs.VideoWidth=v);
            Choice("フレームレート",Prefs.VideoRate,[24,30,60],n=>n+" fps",v=>Prefs.VideoRate=v);
            Choice("発光の強さ",Prefs.ViewBrightness,[0,25,50,75,100],v=>v+" %",v=>{Prefs.ViewBrightness=v;View.Refresh();});
            Check("発光エフェクトを表示",()=>Prefs.Glow,v=>{Prefs.Glow=v;View.Refresh();});
            Check("鍵盤を点灯する",()=>Prefs.LightKeys,v=>{Prefs.LightKeys=v;View.Refresh();});
            Check("ビューのノートに音名を表示",()=>Prefs.ShowNames,v=>{Prefs.ShowNames=v;View.Refresh();});
            Heading(stack,"プロジェクト・操作");
            Choice("復元用の自動保存",Prefs.BackupMinutes,[0,1,2,5,10,15],v=>v==0?"オフ":v+" 分ごと",v=>{Prefs.BackupMinutes=v;NextBackup();});
            stack.Put(Label("作業フォルダーの「バックアップ」に保存します。",11.5,Muted)).TextWrapping=TextWrapping.Wrap;
            stack.Put(Btn("ショートカットキーを変更…",()=>SetPreferencesTab(true),null,200,28,Edge)).HorizontalAlignment=HorizontalAlignment.Left;
            return;
        }
        var filter=preferenceHost.Put(new DockPanel{Margin=new(7,6,7,4),Height=28},Dock.Top);
        filter.Put(UI.Drop((keyGroup==""?"すべて":keyGroup)+" ▾",()=>MenuOf(Shortcuts.Select(s=>s.Category).Distinct().Prepend("").Select<string,(string,string,Action?)>(g=>
            (g==""?"すべて":g,keyGroup==g?"✓":"",()=>{keyGroup=g;SetPreferencesTab(true);RefreshKeyList(true);})).ToArray())),Dock.Left,2).Background=B(Edge);
        filter.Put(Btn("全て初期化",()=>{
            if(MessageBox.Show(this,"ショートカットをすべて初期状態に戻しますか？","設定",MessageBoxButton.OKCancel,MessageBoxImage.Question)==MessageBoxResult.OK)
            {Prefs.Bindings.Clear();ApplyShortcuts();}
        },"すべてのキーを初期化",80,25,Edge),Dock.Right,3);
        filter.Put(UI.Icon("\uE8BB",()=>keyFilter.Clear(),"検索を解除",22,11),Dock.Right);
        filter.Put(Label("検索",11,Muted),margin:4);
        filter.Put(keyFilter);
        preferenceHost.Put(keyScroll);
        RefreshKeyList();
    }
    void RefreshKeyList(bool fromTop=false)
    {
        if(!shortcutsOpen)return;
        double y=fromTop?0:keyScroll.VerticalOffset;
        keyList.Children.Clear();
        var q=keyFilter.Text.Trim();
        int count=0;
        foreach(var entry in Shortcuts)
        {
            string shortcut=ShortcutText(entry.Id);
            if(keyGroup!=""&&entry.Category!=keyGroup || !(entry.Title+entry.Category+shortcut).Contains(q,StringComparison.OrdinalIgnoreCase))continue;
            var row=keyList.Put(new DockPanel{Height=30,Background=B(count++%2==0?"#303235":Bg),Margin=new(6,0,6,0)});
            row.Put(UI.Icon("\uE72C",()=>ResetShortcut(entry),"初期値に戻す　"+(entry.Default==""?"未設定":entry.Default),25,11,Muted),Dock.Right);
            row.Put(UI.Icon("\uE8BB",()=>AssignShortcut(entry.Id,"",out _),"割り当てを解除",25,10,Muted),Dock.Right).IsEnabled=shortcut!="";
            var bind=row.Put(Btn(Label(shortcut==""?"未設定":shortcut,12,shortcut==""?Muted:Accent,true),()=>CaptureShortcut(entry),"クリックして新しいキーを入力",125,23,Field),Dock.Right,3);
            var category=row.Put(Label(entry.Category,11,Muted),margin:6);
            category.Width=76;
            row.SizeChanged+=(_,_)=>category.Visibility=row.ActualWidth>440?Visibility.Visible:Visibility.Collapsed;
            var name=row.Put(Label(entry.Title,12.5,Ink),margin:6);name.ToolTip=entry.Title;
        }
        keyScroll.ScrollToVerticalOffset(y);
        settingsNote.Text=$"{count} 件　｜　キーをクリックして変更　　× で解除　　↶ で初期値";
        settingsNote.Foreground=B(Muted);
    }
    void ResetShortcut(Shortcut entry)
    {
        if(!AssignShortcut(entry.Id,entry.Default,out string message))
        {
            settingsNote.Text=message;settingsNote.ToolTip=message;settingsNote.Foreground=B(Hot);
        }
    }
    void CaptureShortcut(Shortcut entry)
    {
        var content=new StackPanel();
        content.Put(Label(entry.Title,15,Ink,true));
        content.Put(Label("割り当てるキーの組み合わせを押してください。",12.5,Muted)).Margin=new(0,9,0,8);
        var display=content.Put(Label("入力待ち",21,Accent,true));
        display.Height=44;display.HorizontalAlignment=HorizontalAlignment.Center;
        var warning=content.Put(Label("Esc でキャンセル",12,Muted));warning.TextWrapping=TextWrapping.Wrap;
        var dlg=Dialog("ショートカットの変更",content,400);
        var buttons=(StackPanel)((StackPanel)dlg.Content).Children[1];
        var ok=(Button)buttons.Children[1];ok.IsEnabled=false;
        string next="";
        dlg.PreviewKeyDown+=(_,e)=>{
            var key=e.Key==Key.System?e.SystemKey:e.Key;
            if(key==Key.Escape&&Keyboard.Modifiers==ModifierKeys.None){dlg.DialogResult=false;e.Handled=true;return;}
            if(key==Key.Return&&ok.IsEnabled&&Keyboard.Modifiers==ModifierKeys.None){dlg.DialogResult=true;e.Handled=true;return;}
            e.Handled=true;
            if(e.IsRepeat)return;
            string combo=Gesture(key,Keyboard.Modifiers);
            if(combo=="")return;
            next=combo;display.Text=combo;
            string message=!ValidBinding(combo)?"この組み合わせは予約されています。":
                byGesture.TryGetValue(combo,out var used)&&used.Id!=entry.Id?"「"+used.Title+"」が使用中です。別のキーを押すか、先に割り当てを解除してください。":"";
            ok.IsEnabled=message=="";
            warning.Text=ok.IsEnabled?"決定で保存　・　Esc でキャンセル":message;
            warning.Foreground=B(ok.IsEnabled?Muted:Hot);
        };
        if(dlg.ShowDialog()==true&&ok.IsEnabled)AssignShortcut(entry.Id,next,out _);
    }
    void RefreshOperations()
    {
        operations.Children.Clear();operationRows.Clear();
        void Group(string title,string color,params (string id,string label,string icon)[] actions)
        {
            var head=operations.Put(new DockPanel{Height=20,Margin=new(1,1,1,0)});
            head.Put(new Border{Width=3,Height=11,Background=B(color)});
            head.Put(Label(title,11.6,Ink,true),margin:6);
            head.Put(new Border{Height=1,Background=B(Edge)});
            var grid=operations.Put(new UniformGrid{Columns=2});
            foreach(var (id,label,icon) in actions)
            {
                var cmd=Shortcuts.Single(c=>c.Id==id);
                var content=new DockPanel();
                content.Put(Label(ShortcutText(id),11,Muted),Dock.Right,6);
                content.Put(Glyph(icon,14,color),margin:7);
                content.Put(Label(label,12.4,Ink,true));
                var button=grid.Put(Btn(content,cmd.Execute,Hint(cmd.Title,id),double.NaN,30,"#36393C"));
                button.HorizontalContentAlignment=HorizontalAlignment.Stretch;button.Padding=new(0);
                button.Margin=new(1);
                operationRows.Add((button,id));
            }
        }
        operations.Margin=new(6,1,6,6);
        Group("配置・編集","#90B7FF",("item","楽器アイテム","\uE710"),("track","トラック追加","\uE8FD"),
            ("split","分割","\uE8C6"),("duplicate","複製","\uE8C8"),("props","プロパティ","\uE713"),("delete","削除","\uE74D"));
        Group("音源・素材",Accent,("sounds","音源を選択","\uE8D6"),("fx","エフェクト追加","\uE9D9"),
            ("media","音声素材","\uE8B7"),("materials","素材を読込","\uE8E5"),("fxpanel","効果パネル","\uE9D9"),("vst","VSTエフェクト","\uE83E"));
        Group("作曲","#80BDFF",("chord","コード","\uE8F1"),("arp","アルペジオ","\uE8F0"),("synth","シンセサイザー","\uE9D9"),("lyrics","歌詞メモ","\uE8A5"),("stamps","タイムスタンプ","\uE7C1"),("beat","ビート","\uE80A"),("pattern","ドラムを挿入","\uE80A"),
            ("bpm","テンポを変更","\uE916"),("length","曲の長さ","\uE823"));
        Group("ノート編集","#FFC27D",("octaveUp","＋1オクターブ","\uE74A"),("octaveDown","−1オクターブ","\uE74B"),
            ("variation","強弱の揺らぎ","\uE8B1"),("velocity","ベロシティ設定","\uE9D9"),
            ("quantize","位置を揃える","\uE80A"),("all","すべて選択","\uE8B3"));
        Group("歌声","#F0A9CA",("newVoice","歌声アイテム","\uE710"),("utau","UTAU 編集","\uE720"),("lyricBatch","歌詞一括変更","\uE8C8"),("voiceRegister","音源読込","\uE8B7"),("voiceList","保存済み","\uE8F1"),("ustIn","UST 読込","\uE8E5"),("ustOut","UST 保存","\uE74E"));
        Group("確認・書き出し","#B6ABFC",("view","ロールビュー","\uE768"),("score","五線譜","\uE8A5"),
            ("mix","ミキサー","\uE9D9"),("video","MP4 動画","\uE714"),("midiOut","MIDI 保存","\uE898"),("export","WAV 保存","\uE898"));
        FitOperations();UpdateOperationState();
    }
    void FitOperations()
    {
        // Use the outer size so that the scrollbar appearing cannot oscillate the column count.
        double width=operationScroll.ActualWidth-29;
        int columns=width<263?1:width>=825?6:width>=480?3:2;
        var grids=operations.Children.OfType<UniformGrid>().ToArray();
        int rows=grids.Sum(g=>(g.Children.Count+columns-1)/columns);
        double available=operationScroll.ActualHeight-21*grids.Length-8;
        double height=Math.Clamp(Math.Floor(available/Math.Max(1,rows))-2,25,39);
        foreach(var grid in grids)
        {
            grid.Columns=columns;
            foreach(Button b in grid.Children)
            {
                b.Height=height;
                var cell=(DockPanel)b.Content;
                var shortcut=(TextBlock)cell.Children[0];
                shortcut.Visibility=width/columns>=(shortcut.Text.Length>4?173:149)?Visibility.Visible:Visibility.Collapsed;
            }
        }
    }
    void UpdateOperationState()
    {
        operationInfo.Text=$"{Index+1:00}　{Current.Name}　｜　{ClipSelection?.Name??ItemLabel}　"+(Selected.Count==0?"":$"{Selected.Count} 音を選択中");
        operationInfo.Foreground=B(Current.Tint);operationInfo.ToolTip=operationInfo.Text;
        foreach(var (cmd,id) in operationRows)
            cmd.IsEnabled=id switch{"ustOut"=>Item.Vocal&&ClipSelection==null,"delete" or "duplicate"=>Selected.Count>0||ItemFocus||ClipSelection!=null,
                "split"=>ClipSelection!=null||Item.Listed,"octaveUp" or "octaveDown" or "variation" or "quantize"=>Selected.Count>0,"lyricBatch"=>Item.Vocal,_=>true};
    }
}
