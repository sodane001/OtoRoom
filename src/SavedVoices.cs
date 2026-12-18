using Microsoft.Win32;
namespace OtoRoom;

public partial class Studio
{
    internal static string? ChooseVoiceFile(Window owner,bool folder)
    {
        if(folder){
            var dlg=new OpenFolderDialog{Title="音源のフォルダーを選択して OtoRoom に保存"};
            return dlg.ShowDialog(owner)==true?dlg.FolderName:null;
        }
        var file=new OpenFileDialog{Title="UTAU 音源を読み込んで OtoRoom に保存",
            Filter="UTAU 音源|*.zip;*.uar;character.txt;oto.ini;*.wav|音源アーカイブ（ZIP 形式）|*.zip;*.uar|音源の設定ファイル|character.txt;oto.ini|単独の原音（あ）|*.wav"};
        return file.ShowDialog(owner)==true?file.FileName:null;
    }
    public void RegisterVoice(){if(ChooseVoiceFile(this,false) is {} path)OpenVoices(path);}
    void RegisterVoiceFolder(){if(ChooseVoiceFile(this,true) is {} path)OpenVoices(path);}
    internal SavedVoices VoiceWindow()=>new(this,Item.Vocal&&ClipSelection==null?Item.Singer:defaultSinger,testing);
    internal void OpenVoices(string? source=null)
    {
        if(loading!=null||rendering!=null){Status("ファイル処理の完了後に音源を選択できます。");return;}
        var window=VoiceWindow();
        if(source!=null)window.Loaded+=async (_,_)=>await window.ImportAsync(source);
        window.ShowDialog();
        if(window.Choice is {} id){
            if(window.NewPart)AddSinger(id);
            else {UseSinger(id);Workspace.Activate("utau");}
        }
        RefreshVoiceList();
    }
    internal void VoiceSaved(VoiceRef voice)
    {
        RefreshVoiceList();
        // A previously missing singer may be referenced by more than one item.
        if(Song.Tracks.Any(t=>t.Items.Any(m=>m.Singer==voice.Id)))RefreshAll();
        Status($"「{voice.Name}」を保存しました　｜　WAV {voice.Waves} 個　・　原音名 {voice.AliasCount} 種類");
    }
    internal void PreferVoice(string id)
    {
        VoiceLibrary.Prefer(id);RefreshVoiceList();
        Status("新しい歌声アイテムの既定の音源　｜　"+VoiceLibrary.Default.Name);
    }
}

