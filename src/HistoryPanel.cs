using static OtoRoom.ToolsUI;
namespace OtoRoom;

internal sealed record HistoryLine(long Id,string Description,string Track,DateTime Time);

public partial class Studio
{
    readonly Dictionary<long,HistoryLine> descriptions=[];
    internal HistoryPanel HistoryTool {get;private set;}=null!;
    void BuildHistory()
    {
        HistoryTool=new(this);
        Workspace.AddTool("history","操作履歴","\uE81C",HistoryTool,"fx");
    }
    static string OperationName(string source)=>source switch{
        "ApplySound"=>"音源を変更","InsertEffect"=>"エフェクトを追加","EffectRack" or "EffectOptions"=>"エフェクトを編集",
        "MoveEffect"=>"エフェクトの順序を変更","AppendEffects"=>"チェーンを追加","PresetMenu"=>"チェーンを変更",
        "SetEffectControls" or "RefreshEffectPanel" or "ResetEffect"=>"エフェクトの設定を変更",
        "EditParameter" or "Parameter"=>"パラメーターを調整","TrackPalette"=>"トラックの色を変更",
        "ItemNameBar"=>"アイテムのミュート","RefreshNoteInspector"=>"音符の設定を変更",
        "UseVst" or "RefreshVstPanel" or "RecordVst"=>"VST の設定を変更",
        "MasterChange"=>"マスタリングを変更","Mixer"=>"ミキサーを調整","Toggle"=>"ミュート・ソロを切り替え",
        "SetVisualStyle"=>"ビジュアライザーを変更","StageStyle"=>"ピアノロールビューを変更",
        "SetLyricMemo"=>"歌詞メモを編集","PlaceMarker"=>"タイムスタンプを編集","RemoveMarker"=>"タイムスタンプを削除",
        "AddTrack"=>"トラックを追加","RemoveTrack"=>"トラックを削除","ShiftTrack"=>"トラックの順序を変更",
        "Rename"=>"トラック名を変更","TagEditor" or "EditClipTags"=>"タグを編集","Paste"=>"貼り付け・複製",
        "BeginEdit" or "ChangeNotes"=>"音符を編集","DeleteNotes"=>"音符を削除","SetBars"=>"曲の長さを変更",
        "ResizeItem" or "SetAudioLength"=>"アイテムの長さを変更","MovePart" or "Finish"=>"アイテムを移動・調整",
        "SplitPart" or "SplitAudio"=>"アイテムを分割","RenameItem"=>"アイテム名を変更",
        "RemovePart"=>"アイテムを削除","AddPartWithMap"=>"アイテムを追加","AddClips"=>"音声を読み込み",
        "InsertAudioCopy"=>"音声を複製","MoveAudioTo"=>"音声を移動","ToggleReverse"=>"再生方向を変更",
        "AnalyzePitch"=>"ボーカルの音程を解析","Change"=>"ボーカルのピッチを補正","InsertTake"=>"録音テイクを配置",
        "ImportMaterials"=>"素材を読み込み","PlaceMaterial"=>"素材を配置","MaterialRows"=>"素材を編集",
        "SetScale"=>"スケールガイドを変更","AlignNotes"=>"スケールに合わせる","SetProgression"=>"コード進行を編集",
        "PlaceTracks"=>"伴奏を配置","InsertHarmony"=>"コード・アルペジオを配置",
        "PlaceBeat" or "BeatPattern" or "AdjustHit" or "DrumEntryTools" or "EditMenu" or "Adjust"=>"ドラムビートを編集",
        "SetDesign"=>"シンセの音色を編集","RecallPreset"=>"プリセットを適用","CommitTiming"=>"テンポ・拍子を変更",
        "Store" or "Apply"=>"中間点を編集","SetVoiceStyle" or "TuneSelected"=>"歌声を調声",
        "ApplyVoice" or "ApplyDelivery" or "MarkVoiceBreak"=>"歌唱表現を変更","UseSinger"=>"歌声ライブラリを変更",
        "EditLyric" or "AssignLyrics" or "ChangeLyrics"=>"歌詞を変更",
        "ConnectInstrument" or "CreateVocaloid7" or "VocaloidProperties" or "SetScoreReference"=>"歌声エディターを編集",
        _ when source.StartsWith("Mcp",StringComparison.Ordinal)=>"AI連携から編集",
        _ when source.Any(c=>c>=0x3000)=>source,
        _=>"プロジェクトを編集"
    };
    void RecordHistory(string action)
    {
        if(descriptions.Count>past.Count){
            var keep=past.Select(p=>p.Id).ToHashSet();
            foreach(var id in descriptions.Keys.Where(k=>!keep.Contains(k)).ToArray())descriptions.Remove(id);
        }
        descriptions[revision]=new(revision,OperationName(action),Current.Name,DateTime.Now);
    }
    internal long ActiveRevision=>revision;
    internal long SavedRevision=>saved;
    internal IEnumerable<HistoryLine> History()
    {
        foreach(long id in past.Select(p=>p.Id).Append(revision).Concat(future.AsEnumerable().Reverse().Select(f=>f.Id)))
            yield return descriptions.TryGetValue(id,out var d)?d:new(id,"プロジェクトを開いた状態","",default);
    }
    internal void GoToHistory(long? id,bool redo=false)
    {
        if(Recorder?.Active==true){Status("録音中は取り消しとやり直しをお待ちください。");return;}
        if(loading!=null||rendering!=null||!FlushVst())return;
        if(id.HasValue){
            if(id.Value==revision)return;
            redo=future.Any(x=>x.Id==id.Value);
            if(!redo&&!past.Any(x=>x.Id==id.Value))return;
        }
        var src=redo?future:past;var dest=redo?past:future;
        if(src.Count==0)return;
        // Move the existing snapshots, rebuilding audio and the dock just once.
        do{
            var state=src[^1];
            dest.Add(Snapshot(false) with{Selection=state.Selection==null?null:SelectionIndices()});
            int clip;(Song,Index,revision,clip,ItemFocus,_)=state;src.RemoveAt(src.Count-1);
            ClipSelection=clip>=0&&clip<Current.Clips.Count?Current.Clips[clip]:null;
            Selected.Clear();
            if(state.Selection!=null)foreach(var (i,j) in state.Selection)
                if(i<Current.Items.Count&&j<Current.Items[i].Notes.Count)Selected.Add(Current.Items[i].Notes[j]);
        }while(id!=null&&revision!=id&&src.Count!=0);
        Audio.Plugins.RestoreUnchanged(Song);
        QueueVocaloid();
        RefreshAll();Roll.Center();Timeline.Reveal();
        if(Selected.MinBy(n=>n.Tick) is {} selected){Roll.Reveal(selected);if(Item.Vocal)VocalRoll.Reveal(selected);}
        Status(id!=null?"操作履歴から復元しました":redo?"やり直しました":"元に戻しました");
    }
}

