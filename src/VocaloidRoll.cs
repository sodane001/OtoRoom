using Microsoft.Win32;
namespace OtoRoom;

public partial class Studio
{
    readonly Button vocaloidOpen=new();
    StackPanel rollEditTools=null!,rollEntryTools=null!;
    readonly TextBlock editorReadOnly=Label("   VOCALOID7　｜　クリックで再生位置を移動　・　ダブルクリックで編集画面へ   ",12,Accent,true);
    readonly DockPanel vocaloidRollBar=new(){Height=32,Background=B("#253637"),Visibility=Visibility.Collapsed};
    readonly TextBlock vocaloidHint=Label("",12,Muted);
    Button draftSwitch=null!,vocalRefresh=null!,scoreMenu=null!;
    MusicItem? displayedVocaloid;
    VocaloidScore? sequence;
    VocaloidReference? reference;
    byte[]? lastScoreState,lastLiveState;
    Note[] shownNotes=[];
    int projectedFrom,projectedEnd,projectedLimit,scoreRevision,voiceTrack;
    bool draftChosen,fetchingScore;
    long nextRead;
    string readError="";
    internal IReadOnlyList<Note>? SequencerNotes=>displayedVocaloid==Item&&ClipSelection==null&&!draftChosen&&shownNotes.Length!=0?shownNotes:null;
    internal string SequencerSource(Note note)
    {
        var title=reference?.Name??"VOCALOID7";
        return sequence?.Visible.TryGetValue(note,out var entry)==true?
            $"{title}　・　トラック {entry.Track:00}"+(entry.Muted?"　・　ミュート":""):title;
    }
    internal string SequencerColor(Note note)
    {
        if(sequence?.Visible.TryGetValue(note,out var entry)==true){
            if(entry.Muted)return "#A1A4AE";
            return (entry.Track%6) switch{2=>"#F3BAD3",3=>"#F3C481",4=>"#A9C4FA",5=>"#C6B9F8",0=>"#CCE09B",_=>"#72DED0"};
        }
        return "#72DED0";
    }
    FrameworkElement VocaloidRollBar()
    {
        vocaloidOpen.Click+=(_,_)=>StartVocaloid7();vocaloidOpen.Height=24;vocaloidOpen.Padding=new(5,0,5,0);
        vocaloidOpen.Background=B("#2A645C");vocaloidOpen.Cursor=Cursors.Hand;
        vocaloidRollBar.Put(vocaloidOpen,Dock.Left,4);
        draftSwitch=vocaloidRollBar.Put(Btn("下書き",ToggleDraft,"VOCALOID7 の歌声と OtoRoom の下書きを切り替えます",86,24,Edge),Dock.Left,2);
        vocalRefresh=vocaloidRollBar.Put(UI.Icon("\uE72C",()=>_=ReadVocaloidScore(true),"接続中の編集画面から歌詞と音符を読み直す",28,14,Accent),Dock.Left,2);
        scoreMenu=vocaloidRollBar.Put(UI.Drop("表示 ▾",ScoreSources,"トラックの表示・VPRX や MIDI の参照"),Dock.Left,1);
        var midi=vocaloidRollBar.Put(Btn("歌詞付き MIDI…",VocaloidMelody,"OtoRoom の下書きを歌詞付き MIDI で保存",113,24,Edge),Dock.Right,4);
        vocaloidRollBar.Put(vocaloidHint,margin:6);
        vocaloidRollBar.SizeChanged+=(_,_)=>{
            double w=vocaloidRollBar.ActualWidth;
            midi.Visibility=w>730?Visibility.Visible:Visibility.Collapsed;
            vocaloidOpen.Width=w>=470?154:78;
            draftSwitch.Visibility=w>=275?Visibility.Visible:Visibility.Collapsed;
            vocalRefresh.Visibility=w>=244?Visibility.Visible:Visibility.Collapsed;
            UpdateScoreHint();
        };
        Roll.IsVisibleChanged+=(_,_)=>{
            if(!Roll.IsVisible||!Vocaloid7.IsEditor(Item.Generator))return;
            nextRead=0;UpdateVocaloidRoll();
            Dispatcher.BeginInvoke(()=>{
                if(!Roll.IsVisible||displayedVocaloid!=Item)return;
                if(SequencerNotes!=null){Roll.OpenVocalView();RollHint();}
                PollVocaloidScore();
            },System.Windows.Threading.DispatcherPriority.Loaded);
        };
        return vocaloidRollBar;
    }
    internal ContextMenu ScoreSources()
    {
        var menu=new ContextMenu();
        void Add(string name,string tip,bool on,Action? run){
            var option=new MenuItem{Header=name,IsChecked=on,ToolTip=tip,IsEnabled=run!=null};
            option.Click+=(_,_)=>run?.Invoke();menu.Items.Add(option);
        }
        Add("歌声を表示","歌詞・音程・長さを確認します。",SequencerNotes!=null,shownNotes.Length>0?()=>{if(draftChosen)ToggleDraft();}:null);
        Add("下書きを編集","OtoRoom の下書きは独立しています。",SequencerNotes==null,()=>{if(SequencerNotes!=null)ToggleDraft();});
        if(sequence?.Tracks is {Length:>1} tracks){
            menu.Items.Add(new Separator());
            Add("すべての歌声","トラックごとに色分けして表示します。",voiceTrack==0,()=>SetScoreTrack(0));
            foreach(int t in tracks.Take(128))
                Add($"トラック {t:00}","このトラックだけを表示します。",t==voiceTrack,()=>SetScoreTrack(t));
        }
        menu.Items.Add(new Separator());
        Add("VPRX・MIDI を参照…","音符と歌詞だけを取り込み、ピアノロールに表示します。",false,PickScoreFile);
        if(reference!=null)Add("参照を解除してエディターに戻す",reference.Name,false,()=>SetScoreReference(null));
        return menu;
    }
    internal void SetScoreTrack(int track)
    {
        if(sequence==null||track<0||track!=0&&!sequence.Tracks.Contains(track))return;
        voiceTrack=track;Selected.Clear();draftChosen=false;
        SetSequence(sequence,true);UpdateSelection();
    }
    async void PickScoreFile()
    {
        if(loading!=null||rendering!=null||displayedVocaloid!=Item)return;
        var dialog=new OpenFileDialog{Title="音符と歌詞をピアノロールに表示",Filter="歌声のプロジェクト・MIDI|*.vprx;*.vpr;*.mid;*.midi|VOCALOID プロジェクト|*.vprx;*.vpr|MIDI|*.mid;*.midi"};
        if(dialog.ShowDialog(this)!=true)return;
        using var cts=loading=new();Busy(true);var item=Item;
        try{
            var file=await Task.Run(()=>VocaloidScore.LoadFile(dialog.FileName),cts.Token);
            await KeepOriginal(dialog.FileName,cts.Token);
            cts.Token.ThrowIfCancellationRequested();
            if(Item==item)SetScoreReference(file);
        }catch(OperationCanceledException){Status("参照を中止しました。");}
        catch(Exception ex){Error(ex);}
        finally{loading=null;Busy(false);}
    }
    internal void SetScoreReference(VocaloidReference? file)
    {
        if(displayedVocaloid!=Item||Item.Generator?.External is not {} patch)return;
        if(file!=null&&!file.Valid())throw new InvalidDataException("表示できる音符がありません。");
        Selected.Clear();ItemFocus=false;Checkpoint();patch.ScoreReference=file;
        UpdateVocaloidRoll();UpdateSelection();UpdateTitle();
        Status(file==null?"ファイルの参照を解除しました。":$"{file.Name}　｜　{file.Notes.Length} 音を参照中。歌声の再生には VOCALOID7 側でも読み込んでください。");
    }
    void UpdateScoreHint()
    {
        if(displayedVocaloid==null||draftSwitch==null)return;
        bool live=VocaloidReady,showing=SequencerNotes!=null;
        DisplayRollTools(showing);
        vocaloidOpen.Content=vocaloidRollBar.ActualWidth>=470?(live?"VOCALOID7 を開く":"VOCALOID7 に再接続"):(live?"編集画面":"再接続");
        vocaloidOpen.ToolTip=VocaloidAction;
        draftSwitch.Content=showing?"下書きへ":"歌声を表示";
        draftSwitch.IsEnabled=shownNotes.Length!=0;
        vocalRefresh.IsEnabled=reference==null&&live&&!fetchingScore&&!Audio.Playing;
        vocalRefresh.ToolTip=reference==null?"接続中の歌詞と音符を読み直す":"「表示」からファイルの参照を解除すると更新できます。";
        scoreMenu.Content=voiceTrack>0?$"表示　{voiceTrack:00} ▾":"表示 ▾";
        string state=showing?reference!=null?$"参照　{shownNotes.Length} 音　｜　{reference.Name}（表示のみ）":
                $"歌声　{shownNotes.Length} 音　｜　編集は VOCALOID7 で":
            draftChosen?"下書き　｜　「歌声を表示」で表示を切り替えます。":
            sequence?.Outside>0?"歌声がアイテムの範囲外です。長さを確認してください。":
            !live?"下書き　｜　再接続、または「表示」から VPRX を参照できます。":
            fetchingScore?"歌詞と音符を取得中…":
            sequence==null?"下書き　｜　編集後に更新するか「表示」で VPRX を参照できます。":
            "下書き　｜　VOCALOID7 に音符を入力するとここに表示されます。";
        if(!live&&showing&&reference==null)state+="　・　保存済み";
        if(showing&&sequence?.Outside>0)state+=$"　・　範囲外 {sequence.Outside} 音";
        if(readError!="")state=readError;
        vocaloidHint.Text=state;vocaloidHint.ToolTip=state;
    }
    internal void ToggleDraft()
    {
        if(shownNotes.Length==0)return;
        draftChosen=!draftChosen;Selected.Clear();ItemFocus=false;Roll.Center();
        if(SequencerNotes is {} list)Roll.Reveal(list[0]);
        else if(Item.Notes.MinBy(n=>n.Tick) is {} first)Roll.Reveal(first);
        UpdateSelection();
    }
    void DisplayRollTools(bool reading)
    {
        rollEditTools.Visibility=rollEntryTools.Visibility=reading?Visibility.Collapsed:Visibility.Visible;
        bool switched=reading!=(editorReadOnly.Visibility==Visibility.Visible);
        editorReadOnly.Visibility=reading?Visibility.Visible:Visibility.Collapsed;
        if(switched&&Roll.IsVisible)RollHint();
        if(itemLengthButton!=null&&lengthTarget==Item&&Vocaloid7.IsEditor(Item.Generator))
            itemLengthButton.Content=ItemLengthText(Item);
    }
    void UpdateVocaloidRoll()
    {
        bool use=ClipSelection==null&&Vocaloid7.IsEditor(Item.Generator);
        vocaloidRollBar.Visibility=use?Visibility.Visible:Visibility.Collapsed;
        if(!use){displayedVocaloid=null;DisplayRollTools(false);reference=null;lastLiveState=lastScoreState=null;sequence=null;shownNotes=[];return;}
        var patch=Item.Generator!.External!;
        bool changed=displayedVocaloid!=Item||reference!=patch.ScoreReference;
        if(changed){
            displayedVocaloid=Item;draftChosen=false;readError="";nextRead=0;voiceTrack=0;
            reference=patch.ScoreReference;
            lastScoreState=lastLiveState=null;sequence=null;shownNotes=[];scoreRevision++;
        }
        if(reference!=null&&changed)SetSequence(reference.Restore(),true);
        else if(reference==null&&lastScoreState!=patch.State){
            lastScoreState=patch.State;lastLiveState=null;scoreRevision++;
            SetSequence(VocaloidScore.ReadState(patch.State),changed);
        }else if(Item.From!=projectedFrom||Item.End!=projectedEnd||Song.Duration!=projectedLimit)
            SetSequence(sequence,false);
        UpdateScoreHint();
    }
    void SetSequence(VocaloidScore? found,bool changed)
    {
        sequence=found;
        bool empty=shownNotes.Length==0;
        projectedFrom=Item.From;projectedEnd=Item.End;projectedLimit=Song.Duration;
        if(voiceTrack!=0&&found?.Tracks.Contains(voiceTrack)!=true)voiceTrack=0;
        shownNotes=found?.Project(Item,Song.Duration,voiceTrack)??[];
        if(shownNotes.Length==0)draftChosen=false;
        if(SequencerNotes is {} notes&&(changed||empty)){
            if(Selected.Count>0&&!changed)draftChosen=true;
            else{
                Roll.Center();
                if(!Audio.Playing)Roll.Reveal(notes[0]);
            }
        }
        Roll.InvalidateVisual();Timeline.InvalidateVisual();
    }
    void PollVocaloidScore()
    {
        if(displayedVocaloid==null||reference!=null||!Roll.IsVisible||draftChosen||fetchingScore||Audio.Playing||
            VstBusy||rendering!=null||Environment.TickCount64<nextRead)return;
        _=ReadVocaloidScore(false);
    }
    internal async Task ReadVocaloidScore(bool manual)
    {
        nextRead=Environment.TickCount64+2500;
        if(fetchingScore||Audio.Playing||reference!=null||displayedVocaloid!=Item||!Roll.IsVisible||VstBusy||rendering!=null||Roll.IsMouseCaptured||
            Item.Generator is not {} fx||Audio.Plugins.Get(fx) is not {Healthy:true} host||
            !IsEnabled||vocaloidView.Editor is {Available:false})return;
        if(VstEditorWindow.DialogOpen(host.ProcessId)){
            if(manual)Status("VOCALOID7 の確認画面を閉じてから更新してください。");
            return;
        }
        int revision=scoreRevision;var known=lastLiveState??lastScoreState;
        fetchingScore=true;if(manual)UpdateScoreHint();
        bool Current()=>revision==scoreRevision&&displayedVocaloid==Item&&Audio.Plugins.Get(fx)==host&&host.Healthy&&!Dispatcher.HasShutdownStarted;
        try{
            // V7 need not send setDirty after every lyric edit. Also refresh
            // whenever the piano roll is brought back to the front. Reading
            // here never writes a project state or pushes an undo checkpoint.
            var (state,score)=await Task.Run<(byte[]?,VocaloidScore?)>(()=>{
                var bytes=host.Snapshot(forDisplay:true);
                if(known!=null&&bytes.AsSpan().SequenceEqual(known))return (null,(VocaloidScore?)null);
                return (bytes,VocaloidScore.ReadState(bytes));
            });
            if(!Current())return;
            if(state!=null&&score!=null){
                lastLiveState=state;
                SetSequence(score,false);UpdateSelection();
            }
            // Don't cache incomplete snapshots as a successful refresh. The
            // plug-in can be busy restoring its project or changing singers.
            readError=(state!=null?score:sequence)!=null?"":
                shownNotes.Length!=0?"取得できないため前回の歌声を表示中です。処理が終わってから更新してください。":
                manual?"音符を取得できません。VOCALOID7 の処理が終わってから更新してください。":"";
            if(manual)Status(readError!=""?readError:$"VOCALOID7　｜　歌詞と音符を更新しました　{shownNotes.Length} 音");
        }catch(Exception){
            nextRead=Environment.TickCount64+12000;
            if(Current()){
                if(manual)Status(readError="VOCALOID7 の画面を確認してから、もう一度更新してください。");
                else if(shownNotes.Length!=0)readError="前回取得した歌声を表示中です。VOCALOID7 の画面を確認してください。";
            }
        }finally{
            fetchingScore=false;
            if(!Dispatcher.HasShutdownStarted)UpdateScoreHint();
        }
    }
    internal void VocaloidStateChanged(Effect fx)
    {
        if(fx==Item.Generator&&Vocaloid7.IsEditor(fx))UpdateSelection();
    }
}
