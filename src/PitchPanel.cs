using static OtoRoom.ToolsUI;
using static System.Math;
namespace OtoRoom;

public partial class Studio
{
    internal PitchPanel PitchEditor {get;private set;}=null!;
    FrameworkElement notesArea=null!;
    Grid PianoWorkspace(FrameworkElement notes)
    {
        notesArea=notes;
        PitchEditor=new(this);
        var root=new Grid();root.Put(notesArea);root.Put(PitchEditor);
        return root;
    }
    void SyncPianoWorkspace()
    {
        if(PitchEditor==null)return;
        notesArea.Visibility=ClipSelection!=null?Visibility.Collapsed:Visibility.Visible;
        PitchEditor.Sync(ClipSelection);
    }
    internal void OpenPitch()
    {
        if(ClipSelection==null){Status("タイムラインでボーカルの MP3 または WAV を選択してください。");return;}
        Workspace.Activate("roll");
        PitchEditor.Graph.CenterPitch();PitchEditor.Graph.Focus();
        if(ClipSelection.Correction==null)_=AnalyzePitch();
    }
    internal async Task AnalyzePitch(CancellationToken? request=null)
    {
        if(ClipSelection is not {} c||loading!=null||rendering!=null||Recorder.Active)return;
        if(request==null&&c.Correction is {Regions:var parts}&&parts.Any(n=>n.Changed)&&!testing&&
           MessageBox.Show(this,"再解析すると、このクリップの補正はリセットされます。続けますか？","ボーカルの再解析",
                MessageBoxButton.OKCancel,MessageBoxImage.Information)!=MessageBoxResult.OK)return;
        using var cts=loading=request.HasValue?CancellationTokenSource.CreateLinkedTokenSource(request.Value):new();
        Busy(true);
        try{
            Status("ボーカルの音程を解析中…");
            var report=new Progress<int>(n=>{if(loading==cts)Status($"ボーカルの音程を解析中　{n}%");});
            var copy=c.Copy();
            var pitch=await Task.Run(()=>SingerAnalysis.Detect(copy,cts.Token,report),cts.Token);
            cts.Token.ThrowIfCancellationRequested();
            if(c!=ClipSelection)return;
            if(pitch==null){Status("音程を検出できません。伴奏の入っていない歌声を選んでください。");return;}
            // Manual splits change region indices. Never apply the old
            // selection to another syllable with the same array index.
            PitchEditor.Graph.Cancel();
            PitchEditor.Graph.Selected.Clear();
            Edit(()=>c.Correction=pitch);
            PitchEditor.Graph.CenterPitch();
            Status($"ボーカルから {pitch.Regions.Length} 音を検出　｜　上下にドラッグで移動、空白をドラッグで範囲選択");
        }catch(OperationCanceledException){if(request.HasValue)throw;Status("ボーカルの解析を中止しました。");}
        catch(Exception e){if(testing||request.HasValue)throw;Error(e);}
        finally{loading=null;Busy(false);}
    }
    internal void HearPitch()
    {
        if(ClipSelection is not {} c)return;
        var indices=PitchEditor.Graph.Selected;
        var notes=c.Correction?.Regions.Where((n,i)=>n.Meets(c)&&indices.Contains(i)).ToArray();
        if(notes is {Length:>0}){
            int lo=Max(c.In,notes.Min(n=>n.Start)-4410),hi=Min(c.In+c.Frames,notes.Max(n=>n.End)+8820);
            int first=c.Reverse?c.In+c.Frames-hi:lo-c.In;
            PreviewAudio(c,first,hi-lo);
        }else PreviewAudio(c);
    }
}