internal sealed class HistoryPanel:DockPanel
{
    readonly Studio s;
    readonly TextBlock count=Label("",11.5,Muted);
    readonly Button undo,redo;
    readonly StackPanel list=new();
    (long,long,int) shown=(-1,-1,0);
    internal HistoryPanel(Studio owner)
    {
        s=owner;
        var bar=this.Put(new DockPanel{Background=B(Header),Height=31},Dock.Top);
        undo=bar.Put(Btn(Pair("\uE7A7","元に戻す",Ink,12),()=>s.Undo(),s.ShortcutText("undo"),100,25),margin:3);
        redo=bar.Put(Btn(Pair("\uE7A6","やり直す",Ink,12),()=>s.Undo(true),s.ShortcutText("redo"),100,25),margin:3);
        bar.Put(count,margin:6);
        this.Put(ToolsUI.Note("行をクリックすると、その操作の直後に戻ります。戻ってから編集すると、それより後の履歴は消えます。"),Dock.Bottom);
        this.Put(Scroll(list));
        IsVisibleChanged+=(_,_)=>{if(IsVisible)Sync(true);};
    }
    internal void Sync(bool force=false)
    {
        if(!IsVisible)return;
        undo.ToolTip=s.ShortcutText("undo");redo.ToolTip=s.ShortcutText("redo");
        var entries=s.History().ToArray();
        int current=Array.FindIndex(entries,x=>x.Id==s.ActiveRevision);
        undo.IsEnabled=current>0&&s.Recorder?.Active!=true;
        redo.IsEnabled=current<entries.Length-1&&s.Recorder?.Active!=true;
        var key=(s.ActiveRevision,s.SavedRevision,entries.Length);
        if(!force&&key==shown)return;
        shown=key;count.Text=$"{current} / {entries.Length-1}";
        list.Children.Clear();
        for(int i=0;i<entries.Length;i++){
            var line=entries[i];bool active=i==current,stored=line.Id==s.SavedRevision;
            var row=new DockPanel();
            row.Put(Label(active?"▶":"",10,Accent)).Width=21;
            if(stored)row.Put(Label("保存済",10.5,"#B0CCFB"),Dock.Right,3);
            row.Put(Label(line.Time==default?"":line.Time.ToString("HH:mm:ss"),11.2,Muted),Dock.Right,5);
            var title=row.Put(Label(line.Description,12,active?Accent:Ink,active));
            title.TextTrimming=TextTrimming.CharacterEllipsis;
            var item=list.Put(Btn(row,()=>s.GoToHistory(line.Id),line.Description+(line.Track==""?"":"　｜　"+line.Track),
                double.NaN,29,active?"#254840":i%2==0?Bg:Field));
            item.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            item.Padding=new(6,1,3,1);item.Tag=line.Id;item.Opacity=i>current?.57:1;
            if(active)Dispatcher.BeginInvoke(()=>{if(item.IsVisible)item.BringIntoView();},System.Windows.Threading.DispatcherPriority.Loaded);
        }
    }
}
