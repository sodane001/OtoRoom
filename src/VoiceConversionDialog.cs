using static OtoRoom.ToolsUI;
namespace OtoRoom;

public partial class Studio
{
    bool CanConvertVoice=>ClipSelection==null&&(Item.Vocal||Vocaloid7.IsEditor(Item.Generator))&&
        (SequencerNotes??Item.Notes).Count!=0;
    internal void ConvertVoice()
    {
        if(!CanConvertVoice){Status("UTAU または VOCALOID7 の歌声アイテムを選んでください。");return;}
        if(VocaloidInUse||VstBusy||fetchingScore){Status("停止してから歌声を変換してください。");return;}
        if(VocaloidTyping){Status("編集中の歌詞を先に反映してください。");return;}
        try{
            var source=Item;
            var slot=VocaloidSlot;
            var target=slot is {} dest?Song.Tracks[dest.Track].Items[dest.Part]:null;
            var fx=target?.Generator;
            if((!source.Vocal||target==null)&&Song.Tracks.Count>=64){Status("トラックは最大 64 本です。");return;}
            var live=fx==null?null:Audio.Plugins.Get(fx);
            if(fx!=null&&live is {Healthy:true,Sequencer:true}){
                if(VstEditorWindow.DialogOpen(live.ProcessId)){Status("VOCALOID7 の確認画面を閉じてください。");return;}
                RecordVst(fx,true);
            }
            var patch=fx?.External;
            var before=patch?.State;
            if(source.Vocal&&target!=null&&(target.Crop!=null||patch?.DraftBase!=null||patch?.ScoreReference!=null||
                live?.Link.Projection!=null||live?.Link.Last==VocaloidChange.Conflict)){
                Status("VOCALOID7 の参照・切り詰め・同期の保留を解消してから変換してください。");return;
            }
            var visible=SequencerNotes??source.Notes;
            var picked=visible.Where(Selected.Contains).ToArray();
            var all=VoiceConversion.Source(visible);
            var chosen=VoiceConversion.Source(picked);
            if(all.Length==0){Status("休符・ブレス以外の音符がありません。");return;}
            var view=new VoiceConversionDialog(this,source,target,all,chosen,DefaultVoice,Singers,SequencerNotes!=null);
            var dialog=Dialog("歌声の変換",view,566);
            var ok=MelodyTools.Accept(dialog,source.Vocal?"変換して配置":"トラックを追加");
            view.CanApply=valid=>ok.IsEnabled=valid;ok.IsEnabled=view.Valid;
            dialog.Closed+=(_,_)=>Audio.StopPreview();
            if(dialog.ShowDialog()!=true||!view.Valid)return;
            if(Item!=source||patch?.State!=before||VocaloidInUse){Status("歌声が変わりました。確認のためもう一度変換してください。");return;}
            if(!source.Vocal){
                AddMelody(MelodyTools.ItemFor(view.Converted,view.Singer,"VOCALOID7 から変換"),"UTAU","VOCALOID7 から UTAU に変換");
                return;
            }
            if(target==null){
                // No plug-in is loaded on behalf of the user. The normal
                // reconnect action finds this exact item by its class ID.
                var draft=Vocaloid7.NewItem(Song,new Effect{Kind="vst",Mix=100,
                    External=new(){Id=Vocaloid7.ClassId,Name="VOCALOID7 VSTi",Vendor="Yamaha"}});
                draft.Notes=[..view.Converted];
                if(AddMelody(draft,"VOCALOID7","UTAU から VOCALOID7 の下書きに変換"))
                    Status("VOCALOID7 の下書きを作成しました。接続後、空の歌声パートを選ぶと同期できます。");
                return;
            }
            if(view.Replace&&view.Existing.Count>0&&!ConfirmVocaloid(
                $"変換先の {view.Existing.Count} 音を新しい {view.Converted.Length} 音に置き換えますか？\n元の UTAU トラックは残ります。"))return;
            if(live?.Link.Work!=null||patch!.State!=before){Status("同期を確認してからもう一度変換してください。");return;}
            Edit(()=>{
                target.Notes=view.Combined();
                patch.EditTarget=view.Part?.Target;
                if(live!=null){live.Link.Accepted=before;live.Link.Clean=null;}
                Index=slot!.Value.Track;Current.ActiveItem=slot.Value.Part;
                ClipSelection=null;ItemFocus=false;Selected.Clear();
                Selected.UnionWith(view.Converted);
            },"UTAU から VOCALOID7 に変換");
            Workspace.Activate("roll");Timeline.Reveal();Roll.OpenVocalView();Roll.Reveal(view.Converted[0]);
            Status($"UTAU から {view.Converted.Length} 音を変換しました。"+
                (view.Part==null?"空の歌声パートを選んで同期してください。":patch.SyncPaused?"「今すぐ同期」で送信できます。":
                live?.Healthy==true?"VOCALOID7 に同期します。":"再接続すると同期できます。"));
        }catch(Exception e)when(e is InvalidDataException or IOException or InvalidOperationException){
            if(testing)throw;Status(e.Message);
        }
    }
}