internal sealed class PitchPanel:DockPanel
{
    readonly Studio s;
    internal readonly PitchGrid Graph;
    readonly Button analyze,tune,restore,source,split;
    readonly TextBlock summary=Label("",11.7,Muted);
    readonly ValueBox amount=new(0,100,90,53,"目標の音階に近づける割合（%）");
    readonly ValueBox tighten=new(0,100,18,53,"揺れの補正率（%）。0 でビブラートを残し、100 で音の中心に固定します。");
    readonly ValueBox shift=new(-1200,1200,0,69,"選択した音の移動量。100 cent が半音です。");
    readonly CheckBox bypass,guide;
    readonly UIElement fine;
    internal PitchPanel(Studio studio)
    {
        s=studio;Graph=new(studio,this){Focusable=true,ClipToBounds=true};
        Visibility=Visibility.Collapsed;
        var bar=Toolbar(this);
        bar.Put(Label("ボーカル補正",12,Accent,true),margin:5);
        analyze=bar.Put(Primary("音程を解析",()=>_=s.AnalyzePitch(),84,"伴奏の入っていない単独の歌声に適しています。"),margin:3);
        bar.Put(Btn("鼻歌を採譜",()=>_=s.Transcribe(s.ClipSelection),"選択中の音声の補正・トリミングを反映して音符を作ります。",85,25,"#315957"),margin:2);
        bar.Put(UI.Icon("\uE768",s.HearPitch,"選択した音を試聴・停止（最長 10 秒）",30,13,Accent),margin:2);
        bar.Put(Divider());
        bar.Put(Label("強さ",11.8,Muted),margin:3);bar.Put(amount);bar.Put(Label("%",11.5,Muted),margin:2);
        bar.Put(Label("揺れ補正",11.8,Muted),margin:5);bar.Put(tighten);bar.Put(Label("%",11.5,Muted),margin:2);
        guide=bar.Put(Check("スケール",false,null,"スケールガイドの構成音に合わせます。オフでは半音単位で合わせます。"),margin:5);
        tune=bar.Put(Btn("自動補正",Auto,"選択中の音を補正します。未選択ならこのクリップ内の全音が対象です。",72,25,Edge),margin:3);
        restore=bar.Put(Btn("元に戻す",ResetPitch,"選択した音の補正を解除します。未選択ならクリップ全体を解除します。",78,25,Edge),margin:3);
        bypass=bar.Put(Check("原音",false,Bypass,"チェック中は補正を一時停止し、原音と聴き比べられます。"),margin:6);
        bar.Put(Divider());
        bar.Put(UI.Icon("\uE71F",()=>Graph.Zoom(-1),"縮小",28,13));
        bar.Put(UI.Icon("\uE71E",()=>Graph.Zoom(1),"拡大",28,13));
        bar.Put(UI.Icon("\uE740",Graph.CenterPitch,"音程を中央に表示",28,13));
        bar.Put(Btn("音符へ",()=>s.SelectAudio(null),"クリップの選択を解除して通常のピアノロールに戻ります。",60,25,Edge),margin:4);
        var footer=this.Put(new DockPanel{Height=29,Background=B(Header)},Dock.Bottom);
        var actions=Row();fine=actions;
        footer.Put(actions,Dock.Right);
        source=actions.Put(Btn("全選択",Graph.SelectAll,"すべての音域を選択",61,23,Edge),margin:2);
        split=actions.Put(Btn("分割",Graph.SplitHere,"再生位置で音の区切りを分けます。",49,23,Edge),margin:2);
        actions.Put(Label("移動",11,Muted),margin:4);
        actions.Put(shift);shift.Edited+=SetShift;
        actions.Put(Label("cent",11,Muted),margin:5);
        footer.Put(summary,margin:7);
        summary.TextTrimming=TextTrimming.CharacterEllipsis;
        this.Put(Graph);
    }
    internal void Sync(AudioClip? c)
    {
        Visibility=c==null?Visibility.Collapsed:Visibility.Visible;
        Graph.SetClip(c);
        if(c==null)return;
        guide.IsEnabled=s.Song.Guidance!=null;
        guide.Content=s.Song.Guidance is {} g?g.Title:"スケール未設定";
        if(!guide.IsEnabled)guide.IsChecked=false;
        guide.ToolTip=guide.IsEnabled?"オンにするとスケール内の音に自動補正します。":"ツール → スケールガイド で調を選べます。";
        bool analyzed=c.Correction!=null;
        analyze.Content=Label(analyzed?"再解析":"音程を解析",12,Dark,true);
        bypass.IsChecked=c.Correction?.Bypass==true;
        tune.IsEnabled=restore.IsEnabled=bypass.IsEnabled=source.IsEnabled=analyzed;
        fine.Visibility=analyzed?Visibility.Visible:Visibility.Collapsed;
        SelectionInfo();Graph.InvalidateVisual();
    }
    internal void SelectionInfo(int drag=0)
    {
        var active=s.ClipSelection;
        if(active==null)return;
        var sel=Graph.Selected;
        var notes=active.Correction?.Regions;
        split.IsEnabled=sel.Count==1;
        shift.IsEnabled=sel.Count!=0;
        string msg;
        if(notes is not {} items)msg="「音程を解析」で歌声を音ごとに表示できます。";
        else if(sel.Count==0){
            msg=$"{items.Count(n=>n.Meets(active))} 音　｜　全体を補正　・　ドラッグで範囲選択　・　Alt＋ホイールで上下移動";
            shift.Value=0;
        }else{
            var n=items[sel.Min()];
            if(!shift.IsKeyboardFocusWithin)shift.Value=Clamp(n.Shift+drag,-1200,1200);
            msg=sel.Count==1?$"{PitchGrid.NoteLabel(n.Center)}  →  {PitchGrid.NoteLabel(n.Target+drag)}　｜　Shift で微調整":$"{sel.Count} 音選択　｜　上下ドラッグでまとめて移動";
        }
        summary.Text=msg;summary.ToolTip=active.Name+"　｜　"+msg;
    }
    internal void Change(SingerPitch value)
    {
        if(s.ClipSelection is not {Correction:{} old} c||old==value||
           old.Bypass==value.Bypass&&old.Regions.SequenceEqual(value.Regions))return;
        s.Edit(()=>c.Correction=value);
        s.Status($"ボーカル補正　｜　{c.Name}　・　"+(value.Bypass?"原音で試聴":$"{value.Regions.Count(x=>x.Changed&&x.Meets(c))} 音を補正中"));
    }
    void Apply(Func<PitchRegion,PitchRegion> edit)
    {
        if(s.ClipSelection is {Correction:{} p} clip)Change(p.Edit(Graph.Selected,clip,edit));
    }
    internal void Auto()=>Apply(n=>n.Tune(guide.IsChecked==true?s.Song.Guidance:null,amount.Value,tighten.Value));
    internal void ResetPitch()=>Apply(n=>n with{Shift=0,Strength=0});
    void Bypass(bool dry){if(s.ClipSelection?.Correction is {} p)Change(p with{Bypass=dry});}
    void SetShift(int value){if(Graph.Selected.Count!=0)Apply(n=>n with{Shift=value});}
    internal void Nudge(int cents)
    {
        if(Graph.Selected.Count==0||cents==0)return;
        Apply(n=>n with{Shift=Clamp(n.Shift+cents,-1200,1200)});
    }
}
