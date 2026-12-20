using Microsoft.Win32;
using System.Windows.Shell;
using System.Windows.Threading;
namespace OtoRoom;

public partial class Studio:Window
{
    public static string SettingsFolder=>Environment.GetEnvironmentVariable("OTOROOM_PROFILE")??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"OtoRoom");
    static void MigrateProfile()
    {
        if(Environment.GetEnvironmentVariable("OTOROOM_PROFILE")!=null)return;
        string old=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"OtoLoom");
        ImportProfile(old,SettingsFolder);
    }
    static void ImportProfile(string old,string folder)
    {
        if(!Directory.Exists(old)||File.Exists(Path.Combine(folder,".migrated")))return;
        try
        {
            Directory.CreateDirectory(folder);
            foreach(var name in new[]{"workspace.json","library.json","preferences.json"})
            {
                string file=Path.Combine(old,name),target=Path.Combine(folder,name);
                if(!File.Exists(file)||File.Exists(target))continue;
                if(name=="preferences.json"){var p=Preferences.Load(file);p.Wheel=0;p.Save(target);}
                else File.Copy(file,target);
            }
            File.WriteAllText(Path.Combine(folder,".migrated"),UI.Version);
        }catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){}
    }
    public Song Song=new();
    public int Index;
    int Bar=>Song.Bar;
    int Limit=>Song.Limit;
    string Position(int tick)=>Song.Position(tick);
    public Track Current=>Song.Tracks[Index];
    public HashSet<Note> Selected=[];
    List<Note> clipboard=[];
    public readonly Synth Audio=new();
    public readonly Arrangement Timeline;
    public readonly PianoRoll Roll;
    public readonly DockWorkspace Workspace;
    public int PositionTick=>Math.Min(Song.Duration,Audio.Tick);
    public int GridTicks=24,LengthTicks=48,DefaultVel=94;
    public static readonly int[] Units=[384,192,96,48,32,24,16,12];
    public static string Unit(int n)=>n switch{32=>"1/8 T",16=>"1/16 T",_=>"1/"+(Whole/n)};
    record State(Song Song,int Track,long Id,int Clip,bool FocusItem,(int Part,int Note)[]? Selection=null);
    (int,int)[] SelectionIndices()=>Current.Items.SelectMany((m,i)=>m.Notes.Select((n,j)=>(n,i,j)))
        .Where(p=>Selected.Contains(p.n)).Select(p=>(p.i,p.j)).ToArray();
    State Snapshot(bool copy)=>new(copy?VstRack.HistoryCopy(Song):Song,Index,revision,ClipSelection==null?-1:Current.Clips.IndexOf(ClipSelection),ItemFocus);
    readonly List<State> past=[],future=[];
    long revision,counter,saved;
    string? file;
    string title="無題";
    readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(32)};
    readonly bool testing;
    bool wasPlaying;
    CancellationTokenSource? rendering;
    public Studio(bool test=false)
    {
        testing=test;
        Title="OtoRoom";Icon=Logo();FontFamily=Face;FontSize=13;Background=B(Base);Foreground=B(Ink);
        UseLayoutRounding=true;SnapsToDevicePixels=true;
        Width=Math.Min(1490,SystemParameters.WorkArea.Width*.94);Height=Math.Min(925,SystemParameters.WorkArea.Height*.94);
        MinWidth=960;MinHeight=620;WindowStartupLocation=WindowStartupLocation.CenterScreen;
        WindowChrome.SetWindowChrome(this,new(){CaptionHeight=29,ResizeBorderThickness=new(5),GlassFrameThickness=new(0),CornerRadius=new(0),UseAeroCaptionButtons=false});
        if(!test&&SystemParameters.WorkArea.Height<=900)WindowState=WindowState.Maximized;
        Timeline=new(this);Roll=new(this);Workspace=new(this);
        if(!testing)MigrateProfile();
        if(!testing)pluginSignal=PluginChanges.Listen();
        RoomPlugins=PluginStore.Load();
        ConfigureShortcuts();
        Background=B(Base);Foreground=B(Ink);
        GridTicks=Prefs.Grid;LengthTicks=Prefs.Length;DefaultVel=Prefs.Velocity;Roll.Ghost=Prefs.ShowGhost;
        if(test)Song=Song.Demo();
        BuildUI();
        Workspace.Restore(!test);
        RefreshAll();
        Loaded+=(_,_)=>{Roll.Center();timer.Start();};
        timer.Tick+=(_,_)=>RefreshPlayback();
        AttachCommands(this);
        Closing+=(_,e)=>{
            if(testing)return;
            if(loading!=null||rendering!=null){Status("処理の完了を待つか、キャンセルしてください。");e.Cancel=true;return;}
            e.Cancel=!Confirm();if(!e.Cancel){SaveProjectOptions();Workspace.Save();}
        };
        Closing+=(_,e)=>{if(!e.Cancel)ReleaseDock();};
        Closed+=(_,_)=>{timer.Stop();openProjectLock?.Dispose();pluginSignal?.Dispose();vocaloidView.Dispose();Audio.Dispose();};

    }
    internal event Action? ModelChanged;
    internal event Action<int>? PositionChanged;
    public void RefreshPlayback(bool exact=false)
    {
        if(Audio.Playing||wasPlaying||exact)
        {
            int tick=PositionTick;
            if(Prefs.Follow){Timeline.Follow(tick);Roll.Follow(tick);}
            else{Roll.InvalidateVisual();Timeline.InvalidateVisual();}
            if(Prefs.Follow)VocalRoll.Follow(tick);else VocalRoll.InvalidateVisual();
            if(PitchEditor.Graph.IsVisible){
                if(Prefs.Follow)PitchEditor.Graph.Follow(tick);else PitchEditor.Graph.InvalidateVisual();
            }
            UpdatePerformance(tick,exact);Transport();
            wasPlaying=Audio.Playing;
        }
        if(VocalRoll.IsMouseCaptured)VocalRoll.ScrollSelection();
        if(Roll.IsMouseCaptured)Roll.ScrollSelection();
        ReceiveTransport();WatchVst();CheckVocaloidDock();PollVocaloidSync();PollVocaloidScore();
        SoundBrowser.UpdatePreview();UpdatePhrasePreview();SyncToolPreviews();BeatTool?.UpdatePosition();PollBackup();
        PollPlugins();
        foreach(var m in meters)m.InvalidateVisual();MasterTool?.Meter();Recorder?.Meter();VisualTool?.Update();
    }
    public void Status(string text)=>status.Text=text;
    public void Checkpoint([System.Runtime.CompilerServices.CallerMemberName]string operation="")
    {
        past.Add(Snapshot(true));
        int capacity=Math.Clamp(250000/Math.Max(1,Song.Tracks.Sum(t=>t.Items.Sum(p=>p.Notes.Count+(p.Crop?.Hidden.Count??0)))),3,70);
        if(past.Count>capacity)past.RemoveRange(0,past.Count-capacity);
        future.Clear();revision=++counter;RecordHistory(operation);
    }
    public void Undo(bool redo=false)=>GoToHistory(null,redo);
    void RefreshAll(bool rebuildAudio=true)
    {
        if(ClipSelection!=null&&!Current.Clips.Contains(ClipSelection))ClipSelection=null;
        Work?.Bind(Song);
        if(rebuildAudio)Audio.SetSong(Song);
        if(!testing&&Audio.HasMonitor)try{Audio.MonitorEditors();}catch(Exception ex){Status("歌声の試聴を開始できません。"+ex.Message);}
        UpdateTitle();Transport();Inspector();Mixer();UpdateSelection();UpdateVocaloidDock();
        RefreshPerformance();
        SoundBrowser.OnTrack();FxBrowser.OnTrack();EffectRack();RefreshMedia();
        RefreshUnits();RefreshSongTools();RefreshHarmonyTools();RefreshSynthTool();BeatTool?.Sync();
        barsBtn.Content=Song.Bars+" 小節  ▾";
        ModelChanged?.Invoke();
    }
    void UpdateTitle()
    {
        HistoryTool?.Sync();
        Title=(saved==revision?"":"* ")+title+"   —   OtoRoom";
        project.Text=(saved==revision?"":"●  ")+title;
        undoBtn.IsEnabled=past.Count>0&&Recorder?.Active!=true;redoBtn.IsEnabled=future.Count>0&&Recorder?.Active!=true;
    }
    public void Commit()
    {
        Song.Bars=Math.Max(Song.RequiredBars,Song.Bars);
        Song.FitSongItems();
        QueueVocaloid();
        RefreshAll();
    }
    public void Edit(Action action,[System.Runtime.CompilerServices.CallerMemberName]string operation=""){Checkpoint(operation);action();Commit();}
    public void UpdateSelection()
    {
        SyncPianoWorkspace();
        if(Selected.Count>0)ItemFocus=false;
        if(arpeggios?.IsVisible==true)arpeggios.Refresh();
        AutomationEditor?.CheckSelection();Shelf?.Sync();SyncDrumSwitch();ScaleTool?.UpdateSelection();SingingPanel?.Refresh();
        Roll.InvalidateVisual();Timeline.InvalidateVisual();
        UpdateVocaloidRoll();RefreshVocal();Tuner?.Refresh();RefreshNoteInspector();Score.SyncSelection();View.InvalidateVisual();UpdateOperationState();
        selection.Text=Selected.Count==0?$"{Current.Name}  /  {ItemLabel}   {SequencerNotes?.Count??Current.Notes.Count} 音":$"{Selected.Count} ノート選択中";
        selection.Foreground=B(Current.Tint);
        if(ClipSelection is AudioClip c)selection.Text=c.Name+"　"+c.Seconds.ToString("0.00")+" 秒";
        if(Selected.Count==1)
        {
            var n=Selected.First();
            Status($"{PianoRoll.NoteLabel(n.Pitch,Item)}     位置  {Position(n.Tick)}     長さ  {n.Length} tick     ベロシティ  {n.Velocity}");
        }
    }
    public void SelectTrack(int i)
    {
        Index=i;ClipSelection=null;ItemFocus=false;Selected.Clear();RefreshAll();Timeline.Reveal();Roll.Center();Status(Current.Name+"  ・  "+Item.Instrument);
    }
    public void Toggle(int i,bool solo)=>Edit(()=>{var t=Song.Tracks[i];if(solo)t.Solo=!t.Solo;else t.Mute=!t.Mute;});
    void AddTrack(int sound=0,bool duplicate=false)
    {
        if(Song.Tracks.Count>=64){Status("トラックは最大 64 本です。");return;}
        Checkpoint();
        var t=duplicate?Current.Copy():new Track{Sound=sound,Name=Sounds[sound]};
        if(duplicate)t.Name=t.Name[..Math.Min(36,t.Name.Length)]+" コピー";
        t.Color=Song.Tracks.Count%Music.Colors.Length;
        Song.Tracks.Add(t);SelectTrack(Song.Tracks.Count-1);
    }
    void RemoveTrack()
    {
        if(Song.Tracks.Count==1)return;
        Checkpoint();Song.Tracks.RemoveAt(Index);SelectTrack(Math.Min(Index,Song.Tracks.Count-1));
    }
    void ShiftTrack(int delta)
    {
        int i=Index+delta;if(i<0||i>=Song.Tracks.Count)return;
        Checkpoint();var t=Current;Song.Tracks.RemoveAt(Index);Song.Tracks.Insert(i,t);SelectTrack(i);
    }
    public void Rename()
    {
        var name=Prompt("トラック名",Current.Name,40)?.Trim();
        if(!string.IsNullOrEmpty(name))Edit(()=>Current.Name=name);
    }
    public void DeleteNotes()
    {
        if(ClipSelection is AudioClip clip)
        {
            Edit(()=>{Current.Clips.Remove(clip);ClipSelection=null;},"音声を削除");Status("クリップを削除しました");return;
        }
        if(ItemFocus){RemovePart();return;}
        if(Selected.Count==0)return;
        Edit(()=>{foreach(var part in Current.Items)part.Notes.RemoveAll(Selected.Contains);Selected.Clear();});Status("ノートを削除しました");
    }
    void CopyNotes(bool cut=false)
    {
        copiedItem=null;copiedOwners.Clear();
        if(ClipSelection==null&&ItemFocus){copiedItem=Item.Copy();copiedClip=null;clipboard.Clear();if(cut)RemovePart();Status("アイテムをコピーしました");return;}
        if(ClipSelection is AudioClip c)
        {
            copiedClip=c.Copy();clipboard.Clear();if(cut)DeleteNotes();Status("音声クリップをコピーしました");return;
        }
        if(Selected.Count==0)return;
        copiedClip=null;
        CopySelectedNotes();
        if(cut)DeleteNotes();
        Status($"{clipboard.Count} ノートを"+(cut?"切り取りました":"コピーしました"));
    }
    void Paste(bool duplicate=false)
    {
        if((duplicate?ClipSelection:copiedClip) is AudioClip c){InsertAudioCopy(c,duplicate?Song.ClipEnd(c):null);return;}
        if((duplicate?ItemFocus?Item:null:copiedItem) is {} part){
            int where=duplicate?Item.End:Song.GridAt(PositionTick,GridTicks);
            if(where+part.End-part.From>Limit){Status("配置できる範囲を超えます。");return;}
            AddPart(part.Copy(),where);return;
        }
        var list=duplicate?Selected.ToList():clipboard;
        if(list.Count==0)return;
        int start=list.Min(n=>n.Tick),last=list.Max(n=>n.End);
        int at=duplicate?((last+GridTicks-1)/GridTicks*GridTicks):Song.GridAt(PositionTick,GridTicks);
        if(at+last-start>Limit){Status("512 小節を超えます。");return;}
        Edit(()=>{
            ClipSelection=null;ItemFocus=false;Selected.Clear();
            PasteIntoOwners(list,at-start,duplicate);
        });
        Roll.Follow(at);Roll.Center();if(Item.Vocal){VocalRoll.Follow(at);VocalRoll.Center();}
    }
    void All()=>SelectRollNotes();
    void ChangeNotes(Action<Note> change)
    {
        if(Selected.Count>0)Edit(()=>{foreach(var n in Selected)change(n);});
    }
    void MoveNotes(int ticks,int pitch)
    {
        if(Selected.Any(n=>n.Tick+ticks<0||n.End+ticks>Limit||n.Pitch+pitch<0||n.Pitch+pitch>127))return;
        ChangeNotes(n=>{n.Tick+=ticks;n.Pitch+=pitch;});
        if(Selected.Count!=0){
            var first=Selected.MinBy(n=>n.Tick)!;
            Roll.Reveal(first);if(Item.Vocal)VocalRoll.Reveal(first);
            if(pitch!=0)Preview(first.Pitch);
        }
    }
    void Quantize()=>ChangeNotes(n=>n.Tick=Math.Min(Song.GridAt(n.Tick,GridTicks),Limit-n.Length));
    void Velocity()
    {
        if(Number("ベロシティ",Selected.FirstOrDefault()?.Velocity??DefaultVel,1,127) is int v){DefaultVel=Prefs.Velocity=v;SavePreferences();ChangeNotes(n=>n.Velocity=v);}
    }
    public void Seek(int tick,Board? source=null)
    {
        if(Recorder?.Active==true){Status("録音中は開始位置を固定しています。録音終了後に「今の赤線へ」で配置先を変更できます。");return;}
        tick=Math.Clamp(tick,0,Song.Duration);Audio.Seek(tick);
        if(PitchEditor?.Graph is {IsVisible:true} graph){graph.ResumeFollow();if(source!=graph)graph.Follow(tick);graph.InvalidateVisual();}
        Roll.ResumeFollow();Timeline.ResumeFollow();VocalRoll.ResumeFollow();if(source!=VocalRoll)VocalRoll.Follow(tick);VocalRoll.InvalidateVisual();
        if(source!=Roll)Roll.Follow(tick);
        if(source!=Timeline)Timeline.Follow(tick);
        Roll.InvalidateVisual();Timeline.InvalidateVisual();UpdatePerformance(tick,true);Transport();
    }
    public void Preview(int pitch,int? velocity=null,Note? source=null)
    {
        if(testing||Audio.Playing||Recorder?.Active==true||!Prefs.Preview)return;
        try{
            var note=source??Selected.FirstOrDefault(n=>n.Pitch==pitch);
            var owner=note==null?Item:NoteOwner(note)??Item;
            var track=Vocaloid7.IsEditor(owner.Generator)?new Track{Sound=0,Volume=76,Pan=Current.Pan}:
                owner==Item?Current:new Track{Items=[owner],Volume=Current.Volume,Pan=Current.Pan};
            Audio.Preview(track,pitch,velocity??DefaultVel,source:note);
        }catch(Exception e){Status("試聴できません　"+e.Message);}
    }
    void PlayPause()
    {
        if(Recorder?.Active==true){Recorder.Stop();return;}
        try
        {
            if(Audio.Playing)Audio.Pause();
            else if(!FlushVocaloidEdits())return;
            else if(testing){if(PositionTick>=Song.Duration)Seek(0);Audio.Playing=true;}
            else Audio.Play();
            Status(Audio.Playing?"再生中　｜　"+Hint("一時停止","play")+"　・　"+Hint("停止","stop"):"一時停止　｜　"+Hint("再開","play"));
            if(Audio.Playing&&Audio.VoiceWarning!=null)Status(Audio.VoiceWarning);
            Transport();
        }
        catch(Exception e){Error(e);}
    }
    void Stop(){if(Recorder?.Active==true){Recorder.Stop();return;}Audio.Pause(true);Seek(0);}
    // The transport updates the last active entry of the edited type.
    // Inserting a new event is always explicit in the map.
    public void Tempo(int bpm)
    {
        if(bpm is <30 or >300||bpm==Song.TempoAt(PositionTick))return;
        int tick=Song.Changes.LastOrDefault(c=>c.Tick<=PositionTick&&c.Bpm!=null)?.Tick??0;
        ChangeTime(tick,bpm,null,null);
    }
    public void SetMeter(int n,int d)
    {
        var meter=Song.MeasureAt(PositionTick);
        if(!ValidMeter(n,d)||n==meter.Numerator&&d==meter.Denominator)return;
        int tick=Song.Changes.LastOrDefault(c=>c.Tick<=PositionTick&&c.Numerator!=null)?.Tick??0;
        ChangeTime(tick,null,n,d);
    }
    void SetBars()
    {
        if(Number("曲の長さ（小節）",Song.Bars,Song.RequiredBars,512) is int n)Edit(()=>Song.Bars=n);
    }
    bool Confirm()
    {
        if(Recorder?.ConfirmSwitch()==false)return false;
        if(!FlushVst()){
            if(testing)return false;
            return MessageBox.Show(this,CaptureIssue+"\n\n変更を保存せずに続行しますか？","OtoRoom",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes;
        }
        if(revision==saved)return true;
        var answer=MessageBox.Show(this,"「"+title+"」の変更を保存しますか？","OtoRoom",MessageBoxButton.YesNoCancel,MessageBoxImage.Question);
        return answer==MessageBoxResult.No||answer==MessageBoxResult.Yes&&Save();
    }
    public void New(bool demo=false)
    {
        if(loading==null&&Confirm())Reset(demo?Song.Demo():new Song(),demo?"星のしずく  (デモ)":"無題",null);
    }
    void Reset(Song song,string name,string? path,ProjectFolder? folder=null)
    {
        if(Work!=null&&Work!=folder)SaveProjectOptions();
        Stop();ClipSelection=null;copiedItem=null;copiedClip=null;Song=song;Index=0;Selected.Clear();file=path;title=name;
        previousLayout=null;clipboard.Clear();copiedOwners.Clear();
        ChangeWork(folder);
        descriptions.Clear();past.Clear();future.Clear();saved=revision=counter=0;CloseEffectsList();ItemFocus=false;
        BeatTool?.ResetGrid();Timeline.Zoom(0);Roll.Zoom(0);Timeline.Reveal();RefreshAll();Roll.Center();RollHint();
    }
    const string ProjectFilter="OtoRoom プロジェクト|*.otoroom";
    void Browse(bool midi=false)
    {
        var dlg=new OpenFileDialog{Filter=ProjectFilter+";*.otoloom|MIDI ファイル|*.mid;*.midi|音声を追加|*.wav;*.mp3|"+PluginInstaller.Filter,FilterIndex=midi?2:1};
        if(dlg.ShowDialog(this)==true)Open(dlg.FileName);
    }
    public void Open(string path)=>OpenCore(path);
    async void OpenCore(string path,ProjectEntry? moved=null,bool confirmed=false,string? restore=null)
    {
        if(loading!=null||rendering!=null)return;
        if(RoomPlugin.IsFile(path)&&!Directory.Exists(path)){ImportPlugin(path);return;}
        if(Directory.Exists(path)){
            var main=ProjectFolder.Find(path);
            if(main==null){Status("フォルダー内の .otoroom ファイルを指定してください。");return;}
            path=main;
        }
        if(IsAudio(path)){ImportAudio([path],PositionTick);return;}
        if(!confirmed&&!Confirm())return;
        path=Path.GetFullPath(path);
        using var cts=loading=new();
        Effect? reopenEditor=null;
        Busy(true);Status("読み込み中　"+Path.GetFileName(path));
        try
        {
            bool midi=Path.GetExtension(path).ToLowerInvariant() is ".mid" or ".midi";
            var song=await Task.Run(()=>midi?MidiIO.Read(path):Song.Load(path,cts.Token),cts.Token);
            cts.Token.ThrowIfCancellationRequested();
            var folder=song.IsBackup?null:song.LoadedFrom;
            bool separateBackup=song.IsBackup;
            if(restore==null&&!testing&&folder?.HasRecovery==true){
                var answer=MessageBox.Show(this,"前回の保存より新しい自動保存が見つかりました。復元して開きますか？\n「いいえ」で最後に手動保存した曲を開きます。","OtoRoom　｜　"+folder.Name,MessageBoxButton.YesNoCancel,MessageBoxImage.Question);
                if(answer==MessageBoxResult.Cancel)return;
                if(answer==MessageBoxResult.Yes)restore=ProjectFolder.Recovery;
            }
            if(restore!=null){
                song=await LoadBackup(song,restore,cts.Token);
                folder=song.LoadedFrom!.RestoreTo(folder!);
            }
            if(song.Tracks.SelectMany(t=>t.Items).Any(m=>m.Vocal&&m.Notes.Count>0)){
                Status("歌声を準備中　"+Path.GetFileName(path));
                await Task.Run(()=>WarmVoices(song,cts.Token),cts.Token);
                cts.Token.ThrowIfCancellationRequested();
            }
            if(VstRack.Effects(song).Any())
            {
                Status(Vocaloid7.HasEditor(song)?Vocaloid7.Waiting:"VST を起動中　"+Path.GetFileName(path));
                using var prepared=new VstRack{Catalog=Audio.Plugins.Catalog.Copy()};
                await Task.Run(()=>prepared.Prepare(song,cts.Token),cts.Token);
                cts.Token.ThrowIfCancellationRequested();
                Audio.Plugins.Adopt(prepared);
            }
            Reset(song,Path.GetFileNameWithoutExtension(path),separateBackup||midi||Path.GetExtension(path).Equals(".otoloom",StringComparison.OrdinalIgnoreCase)?null:path,folder);
            if(folder!=null)RestoreProjectOptions();
            if(separateBackup||restore!=null){
                revision=++counter;UpdateTitle();Status("バックアップから復元しました。内容を確認して保存してください。");
            }
            if(midi)pendingOriginals.Add(path);
            if(folder?.Warning is {} warning)Status(warning);
            RememberProject(relocated:moved);
            if(VstRack.Effects(Song).Any(f=>Audio.Plugins.Problem(f)!=null))Status("未登録または停止中の VST があります。該当する処理をバイパスしました。");
            if(Audio.VoiceWarning!=null)Status(Audio.VoiceWarning);
            // V7 can open its own editor during project restore, before IPlugView is requested.
            if(!midi&&VocaloidEffect is {} v7&&Audio.Plugins.Get(v7) is {Healthy:true} connected&&
                (Workspace.IsCurrent("vocaloid")||VstEditorWindow.FindMain(connected.ProcessId)!=0))reopenEditor=v7;
            if(midi){Song.RememberMidi(song,Path.GetFileNameWithoutExtension(path));RefreshMedia();Workspace.Activate("media");revision=++counter;UpdateTitle();Status($"MIDI 読み込み完了　・　{Song.Bpm} BPM　{Song.Numerator}/{Song.Denominator} 拍子");}
        }catch(OperationCanceledException){Status("読み込みを中止しました");}
        catch(Exception ex){Status("読み込みに失敗しました");Error(ex);}
        finally{loading=null;Busy(false);}
        if(reopenEditor!=null)await ShowVst(reopenEditor);
    }
    void Error(Exception e)=>MessageBox.Show(this,e.Message,"OtoRoom",MessageBoxButton.OK,MessageBoxImage.Warning);
    bool Save(bool force=false)
    {
        if(!CaptureForSave())return false;
        try{return file==null||force?SaveInNewFolder():SaveProject();}
        catch(Exception ex){Error(ex);return false;}
    }
    void ExportMidi()
    {
        if(rendering!=null||loading!=null)return;
        var dlg=new SaveFileDialog{FileName=title,Filter="標準 MIDI ファイル|*.mid",DefaultExt=".mid"};
        if(!SetExportDirectory(dlg)||dlg.ShowDialog(this)!=true)return;
        var song=Song.Copy();string path=dlg.FileName;
        if(song.Tracks.Any(t=>t.Clips.Count>0)&&MessageBox.Show(this,"MIDI に音声クリップやエフェクトは含まれません。ノートを書き出しますか？","MIDI 書き出し",MessageBoxButton.OKCancel,MessageBoxImage.Information)!=MessageBoxResult.OK)return;
        try{MidiIO.Save(song,path);Status("MIDI を保存しました　"+path);}catch(Exception ex){Error(ex);}
    }
}
