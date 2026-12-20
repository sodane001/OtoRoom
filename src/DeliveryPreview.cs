using System.Windows.Threading;
namespace OtoRoom;

public partial class Studio
{
    internal void ComparePerformance(Song song,MusicItem part,VocalLine line,int first,int end,bool live)
    {
        Audio.AuditionPrepared(song,part,line,first,end,live);
        previewItem=Item;comparing=false;
        UpdatePhrasePreview();Transport();
    }
    internal async void OpenDeliveryEditor()
    {
        var chosen=DeliverySelection();
        if(chosen.Length==0||loading!=null||rendering!=null||VstBusy)return;
        long initial=revision;
        var editor=new DeliveryEditor(this,chosen,testing);
        var dialog=Dialog("選択調声　｜　歌い方を聴き比べる",editor,686);
        var ok=(Button)((StackPanel)((StackPanel)dialog.Content).Children[1]).Children[1];
        ok.Content=Label("適用",13,Dark,true);ok.IsEnabled=false;
        editor.CanApply=valid=>ok.IsEnabled=valid;
        dialog.Closed+=(_,_)=>editor.Stop();
        if(dialog.ShowDialog()!=true||!ok.IsEnabled)return;
        if(initial!=revision||!chosen.SequenceEqual(DeliverySelection())){
            Status("選択した歌声が変わりました。もう一度選択してください。");return;
        }
        var draft=editor.Plan;
        await ApplyDelivery(n=>draft[n],editor.Pronounce);
    }
}

internal sealed partial class DeliveryEditor:StackPanel
{
    readonly DispatcherTimer playback=new(){Interval=TimeSpan.FromMilliseconds(50)};
    CancellationTokenSource? request;
    bool? listening;
    internal void Stop()
    {
        playback.Stop();request?.Cancel();request=null;
        if(listening!=null&&studio.Audio.PreviewSound==Synth.PhrasePreview)studio.StopVoiceAudition();
        listening=null;
        info.Text="試聴は歌声だけで再生します。";
        lane.CursorTick=-1;lane.InvalidateVisual();
        stop.IsEnabled=false;
    }
    internal async Task Listen(bool draft)
    {
        Stop();
        if(draft&&!Valid)return;
        using var cancel=request=new CancellationTokenSource();
        var token=cancel.Token;
        try{
            var song=studio.Song;
            // Copy the whole item for the same neighbours, ties and VCV
            // transitions as the real project. Only audition the chosen range.
            var edited=Plan;
            bool nearby=withContext.IsChecked==true,skip=shorten.IsChecked==true;
            var items=new List<(MusicItem Part,Note[] Selection)>();
            foreach(var (original,_) in studio.VoiceGroups()){
                var copy=original.Copy();
                var indices=Enumerable.Range(0,copy.Notes.Count).OrderBy(i=>copy.Notes[i].Tick).ToArray();
                var selection=new HashSet<Note>();
                for(int j=0;j<indices.Length;j++){
                    int i=indices[j];
                    if(!edited.TryGetValue(original.Notes[i],out var value))continue;
                    if(draft){
                        copy.Notes[i].Delivery=value;
                        copy.Notes[i].LongVowel=Pronounce(original.Notes[i]);
                    }
                    selection.Add(copy.Notes[i]);
                    if(nearby){
                        if(j>0&&VoiceCurve.Linked(copy.Notes[indices[j-1]],copy.Notes[i],song.Frame,true))selection.Add(copy.Notes[indices[j-1]]);
                        if(j+1<indices.Length&&VoiceCurve.Linked(copy.Notes[i],copy.Notes[indices[j+1]],song.Frame,true))selection.Add(copy.Notes[indices[j+1]]);
                    }
                }
                if(selection.Count>0)items.Add((copy,selection.ToArray()));
            }
            if(items.Count==0)return;
            if(studio.Audio.Capturing){studio.Status("録音を終了してから試聴してください。");return;}
            studio.Audio.Pause();stop.IsEnabled=true;
            info.Text="歌声を準備中…";
            var preview=await Task.Run(()=>{
                var source=items.Select(p=>(new VocalLine(p.Part,song.Frame,token),p.Selection));
                var line=VocalLine.Audition(source,out int first,out int end,skip,items.Select(p=>p.Part).ToArray());
                return (line,first,end);
            },token);
            if(token.IsCancellationRequested||request!=cancel||!IsVisible||song!=studio.Song)return;
            studio.ComparePerformance(song,items[0].Part,preview.line,preview.first,preview.end,!testing);
            listening=draft;
            info.Text=draft?"変更後を試聴中":"変更前を試聴中";
            playback.Start();UpdateCursor();
        }catch(OperationCanceledException)when(token.IsCancellationRequested){}
        catch(Exception ex){
            if(!token.IsCancellationRequested){Stop();info.Text="試聴できません　"+ex.Message;}
        }finally{
            if(request==cancel)request=null;
        }
    }
    void UpdateCursor()
    {
        int tick=studio.Audio.PhraseTick;
        if(tick<0){Stop();return;}
        lane.CursorTick=tick;lane.InvalidateVisual();
    }
}
