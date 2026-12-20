namespace OtoRoom;

public partial class Studio
{
    async void OpenVocaloidPiano()
    {
        if(VocaloidSlot==null&&await ConnectVocaloid7(show:false)==null)return;
        if(VocaloidSlot is not {} slot)return;
        if(slot.Track!=Index||slot.Part!=Current.ActiveItem||ClipSelection!=null)
            SelectPart(slot.Track,slot.Part,false);
        ItemFocus=false;Workspace.Activate("roll");WakeVocaloid();UpdateVocaloidRoll();
        if(Item.Generator?.External is not {} patch)return;
        if(patch.EditTarget!=null){
            if(SequencerNotes!=null)ToggleDraft();
        }else if(patch.ScoreReference==null)BeginVocaloidEdit();
        Roll.OpenVocalView();Roll.Focus();RollHint();
    }
    bool ConfirmVocaloid(string message)=>testing||MessageBox.Show(this,message,"VOCALOID7　｜　歌声の同期",
        MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
    bool CanPrepareVoice()
    {
        if(loading!=null||VocaloidInUse||fetchingScore||Roll.IsMouseCaptured){
            Status("再生・録音または現在の処理が終わってから操作してください。");return false;
        }
        if(Item.Generator is not {} fx||!Vocaloid7.IsEditor(fx))return false;
        if(Audio.Plugins.Get(fx) is {Healthy:true,Sequencer:true} host){
            if(VstEditorWindow.DialogOpen(host.ProcessId)){Status("VOCALOID7 の確認画面を閉じてから操作してください。");return false;}
            try{RecordVst(fx,true);}catch(Exception ex){Status(ex.Message);return false;}
        }
        return true;
    }
    internal void EditProjectedNote(Note? note)
    {
        int? track=note!=null&&sequence?.Visible.TryGetValue(note,out var value)==true?value.Track:null;
        if(!BeginVocaloidEdit(note,track))return;
        if(note!=null&&Item.Notes.FirstOrDefault(n=>n.Tick==note.Tick&&n.Pitch==note.Pitch) is {} found)EditLyric(found);
    }
    bool BeginVocaloidEdit(Note? at=null,int? track=null)
    {
        if(reference!=null)return CopyVisibleVoice();
        if(!CanPrepareVoice())return false;
        var patch=Item.Generator!.External!;
        var project=VocaloidSequence.TryRead(patch.State);
        if(project==null||project.Parts.Count==0){
            if(shownNotes.Length>0)return CopyVisibleVoice();
            Status("歌声パートを VOCALOID7 で作成してから「歌声」を開いてください。下書きは歌詞付き MIDI でも渡せます。");
            return false;
        }
        var choices=project.Parts.Where(p=>(track==null||p.Track==track)&&(voiceTrack==0||p.Track==voiceTrack)&&
            (at==null||p.ContainsTick(at.Tick-Item.From))).ToArray();
        if(choices.Length==1)return BindVocaloidPart(choices[0]);
        var choicesMenu=new ContextMenu();
        FillVocaloidParts(choicesMenu,project);
        ShowMenu(scoreMenu,choicesMenu);return false;
    }
    internal bool BindVocaloidPart(VocaloidSequence.Part part)
    {
        if(Item.Generator is not {External:{} patch} fx||!Vocaloid7.IsEditor(fx)||ClipSelection!=null)return false;
        if(VocaloidSequence.TryRead(patch.State)?.Find(part.Target)?.Target!=part.Target){
            Status("パートが変更されました。もう一度選んでください。");return false;
        }
        if(patch.EditTarget==part.Target){
            if(SequencerNotes!=null)ToggleDraft();
            return true;
        }
        if(Item.Crop!=null){Status("アイテムの端を戻してからパートを編集してください。");return false;}
        try{
            var notes=part.ToNotes(Item.From,Item.WholeSong?Limit:Item.End);
            var original=VocaloidSequence.TryRead(patch.State)?.Find(patch.EditTarget);
            bool dirty=Item.Notes.Count!=0&&(original==null||original.Target!=patch.EditTarget||
                !original.Matches(VocaloidTransfer.Ordered(Item),Item.From));
            bool carry=dirty&&part.Count==0&&patch.EditTarget==null;
            bool omitAi=carry&&!part.Ai&&Item.Notes.Any(n=>n.Vocaloid?.Adjusted==true);
            if(omitAi&&!ConfirmVocaloid("従来のパートでは AI 用の声量などを反映できません。AI 調声を除いた音符を送りますか？"))return false;
            if(dirty&&!ConfirmVocaloid(carry?$"下書き {Item.Notes.Count} 音を空の {part.Target.Label} に同期しますか？":
                $"下書きを {part.Target.Label} の {part.Count} 音に入れ替えますか？\n必要な下書きは先に歌詞付き MIDI で保存できます。"))return false;
            Checkpoint("VOCALOID7 のパートを選択");
            if(!carry)Item.Notes=notes;
            else if(omitAi)foreach(var n in Item.Notes)n.Vocaloid=new(Phoneme:n.Vocaloid?.Phoneme,CurveKnown:true);
            patch.ScoreReference=null;patch.EditTarget=part.Target;patch.SyncPaused=false;patch.DraftBase=null;
            if(Audio.Plugins.Get(fx) is {} host)host.Link.Accepted=patch.State;
            Selected.Clear();ItemFocus=false;voiceTrack=0;draftChosen=true;readError="";
            Commit();Roll.OpenVocalView();Roll.Focus();
            Status($"{part.Target.Label}　｜　{Item.Notes.Count} 音　・　ダブルクリックで歌詞を入力できます。");
            return true;
        }catch(InvalidDataException ex){Status(ex.Message);return false;}
    }
    bool CopyVisibleVoice()
    {
        if(shownNotes.Length==0||Item.Generator?.External is not {} patch||VocaloidInUse||Item.Crop!=null)return false;
        if(!ConfirmVocaloid($"表示中の {shownNotes.Length} 音を OtoRoom の下書きにコピーしますか？\n今の下書きは入れ替わり、自動同期は解除されます。参照ファイルは変更しません。"))return false;
        if(Audio.Plugins.Get(Item.Generator) is {Link.Work:not null} host)FinishVocaloid(Item.Generator,host);
        Checkpoint("歌声を下書きにコピー");
        Item.Notes=shownNotes.Select(n=>n.Copy()).ToList();
        patch.EditTarget=null;patch.SyncPaused=false;patch.DraftBase=null;draftChosen=true;
        Selected.Clear();ItemFocus=false;Commit();Roll.OpenVocalView();
        Status("下書きにコピーしました。歌詞付き MIDI で保存できます。");return true;
    }
    void FillVocaloidParts(ItemsControl menu,VocaloidSequence project)
    {
        var selected=Item.Generator?.External?.EditTarget;
        void Fill(ItemsControl parent,int start,int count){
            if(count<=40){
                for(int i=start;i<start+count;i++){
                    var p=project.Parts[i];
                    var row=new MenuItem{Header=$"トラック {p.Track:00}　パート {p.Index:00}　{p.Name}",
                        InputGestureText=$"{p.Count} 音"+(p.Muted?"　消音":""),IsChecked=selected?.Track==p.Track&&selected.Part==p.Index};
                    row.Click+=(_,_)=>{if(CanPrepareVoice())BindVocaloidPart(p);};
                    parent.Items.Add(row);
                }
                return;
            }
            int step=40;
            while(step*40<count)step*=40;
            for(int i=start;i<start+count;i+=step){
                int first=i,size=Math.Min(step,start+count-i);
                var range=new MenuItem{Header=$"{first+1} ～ {first+size}"};
                range.Items.Add(new MenuItem{IsEnabled=false});
                bool loaded=false;
                range.SubmenuOpened+=(_,_)=>{
                    if(loaded)return;
                    loaded=true;range.Items.Clear();Fill(range,first,size);
                };
                parent.Items.Add(range);
            }
        }
        Fill(menu,0,project.Parts.Count);
    }
    void ToggleVocaloidSync()
    {
        if(Item.Generator is not {External:{EditTarget:not null} patch} fx){BeginVocaloidEdit();return;}
        if(Audio.Plugins.Get(fx) is {Link.Work:not null} host)FinishVocaloid(fx,host);
        Edit(()=>patch.SyncPaused=!patch.SyncPaused,"VOCALOID7 の自動同期を変更");
        Status(patch.SyncPaused?"自動同期をオフにしました。「歌声」から手動で同期できます。":"自動同期をオンにしました。");
    }
    void SyncFromRoll(VocaloidDirection direction)
    {
        if(Item.Generator is not {} fx||Audio.Plugins.Get(fx) is not {Healthy:true,Sequencer:true} host||!Linked(fx,host))return;
        if(VocaloidInUse||VstBusy){Status("停止後に同期できます。");return;}
        if(direction==VocaloidDirection.Receive&&!ConfirmVocaloid("このパートの下書きを VOCALOID7 の音符と歌詞で置き換えますか？"))return;
        if(direction==VocaloidDirection.Replace&&!ConfirmVocaloid($"VOCALOID7 の {fx.External!.EditTarget!.Label} を、OtoRoom の {Item.Notes.Count} 音で置き換えますか？\nこのパートで VOCALOID7 側に加えた変更は失われます。"))return;
        if(SyncVocaloid(fx,host,direction)){
            if(SequencerNotes!=null)ToggleDraft();
            Status($"VOCALOID7　｜　{Item.Notes.Count} 音を同期しました。");
        }
    }
}
