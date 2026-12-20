namespace OtoRoom;

public partial class Studio
{
    sealed record VoiceBar(DockPanel Bar,TextBox Lyrics,Button Tune,Button Singer,Button Auto,
        Button Play,Button Back,Button Next,Button More,bool Compact);
    readonly List<VoiceBar> voiceTools=[];
    readonly Button missingLink=Btn("",()=>{},"原音が見つからない次のノートへ",double.NaN,22);
    readonly Button remainingLink=Btn("",()=>{},"残りの歌詞を入力欄に戻します",double.NaN,22);
    MusicItem? remainingItem,previewItem;
    string[] remaining=[];
    HashSet<int> remainingBreaks=[];
    bool wasPreviewing;
    PianoRoll? previousVoiceView;
    void WatchVoiceTab(PianoRoll target)
    {
        target.IsVisibleChanged+=(_,_)=>{
            if(!Item.Vocal||ClipSelection!=null)return;
            if(!target.IsVisible){previousVoiceView=target;return;}
            var from=previousVoiceView;
            var current=Item;
            Dispatcher.BeginInvoke(()=>{
                if(current==Item&&target.IsVisible&&current.Vocal)target.OpenVocalView(from);
            },System.Windows.Threading.DispatcherPriority.Loaded);
        };
    }

