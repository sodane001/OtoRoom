namespace OtoLoom;

public partial class Studio
{
    readonly StackPanel keyList=new();
    readonly StackPanel operations=new();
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
        var heading=actions.Put(new DockPanel{Height=27,Background=B(Header)},Dock.Top);
        heading.Put(operationInfo,margin:8);
        actions.Put(new ScrollViewer{Content=operations,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Focusable=false});
        Workspace.AddPanel("actions","操作","\uE90F",actions,Row());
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
            Heading(stack,"タイムライン");
            var wheel=stack.Put(new DockPanel{Height=36});
            wheel.Put(Label("ホイール",12.5)).Width=98;
            var select=wheel.Put(UI.Drop(WheelNames[Prefs.Wheel]+"  ▾",()=>MenuOf(WheelNames.Select<string,(string,string,Action?)>((name,i)=>
                (name,i==Prefs.Wheel?"✓":"",()=>{Prefs.Wheel=i;SavePreferences();SetPreferencesTab(false);})).ToArray())));
            select.Background=B(Field);select.HorizontalContentAlignment=HorizontalAlignment.Left;
            stack.Put(Label("Shift で左右に移動　・　Alt でトラック移動　・　Ctrl でズーム",11.5,Muted)).TextWrapping=TextWrapping.Wrap;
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
            Heading(stack,"作曲・起動");
            Check("ノートの入力・移動時に試聴する",()=>Prefs.Preview,v=>Prefs.Preview=v);
            Check("次回の起動時に空のプロジェクトを開く",()=>Prefs.StartBlank,v=>Prefs.StartBlank=v);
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
        void Group(string title,params string[] ids)
        {
            Heading(operations,title);
            foreach(string id in ids)
            {
                var cmd=Shortcuts.Single(c=>c.Id==id);
                var content=new DockPanel();
                content.Put(Label(ShortcutText(id),11,Muted),Dock.Right,6);
                content.Put(Label(cmd.Title,12.5),margin:8);
                var button=operations.Put(Btn(content,cmd.Execute,cmd.Title,double.NaN,25,"#303235"));
                button.HorizontalContentAlignment=HorizontalAlignment.Stretch;button.Padding=new(0);button.Margin=new(0,0,0,1);
                operationRows.Add((button,id));
            }
        }
        operations.Margin=new(7,2,7,7);
        Group("音源・素材","sounds","fx","media");
        Group("入力","chord","pattern");
        Group("選択したノート","octaveUp","octaveDown","variation","velocity","quantize");
        Group("曲","length","bpm");
        UpdateOperationState();
    }
    void UpdateOperationState()
    {
        operationInfo.Text=$"{Current.Name}　｜　{Selected.Count} ノート選択";
        operationInfo.Foreground=B(Current.Tint);
        foreach(var (cmd,id) in operationRows)
            cmd.IsEnabled=id switch{"octaveUp" or "octaveDown" or "variation" or "quantize"=>Selected.Count>0,"chord"=>!Current.Drums,_=>true};
    }
}