internal sealed class SavedVoices:Window
{
    readonly Studio studio;
    readonly bool testing;
    readonly DockPanel body=new(){Margin=new(16,13,16,14)};
    readonly DockPanel top=new();
    readonly StackPanel rows=new();
    readonly TextBox search=new(){Height=27,MaxLength=90,ToolTip="音源名で絞り込み"};
    readonly TextBlock count=Label("",12,Muted);
    readonly TextBlock message=Label("",12,Muted);
    readonly TextBlock detail=Label("",12,Muted);
    readonly Button apply,add,prefer,play,saveCopy;
    readonly Button close;
    readonly StackPanel actions=Row();
    readonly List<(VoiceRef voice,Button row)> visible=[];
    readonly ScrollViewer scroll;
    CancellationTokenSource? importing;
    string selected;
    public string? Choice {get;private set;}
    public bool NewPart {get;private set;}
    internal string SelectedId=>selected;
    internal bool IsImporting=>importing!=null;
    internal SavedVoices(Studio owner,string initial,bool test)
    {
        studio=owner;testing=test;selected=initial;
        Owner=owner;Title="保存済み音源　｜　UTAU";Icon=Logo();FontFamily=Face;FontSize=13;
        Width=694;Height=482;MinWidth=619;MinHeight=412;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        Background=B(Bg);Foreground=B(Ink);ShowInTaskbar=false;UseLayoutRounding=true;SnapsToDevicePixels=true;
        if(testing){Opacity=0;ShowActivated=false;}
        Content=body;
        body.Put(top,Dock.Top);
        var tools=top.Put(new DockPanel{Height=32,LastChildFill=false},Dock.Top);
        tools.Put(Pair("\uE720","歌声音源",Ink,15));
        tools.Put(count,margin:9);
        var read=tools.Put(Row(),Dock.Right);
        read.Put(Btn(Pair("\uE8E5","ファイルから…",Accent,12),()=>Browse(false),"ZIP・UAR・character.txt・oto.ini・WAV を選択",double.NaN,27,Header));
        read.Put(Btn(Pair("\uE8B7","フォルダーから…",Ink,12),()=>Browse(true),"展開済みの音源フォルダーを選択",double.NaN,27,Header),margin:5);
        read.Put(UI.Drop("UTAU から ▾",Installed,"この PC の UTAU 音源フォルダーから選んでコピー")).Background=B(Header);
        read.Put(UI.Icon("\uE838",ShowFolder,"OtoRoom の保存先を開く　｜　"+VoiceStorage.Root,27,14,Muted),margin:2);
        top.Put(Label("ZIP・UAR・character.txt・oto.ini・WAV や音源フォルダーをここにドロップして保存できます。",12,Muted),Dock.Top).Margin=new(0,6,0,10);
        var filter=top.Put(new DockPanel(),Dock.Top);filter.Margin=new(0,0,0,7);
        filter.Put(Glyph("\uE721",14,Muted),margin:6);filter.Put(Label("音源を検索",12,Muted)).Margin=new(1,0,10,0);
        filter.Put(UI.Icon("\uE894",()=>search.Clear(),"検索をクリア",28,13,Muted),Dock.Right);
        filter.Put(search);

        var footer=body.Put(new DockPanel(),Dock.Bottom);
        close=footer.Put(Btn("閉じる",CloseOrCancel,"音源だけ保存して閉じる",76,30,Edge),Dock.Right);
        footer.Put(actions);
        play=actions.Put(Btn(Pair("\uE768","試聴",Ink,12),Audition,"短いメロディで歌声を確認",75,30,Header));
        prefer=actions.Put(Btn("既定にする",SetPreferred,"新しい歌声アイテムと次回起動時に使用",90,30,Header),margin:5);
        actions.Put(Divider());
        apply=actions.Put(Btn(studio.Item.Vocal?"選択中の歌声に適用":"選択中の楽器を歌声に",()=>Choose(false),"ノートを残して音源を切り替えます",140,30,Edge));
        add=actions.Put(Btn(Label("＋ 歌声アイテムを追加",12.5,Dark,true),()=>Choose(true),"再生位置に新しいアイテムを作成",158,30,Accent),margin:5);
        message.MinHeight=26;message.TextWrapping=TextWrapping.Wrap;message.MaxHeight=70;
        body.Put(message,Dock.Bottom).Margin=new(0,4,0,8);
        var meta=body.Put(new DockPanel{Margin=new(0,8,0,0),Height=26},Dock.Bottom);
        saveCopy=meta.Put(Btn("コピーして保存",()=>{if(Current is {} r)_=ImportAsync(r.Folder);},"以前の登録先からこの PC の音源一覧にコピーします",111,25,Edge),Dock.Right);
        meta.Put(detail);
        scroll=new ScrollViewer{Content=rows,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Focusable=false};
        body.Put(Box(scroll,Field));
        search.TextChanged+=(_,_)=>Populate();
        PreviewKeyDown+=(_,e)=>{
            if(e.Key==Key.Escape){e.Handled=true;CloseOrCancel();return;}
            if(IsImporting)return;
            if(e.Key is Key.Up or Key.Down&&visible.Count>0){
                int i=visible.FindIndex(v=>v.voice.Id==selected);e.Handled=true;
                Select(visible[Math.Clamp(i+(e.Key==Key.Down?1:-1),0,visible.Count-1)].voice.Id);
            }
            if(e.Key==Key.Space&&!search.IsKeyboardFocusWithin&&play.IsEnabled){e.Handled=true;Audition();}
        };
        AllowDrop=true;
        PreviewDragOver+=(_,e)=>{
            if(e.Data.GetDataPresent(DataFormats.FileDrop)){
                e.Handled=true;e.Effects=IsImporting?DragDropEffects.None:DragDropEffects.Copy;
            }
        };
        PreviewDrop+=async (_,e)=>{
            if(e.Data.GetData(DataFormats.FileDrop) is not string[] paths)return;
            e.Handled=true;
            if(paths.Length!=1){Info("音源は 1 つずつドロップしてください。",Hot);return;}
            await ImportAsync(paths[0]);
        };
        Closing+=(_,e)=>{if(IsImporting){e.Cancel=true;importing?.Cancel();}};
        Closed+=(_,_)=>StopAudition();
        Populate();
        Info("「既定にする」で次回から使う音源を選べます。選択しただけでは曲は変わりません。");
    }
    VoiceRef? Current=>visible.FirstOrDefault(v=>v.voice.Id==selected).voice;
    static bool Available(VoiceRef voice)=>voice.Id==VoiceLibrary.Demo||Directory.Exists(voice.Folder);
    void Info(string text,string color=Muted)
    {
        message.Text=text;message.ToolTip=text;message.Foreground=B(color);
    }
    void Populate()
    {
        visible.Clear();rows.Children.Clear();
        var voices=studio.Singers;
        count.Text=$"{voices.Length} 件";
        foreach(var voice in voices.Where(r=>r.Name.Contains(search.Text.Trim(),StringComparison.OrdinalIgnoreCase)).OrderByDescending(r=>r.Preferred).ThenBy(r=>r.Id==VoiceLibrary.Demo).ThenBy(r=>r.Name)){
            bool local=studio.Work?.Local(voice.Id)!=null,ok=Available(voice);
            var line=new DockPanel();
            line.Put(Glyph(local?"\uE8B7":"\uE720",15,ok?"#F4BAD9":Hot)).Margin=new(3,0,11,0);
            line.Put(Label(!ok?"見つかりません":local?"作業フォルダー":voice.Stored?"保存済み":"従来の登録先",12,!ok?Hot:voice.Stored?Accent:Muted),Dock.Right,6);
            if(voice.Preferred)line.Put(Label("既定",12,"#FFCE87",true),Dock.Right,9);
            if(studio.Item.Singer==voice.Id)line.Put(Label("使用中",12,Ink),Dock.Right,8);
            line.Put(Label(voice.Name,13.5,Ink,true));
            var row=rows.Put(Btn(line,()=>Select(voice.Id),voice.Folder,double.NaN,38));
            row.HorizontalContentAlignment=HorizontalAlignment.Stretch;row.Padding=new(10,0,8,0);
            row.BorderThickness=new(3,0,0,0);row.Tag=voice.Id;
            System.Windows.Automation.AutomationProperties.SetName(row,voice.Name);
            visible.Add((voice,row));
        }
        if(visible.Count==0)rows.Put(Label(voices.Length==0?"ファイルまたはフォルダーから音源を登録してください。":"該当する音源がありません。",13,Muted)).Margin=new(16);
        Select(Current?.Id??visible.FirstOrDefault().voice?.Id??"");
    }
    internal void Select(string id)
    {
        if(selected!=id)StopAudition();
        selected=id;
        foreach(var r in visible){
            bool active=r.voice.Id==id;
            r.row.Background=B(active?"#304340":Field);
            r.row.BorderBrush=B(active?Accent:Field);
            if(active&&r.row.IsLoaded)r.row.BringIntoView();
        }
        var v=Current;
        bool ok=v!=null&&Available(v);
        bool localOnly=ok&&studio.Work?.Local(id)!=null&&!VoiceLibrary.All.Any(x=>x.Id==id);
        prefer.IsEnabled=ok&&!localOnly&&v?.Preferred!=true;play.IsEnabled=add.IsEnabled=ok;
        apply.IsEnabled=ok&&studio.ClipSelection==null&&studio.Item.Singer!=id;
        saveCopy.Visibility=localOnly||ok&&v is {Stored:false}?Visibility.Visible:Visibility.Collapsed;
        detail.Text=v==null?"":!ok?"元の音源をもう一度読み込んでください。":
            studio.Work?.Local(id)!=null?$"WAV {v.Waves:N0} 個　｜　原音名 {v.AliasCount:N0} 種類　｜　作業フォルダーに保存済み":
            v.Stored?$"WAV {v.Waves:N0} 個　｜　原音名 {v.AliasCount:N0} 種類　｜　この PC の OtoRoom に保存済み":
            "元フォルダーを参照中　｜　コピーすると元の場所を移動できます。";
        detail.ToolTip=v?.Folder;
    }
    internal void Choose(bool create)
    {
        if(IsImporting||Current is not {} voice||!Available(voice)||(!create&&!apply.IsEnabled))return;
        Choice=voice.Id;NewPart=create;Close();
    }
    internal void SetPreferred()
    {
        if(Current is not {} voice||!Available(voice))return;
        try{
            studio.PreferVoice(voice.Id);Populate();
            Info("新しい歌声アイテムには「"+voice.Name+"」を使います。次回起動時も有効です。",Accent);
        }catch(Exception ex){Info("既定の音源を変更できません。　"+ex.Message,Hot);}
    }
    internal void Audition()
    {
        try{
            if(studio.Audio.PreviewSound==-4){StopAudition();return;}
            if(Current is {} voice)studio.Audio.AuditionVoice(voice,!testing,studio.Work?.Local(voice.Id));
        }catch(Exception ex){Info("試聴できません。　"+ex.Message,Hot);}
    }
    void StopAudition(){if(studio.Audio.PreviewSound==-4)studio.Audio.StopPreview();}
    void CloseOrCancel()
    {
        if(importing!=null){importing.Cancel();Info("保存を中止しています…");}
        else Close();
    }
    void ShowFolder()
    {
        try{
            Directory.CreateDirectory(VoiceStorage.Root);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(VoiceStorage.Root){UseShellExecute=true});
        }catch(Exception ex){Info("保存先を開けません。　"+ex.Message,Hot);}
    }
    void Browse(bool folder)
    {
        if(Studio.ChooseVoiceFile(this,folder) is {} path)_=ImportAsync(path);
    }
    internal ContextMenu Installed()
    {
        var menu=new ContextMenu();
        foreach(var parent in new[]{Environment.SpecialFolder.ApplicationData,Environment.SpecialFolder.ProgramFilesX86,Environment.SpecialFolder.ProgramFiles}
            .Select(Environment.GetFolderPath).Where(p=>p.Length>0).Distinct(StringComparer.OrdinalIgnoreCase)){
            string path=Path.Combine(parent,"UTAU","voice");
            try{
                if(!Directory.Exists(path))continue;
                foreach(string dir in Directory.EnumerateDirectories(path).OrderBy(Path.GetFileName).Take(500)){
                    if(File.GetAttributes(dir).HasFlag(FileAttributes.ReparsePoint))continue;
                    var item=new MenuItem{Header=Path.GetFileName(dir),ToolTip=dir,InputGestureText="読み込む"};
                    item.Click+=async (_,_)=>await ImportAsync(dir);menu.Items.Add(item);
                }
            }catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){}
        }
        if(menu.Items.Count==0)menu.Items.Add(new MenuItem{Header="標準の保存先に音源がありません",IsEnabled=false});
        menu.Items.Add(new Separator());var open=new MenuItem{Header="ほかのフォルダーを選択…"};
        open.Click+=(_,_)=>Browse(true);menu.Items.Add(open);
        return menu;
    }
    internal async Task<VoiceRef?> ImportAsync(string path)
    {
        if(IsImporting)return null;
        StopAudition();
        using var token=importing=new CancellationTokenSource();
        try{
            top.IsEnabled=scroll.IsEnabled=saveCopy.IsEnabled=actions.IsEnabled=false;close.Content="中止";
            close.ToolTip="読み込みを中止します";
            Info("音源を確認中…　"+Path.GetFileName(path));
            var progress=new Progress<(int done,int total)>(p=>{
                if(importing==token&&!token.IsCancellationRequested)Info($"保存中　{p.done:N0} / {p.total:N0} ファイル　・　{Path.GetFileName(path)}",Accent);
            });
            var bank=await Task.Run(()=>VoiceStorage.Import(path,false,token.Token,progress),token.Token);
            if(studio.Work is {} project)await Task.Run(()=>project.AddVoice(bank,token.Token),token.Token);
            studio.VoiceSaved(bank.Ref);
            search.Clear();selected=bank.Ref.Id;Populate();
            Info("「"+bank.Ref.Name+"」を保存しました。"+(Path.GetExtension(path).Equals(".wav",StringComparison.OrdinalIgnoreCase)?"歌詞「あ」でこの原音を鳴らせます。":"「閉じる」で曲を変更せずに終了できます。"),Accent);
            return bank.Ref;
        }catch(OperationCanceledException){Info("音源の読み込みを中止しました。");}
        catch(Exception ex){Info("音源を保存できません。　"+ex.Message,Hot);}
        finally{
            top.IsEnabled=scroll.IsEnabled=saveCopy.IsEnabled=actions.IsEnabled=true;
            close.Content="閉じる";close.ToolTip="音源だけ保存して閉じる";importing=null;
        }
        return null;
    }
}