internal sealed class VoiceConversionDialog:StackPanel
{
    readonly Studio studio;
    readonly MusicItem? target;
    readonly Note[] all,selected;
    readonly bool toV7,previewOnly;
    readonly VocaloidSequence.Part? origin;
    readonly MelodyGraph graph=new();
    readonly TextBlock info=Label("",12,Muted);
    readonly TextBlock summary=Label("",14,Accent,true);
    readonly Button play;
    readonly CheckBox replace;
    bool range,expression=true,align;
    internal bool Replace=>replace.IsEnabled&&replace.IsChecked==true;
    internal VoiceRef Singer;
    internal VocaloidSequence.Part? Part;
    internal Note[] Converted=[];
    internal IReadOnlyList<Note> Existing=[];
    internal Action<bool>? CanApply;
    internal bool Valid {get;private set;}
    internal List<Note> Combined()=>Replace?[..Converted]:[..Existing,..Converted];
    internal VoiceConversionDialog(Studio s,MusicItem source,MusicItem? destination,Note[] notes,Note[] picked,
        VoiceRef singer,VoiceRef[] voices,bool visible)
    {
        studio=s;toV7=source.Vocal;target=destination;Singer=singer;all=notes;selected=picked;range=picked.Length>0;previewOnly=visible;
        var patch=target?.Generator?.External;
        var project=patch==null?null:VocaloidSequence.TryRead(patch.DraftBase??patch.State);
        var current=project?.Find(patch?.EditTarget);
        if(toV7&&patch?.EditTarget!=null&&current?.Target!=patch.EditTarget)
            throw new InvalidDataException("VOCALOID7 の歌声を読み直してから変換してください。");
        origin=visible?null:current;
        var header=this.Put(new DockPanel());
        play=header.Put(Btn("▷  ピアノ試聴",()=>studio.PreviewMelody(Converted),"変換する音符を試聴・停止",108,26,Edge),Dock.Right);
        header.Put(summary);
        this.Put(graph);
        var choices=this.Put(Row());
        var scope=MelodyTools.Choice(choices,"変換する音符",new[]{true,false},range,
            x=>x?$"選択した {selected.Length} 音":$"すべての {all.Length} 音",x=>{range=x;Refresh();},144);
        scope.IsEnabled=selected.Length>0&&selected.Length!=all.Length;
        if(!toV7){
            MelodyTools.Choice(choices,"新しいトラックの UTAU 音源",voices.Length==0?[singer]:voices,singer,
                v=>v.Name,v=>{Singer=v;Refresh();},350);
        }else if(project is {Parts.Count:>0}&&target!=null){
            bool dirty=target.Notes.Count!=0&&(current==null||!current.Matches(VocaloidTransfer.Ordered(target),target.From));
            if(dirty&&current==null)throw new InvalidDataException("先に VOCALOID7 の下書きを空の歌声パートに同期してください。");
            Part=current??project.Parts.FirstOrDefault(p=>p.Count==0)??project.Parts[0];
            var choice=MelodyTools.Choice(choices,"変換先のパート",project.Parts.ToArray(),Part,
                p=>$"{p.Target.Label}　{p.Name}　{p.Count} 音",p=>{Part=p;ResetDestination();},350);
            choice.IsEnabled=!dirty&&project.Parts.Count>1;
        }else choices.Put(Label("VOCALOID7 の下書きに配置",12,Ink,true),margin:6);
        var options=this.Put(Row());options.Margin=new(0,9,0,7);
        options.Put(Check("調声を引き継ぐ",expression=!visible,x=>{expression=x;Refresh();},
            "音程の微調整・声量・ビブラートは近い値に変換します。ピッチカーブは音符ごとに引き継ぎます。")).IsEnabled=!visible;
        replace=Check("変換先の音符を置換",false,_=>Refresh(),"オフでは既存の音符の後に追加します。");
        if(toV7){
            options.Put(Check("先頭を詰める",false,x=>{align=x;Refresh();},"変換先の開始位置または最後の音の直後に合わせます。"),margin:14);
            options.Put(replace);
        }
        this.Put(info);info.TextWrapping=TextWrapping.Wrap;info.MinHeight=40;info.Margin=new(0,6,0,0);
        this.Put(ToolsUI.Note("元の歌声と音源は残ります。音色や発音は変換先の音源により変わります。")).Margin=new(0,9,0,0);
        ResetDestination();
    }
    void ResetDestination(){replace.IsChecked=false;Refresh();}
    void Refresh()
    {
        studio.Audio.StopPreview();
        var melody=range?selected:all;
        var patch=target?.Generator?.External;
        int from=target?.From??0;
        summary.Text=(toV7?"UTAU　→　VOCALOID7":"VOCALOID7　→　UTAU")+$"　　{melody.Length} 音";
        Valid=false;Converted=[];info.Foreground=B(Muted);
        try{
            if(melody.Length==0)throw new InvalidDataException("変換する音符を選んでください。");
            if(!toV7){
                Converted=melody.Select(n=>VoiceConversion.ToUtau(n,origin,expression)).ToArray();
                info.Text=previewOnly?"表示中の音程・位置・長さ・歌詞をコピーします。調声を含める場合はパート編集に戻ってください。":
                    Singer==VoiceLibrary.Unassigned?"UTAU 音源は追加後に選べます。音符と歌詞は音源を選ぶ前から編集できます。":
                    expression?"ピッチカーブ・音程の微調整・声量・歌い始めと語尾の強さ・ビブラートを引き継ぎます。":"音程・位置・長さ・歌詞・ベロシティをコピーします。";
            }else{
                int limit=target==null||target.WholeSong?studio.Song.Limit:target.End;
                Existing=target==null?[]:Part==null||Part.Target==patch?.EditTarget?VocaloidTransfer.Ordered(target):Part.ToNotes(from,limit);
                replace.IsEnabled=Existing.Count>0;
                var converted=melody.Select(n=>VoiceConversion.ToVocaloid(studio.Song,n,Part?.Ai!=false,expression)).ToArray();
                Converted=VoiceConversion.Place(converted,Existing,from+(Part?.FirstTick??0),limit,!Replace,align);
                if(Part!=null)_=Part.Write(Combined(),from);
                info.Text=$"開始 {studio.Song.Position(Converted[0].Tick)}　・　"+
                    (Replace?$"変換先の {Existing.Count} 音を置き換えます。":Existing.Count>0?$"既存の {Existing.Count} 音の後に追加します。":"空のパートに追加します。")+
                    (Part==null?"\n接続後に空の歌声パートを選び、同期してください。":Part.Ai?
                        "\n調声は VOCALOID:AI 用に近い値へ変換できます。":"\nこのパートでは AI 調声を除いて変換します。");
            }
            Valid=true;
        }catch(InvalidDataException ex){info.Text=ex.Message;info.Foreground=B(Hot);}
        graph.Show(Converted,toV7);play.IsEnabled=Converted.Length>0;CanApply?.Invoke(Valid);
    }
}