    static void WarmVoices(Song song,CancellationToken token)
    {
        bool solo=song.Tracks.Any(t=>t.Solo);
        foreach(var t in song.Tracks.Where(t=>!t.Mute&&(!solo||t.Solo)&&t.Volume>0))
            foreach(var m in t.Items.Where(m=>m.Vocal&&!m.Mute&&m.Audible&&m.Notes.Count>0))
                _=new VocalLine(m,song.Frame,token);
    }
    bool comparing;
    internal void PlayVoiceSelection()=>PlayVoiceSelection(false);
    internal void CompareVoiceSelection()=>PlayVoiceSelection(true);
    internal void StopVoiceAudition(){Audio.StopPreview();UpdatePhrasePreview();}
    internal void PlayVoiceSelection(bool withoutTuning)
    {
        if(Audio.PreviewSound==Synth.PhrasePreview&&comparing==withoutTuning){
            Audio.StopPreview();UpdatePhrasePreview();Status("歌声の試聴を停止しました。");return;
        }
        if(ClipSelection!=null||loading!=null||rendering!=null)return;
        try{
            var parts=VoiceGroups(Selected.Count==0);
            if(parts.Length==0)return;
            var notes=parts.SelectMany(p=>p.Notes).ToArray();
            if(notes.All(VoiceCurve.Rest)){Status("休符を除いた音符を選んでください。");return;}
            if(withoutTuning){
                // Keep the original neighbours and bank so only manual adjustments differ.
                parts=parts.Select(g=>{
                    var copy=g.Item.Copy();
                    var chosen=g.Notes.ToHashSet();
                    var notes=copy.Notes.Where((n,i)=>chosen.Contains(g.Item.Notes[i])).ToArray();
                    foreach(var n in notes)n.ClearTuning();
                    return (copy,notes);
                }).ToArray();
            }
            Audio.AuditionPhrase(Song,parts,!testing);comparing=withoutTuning;
            previewItem=Item;UpdatePhrasePreview();Transport();
            string singer=parts.Length==1?parts[0].Item.SingerName:parts.Length+" アイテム";
            string mode=comparing?"比較試聴中（手動調声なし）":"歌声だけを試聴中";
            Status($"{mode}　｜　{singer}　{notes.Length} 音　・　伴奏とエフェクトは休止中");
        }catch(Exception ex){Status("歌声を試聴できません。"+ex.Message);}
    }
    void UpdatePhrasePreview()
    {
        bool active=Audio.PreviewSound==Synth.PhrasePreview;
        if(active&&(previewItem!=Item||ClipSelection!=null)){Audio.StopPreview();active=false;}
        if(!active&&!wasPreviewing)return;
        if(active!=wasPreviewing){
            foreach(var bar in voiceTools)UpdateVoiceButtons(bar,active);
            if(!active){previewItem=null;if(!Audio.Playing)Status("歌声の試聴が終了しました。");}
        }
        wasPreviewing=active;
        Tuner?.RefreshPreview(active);
        int position=Audio.PhraseTick;
        foreach(var roll in new[]{Roll,VocalRoll}){
            if(!roll.IsVisible)continue;
            if(active&&Prefs.Follow&&position>=0&&!roll.IsMouseCaptured)roll.Follow(position);
            else roll.InvalidateVisual();
        }
    }
    static string StyleName(VoiceStyle style)=>style switch{
        VoiceStyle.Sad=>"悲しい",VoiceStyle.Happy=>"楽しい",VoiceStyle.Wistful=>"切ない",VoiceStyle.Angry=>"怒り",
        VoiceStyle.Whisper=>"ささやく",VoiceStyle.Emotional=>"感情を込めて",
        VoiceStyle.Soft=>"やわらか",VoiceStyle.Strong=>"はっきり",VoiceStyle.Manual=>"オフ",_=>"自然"
    };
    // Long imports and voice switches can involve hundreds of WAV files.
    // Prepare a copy so cancellation never changes the song or its undo history.
    Task<bool> WarmVoiceEdit(Action<MusicItem> change,Action apply)
    {
        if(loading!=null||rendering!=null)return Task.FromResult(false);
        var original=Item;long expected=revision;
        var next=original.Copy();change(next);
        return WarmCopies([next],original,expected,apply);
    }
    Task<bool> WarmNotes(IReadOnlyCollection<Note> targets,Action<Note,Note> edit,Action apply,CancellationToken token=default)
    {
        if(loading!=null||rendering!=null)return Task.FromResult(false);
        var set=targets.ToHashSet();
        var tasks=new List<MusicItem>();
        foreach(var part in Current.Items.Where(m=>m.Vocal&&m.Notes.Any(set.Contains))){
            var copy=part.Copy();
            for(int i=0;i<part.Notes.Count;i++)if(set.Contains(part.Notes[i]))edit(part.Notes[i],copy.Notes[i]);
            tasks.Add(copy);
        }
        return WarmCopies(tasks,Item,revision,apply,token);
    }
    async Task<bool> WarmCopies(List<MusicItem> copies,MusicItem original,long expected,Action apply,CancellationToken token=default)
    {
        if(copies.Count==0)return false;
        var project=Song;
        using var cts=loading=CancellationTokenSource.CreateLinkedTokenSource(token);
        string target=copies.Count==1?copies[0].SingerName:copies.Count+" アイテム";
        Busy(true);Status($"歌声を準備中　｜　{target}　{copies.Sum(m=>m.Notes.Count)} 音");
        try{
            await Task.Run(()=>{
                foreach(var m in copies)_=new VocalLine(m,project.Frame,cts.Token);
            },cts.Token);
            cts.Token.ThrowIfCancellationRequested();
            if(original!=Item||revision!=expected){Status("編集中のアイテムが変わりました。もう一度選んでください。");return false;}
            // WPF can dispatch another command between completion of this
            // task and its caller. Commit while the editor is still locked.
            apply();
            return true;
        }catch(OperationCanceledException){Status("歌声の変更を中止しました。");return false;}
        catch(Exception ex){Error(ex);return false;}
        finally{loading=null;Busy(false);}
    }
    internal async void SetVoiceStyle(VoiceStyle style,int? expression)
    {
        if(!Item.Vocal||ClipSelection!=null||!Enum.IsDefined(style)||expression is <0 or >150)return;
        if(Item.VoiceStyle==style&&expression==Item.Expression)return;
        if(Audio.PreviewSound==Synth.PhrasePreview)Audio.StopPreview();
        void Change(MusicItem item){item.VoiceStyle=style;item.Expression=expression;}
        void Apply(){
            Edit(()=>Change(Item));
            Status(style==VoiceStyle.Manual?"自動調声をオフにしました。手動で調整した値を使います。":
                $"自動調声　{StyleName(style)}　{expression??100}%　｜　選択中の歌声アイテムに適用しました。");
        }
        if(!testing&&Item.Notes.Count>=60)await WarmVoiceEdit(Change,Apply);
        else Apply();
    }
    internal ContextMenu VoiceStyleMenu()
    {
        var m=new ContextMenu();int amount=Item.Expression??100;
        AddDeliveryMenu(m);
        if(m.Items.Count>0)m.Items.Add(new MenuItem{Header="アイテム全体の自動調声",IsEnabled=false});
        void Option(string title,string detail,bool on,Action action){
            var o=new MenuItem{Header=title,IsChecked=on,InputGestureText=detail};o.Click+=(_,_)=>action();m.Items.Add(o);
        }
        foreach(var (style,detail) in new[]{
            (VoiceStyle.Natural,"なめらかな音のつながり"),(VoiceStyle.Soft,"やさしい歌い出し"),
            (VoiceStyle.Strong,"くっきりしたアクセント"),(VoiceStyle.Whisper,"息を含んだやさしい声"),
            (VoiceStyle.Emotional,"声の膨らみと余韻"),
            (VoiceStyle.Sad,"息とともに下がる語尾"),(VoiceStyle.Happy,"弾む歌い出し"),
            (VoiceStyle.Wistful,"深い揺れと余韻"),(VoiceStyle.Angry,"鋭い声の立ち上がり"),(VoiceStyle.Manual,"手動の調整だけを使う")})
            Option(StyleName(style),detail,Item.VoiceStyle==style,()=>
                SetVoiceStyle(style,style!=VoiceStyle.Manual&&Item.Expression==0?100:Item.Expression));
        m.Items.Add(new Separator());
        VoiceStyle current=Item.VoiceStyle==VoiceStyle.Manual?VoiceStyle.Natural:Item.VoiceStyle;
        foreach(var value in new[]{50,100,150})Option("調声の強さ　"+value+"%",value==100?"標準":"",value==amount&&Item.VoiceStyle!=VoiceStyle.Manual,
            ()=>SetVoiceStyle(current,value));
        Option("強さを指定…",amount+"%",false,()=>{
            if(Number("自動調声の強さ（%）",amount,0,150) is int n)SetVoiceStyle(current,n);
        });
        m.Items.Add(new Separator());
        VoicePressureMenu(m);
        Option("歌唱表現を開く",ShortcutText("expression"),false,()=>OpenExpression());
        Option("手動調声を開く",ShortcutText("tune"),false,OpenTuner);
        Option("歌声だけを試聴",Selected.Count>0?"選択範囲":"全体",false,PlayVoiceSelection);
        var manual=new MenuItem{Header="音符ごとの調整",IsEnabled=Selected.Count!=0};
        if(Selected.Count!=0){
            var source=Tuning();
            while(source.Items.Count>0){var o=source.Items[0];source.Items.RemoveAt(0);manual.Items.Add(o);}
        }
        m.Items.Add(manual);
        if(remainingItem==Item&&remaining.Length>0)
            Option("歌詞の続きを入力",remaining.Length+" 音",false,()=>{
                var bar=voiceTools.FirstOrDefault(v=>v.Lyrics.IsVisible);
                if(bar!=null)ContinueLyrics(bar.Lyrics);
            });
        Option("原音を選択…","",false,PickAlias);
        if(Audio.VoiceOf(Item)?.Missing.Count>0)Option("原音のない次の音符へ","",false,NextMissing);
        return m;
    }
    internal Note[] BreakTargets(bool mark)
    {
        var targets=new List<Note>();
        foreach(var (item,notes) in VoiceGroups()){
            if(!mark){targets.AddRange(notes.Where(n=>n.PhraseBreak));continue;}
            // Ctrl selections can contain several disjoint lyric regions.
            // A rest ends a group. Do not change intervening syllables.
            var wanted=notes.ToHashSet();
            Note? pending=null;
            void Finish(){if(pending is {PhraseBreak:false})targets.Add(pending);pending=null;}
            foreach(var n in item.Notes.OrderBy(x=>x.Tick)){
                if(!wanted.Contains(n)||!VocalHarmony.Melody(n)){Finish();continue;}
                if(pending!=null&&!VoiceCurve.Linked(pending,n,Song.Frame))Finish();
                pending=n;
            }
            Finish();
        }
        return targets.ToArray();
    }
    internal async void MarkVoiceBreak(bool mark)
    {
        if(loading!=null||rendering!=null||VstBusy||Recorder.Active)return;
        var notes=BreakTargets(mark);
        if(notes.Length==0){Status(mark?"歌い終わりにする音符を選択してください。":"区切りのある音符を選択してください。");return;}
        if(Audio.PreviewSound is Synth.PhrasePreview or Synth.ChorusPreview)Audio.StopPreview();
        void Apply(){
            Checkpoint();past[^1]=past[^1] with{Selection=SelectionIndices()};
            foreach(var n in notes)n.PhraseBreak=mark;
            Commit();RefreshVocal(true);
            Status($"フレーズの区切りを {notes.Length} か所"+(mark?"に追加しました。":"から外しました。")+"　｜　Ctrl+Z で元に戻す");
        }
        if(notes.Length>=8||Current.AllNotes.Skip(40).Any())await WarmNotes(notes,(_,copy)=>copy.PhraseBreak=mark,Apply);
        else Apply();
    }
    internal (MusicItem Item,Note[] Notes)[] VoiceGroups(bool whole=false)
    {
        if(ClipSelection!=null)return [];
        if(whole)return Item.Vocal?[(Item,Item.Notes.ToArray())]:[];
        if(Selected.Count==0)return [];
        return Current.Items.Where(m=>m.Vocal).Select(m=>(Item:m,Notes:m.Notes.Where(Selected.Contains).ToArray()))
            .Where(g=>g.Notes.Length>0).ToArray();
    }
    internal Note[] SelectedVoices()=>VoiceGroups().SelectMany(p=>p.Notes).OrderBy(n=>n.Tick).ThenBy(n=>n.Pitch).ToArray();
    internal Note[] VocalOrder()=>Item.Notes.OrderBy(n=>n.Tick).ThenBy(n=>n.Pitch).ToArray();
    void FocusLyric(Note n,TextBox? input)
    {
        Selected.Clear();Selected.Add(n);
        if(!Item.Notes.Contains(n)&&NoteOwner(n) is {} owner)FocusRollItem(owner);
        UpdateSelection();RefreshVocal(true);
        foreach(var roll in new[]{Roll,VocalRoll})if(roll.IsVisible)roll.Reveal(n);
        if(input!=null){input.Focus();input.SelectAll();}
    }
    internal void NavigateLyric(int direction,TextBox? input=null)
    {
        var notes=OnlyActivePart||EditingVocaloid?VocalOrder():Current.Items.Where(m=>m.Vocal).SelectMany(m=>m.Notes)
            .OrderBy(n=>n.Tick).ThenBy(n=>n.Pitch).ToArray();
        if(notes.Length==0)return;
        int i=direction>0?Array.FindLastIndex(notes,Selected.Contains):Array.FindIndex(notes,Selected.Contains);
        if(i<0)i=direction>0?0:notes.Length-1;
        else i=Math.Clamp(i+direction,0,notes.Length-1);
        FocusLyric(notes[i],input);
    }
    void NextMissing()
    {
        if(Audio.VoiceOf(Item) is not {Missing.Count:>0} line)return;
        var notes=VocalOrder();int i=Array.FindLastIndex(notes,Selected.Contains);
        var next=notes.Skip(i+1).Concat(notes.Take(i+1)).FirstOrDefault(line.Missing.Contains);
        if(next!=null)FocusLyric(next,voiceTools.FirstOrDefault(v=>v.Lyrics.IsVisible)?.Lyrics);
    }
    static string KeepWords(IEnumerable<string> words)=>string.Join(" ",words.Select(s=>s.Any(char.IsWhiteSpace)?"["+s+"]":s));
    void ContinueLyrics(TextBox input)
    {
        if(remainingItem!=Item||remaining.Length==0)return;
        input.Text=string.Join(" ",remaining.Select((word,i)=>KeepWords([word])+(remainingBreaks.Contains(i)?"、":"")));input.Focus();input.SelectAll();
    }
    internal async Task<int> ApplyVocalText(TextBox input,bool advance)
    {
        var ordered=VocalOrder();
        var before=Selected.Count==0?ordered:EditingVocaloid?ordered.Where(Selected.Contains).ToArray():SelectedVoices();
        if(before.Length==0){Status("先に歌わせたい音の高さにノートを入力してください。");return 0;}
        var value=input.Text;
        if(Selected.Count==1&&value.Trim()==(before[0].Lyric??"あ")&&advance){
            NavigateLyric(1,input);return 1;
        }
        int count=await SubmitLyrics(value);
        if(count==0)return 0;
        if(remainingItem==Item&&remaining.Length>0){
            ContinueLyrics(input);
            Status($"{count} 音に反映しました。残りの {remaining.Length} 音分は入力欄に残しています。");return count;
        }
        if(advance){
            if(!ordered.Contains(before[^1])||before.Any(n=>!Item.Notes.Contains(n))){
                FocusLyric(before[Math.Min(before.Length,count)-1],input);NavigateLyric(1,input);return count;
            }
            int end=before.Length>1?Array.IndexOf(ordered,before[count-1])+1:Array.IndexOf(ordered,before[0])+count;
            if(end<ordered.Length)FocusLyric(ordered[end],input);
            else{FocusLyric(ordered[^1],null);Status("最後の音符まで歌詞を反映しました。");}
        }
        return count;
    }
    void UpdateVoiceButtons(VoiceBar v,bool playing)
    {
        double w=v.Bar.ActualWidth;
        string mode=StyleName(Item.VoiceStyle);int strength=Item.Expression??100;
        bool auto=Item.VoiceStyle!=VoiceStyle.Manual;
        v.Auto.Content=w>=615?$"自動調声　{mode} ▾":w>=390?$"調声　{mode} ▾":"調声 ▾";
        v.Auto.Width=w>=615?141:w>=390?114:62;
        v.Auto.Background=B(auto?"#28514D":Edge);
        if(Selected.Count==1&&Selected.First().Delivery is {} local){
            v.Auto.Content=w>=615?$"選択　{local.Label} ▾":w>=390?$"選択　{local.Mark} ▾":"調声 ▾";
            v.Auto.Background=B("#34505F");
        }
        v.Auto.ToolTip=$"アイテムの自動調声　{mode}　{strength}%\n選択調声で一部の音符に歌い方を指定できます。手動の値は保持されます。";
        v.Play.Content=w>=715?Pair(playing?"\uE71A":"\uE768",playing?"試聴停止":"歌声だけ",playing?Hot:Accent,12):
            Glyph(playing?"\uE71A":"\uE768",13,playing?Hot:Accent);
        v.Play.Width=w>=715?93:30;v.Play.IsEnabled=Item.Notes.Count>0;
        v.Play.ToolTip=Hint(playing?"試聴を停止":Selected.Count==0?"このアイテムの歌声だけを試聴":"選択した音符の歌声だけを試聴","voiceSolo");
        v.Back.IsEnabled=v.Next.IsEnabled=Item.Notes.Count>0;
        v.Tune.IsEnabled=Item.Notes.Count!=0;
        v.More.Visibility=w>=530?Visibility.Visible:Visibility.Collapsed;
    }
}
