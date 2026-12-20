namespace OtoRoom;

public partial class Studio
{
    internal bool EditingVocaloid=>ClipSelection==null&&Vocaloid7.IsEditor(Item.Generator)&&SequencerNotes==null;
    readonly DockPanel vocaloidLyricBar=new(){Height=34,Background=B("#22282C"),Visibility=Visibility.Collapsed};
    readonly TextBox vocaloidLyrics=new(){Height=25,FontFamily=Face,FontSize=13,MaxLength=8000,
        ToolTip="かなを 1 音ずつ割り当てます。例　きらきら ひかる\nEnter・Tab で反映して次へ　｜　Shift+Tab で前へ　｜　Esc で戻る"};
    readonly TextBlock vocaloidPosition=Label("",11.5,Muted);
    Button vocaloidTune=null!,vocaloidBatch=null!,vocaloidPreview=null!,vocaloidContinue=null!;
    Note? lyricSelection;
    MusicItem? lyricPart;
    bool VocaloidTyping=>vocaloidLyrics.IsKeyboardFocusWithin&&vocaloidLyrics.Text!=(lyricSelection==null?"":lyricSelection.Lyric??"あ");
    static void SetSyllable(Note note,string text)
    {
        if(note.Lyric!=text&&note.Vocaloid is {Phoneme:not null} info)note.Vocaloid=info with{Phoneme=null};
        note.Lyric=text;
    }
    FrameworkElement VocaloidLyricBar()
    {
        var bar=vocaloidLyricBar;
        var caption=bar.Put(Label("歌詞",12,Ink,true),margin:7);
        var back=bar.Put(UI.Icon("\uE76B",()=>NavigateLyric(-1,vocaloidLyrics),"前の歌詞へ　Shift+Tab",23,11));
        vocaloidTune=bar.Put(HintFor(Btn("調声…",TuneVocaloid,"発音記号・音程・声量・ビブラートを編集",65,24,"#305E59"),"tune"),Dock.Right,4);
        vocaloidPreview=bar.Put(Btn("ピアノ試聴",PreviewVocaloid,"選択中の旋律をピアノで確認します。もう一度押すと停止します。",87,24,Edge),Dock.Right,1);
        vocaloidBatch=bar.Put(HintFor(Btn("歌詞一括",OpenBatchLyrics,"順に割り当て・同じ歌詞・置換",72,24,Edge),"lyricBatch"),Dock.Right,3);
        var apply=bar.Put(Btn("反映",async ()=>{
            if(await ApplyVocalText(vocaloidLyrics,false)>0&&(remainingItem!=Item||remaining.Length==0)){
                Roll.Focus();RefreshVocaloidLyrics(true);
            }
        },"選んだ音符から歌詞を割り当てます。未選択なら先頭から。",49,24,"#305E59"),Dock.Right,3);
        vocaloidContinue=bar.Put(Btn("",()=>ContinueLyrics(vocaloidLyrics),"前回割り当て切れなかった歌詞を表示",75,24,Field),Dock.Right,2);
        bar.Put(vocaloidPosition,Dock.Right,4);
        var next=bar.Put(UI.Icon("\uE76C",()=>NavigateLyric(1,vocaloidLyrics),"次の歌詞へ　Tab",23,11),Dock.Right);
        bar.Put(vocaloidLyrics);
        vocaloidLyrics.PreviewKeyDown+=(_,e)=>{
            if(e.Key==Key.Enter){_=ApplyVocalText(vocaloidLyrics,true);e.Handled=true;}
            else if(e.Key==Key.Tab&&(Keyboard.Modifiers&~ModifierKeys.Shift)==0){
                if(Keyboard.Modifiers==ModifierKeys.Shift)NavigateLyric(-1,vocaloidLyrics);
                else if(!string.IsNullOrWhiteSpace(vocaloidLyrics.Text)&&Selected.Count==1)_=ApplyVocalText(vocaloidLyrics,true);
                else NavigateLyric(1,vocaloidLyrics);
                e.Handled=true;
            }else if(e.Key==Key.Escape){Roll.Focus();RefreshVocaloidLyrics(true);e.Handled=true;}
        };
        bar.SizeChanged+=(_,_)=>{
            double w=bar.ActualWidth;
            vocaloidPosition.Visibility=w>=660?Visibility.Visible:Visibility.Collapsed;
            vocaloidPreview.Visibility=w>=530?Visibility.Visible:Visibility.Collapsed;
            vocaloidBatch.Visibility=w>=375?Visibility.Visible:Visibility.Collapsed;
            back.Visibility=next.Visibility=w>=320?Visibility.Visible:Visibility.Collapsed;
            apply.Visibility=w>=260?Visibility.Visible:Visibility.Collapsed;
            caption.Visibility=w>=184?Visibility.Visible:Visibility.Collapsed;
            RefreshVocaloidLyrics(false);
        };
        return bar;
    }
    void RefreshVocaloidLyrics(bool force)
    {
        RefreshVoicePencil();
        if(vocaloidTune==null)return;
        bool on=EditingVocaloid;
        vocaloidLyricBar.Visibility=on?Visibility.Visible:Visibility.Collapsed;
        if(!on){lyricSelection=null;lyricPart=null;return;}
        var n=Selected.Count==1&&Item.Notes.Contains(Selected.First())?Selected.First():null;
        if(force||lyricPart!=Item||n!=lyricSelection||!VocaloidTyping&&n!=null&&vocaloidLyrics.Text!=(n.Lyric??"あ"))
            vocaloidLyrics.Text=n==null?"":n.Lyric??"あ";
        lyricPart=Item;lyricSelection=n;
        vocaloidBatch.IsEnabled=vocaloidTune.IsEnabled=vocaloidPreview.IsEnabled=vocaloidLyrics.IsEnabled=Item.Notes.Count>0;
        vocaloidPosition.Text=n!=null?$"{PianoRoll.NoteLabel(n.Pitch,Item)}　{Array.IndexOf(VocalOrder(),n)+1} / {Item.Notes.Count}":
            Selected.Count>0?$"{Selected.Count} 音選択":$"全 {Item.Notes.Count} 音";
        vocaloidContinue.Content=$"残り {remaining.Length} 音";
        vocaloidContinue.Visibility=remainingItem==Item&&remaining.Length>0&&vocaloidLyricBar.ActualWidth>=440?Visibility.Visible:Visibility.Collapsed;
    }
    internal void PreviewVocaloid()
    {
        if(!EditingVocaloid||VocaloidInUse)return;
        var notes=Item.Notes.Where(n=>Selected.Count==0||Selected.Contains(n)).Select(n=>n.Copy()).ToList();
        if(notes.Count==0)return;
        try{
            Audio.AuditionScore([new MusicItem{Sound=0,Notes=notes}],Song.Bpm,!testing,Song.Clock);
            Status(Audio.PreviewSound==-3?"ピアノで旋律を確認中　｜　最大 10 秒。歌声は曲の再生で確認できます。":"試聴を停止しました。");
        }catch(Exception e){Status("試聴できません　"+e.Message);}
    }
    void AddVocaloidNoteMenu(ContextMenu menu)
    {
        menu.Items.Add(new Separator());
        void Add(string label,string key,Action action,bool enabled){
            var row=new MenuItem{Header=label,InputGestureText=key,IsEnabled=enabled};
            row.Click+=(_,_)=>action();menu.Items.Add(row);
        }
        var first=Item.Notes.Where(Selected.Contains).MinBy(n=>n.Tick);
        Add("歌詞を入力","",()=>EditLyric(first!),first!=null);
        Add("歌詞を一括変更…",ShortcutText("lyricBatch"),OpenBatchLyrics,Item.Notes.Count>0);
        Add("VOCALOID7 の調声…",ShortcutText("tune"),TuneVocaloid,Item.Notes.Count>0);
        Add("ピアノで試聴","",PreviewVocaloid,Item.Notes.Count>0);
    }
}
