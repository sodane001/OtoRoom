using Microsoft.Win32;
namespace OtoRoom;

public partial class Studio
{
    public AudioClip? ClipSelection {get;private set;}
    AudioClip? copiedClip;
    readonly StackPanel mediaList=new();
    TextBox mediaFilter=null!;
    CancellationTokenSource? loading;

    FrameworkElement BuildMediaPanel()
    {
        SetupDrop();var body=new DockPanel();
        body.AllowDrop=true;
        body.Drop+=(_,e)=>{if(e.Data.GetData(DataFormats.FileDrop) is string[] paths){e.Handled=true;_=ImportMaterials(paths);}};
        var bar=body.Put(new DockPanel{Height=34,Background=B(Header)},Dock.Top);
        bar.Put(HintFor(Btn(Pair("\uE710","素材を読込",Ink,12),BrowseMaterials,"MP3・WAV・MIDI を一覧へ追加",105,25,Edge),"materials"),margin:5);
        bar.Put(Label("タイムラインへドラッグで配置",11,Muted),margin:5);
        var filter=body.Put(new DockPanel{Margin=new(5,4,5,3),Height=26},Dock.Top);
        filter.Put(Label("名前・タグ",11,Muted),margin:4);
        filter.Put(UI.Icon("\uE8BB",()=>mediaFilter.Clear(),"検索を解除",24,11),Dock.Right);
        mediaFilter=filter.Put(new TextBox{MaxLength=80,Height=25,FontFamily=Face,FontSize=12});
        mediaFilter.TextChanged+=(_,_)=>RefreshMedia();
        mediaFilter.PreviewKeyDown+=(_,e)=>{if(e.Key is Key.Escape or Key.Enter){if(e.Key==Key.Escape)mediaFilter.Clear();Focus();e.Handled=true;}};
        body.Put(new ScrollViewer{Content=mediaList,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Focusable=false});
        return body;
    }
    void RefreshMedia()
    {
        mediaList.Children.Clear();
        string[] query=Tags(mediaFilter.Text);
        MaterialRows(query);
        if(Song.Tracks.Any(t=>t.Clips.Count>0))Heading(mediaList,"配置済みの音声");
        for(int j=0;j<Song.Tracks.Count;j++)
        {
            int i=j;var track=Song.Tracks[i];
            foreach(var c in track.Clips.OrderBy(c=>c.Tick))
            {
                string text=string.Join(' ',track.Name,track.Tags,c.Name,c.Tags,c.Source.Type);
                if(!query.All(q=>text.Contains(q,StringComparison.OrdinalIgnoreCase)))continue;
                var row=mediaList.Put(new DockPanel{Height=55,Margin=new(4,2,4,0),Background=B(c==ClipSelection?"#37484B":"#303336")});
                row.Put(new Border{Background=B(track.Tint),Width=3});
                row.Put(UI.Icon("\uE768",()=>PreviewAudio(c),"試聴・停止（最長 10 秒）",27,13,Accent));
                row.Put(UI.Icon("\uE710",()=>InsertAudioCopy(c),"再生位置に重ねて追加",27,13),Dock.Right);
                row.Put(Btn("#",()=>EditClipTags(c),"素材のタグを編集",24,23),Dock.Right);
                var info=new StackPanel();
                info.Put(Label(c.Name,12.5,Ink,true));
                info.Put(Label($"{c.Source.Type}   {c.Seconds:0.00} 秒   {i+1:00} {track.Name}   {Position(c.Tick)}",10.8,Muted));
                info.Put(Label(string.Join("  ",Tags(c.Tags+" "+track.Tags).Select(tag=>"#"+tag)),10,"#94D1C9"));
                var choose=row.Put(Btn(info,()=>{SelectTrack(i);SelectAudio(c);Seek(c.Tick);Workspace.Activate("arrange");Workspace.Activate("track");},
                    c.Name+"　｜　再生位置を移動してプロパティを開く",double.NaN,54));
                choose.Padding=new(3,0,3,0);choose.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            }
        }
        if(mediaList.Children.Count==0)
        {
            var message=mediaList.Put(Label(query.Length==0?"MP3・WAV・MIDI をここにドロップできます":"一致する素材がありません",12,Muted),margin:11);
            message.Height=45;
        }
    }
    public void SelectAudio(AudioClip? clip)
    {
        if(clip!=null&&!Current.Clips.Contains(clip))return;
        if(clip!=null)Selected.Clear();
        ItemFocus=false;
        ClipSelection=clip;
        Inspector();EffectRack();FxBrowser.OnTrack();SoundBrowser.OnTrack();RefreshMedia();UpdateSelection();
    }
    void PreviewAudio(AudioClip clip,int start=0,int? length=null)
    {
        try
        {
            if(Audio.PreviewSound==-2)Audio.StopPreview();
            else{Audio.AuditionClip(clip,!testing,start,length);Status("試聴中　"+clip.Name+"　・　最長 10 秒");}
        }
        catch(Exception ex){Status("試聴できません　"+ex.Message);}
    }
    void EditClipTags(AudioClip clip)
    {
        var labels=Prompt(clip.Name+" のタグ",clip.Tags,100);
        if(labels!=null)Edit(()=>clip.Tags=string.Join(" ",Tags(labels)));
    }
    static bool IsAudio(string path)=>Path.GetExtension(path).ToLowerInvariant() is ".mp3" or ".wav";
    public void OnFilesDropped(object sender,DragEventArgs e)
    {
        if(e.Data.GetData(DataFormats.FileDrop) is not string[] paths||paths.Length==0)return;
        e.Handled=true;
        if(paths.All(path=>IsAudio(path)||Path.GetExtension(path).ToLowerInvariant() is ".mid" or ".midi")&&!paths.All(IsAudio)){_=ImportMaterials(paths);return;}
        if(paths.All(IsAudio))
        {
            int at=PositionTick;
            if(Timeline.IsVisible&&Window.GetWindow(Timeline)==sender)
            {
                var pt=e.GetPosition(Timeline);
                if(new Rect(Timeline.RenderSize).Contains(pt))at=Timeline.DropTime(pt.X);
            }
            ImportAudio(paths,at);
        }
        else if(paths.Length==1)Open(paths[0]);
        else Status("複数ファイルの同時追加には MP3・WAV を選択してください。");
    }
    void BrowseAudio()
    {
        var dlg=new OpenFileDialog{Title="音声を新しいトラックに追加",Filter="音声ファイル|*.mp3;*.wav|MP3|*.mp3|WAV|*.wav",Multiselect=true};
        if(dlg.ShowDialog(this)==true)ImportAudio(dlg.FileNames,PositionTick);
    }
    void Busy(bool busy)
    {
        cancelBtn.Visibility=busy||rendering!=null?Visibility.Visible:Visibility.Collapsed;
        Workspace.IsEnabled=!busy;
        menusBar.IsEnabled=transportBar.IsEnabled=toolsTab.IsEnabled=!busy;
        foreach(Window child in OwnedWindows)if(child is not ExportWindow)child.IsEnabled=!busy;
    }
    async void ImportAudio(string[] paths,int tick)
    {
        if(loading!=null||rendering!=null){Status("現在のファイル処理が終わるまでお待ちください。");return;}
        if(paths.Length+Song.Tracks.Count>64){Status("トラックは最大64本です。");return;}
        using var cts=loading=new();
        try
        {
            var assets=Song.Sources.ToDictionary(a=>a.Key);
            long free=AudioAsset.MemoryLimit-assets.Values.Sum(a=>a.Cost);
            Busy(true);
            var clips=new List<AudioClip>();
            for(int i=0;i<paths.Length;i++)
            {
                string path=paths[i];Status($"読み込み中  {i+1}/{paths.Length}　{Path.GetFileName(path)}");
                var source=await Task.Run(()=>AudioAsset.Read(path,cts.Token,free),cts.Token);
                if(assets.TryGetValue(source.Key,out var known))source=known;
                else{assets[source.Key]=source;free-=source.Cost;}
                clips.Add(AudioClip.Create(source,Path.GetFileNameWithoutExtension(path),tick));
            }
            await KeepAudio(clips,cts.Token);
            cts.Token.ThrowIfCancellationRequested();
            AddClips(clips);
        }
        catch(OperationCanceledException){Status("音声の追加を中止しました");}
        catch(Exception ex){Error(ex);}
        finally{loading=null;Busy(false);}
    }
    public void AddClips(List<AudioClip> clips)
    {
        if(clips.Count==0)return;
        if(clips.Count+Song.Tracks.Count>64 || clips.Any(c=>c.Tick<0||c.Tick>=Limit||Song.ClipEnd(c)>Limit))
            throw new InvalidDataException("追加すると 64 トラックまたは 512 小節を超えます。");
        int first=Song.Tracks.Count;
        Checkpoint();
        foreach(var clip in clips)
        {
            Song.RememberAudio(clip);
            var t=new Track{Name=clip.Name[..Math.Min(40,clip.Name.Length)],Color=Song.Tracks.Count%Music.Colors.Length,Tags="音声",Clips=[clip]};
            Song.Tracks.Add(t);
        }
        Index=first;Selected.Clear();ClipSelection=clips[0];ItemFocus=false;
        Commit();Timeline.Reveal();Seek(clips[0].Tick);
        Workspace.Activate("arrange");Workspace.Activate("track");Workspace.Activate("media");
        Status($"{clips.Count} 件の音声を追加しました　｜　両端をドラッグでトリミング　・　分割 {ShortcutText("split")}");
    }
    void InsertAudioCopy(AudioClip clip,int? position=null)
    {
        int at=position??Song.GridAt(PositionTick,GridTicks);
        if(at<0||at>=Limit||Song.Clock.ClipEnd(at,clip.Frames)>Limit){Status("512 小節を超えます。");return;}
        if(!Song.Sources.Any(a=>a.Key==clip.AssetKey)&&Song.Sources.Sum(a=>a.Cost)+clip.Source.Cost>AudioAsset.MemoryLimit)
        {Status("音声データの容量上限を超えます。");return;}
        var copy=clip.Copy();copy.Tick=at;
        Edit(()=>{Current.Clips.Add(copy);ClipSelection=copy;Selected.Clear();});
        Timeline.Follow(at);Status("音声を追加しました。重なった区間はミックスされます。");
    }
    void MoveAudioTo()
    {
        if(ClipSelection is not AudioClip clip)return;
        if(AskTime(clip.Tick,0,clip.Frames) is int at){Edit(()=>clip.Tick=at);Seek(at);}
    }
    public void SplitAudio()
    {
        if(ClipSelection is not AudioClip clip)return;
        int at=PositionTick,cut=Song.Frame(at)-Song.Frame(clip.Tick);
        if(cut<1||cut>=clip.Frames){Status("分割する位置に再生カーソルを合わせてください。");return;}
        Edit(()=>{
            var right=clip.Copy();right.TrimMotion(clip.Tick-at);right.Tick=at;
            right.SlicePlayback(cut,clip.Frames-cut);
            clip.SlicePlayback(0,cut);
            Current.Clips.Add(right);ClipSelection=right;
        });
    }
    public ContextMenu ClipMenu()=>MenuOf(("ボーカルのピッチ補正…",ShortcutText("clipPitch"),OpenPitch),("中間点・移動方法",ShortcutText("motion"),()=>OpenMotion()),("再生位置で分割",ShortcutText("split"),SplitAudio),("位置を指定…","",MoveAudioTo),
        ("長さを変更…",ShortcutText("itemLength"),SetItemLength),(ClipSelection?.Reverse==true?"✓ 逆再生":"逆再生",ShortcutText("clipReverse"),ToggleReverse),
        ("複製",ShortcutText("duplicate"),()=>Paste(true)),("コピー",ShortcutText("copy"),()=>CopyNotes()),("削除",ShortcutText("delete"),DeleteNotes),
        ("タグを編集…","",()=>{if(ClipSelection!=null)EditClipTags(ClipSelection);}),
        ("エフェクトを追加…",ShortcutText("fx"),BrowseEffects));
}
