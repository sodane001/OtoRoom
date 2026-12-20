using System.Windows.Shell;
using Microsoft.Win32;
namespace OtoRoom;

internal sealed partial class ProjectPicker:Window
{
    readonly bool saving;
    readonly Song? copy;
    readonly ProjectFolder? source;
    readonly string[] originals;
    readonly TextBox search=new(){Height=28,MaxLength=256},bpm=new(){Text="112",MaxLength=3},bars=new(){Text="16",MaxLength=3};
    internal readonly TextBox NameField=new(){Height=32,MaxLength=100},FolderField=new(){Height=31,MaxLength=2000};
    readonly TextBlock destination=Label("",12.5,Accent),message=Label("",12,Muted),counter=Label("",12,Muted),tick=Glyph("",14,Accent);
    readonly StackPanel rows=new();
    readonly ScrollViewer scroll=new(){Focusable=true,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
    readonly Grid content=new();
    readonly List<(ProjectEntry Item,Button Row,bool Exists,RemovedProject? Deleted)> shown=[];
    readonly Button open,confirm,folderMode,meter,abort;
    int numerator=4,denominator=4;
    ProjectIndex index=new();
    int selected=-1;
    bool child=true;
    CancellationTokenSource? operation;

    internal string? ChosenFile {get;private set;}
    internal ProjectFolder? Created {get;private set;}
    internal Song? InitialSong {get;private set;}
    internal ProjectEntry? Relocated {get;private set;}
    internal string ParentFolder=>FolderField.Text.Trim();
    internal int VisibleProjects=>shown.Count;
    internal bool Child{get=>child;set{child=value;UpdatePath();}}
    internal bool CreateEnabled=>confirm.IsEnabled;
    internal string Destination=>destination.Text;
    internal string ErrorText=>message.Text;
    internal string? ImportedPlugin {get;private set;}
    internal void PluginAdded(RoomPlugin pack)
    {
        ImportedPlugin=pack.Id;
        if(Owner is Studio studio)studio.ReloadPlugins();
        Info("「"+pack.Name+"」を登録しました。曲を開いて「ツール」→「専用プラグイン」で使えます。");
    }

    internal ProjectPicker(Song? snapshot=null,string? suggested=null,ProjectFolder? source=null,string[]? pending=null)
    {
        saving=snapshot!=null;copy=snapshot;this.source=source;originals=pending??[];
        Title=saving?"名前を付けて保存   —   OtoRoom":"プロジェクト   —   OtoRoom";
        Icon=Logo();FontFamily=Face;FontSize=13;Foreground=B(Ink);Background=B(Bg);
        Width=saving?530:926;Height=saving?478:540;MinWidth=saving?415:760;MinHeight=385;
        Width=Math.Min(Width,SystemParameters.WorkArea.Width);Height=Math.Min(Height,SystemParameters.WorkArea.Height);
        WindowStartupLocation=WindowStartupLocation.CenterScreen;
        UseLayoutRounding=SnapsToDevicePixels=true;
        WindowChrome.SetWindowChrome(this,new(){CaptionHeight=37,ResizeBorderThickness=new(5),GlassFrameThickness=new(0),CornerRadius=new(0),UseAeroCaptionButtons=false});
        var page=new DockPanel();Content=new Border{Child=page,BorderBrush=B("#494D50"),BorderThickness=new(1)};
        var title=page.Put(new DockPanel{Height=39,Background=B("#1E1F21")},Dock.Top);
        title.Put(new Image{Source=Logo(),Height=22,Width=22,Margin=new(13,0,8,0)});
        title.Put(Label("OtoRoom",15,Ink,true));
        title.Put(Divider(),margin:4);
        title.Put(Label(saving?"名前を付けて保存":"プロジェクト",13,Muted,true));
        var caption=title.Put(Row(),Dock.Right);WindowChrome.SetIsHitTestVisibleInChrome(caption,true);
        if(!saving)caption.Put(Btn("チュートリアル",()=>new Tutorial(this).ShowDialog(),"基本の操作を確認",116,26,Edge),margin:8);
        caption.Put(UI.Icon("\uE921",()=>WindowState=WindowState.Minimized,"最小化",43,11));
        caption.Put(UI.Icon("\uE8BB",Cancel,"閉じる",44,12));
        title.Put(Label(UI.Version+"   DEV",11,Muted,false,Mono)).HorizontalAlignment=HorizontalAlignment.Right;
        var foot=page.Put(new DockPanel{Background=B("#202123"),MinHeight=36},Dock.Bottom);
        abort=foot.Put(Btn("キャンセル",Cancel,null,89,26,Edge),Dock.Right,7);
        abort.Visibility=Visibility.Collapsed;abort.Focusable=true;
        foot.Put(Glyph("\uE946",13,Muted),margin:12);
        foot.Put(message).Margin=new(0,7,10,7);message.TextWrapping=TextWrapping.Wrap;
        page.Put(content);
        if(!saving)content.ColumnDefinitions.Add(new(){Width=new GridLength(51,GridUnitType.Star)});
        content.ColumnDefinitions.Add(new(){Width=new GridLength(49,GridUnitType.Star)});
        open=Btn("選択して開く",OpenSelection,"選択中の曲を開く　Enter",110,32,"#375B57");
        if(!saving)BuildList();
        var edit=content.Put(new DockPanel{Background=B(Bg)});
        if(!saving)Grid.SetColumn(edit,1);
        var form=new StackPanel{Margin=new(23,17,23,10)};
        var bottom=edit.Put(new DockPanel{Margin=new(23,10,23,18),LastChildFill=false},Dock.Bottom);
        confirm=bottom.Put(Btn(Pair(saving?"\uE74E":"\uE710",saving?"保存して作業を続ける":"作成して開く",Dark,13),()=>_=CreateAsync(),null,saving?177:149,35,Accent),Dock.Right);
        confirm.Focusable=true;
        if(saving){var back=bottom.Put(Btn("キャンセル",Cancel,null,86,35,Edge),Dock.Right,8);back.Focusable=true;}
        edit.Put(new ScrollViewer{Content=form,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Focusable=false});
        form.Put(Label(saving?"作業フォルダーにまとめて保存":"新しいプロジェクト",18,Ink,true));
        Caption(form,"プロジェクト名");
        form.Put(NameField);NameField.FontSize=14;
        System.Windows.Automation.AutomationProperties.SetName(NameField,"プロジェクト名");
        Caption(form,"作業フォルダー");
        var path=form.Put(new DockPanel());
        path.Put(Btn(Pair("\uE8B7","参照…",Ink,12),BrowseFolder,"フォルダーを選択",84,31,Edge),Dock.Right).Margin=new(6,0,0,0);
        path.Put(FolderField);FolderField.FontSize=12.5;
        System.Windows.Automation.AutomationProperties.SetName(FolderField,"作業フォルダー");
        var line=Row();line.Put(tick);line.Put(Label("プロジェクト名のフォルダーを作成",12.5,Ink),margin:7);
        folderMode=form.Put(Btn(line,()=>Child=!Child,"オフにすると選択した空のフォルダーをそのまま使います。"));
        folderMode.Focusable=true;folderMode.HorizontalContentAlignment=HorizontalAlignment.Left;folderMode.Padding=new(0);folderMode.Margin=new(0,3,0,1);
        var hint=form.Put(new DockPanel{Background=B("#22282A"),Margin=new(0,4,0,0),MinHeight=43});
        hint.Put(Glyph("\uE8A5",15,Accent),margin:11);hint.Put(destination).Margin=new(0,7,9,7);
        destination.TextWrapping=TextWrapping.Wrap;destination.MaxHeight=53;
        meter=Btn("4 / 4  ▾",ChangeMeter,null,double.NaN,30,Field);
        meter.HorizontalContentAlignment=HorizontalAlignment.Left;
        if(!saving){
            var fields=form.Put(new UniformGrid{Columns=3,Rows=1,Margin=new(0,0,-12,0)});
            foreach(var (label,control) in new (string,Control)[]{("テンポ（BPM）",bpm),("拍子",meter),("小節数",bars)}){
                var cell=fields.Put(new StackPanel{Margin=new(0,0,12,0)});
                Caption(cell,label);control.Height=30;control.Focusable=true;
                System.Windows.Automation.AutomationProperties.SetName(control,label);cell.Put(control);
            }
        }
        var help=form.Put(Label(saving?"曲、読み込んだ素材、使用中の UTAU 音源を新しい場所へコピーします。元の曲はそのまま残ります。":
            "素材・使用する UTAU 音源・書き出し・バックアップを、作業フォルダーにまとめます。",12,Muted));
        help.TextWrapping=TextWrapping.Wrap;help.Margin=new(0,15,0,0);
        string? warning=null;
        try{index=ProjectIndex.Read();}
        catch(Exception e){warning="一覧を読み込めません。ファイルから開けます。　"+e.Message;}
        FolderField.Text=source!=null?Path.GetDirectoryName(source.Root)??index.SuggestedFolder():index.SuggestedFolder();
        string first=saving?ProjectFolder.Stem(suggested??"新しい曲",93)+(source!=null?" のコピー":""):"新しい曲";
        NameField.Text=first;
        for(int i=2;i<1000&&Directory.Exists(Path.Combine(ParentFolder,NameField.Text));i++)NameField.Text=first+" "+i;
        FolderField.TextChanged+=(_,_)=>UpdatePath();NameField.TextChanged+=(_,_)=>UpdatePath();
        bpm.TextChanged+=(_,_)=>UpdatePath();bars.TextChanged+=(_,_)=>UpdatePath();
        search.TextChanged+=(_,_)=>ShowRows();
        if(!saving)ShowRows();
        UpdatePath();if(warning!=null)Info(warning,true);
        Loaded+=(_,_)=>{NameField.Focus();NameField.SelectAll();};
        Closing+=(_,e)=>{if(operation!=null){e.Cancel=true;operation.Cancel();}};
        PreviewKeyDown+=Keys;
    }
    static void Caption(Panel panel,string text)=>panel.Put(Label(text,12.5,Muted,true)).Margin=new(0,15,0,5);
    void Info(string text,bool error=false){
        message.Text=text.ReplaceLineEndings(" ");message.ToolTip=text;message.Foreground=B(error?Hot:Muted);
    }
    void Cancel(){if(operation!=null)operation.Cancel();else Close();}
    void Keys(object sender,KeyEventArgs e)
    {
        if(e.Key==Key.Escape){Cancel();e.Handled=true;return;}
        if(operation!=null)return;
        if(!saving&&Keyboard.Modifiers==ModifierKeys.Control&&e.Key==Key.O){BrowseFile();e.Handled=true;return;}
        if(!saving&&Keyboard.Modifiers==ModifierKeys.Control&&e.Key==Key.F){search.Focus();search.SelectAll();e.Handled=true;return;}
        bool list=!saving&&(search.IsKeyboardFocused||scroll.IsKeyboardFocusWithin||open.IsKeyboardFocused);
        if(list&&selected>=0&&!search.IsKeyboardFocused&&!inTrash&&Keyboard.Modifiers==ModifierKeys.None&&e.Key is Key.Delete or Key.F2){
            var current=shown[selected];e.Handled=true;
            if(current.Exists&&!e.IsRepeat){
                if(e.Key==Key.Delete)DeleteProject(current.Item);
                else RenameProject(current.Item);
            }
            return;
        }
        if(list&&e.Key is Key.Down or Key.Up&&shown.Count>0){
            Select(Math.Clamp(selected+(e.Key==Key.Up?-1:1),0,shown.Count-1));e.Handled=true;return;
        }
        if(e.Key==Key.Enter&&Keyboard.Modifiers==ModifierKeys.None&&!e.IsRepeat){
            if(list)OpenSelection();
            else if(Keyboard.FocusedElement is Button)return;
            else _=CreateAsync();
            e.Handled=true;
        }
    }
    void BuildList()
    {
        var area=content.Put(new DockPanel{Background=B("#222427"),Margin=new(0,0,1,0)});
        var heading=area.Put(new DockPanel{Margin=new(20,17,17,13)},Dock.Top);
        heading.Put(UI.Icon("\uE72C",RefreshList,"プロジェクト一覧を更新",28,13),Dock.Right);
        BuildOrganizer(heading);
        var filter=area.Put(new DockPanel{Margin=new(20,0,20,11),Background=B(Field),Height=30},Dock.Top);
        filter.Put(Glyph("\uE721",14,Muted),margin:9);
        var clear=filter.Put(UI.Icon("\uE894",()=>search.Clear(),"検索をクリア",26,11,Muted),Dock.Right);
        clear.Visibility=Visibility.Collapsed;
        var box=filter.Put(new Grid());box.Put(search);search.BorderThickness=new(0);search.Padding=new(2);
        var prompt=box.Put(Label("曲名・場所で検索",12,Muted));prompt.IsHitTestVisible=false;prompt.Margin=new(3,0,0,0);
        System.Windows.Automation.AutomationProperties.SetName(search,"プロジェクトを検索");
        search.TextChanged+=(_,_)=>{prompt.Visibility=search.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
            clear.Visibility=search.Text.Length==0?Visibility.Collapsed:Visibility.Visible;};
        var actions=area.Put(new DockPanel{Margin=new(20,13,20,19),LastChildFill=false},Dock.Bottom);
        open.Focusable=true;actions.Put(open,Dock.Right);
        actions.Put(Btn(Pair("\uE8A5","開く…",Ink,12),()=>BrowseFile(),"ファイルから開く　Ctrl + O",81,32,Edge)).Focusable=true;
        actions.Put(Btn(Pair("\uE8B7","フォルダー…",Ink,12),OpenFolder,"作業フォルダーから開く",119,32,Header),margin:6).Focusable=true;
        scroll.Content=rows;scroll.Margin=new(15,0,12,0);area.Put(scroll);
        AllowDrop=true;
        DragOver+=(_,e)=>{e.Effects=e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Copy:DragDropEffects.None;e.Handled=true;};
        Drop+=(_,e)=>{
            if(operation==null&&e.Data.GetData(DataFormats.FileDrop) is string[] {Length:1} files)Choose(files[0]);
            e.Handled=true;
        };
    }
    void RefreshList(){
        try{index=ProjectIndex.Read();ShowRows();UpdatePath();}
        catch(Exception ex){Info("一覧を読み込めません。"+ex.Message,true);}
    }
    void ShowRows()
    {
        string query=search.Text.Trim();
        string? prior=selected<0?null:shown[selected].Deleted?.StoredFile??shown[selected].Item.FullPath;
        rows.Children.Clear();shown.Clear();selected=-1;
        foreach(var (item,deleted) in OrderedProjects().Where(p=>p.Item.FullPath.Contains(query,StringComparison.CurrentCultureIgnoreCase))){
            int number=shown.Count;
            bool exists=File.Exists(deleted?.StoredFile??item.FullPath);
            var cell=new DockPanel();cell.Put(Glyph(!exists?"\uE7BA":inTrash?"\uE74D":item.Pinned?"\uE718":"\uE8D6",17,
                !exists?Hot:item.Pinned&&!inTrash?"#FFCE70":Accent)).Margin=new(0,0,9,0);
            var extra=cell.Put(Btn(inTrash?"操作 ▾":"整理 ▾",()=>RowMenu(number),
                inTrash?"元の場所に戻す・保存場所を開く":"固定・名前の変更・移動・削除",54,25,Edge),Dock.Right);
            extra.FontSize=11.5;
            var text=cell.Put(new StackPanel{VerticalAlignment=VerticalAlignment.Center});
            var head=text.Put(new DockPanel());
            head.Put(Label(exists?(deleted?.Removed??item.Opened).ToLocalTime().ToString("yyyy/MM/dd HH:mm"):"場所を確認",11,exists?Muted:Hot),Dock.Right,5);
            head.Put(Label(item.Name,13.5,Ink,true));
            text.Put(Label((deleted==null?"":deleted.WholeFolder?"フォルダー　":"曲のみ　")+item.Folder,11.5,Muted)).Margin=new(0,3,0,0);
            var row=rows.Put(Btn(cell,()=>{Select(number);scroll.Focus();},item.FullPath,double.NaN,61,Field));
            row.HorizontalContentAlignment=HorizontalAlignment.Stretch;row.BorderThickness=new(3,0,0,0);row.Margin=new(0,0,4,2);row.Padding=new(10,2,3,2);
            row.MouseDoubleClick+=(_,e)=>{if(!extra.IsMouseOver){Select(number);OpenSelection();e.Handled=true;}};
            row.PreviewMouseRightButtonUp+=(_,e)=>{RowMenu(number);e.Handled=true;};
            shown.Add((item,row,exists,deleted));
        }
        counter.Text=shown.Count+" 件";
        trashButton.Content=inTrash?"一覧へ戻る":$"ごみ箱 {index.Trash.Count}";
        listTitle.Text=inTrash?"ごみ箱":"プロジェクト一覧";
        sortButton.Visibility=inTrash?Visibility.Collapsed:Visibility.Visible;
        if(shown.Count==0){
            var empty=rows.Put(new StackPanel{Margin=new(15,64,15,0)});
            empty.Put(Glyph(query==""?"\uE8B7":"\uE721",35,"#82989B")).HorizontalAlignment=HorizontalAlignment.Center;
            var tip=empty.Put(Label(query!=""?"一致するプロジェクトがありません":inTrash?"ごみ箱は空です":"まだプロジェクトがありません",14,Ink,true));
            tip.HorizontalAlignment=HorizontalAlignment.Center;tip.Margin=new(0,16,0,6);
            var sub=empty.Put(Label(query!=""?"別の曲名やフォルダー名で検索してください。":inTrash?"削除したプロジェクトはここから元に戻せます。":"ここに曲や作業フォルダーをドロップできます。\n.otoroomp は専用プラグインとして登録します。",12,Muted));
            sub.TextAlignment=TextAlignment.Center;sub.HorizontalAlignment=HorizontalAlignment.Center;sub.TextWrapping=TextWrapping.Wrap;
        }
        Select(Math.Max(0,shown.FindIndex(p=>(p.Deleted?.StoredFile??p.Item.FullPath)==prior)));
    }
    internal void Select(int i)
    {
        selected=i>=0&&i<shown.Count?i:-1;open.IsEnabled=selected>=0&&(!inTrash||shown[selected].Exists);
        open.Content=inTrash?"元に戻す…":selected<0||shown[selected].Exists?"選択して開く":"場所を指定…";
        open.ToolTip=inTrash?"元の場所へ復元する　Enter":"選択中の曲を開く　Enter";
        for(int j=0;j<shown.Count;j++){
            var b=shown[j].Row;b.Background=B(j==selected?"#304340":"#2D3033");b.BorderBrush=B(j==selected?Accent:"#2D3033");
            if(j==selected&&b.IsLoaded)b.BringIntoView();
        }
    }
    void RowMenu(int i)
    {
        Select(i);
        ShowMenu(shown[i].Row,OrganizerMenu(i),true);
    }
    void OpenSelection()
    {
        if(selected<0)return;
        if(shown[selected].Deleted is {} removed){if(shown[selected].Exists)RestoreProject(removed);return;}
        var p=shown[selected].Item;
        if(File.Exists(p.FullPath))Choose(p.FullPath);else BrowseFile(p);
    }
    void BrowseFile(ProjectEntry? moved=null,string? initial=null)
    {
        var picker=new OpenFileDialog{Title=moved!=null?"移動先のプロジェクトを選択":"プロジェクトを開く",
            Filter=moved!=null?"OtoRoom プロジェクト|*.otoroom":"OtoRoom プロジェクト|*.otoroom;*.otoloom|"+PluginInstaller.Filter,FileName=moved?.FileName??""};
        if(initial!=null)picker.InitialDirectory=initial;
        if(picker.ShowDialog(this)==true)Choose(picker.FileName,moved);
    }
    void OpenFolder(){
        var dlg=new OpenFolderDialog{Title="既存の作業フォルダーを開く"};
        if(dlg.ShowDialog(this)==true)Choose(dlg.FolderName);
    }
    internal void Choose(string path,ProjectEntry? moved=null)
    {
        if(operation!=null||saving)return;
        try{
            if(moved==null&&RoomPlugin.IsFile(path)&&!Directory.Exists(path)){
                if(PluginInstaller.Confirm(this,path) is {} pack)PluginAdded(pack);
                return;
            }
            if(Directory.Exists(path)){
                var found=ProjectFolder.Find(path);
                if(found==null){BrowseFile(null,path);return;}
                path=found;
            }
            if(!File.Exists(path)||Path.GetExtension(path).ToLowerInvariant() is not (".otoroom" or ".otoloom")){
                Info("OtoRoom プロジェクトを選んでください。",true);return;
            }
            ChosenFile=Path.GetFullPath(path);Relocated=moved;Finish();
        }catch(Exception ex){Info(ex.Message,true);}
    }
    void Finish(){if(IsVisible)DialogResult=true;}
    void BrowseFolder()
    {
        var picker=new OpenFolderDialog{Title="プロジェクトの保存先を選択"};
        if(Directory.Exists(ParentFolder))picker.InitialDirectory=ParentFolder;
        if(picker.ShowDialog(this)==true)FolderField.Text=picker.FolderName;
    }
    void ChangeMeter(){
        ShowMenu(meter,MenuOf(new[]{(2,4),(3,4),(4,4),(5,4),(6,8),(7,8),(9,8),(12,8)}.Select<(int,int),(string,string,Action?)>(v=>
            ($"{v.Item1} / {v.Item2}",v==(numerator,denominator)?"✓":"",(Action?)(()=>{
                (numerator,denominator)=v;meter.Content=$"{numerator} / {denominator}  ▾";}))).ToArray()));
    }
    string GetTarget()
    {
        string dest=ProjectFolder.Location(ParentFolder,NameField.Text,child);
        if(!saving&&(!int.TryParse(bpm.Text,out int speed)||speed is <30 or >300||
           !int.TryParse(bars.Text,out int count)||count is <1 or >512))
            throw new InvalidDataException("テンポは 30〜300、小節数は 1〜512 で指定してください。");
        return dest;
    }
    void UpdatePath()
    {
        tick.Text=child?"\uE73A":"\uE739";
        try{
            var path=GetTarget();destination.Text=path;destination.ToolTip=path;
            string root=Path.GetDirectoryName(path)!;
            bool occupied=File.Exists(root)||Directory.Exists(root)&&Directory.EnumerateFileSystemEntries(root).Any();
            confirm.IsEnabled=!occupied;
            Info(occupied?"保存先にファイルがあります。空のフォルダーか別のプロジェクト名を選んでください。":
                child?"指定した場所に曲名のフォルダーを作ります。":"指定した空のフォルダーをそのまま使います。",occupied);
        }catch(Exception ex){destination.Text="保存先を確認してください";destination.ToolTip=null;confirm.IsEnabled=false;Info(ex.Message,true);}
    }
    internal async Task CreateAsync()
    {
        if(operation!=null)return;
        UpdatePath();if(!confirm.IsEnabled)return;
        using var cts=operation=new();
        content.IsEnabled=false;abort.Visibility=Visibility.Visible;Info("作業フォルダーを準備しています…");
        try{
            string file=GetTarget();
            var song=copy??new Song{Bpm=int.Parse(bpm.Text),Bars=int.Parse(bars.Text),Numerator=numerator,Denominator=denominator};
            Created=await Task.Run(()=>ProjectFolder.Create(file,song,source,originals,cts.Token),cts.Token);
            InitialSong=song;ChosenFile=Created.FilePath;
        }catch(OperationCanceledException){Info("作成をキャンセルしました。");}
        catch(Exception ex){Info(ex.Message,true);}
        finally{operation=null;content.IsEnabled=true;abort.Visibility=Visibility.Collapsed;}
        if(Created!=null)Finish();
    }
}
